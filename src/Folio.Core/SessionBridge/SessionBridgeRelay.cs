using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Microsoft.Extensions.Logging;

namespace Folio.Core.SessionBridge;

/// <summary>
/// The logic of <c>folio bridge</c> (ADR 0840): relays one Claude session's JSON lines between the mod's pipes (this process's
/// standard input and output) and Folio's <c>inbox</c> capability. The process shows no UI and never activates a window; the
/// Folio it may start is started quietly by the connector.
/// <list type="number">
/// <item>Lines before a valid <c>hello</c> are answered with an <c>error</c> line (<c>helloFirst</c>, or why the line is invalid).
/// End of input before a hello exits 0 without touching Folio.</item>
/// <item>On <c>hello</c> it connects (<see cref="IInboxConnector"/>, which starts Folio quietly if none runs, or with
/// <c>--no-start</c> connects to a running one only) and writes Folio's
/// <c>welcome</c>. If Folio cannot be reached it writes <c>error folioUnavailable</c> and exits 3; if Folio does not accept
/// sessions or refuses this one, the error and exit 4.</item>
/// <item>Then each input line is validated (<see cref="SessionBridgeCodec"/>, direction to Folio) and must name the hello's
/// session; a bad line gets an <c>error</c> line and is not forwarded, and the relay keeps running. Folio's answers (only for
/// this session) and errors are written as lines.</item>
/// <item>End of input sends <c>bye</c> (unless the session sent it) and exits 0; a <c>bye</c> line is forwarded and exits 0.
/// Losing Folio writes <c>error disconnected</c> and exits 3; the mod may start a new bridge and say hello again.</item>
/// </list>
/// Standard output carries protocol lines only.
/// </summary>
public static class SessionBridgeRelay
{
    private static readonly TimeSpan ByeTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Runs the relay until the session ends or Folio goes away; returns the process exit code (<see cref="ExitCodes"/>).</summary>
    public static async Task<int> RunAsync(Stream input, Stream output, IInboxConnector connector, ILogger logger, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(connector);
        ArgumentNullException.ThrowIfNull(logger);

        var reader = new JsonLineReader(input);
        var writer = new LineWriter(output);

        SessionHello? hello = await ReadHelloAsync(reader, writer, cancellationToken).ConfigureAwait(false);
        if (hello is null)
        {
            logger.LogInformation("folio bridge: input ended before a hello; nothing to relay");
            return ExitCodes.Success;
        }

        int sessionVersion = SessionBridgeProtocol.VersionOf(hello);

        // While Folio is reached (and may ask the person, up to two minutes), standard input is still watched: a session that ends
        // meanwhile stops the attempt, so Folio's prompt for it goes away. A line that arrives meanwhile is kept for the relay.
        Task<SessionParseResult?> firstLine = ReadOrEndAsync(reader, logger, cancellationToken);
        IInboxConnection connection;
        using var connecting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            Task<IInboxConnection> connect = connector.ConnectAsync(
                hello, (waiting, ct) => OnWaitingAsync(waiting, sessionVersion, writer, hello.Session, logger), connecting.Token);
            if (await Task.WhenAny(connect, firstLine).ConfigureAwait(false) == firstLine && await firstLine.ConfigureAwait(false) is null)
            {
                logger.LogInformation("folio bridge: session {Session} ended before Folio welcomed it", hello.Session);
                await connecting.CancelAsync().ConfigureAwait(false);
                await AbandonAsync(connect, hello.Session, logger).ConfigureAwait(false);
                return ExitCodes.Success;
            }

            connection = await connect.ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InboxUnavailableException or SessionRefusedException)
        {
            SessionError error = ex is SessionRefusedException refused
                ? refused.Error
                : SessionBridgeCodec.Error(SessionBridgeProtocol.ErrorCodes.InboxUnavailable, ex.Message);
            logger.LogWarning("folio bridge: session {Session} not accepted: {Code} {Message}", hello.Session, error.Code, error.Message);
            await writer.TryWriteAsync(error).ConfigureAwait(false);
            return ExitCodes.RequestRejected;
        }
        catch (Exception ex) when (ex is IpcException or TimeoutException or UnauthorizedAccessException or IOException)
        {
            logger.LogWarning(ex, "folio bridge: Folio could not be reached for session {Session}", hello.Session);
            await writer.TryWriteAsync(SessionBridgeCodec.Error(SessionBridgeProtocol.ErrorCodes.FolioUnavailable, "Folio could not be reached or started: " + ex.Message))
                .ConfigureAwait(false);
            return ExitCodes.InstanceUnavailable;
        }

        await using (connection.ConfigureAwait(false))
        {
            logger.LogInformation("folio bridge: session {Session} connected", hello.Session);
            // The session hears the version it said (or an older Folio's), never more than it speaks.
            var welcome = new SessionWelcome(Math.Min(sessionVersion, connection.Welcome.Protocol));
            if (!await writer.TryWriteAsync(welcome).ConfigureAwait(false))
            {
                await TrySendByeAsync(connection, hello.Session, logger).ConfigureAwait(false);
                return ExitCodes.Success;
            }

            using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Task<int> fromFolio = PumpFromFolioAsync(connection, writer, hello.Session, welcome.Protocol, logger, stop.Token);
            Task<int> fromSession = PumpFromSessionAsync(reader, firstLine, writer, connection, hello.Session, welcome.Protocol, logger, stop.Token);
            Task<int> first = await Task.WhenAny(fromFolio, fromSession).ConfigureAwait(false);
            await stop.CancelAsync().ConfigureAwait(false);
            if (first == fromSession)
            {
                // The session ended (bye sent): stop listening to Folio before the connection is closed.
                await Swallow(fromFolio).ConfigureAwait(false);
                return await fromSession.ConfigureAwait(false);
            }

            // Folio went away. Reading standard input may not observe cancellation, so the input pump is left behind: the
            // process exits with this code right after.
            _ = Swallow(fromSession);
            return await fromFolio.ConfigureAwait(false);
        }
    }

    private static async Task<SessionHello?> ReadHelloAsync(JsonLineReader reader, LineWriter writer, CancellationToken cancellationToken)
    {
        while (true)
        {
            SessionParseResult? parsed = await ReadMessageAsync(reader, cancellationToken).ConfigureAwait(false);
            if (parsed is null)
            {
                return null;
            }

            switch (parsed.Message)
            {
                case null:
                    await writer.TryWriteAsync(parsed.Error!).ConfigureAwait(false);
                    break;
                case SessionHello { Protocol: { } version } when !SessionBridgeProtocol.IsSupported(version):
                    await writer.TryWriteAsync(SessionBridgeCodec.Error(
                        SessionBridgeProtocol.ErrorCodes.UnsupportedProtocol,
                        $"This Folio speaks session bridge protocol {SessionBridgeProtocol.MinVersion} to {SessionBridgeProtocol.Version}, not {version}."))
                        .ConfigureAwait(false);
                    break;
                case SessionHello hello:
                    return hello;
                default:
                    await writer.TryWriteAsync(SessionBridgeCodec.Error(
                        SessionBridgeProtocol.ErrorCodes.HelloFirst, "Send 'hello' first.", InboxEndpoint.IdOf(parsed.Message))).ConfigureAwait(false);
                    break;
            }
        }
    }

    // The next non-blank line, parsed (to Folio); null at the end of input. A line that is too long becomes an error result.
    private static async Task<SessionParseResult?> ReadMessageAsync(JsonLineReader reader, CancellationToken cancellationToken)
    {
        while (true)
        {
            LineRead line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            switch (line.Kind)
            {
                case LineReadKind.End:
                    return null;
                case LineReadKind.TooLong:
                    return new SessionParseResult(null, SessionBridgeCodec.Error(
                        SessionBridgeProtocol.ErrorCodes.LineTooLong, $"The line is longer than {SessionBridgeProtocol.MaxLineBytes} bytes."));
                default:
                    if (IsBlank(line.Bytes.Span))
                    {
                        continue;
                    }

                    return SessionBridgeCodec.Parse(line.Bytes.Span, SessionBridgeDirection.ToFolio);
            }
        }
    }

    // ReadMessageAsync, with a broken standard input read as its end.
    private static async Task<SessionParseResult?> ReadOrEndAsync(JsonLineReader reader, ILogger logger, CancellationToken cancellationToken)
    {
        try
        {
            return await ReadMessageAsync(reader, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException ex)
        {
            logger.LogInformation("folio bridge: standard input broke ({Message}); ending the session", ex.Message);
            return null;
        }
    }

    // Folio holds the hello (it asks the person). A session of protocol 2 or later gets the 'waiting' line; an older one cannot
    // read it, so the wait is only logged (standard error) and the session simply hears its welcome or refusal later. Standard
    // output stays protocol lines only.
    private static async Task OnWaitingAsync(SessionWaiting waiting, int sessionVersion, LineWriter writer, string session, ILogger logger)
    {
        logger.LogInformation("folio bridge: Folio holds session {Session}'s hello ({Reason}): {Message}", session, waiting.Reason, waiting.Message);
        if (sessionVersion >= SessionBridgeProtocol.WaitingVersion)
        {
            await writer.TryWriteAsync(waiting).ConfigureAwait(false);
        }
    }

    // The session ended while its hello was still on the way: whatever the attempt became, the session is not there to use it.
    private static async Task AbandonAsync(Task<IInboxConnection> connect, string session, ILogger logger)
    {
        try
        {
            IInboxConnection connection = await connect.ConfigureAwait(false);
            await using (connection.ConfigureAwait(false))
            {
                await TrySendByeAsync(connection, session, logger).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IpcException or TimeoutException or UnauthorizedAccessException or IOException)
        {
            // Cancelled, refused or unreachable: nothing to close.
        }
    }

    private static async Task<int> PumpFromSessionAsync(
        JsonLineReader reader,
        Task<SessionParseResult?> firstLine,
        LineWriter writer,
        IInboxConnection connection,
        string session,
        int version,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        Task<SessionParseResult?>? pending = firstLine;
        while (true)
        {
            // The first line was already being read while Folio was reached.
            SessionParseResult? parsed = pending is not null
                ? await pending.WaitAsync(cancellationToken).ConfigureAwait(false)
                : await ReadOrEndAsync(reader, logger, cancellationToken).ConfigureAwait(false);
            pending = null;

            if (parsed is null)
            {
                logger.LogInformation("folio bridge: standard input ended; saying bye for session {Session}", session);
                await TrySendByeAsync(connection, session, logger).ConfigureAwait(false);
                return ExitCodes.Success;
            }

            if (parsed.Message is not { } message)
            {
                await writer.TryWriteAsync(parsed.Error!).ConfigureAwait(false);
                continue;
            }

            string? id = InboxEndpoint.IdOf(message);
            if (message is SessionHello)
            {
                await writer.TryWriteAsync(SessionBridgeCodec.Error(SessionBridgeProtocol.ErrorCodes.HelloFirst, "'hello' was already sent; one bridge serves one session."))
                    .ConfigureAwait(false);
                continue;
            }

            if (InboxEndpoint.SessionOf(message) is { } other && other != session)
            {
                await writer.TryWriteAsync(SessionBridgeCodec.Error(
                    SessionBridgeProtocol.ErrorCodes.WrongSession, "The message names another session than this bridge's 'hello'.", id)).ConfigureAwait(false);
                continue;
            }

            // The bridge always speaks the newest protocol on the pipe, so Folio cannot see what the session said: the version the
            // session was welcomed at (its own, or an older Folio's) decides here.
            if (InboxEndpoint.RefusedForVersion(message, version) is { } tooNew)
            {
                await writer.TryWriteAsync(tooNew).ConfigureAwait(false);
                continue;
            }

            try
            {
                await connection.SendAsync(message, cancellationToken).ConfigureAwait(false);
            }
            catch (ArgumentException ex)
            {
                // A line within the limit that is longer when written again (emoji are escaped): this one is refused, the session goes on.
                logger.LogWarning("folio bridge: a '{Type}' could not be passed on ({Message})", message.Type, ex.Message);
                await writer.TryWriteAsync(SessionBridgeCodec.Error(
                    SessionBridgeProtocol.ErrorCodes.LineTooLong,
                    $"The message is longer than {SessionBridgeProtocol.MaxLineBytes} bytes when it is passed on to Folio. Shorten its text.",
                    id)).ConfigureAwait(false);
                continue;
            }
            catch (IpcException ex)
            {
                // Folio is gone; the other pump reports it.
                logger.LogInformation("folio bridge: sending to Folio failed ({Message})", ex.Message);
                await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
            }

            if (message is SessionBye)
            {
                logger.LogInformation("folio bridge: session {Session} said bye", session);
                return ExitCodes.Success;
            }
        }
    }

    private static async Task<int> PumpFromFolioAsync(
        IInboxConnection connection, LineWriter writer, string session, int version, ILogger logger, CancellationToken cancellationToken)
    {
        string reason;
        try
        {
            while (true)
            {
                SessionMessage? message = await connection.ReceiveAsync(cancellationToken).ConfigureAwait(false);
                if (message is null)
                {
                    reason = "Folio closed the connection.";
                    break;
                }

                switch (message)
                {
                    case SessionAnswer answer when answer.Session != session:
                        // Never pass on an answer meant for another session (concept section 6).
                        logger.LogWarning("folio bridge: dropped an answer for another session");
                        break;
                    case SessionAnswer { AsCorrection: true } correction when version < SessionBridgeProtocol.CorrectionVersion:
                        // The session was welcomed at a version that cannot read the flag. Passing the answer on without it would
                        // hide that it corrects a guess, so it is not passed on, and Folio hears that it failed.
                        logger.LogWarning("folio bridge: a correction cannot go to session {Session} (protocol {Version})", session, version);
                        await TryReportFailedAsync(
                            connection,
                            new SessionAnswerFailed(
                                correction.Id,
                                $"the session speaks protocol {version}, which cannot take an answer sent as a correction",
                                session),
                            logger).ConfigureAwait(false);
                        break;
                    case SessionAnswer or SessionError:
                        if (!await writer.TryWriteAsync(message).ConfigureAwait(false))
                        {
                            logger.LogInformation("folio bridge: standard output closed");
                        }

                        break;
                    default:
                        logger.LogWarning("folio bridge: ignored an unexpected '{Type}' from Folio", message.Type);
                        break;
                }
            }
        }
        catch (IpcException ex)
        {
            reason = ex is IpcRemoteErrorException { Code: IpcProtocol.ErrorCodes.ShuttingDown } ? "Folio is shutting down." : "The connection to Folio was lost: " + ex.Message;
        }

        logger.LogInformation("folio bridge: {Reason}", reason);
        await writer.TryWriteAsync(SessionBridgeCodec.Error(SessionBridgeProtocol.ErrorCodes.Disconnected, reason)).ConfigureAwait(false);
        return ExitCodes.InstanceUnavailable;
    }

    private static async Task TrySendByeAsync(IInboxConnection connection, string session, ILogger logger)
    {
        try
        {
            using var timeout = new CancellationTokenSource(ByeTimeout);
            await connection.SendAsync(new SessionBye(session), timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IpcException or OperationCanceledException)
        {
            logger.LogInformation("folio bridge: could not say bye ({Message})", ex.Message);
        }
    }

    private static async Task TryReportFailedAsync(IInboxConnection connection, SessionAnswerFailed failed, ILogger logger)
    {
        try
        {
            using var timeout = new CancellationTokenSource(ByeTimeout);
            await connection.SendAsync(failed, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IpcException or OperationCanceledException)
        {
            // Folio is gone; this pump reports the loss when its next read fails.
            logger.LogInformation("folio bridge: could not report the refused correction ({Message})", ex.Message);
        }
    }

    private static async Task<int> Swallow(Task<int> task)
    {
        try
        {
            return await task.ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IpcException or IOException or ObjectDisposedException)
        {
            return ExitCodes.Success;
        }
    }

    private static bool IsBlank(ReadOnlySpan<byte> line)
    {
        foreach (byte b in line)
        {
            if (b is not ((byte)' ' or (byte)'\t' or (byte)'\r'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Writes whole lines to standard output, one at a time.</summary>
    private sealed class LineWriter(Stream output)
    {
        private readonly SemaphoreSlim _lock = new(1, 1);
        private bool _broken;

        // False when the output is gone (the mod closed its end).
        public async Task<bool> TryWriteAsync(SessionMessage message)
        {
            byte[] json = SessionBridgeCodec.SerializeToUtf8(message);
            byte[] line = new byte[json.Length + 1];
            json.CopyTo(line, 0);
            line[^1] = (byte)'\n';
            await _lock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (_broken)
                {
                    return false;
                }

                await output.WriteAsync(line).ConfigureAwait(false);
                await output.FlushAsync().ConfigureAwait(false);
                return true;
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException)
            {
                _broken = true;
                return false;
            }
            finally
            {
                _lock.Release();
            }
        }
    }
}
