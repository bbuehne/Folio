using System.IO.Pipelines;
using System.Text;
using System.Threading.Channels;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Folio.Core.SessionBridge;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static Folio.Core.Tests.Ipc.IpcTestSupport;
using Codes = Folio.Core.SessionBridge.SessionBridgeProtocol.ErrorCodes;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.SessionBridge;

/// <summary>
/// <c>folio bridge</c>'s relay (ADR 0840) between fake standard input/output and a fake Folio connection: hello first, validation
/// without crashing, forwarding both ways, session isolation, end of input sending bye, Folio going away, and connection failures.
/// </summary>
public sealed class SessionBridgeRelayTests
{
    private static readonly string HelloLine = HereInJson("""{"type":"hello","session":"s-1","name":"Work","cwd":"C:\\src","client":"test/1"}""");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EndOfInputBeforeHello_ExitsZero_WithoutTouchingFolio()
    {
        await using var bridge = new Harness();

        await bridge.CloseInputAsync();

        Assert.Equal(ExitCodes.Success, await bridge.ExitCodeAsync());
        Assert.Equal(0, bridge.Connector.Connects);
    }

    [Fact]
    public async Task LinesBeforeHello_AreRefused_ThenHelloConnects_AndTheWelcomeIsWritten()
    {
        await using var bridge = new Harness();

        await bridge.WriteAsync("""{"type":"item.add","session":"s-1","id":"q1","kind":"note","title":"early"}""");
        await bridge.WriteAsync("not json");
        await bridge.WriteAsync("   ");
        await bridge.WriteAsync(HelloLine);

        Assert.Equal((Codes.HelloFirst, "q1"), Error(await bridge.ReadAsync()));
        Assert.Equal(Codes.Malformed, Error(await bridge.ReadAsync()).Code);
        Assert.Equal(new SessionWelcome(1), await bridge.ReadAsync());
        Assert.Equal(new SessionHello("s-1", "Work", Here(@"C:\src"), "test/1"), Assert.Single(bridge.Connector.Hellos));
    }

    [Fact]
    public async Task ValidLines_AreForwarded_BadOnesRefused_WithoutStoppingTheRelay()
    {
        await using var bridge = await Harness.ConnectedAsync();

        await bridge.WriteAsync("""{"type":"item.add","session":"s-1","id":"q1","kind":"question","title":"Port?","options":["80","8080"],"priority":"high"}""");
        await bridge.WriteAsync("""{"type":"item.add","session":"s-1","id":"q2","kind":"bogus","title":"t"}""");
        await bridge.WriteAsync("""{"type":"approve","session":"s-1"}""");
        await bridge.WriteAsync("{\"type\":\"bye\",\"session\":\"s-1\"" + new string(' ', SessionBridgeProtocol.MaxLineBytes) + "}");
        await bridge.WriteAsync([0x7B, 0xC3, 0x28, 0x7D]);
        await bridge.WriteAsync("""{"type":"item.update","session":"s-1","id":"q1","title":"Which port?"}""");

        Assert.Equal("q1", Assert.IsType<SessionItemAdd>(await bridge.Connection.SentAsync()).Id);
        Assert.Equal((Codes.Invalid, "q2"), Error(await bridge.ReadAsync()));
        Assert.Equal(Codes.UnknownType, Error(await bridge.ReadAsync()).Code);
        Assert.Equal(Codes.LineTooLong, Error(await bridge.ReadAsync()).Code);
        Assert.Equal(Codes.Malformed, Error(await bridge.ReadAsync()).Code);
        Assert.Equal("Which port?", Assert.IsType<SessionItemUpdate>(await bridge.Connection.SentAsync()).Title);
        Assert.False(bridge.Run.IsCompleted);
    }

    [Fact]
    public async Task ALongLineInAnotherScript_IsPassedOn_AlthoughItsEscapedFormWouldNotFit()
    {
        await using var bridge = await Harness.ConnectedAsync();
        string body = new('漢', SessionBridgeProtocol.MaxBodyLength);

        await bridge.WriteAsync($$"""{"type":"item.add","session":"s-1","id":"q1","kind":"note","title":"t","body":"{{body}}"}""");

        Assert.Equal(body, Assert.IsType<SessionItemAdd>(await bridge.Connection.SentAsync()).Body);
    }

    [Fact]
    public async Task ALineThatGrowsPastTheLimitWhenPassedOn_IsRefused_AndTheRelayGoesOn()
    {
        await using var bridge = await Harness.ConnectedAsync();
        string body = string.Concat(Enumerable.Repeat("\U0001F600", SessionBridgeProtocol.MaxBodyLength / 2));

        await bridge.WriteAsync($$"""{"type":"item.add","session":"s-1","id":"q1","kind":"note","title":"t","body":"{{body}}"}""");
        await bridge.WriteAsync("""{"type":"item.add","session":"s-1","id":"q2","kind":"note","title":"next"}""");

        Assert.Equal((Codes.LineTooLong, "q1"), Error(await bridge.ReadAsync()));
        Assert.Equal("q2", Assert.IsType<SessionItemAdd>(await bridge.Connection.SentAsync()).Id);
        Assert.False(bridge.Run.IsCompleted);
    }

    [Fact]
    public async Task OneBridgeServesOneSession()
    {
        await using var bridge = await Harness.ConnectedAsync();

        await bridge.WriteAsync("""{"type":"item.add","session":"s-2","id":"q1","kind":"note","title":"other"}""");
        await bridge.WriteAsync(HelloLine.Replace("s-1", "s-3", StringComparison.Ordinal));
        await bridge.WriteAsync("""{"type":"item.add","session":"s-1","id":"q2","kind":"note","title":"mine"}""");

        Assert.Equal((Codes.WrongSession, "q1"), Error(await bridge.ReadAsync()));
        Assert.Equal(Codes.HelloFirst, Error(await bridge.ReadAsync()).Code);
        Assert.Equal("q2", Assert.IsType<SessionItemAdd>(await bridge.Connection.SentAsync()).Id);
    }

    [Fact]
    public async Task AnswersAndErrorsFromFolio_AreWritten_ButNeverAnAnswerForAnotherSession()
    {
        await using var bridge = await Harness.ConnectedAsync();

        bridge.Connection.Incoming(new SessionAnswer("s-2", "q1", "not yours", []));
        bridge.Connection.Incoming(new SessionAnswer("s-1", "q1", "Use 8080", ["8080"]));
        bridge.Connection.Incoming(new SessionError(Codes.DuplicateItem, "dup", "q1"));

        SessionAnswer answer = Assert.IsType<SessionAnswer>(await bridge.ReadAsync());
        Assert.Equal(("s-1", "Use 8080"), (answer.Session, answer.Text));
        Assert.Equal(Codes.DuplicateItem, Error(await bridge.ReadAsync()).Code);
    }

    [Fact]
    public async Task EndOfInput_SendsBye_AndExitsZero()
    {
        await using var bridge = await Harness.ConnectedAsync();

        await bridge.CloseInputAsync();

        Assert.Equal(ExitCodes.Success, await bridge.ExitCodeAsync());
        Assert.Equal(new SessionBye("s-1"), await bridge.Connection.SentAsync());
        Assert.True(bridge.Connection.Disposed);
    }

    [Fact]
    public async Task AByeLine_IsForwarded_AndTheRelayEnds_WithoutASecondBye()
    {
        await using var bridge = await Harness.ConnectedAsync();

        await bridge.WriteAsync("""{"type":"bye","session":"s-1"}""");

        Assert.Equal(ExitCodes.Success, await bridge.ExitCodeAsync());
        Assert.Equal(new SessionBye("s-1"), await bridge.Connection.SentAsync());
        Assert.False(bridge.Connection.TryGetSent(out _));
    }

    [Fact]
    public async Task FolioGoingAway_WritesDisconnected_AndExitsThree()
    {
        await using var bridge = await Harness.ConnectedAsync();

        bridge.Connection.CloseFromFolio();

        Assert.Equal(Codes.Disconnected, Error(await bridge.ReadAsync()).Code);
        Assert.Equal(ExitCodes.InstanceUnavailable, await bridge.ExitCodeAsync());
    }

    [Fact]
    public async Task FolioUnreachable_WritesFolioUnavailable_AndExitsThree()
    {
        await using var bridge = new Harness(new FakeConnector { Failure = new InstanceUnavailableException("no Folio") });

        await bridge.WriteAsync(HelloLine);

        Assert.Equal(Codes.FolioUnavailable, Error(await bridge.ReadAsync()).Code);
        Assert.Equal(ExitCodes.InstanceUnavailable, await bridge.ExitCodeAsync());
    }

    [Fact]
    public async Task AFolioWithoutInbox_WritesInboxUnavailable_AndExitsFour()
    {
        await using var bridge = new Harness(new FakeConnector { Failure = new InboxUnavailableException() });

        await bridge.WriteAsync(HelloLine);

        Assert.Equal(Codes.InboxUnavailable, Error(await bridge.ReadAsync()).Code);
        Assert.Equal(ExitCodes.RequestRejected, await bridge.ExitCodeAsync());
    }

    [Fact]
    public async Task ARefusedSession_PassesFoliosReasonOn_AndExitsFour()
    {
        await using var bridge = new Harness(new FakeConnector { Failure = new SessionRefusedException(new SessionError(Codes.SessionInUse, "in use")) });

        await bridge.WriteAsync(HelloLine);

        Assert.Equal(Codes.SessionInUse, Error(await bridge.ReadAsync()).Code);
        Assert.Equal(ExitCodes.RequestRejected, await bridge.ExitCodeAsync());
    }

    [Fact]
    public async Task AnUnsupportedProtocolInHello_IsRefusedLocally()
    {
        await using var bridge = new Harness();

        await bridge.WriteAsync(HelloLine.Replace("}", ",\"protocol\":9}", StringComparison.Ordinal));
        await bridge.WriteAsync(HelloLine);

        Assert.Equal(Codes.UnsupportedProtocol, Error(await bridge.ReadAsync()).Code);
        Assert.IsType<SessionWelcome>(await bridge.ReadAsync());
        Assert.Single(bridge.Connector.Hellos);
    }

    private static readonly SessionWaiting Asking = new(SessionBridgeProtocol.WaitReasons.Permission, "Folio is asking the person.");

    [Fact]
    public async Task AProtocol2Session_HearsThatFolioAsks_ThenItsWelcome()
    {
        await using var bridge = new Harness(new FakeConnector { Waiting = Asking });
        bridge.Connection.Welcome = new SessionWelcome(2);

        await bridge.WriteAsync(HelloLine.Replace("}", ",\"protocol\":2}", StringComparison.Ordinal));

        Assert.Equal(Asking, await bridge.ReadAsync());
        bridge.Connector.Release.SetResult();
        Assert.Equal(new SessionWelcome(2), await bridge.ReadAsync());
    }

    [Fact]
    public async Task AProtocol1Session_NeverGetsTheWaitingLine_ItCannotRead()
    {
        await using var bridge = new Harness(new FakeConnector { Waiting = Asking });
        bridge.Connection.Welcome = new SessionWelcome(2);

        await bridge.WriteAsync(HelloLine); // no protocol: version 1
        await bridge.Connector.Asked.Task.WaitAsync(Guard, Ct); // the bridge heard Folio say it waits
        bridge.Connector.Release.SetResult();

        // Standard output carries only what version 1 knows: the first line is the welcome, at version 1.
        Assert.Equal(new SessionWelcome(1), await bridge.ReadAsync());
    }

    [Fact]
    public async Task AnOlderFolio_WelcomesAProtocol2Session_AtItsOwnVersion()
    {
        await using var bridge = new Harness();

        await bridge.WriteAsync(HelloLine.Replace("}", ",\"protocol\":2}", StringComparison.Ordinal));

        Assert.Equal(new SessionWelcome(1), await bridge.ReadAsync()); // the fake Folio speaks 1
    }

    [Fact]
    public async Task AProtocol3HellosRoot_IsPassedToFolio_AndARootAtAnOlderVersionIsRefusedLocally()
    {
        await using var bridge = new Harness();
        bridge.Connection.Welcome = new SessionWelcome(3);

        await bridge.WriteAsync(HereInJson(HelloLine.Replace("}", ",\"protocol\":2,\"root\":\"C:\\\\src\"}", StringComparison.Ordinal)));
        await bridge.WriteAsync(HereInJson(HelloLine.Replace("}", ",\"protocol\":3,\"root\":\"C:\\\\src\"}", StringComparison.Ordinal)));

        Assert.Equal(Codes.Invalid, Error(await bridge.ReadAsync()).Code);
        Assert.Equal(new SessionWelcome(3), await bridge.ReadAsync());
        Assert.Equal(new SessionHello("s-1", "Work", Here(@"C:\src"), "test/1", 3, Here(@"C:\src")), Assert.Single(bridge.Connector.Hellos));
    }

    [Fact]
    public async Task TheSessionEndingWhileFolioAsks_StopsTheAttempt_AndExitsZero()
    {
        await using var bridge = new Harness(new FakeConnector { Waiting = Asking });

        await bridge.WriteAsync(HelloLine.Replace("}", ",\"protocol\":2}", StringComparison.Ordinal));
        Assert.Equal(Asking, await bridge.ReadAsync());
        await bridge.CloseInputAsync();

        await bridge.Connector.Cancelled.Task.WaitAsync(Guard, Ct); // Folio's prompt for it goes with the connection
        Assert.Equal(ExitCodes.Success, await bridge.ExitCodeAsync());
    }

    [Fact]
    public async Task ALineSentWhileFolioAsks_IsRelayedAfterTheWelcome()
    {
        await using var bridge = new Harness(new FakeConnector { Waiting = Asking });

        await bridge.WriteAsync(HelloLine.Replace("}", ",\"protocol\":2}", StringComparison.Ordinal));
        Assert.Equal(Asking, await bridge.ReadAsync());
        await bridge.WriteAsync("""{"type":"item.add","session":"s-1","id":"q1","kind":"note","title":"early"}""");
        bridge.Connector.Release.SetResult();

        Assert.IsType<SessionWelcome>(await bridge.ReadAsync());
        Assert.Equal("q1", Assert.IsType<SessionItemAdd>(await bridge.Connection.SentAsync()).Id);
    }

    private const string StatusLine = """{"type":"session.status","session":"s-1","state":"waitingOnYou","report":"Need the port.\nSee q1.","at":"2026-12-18T10:15:00Z"}""";

    [Fact]
    public async Task AStatusFromAProtocol2Session_IsRelayedToFolio()
    {
        await using var bridge = new Harness();
        bridge.Connection.Welcome = new SessionWelcome(2);
        await bridge.WriteAsync(HelloLine.Replace("}", ",\"protocol\":2}", StringComparison.Ordinal));
        Assert.Equal(new SessionWelcome(2), await bridge.ReadAsync());

        await bridge.WriteAsync(StatusLine);
        await bridge.WriteAsync(StatusLine.Replace("s-1", "s-2", StringComparison.Ordinal));
        await bridge.WriteAsync("""{"type":"session.status","session":"s-1","state":"asleep"}""");

        SessionStatus status = Assert.IsType<SessionStatus>(await bridge.Connection.SentAsync());
        Assert.Equal((SessionState.WaitingOnYou, "Need the port.\nSee q1."), (status.State, status.Report));
        Assert.Equal(Codes.WrongSession, Error(await bridge.ReadAsync()).Code);
        Assert.Equal(Codes.Invalid, Error(await bridge.ReadAsync()).Code);
        Assert.False(bridge.Connection.TryGetSent(out _));
    }

    [Fact]
    public async Task AStatusFromAProtocol1Session_IsRefusedLocally_AndNeverReachesFolio()
    {
        await using var bridge = await Harness.ConnectedAsync(); // version 1

        await bridge.WriteAsync(StatusLine);
        await bridge.WriteAsync("""{"type":"item.add","session":"s-1","id":"q1","kind":"note","title":"after"}""");

        Assert.Equal(Codes.UnknownType, Error(await bridge.ReadAsync()).Code);
        Assert.Equal("q1", Assert.IsType<SessionItemAdd>(await bridge.Connection.SentAsync()).Id);
    }

    [Fact]
    public async Task AStatusFromAProtocol2Session_ToAnOlderFolio_IsRefusedLocally()
    {
        await using var bridge = new Harness(); // the fake Folio welcomes at 1
        await bridge.WriteAsync(HelloLine.Replace("}", ",\"protocol\":2}", StringComparison.Ordinal));
        Assert.Equal(new SessionWelcome(1), await bridge.ReadAsync());

        await bridge.WriteAsync(StatusLine);

        Assert.Equal(Codes.UnknownType, Error(await bridge.ReadAsync()).Code);
        Assert.False(bridge.Connection.TryGetSent(out _));
    }

    // ---- Assumed items and corrections (protocol 2, folio-ltg.14) ------------------------------------------------------------

    private const string AssumedLine =
        """{"type":"item.add","session":"s-1","id":"q1","kind":"question","title":"Port?","status":"assumed","assumption":"Port 8080"}""";

    [Fact]
    public async Task AProtocol2Session_SendsAnAssumedItem_AndHearsACorrection()
    {
        await using var bridge = new Harness();
        bridge.Connection.Welcome = new SessionWelcome(2);
        await bridge.WriteAsync(HelloLine.Replace("}", ",\"protocol\":2}", StringComparison.Ordinal));
        Assert.Equal(new SessionWelcome(2), await bridge.ReadAsync());

        await bridge.WriteAsync(AssumedLine);
        await bridge.WriteAsync("""{"type":"item.update","session":"s-1","id":"q1","assumption":"Port 8081"}""");
        SessionItemAdd add = Assert.IsType<SessionItemAdd>(await bridge.Connection.SentAsync());
        Assert.Equal((InboxItemStatus.Assumed, "Port 8080"), (add.Status, add.Assumption));
        Assert.Equal("Port 8081", Assert.IsType<SessionItemUpdate>(await bridge.Connection.SentAsync()).Assumption);

        bridge.Connection.Incoming(new SessionAnswer("s-1", "q1", "Use 9090", [], AsCorrection: true));
        SessionAnswer answer = Assert.IsType<SessionAnswer>(await bridge.ReadAsync());
        Assert.Equal(("q1", "Use 9090", true), (answer.Id, answer.Text, answer.AsCorrection));
    }

    [Fact]
    public async Task AProtocol1Session_CannotSendAnAssumedItem_AndACorrectionForItFails_WithoutReachingIt()
    {
        await using var bridge = await Harness.ConnectedAsync(); // version 1

        await bridge.WriteAsync(AssumedLine);
        Assert.Equal((Codes.Invalid, "q1"), Error(await bridge.ReadAsync()));
        Assert.False(bridge.Connection.TryGetSent(out _));

        // Folio never sends one to a version 1 session; if it did, the session would not read the flag, so it is not passed on.
        bridge.Connection.Incoming(new SessionAnswer("s-1", "q1", "Use 9090", [], AsCorrection: true));
        bridge.Connection.Incoming(new SessionAnswer("s-1", "q2", "plain", []));
        SessionAnswerFailed failed = Assert.IsType<SessionAnswerFailed>(await bridge.Connection.SentAsync());
        Assert.Equal(("q1", "s-1"), (failed.Id, failed.Session));
        SessionAnswer plain = Assert.IsType<SessionAnswer>(await bridge.ReadAsync());
        Assert.Equal(("q2", false), (plain.Id, plain.AsCorrection));
    }

    private static (string Code, string? Id) Error(SessionMessage message)
    {
        SessionError error = Assert.IsType<SessionError>(message);
        return (error.Code, error.Id);
    }

    /// <summary>The relay running on in-memory standard input and output.</summary>
    private sealed class Harness : IAsyncDisposable
    {
        private readonly Pipe _input = new();
        private readonly Pipe _output = new();
        private readonly JsonLineReader _outputLines;

        public Harness(FakeConnector? connector = null)
        {
            Connector = connector ?? new FakeConnector();
            _outputLines = new JsonLineReader(_output.Reader.AsStream());
            Stream output = _output.Writer.AsStream();
            Run = Task.Run(async () =>
            {
                int code = await SessionBridgeRelay.RunAsync(_input.Reader.AsStream(), output, Connector, NullLogger.Instance, CancellationToken.None);
                await _output.Writer.CompleteAsync();
                return code;
            });
        }

        public FakeConnector Connector { get; }

        public FakeConnection Connection => Connector.Connection;

        public Task<int> Run { get; }

        public static async Task<Harness> ConnectedAsync()
        {
            var harness = new Harness();
            await harness.WriteAsync(HelloLine);
            Assert.IsType<SessionWelcome>(await harness.ReadAsync());
            return harness;
        }

        public Task WriteAsync(string line) => WriteAsync(Encoding.UTF8.GetBytes(line));

        public async Task WriteAsync(byte[] line)
        {
            await _input.Writer.WriteAsync(line.Append((byte)'\n').ToArray(), Ct);
        }

        public async Task CloseInputAsync() => await _input.Writer.CompleteAsync();

        public async Task<SessionMessage> ReadAsync()
        {
            LineRead line = await _outputLines.ReadLineAsync(Ct).AsTask().WaitAsync(Guard, Ct);
            Assert.Equal(LineReadKind.Line, line.Kind);
            SessionParseResult parsed = SessionBridgeCodec.Parse(line.Bytes.Span, SessionBridgeDirection.ToSession);
            Assert.Null(parsed.Error);
            return parsed.Message!;
        }

        public async Task<int> ExitCodeAsync() => await Run.WaitAsync(Guard, Ct);

        public async ValueTask DisposeAsync()
        {
            await _input.Writer.CompleteAsync();
            try
            {
                await Run.WaitAsync(Guard, CancellationToken.None);
            }
            catch (TimeoutException)
            {
                // A test that left Folio "gone" leaves the input pump behind by design; nothing else to wait for.
            }
        }
    }

    private sealed class FakeConnector : IInboxConnector
    {
        private int _connects;

        public Exception? Failure { get; init; }

        public List<SessionHello> Hellos { get; } = [];

        public int Connects => _connects;

        public FakeConnection Connection { get; } = new();

        /// <summary>When set, the connect says this (Folio holds the hello) and then waits for <see cref="Release"/>.</summary>
        public SessionWaiting? Waiting { get; init; }

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<IInboxConnection> ConnectAsync(SessionHello hello, Func<SessionWaiting, CancellationToken, Task>? onWaiting, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _connects);
            Hellos.Add(hello);
            if (Waiting is { } waiting)
            {
                if (onWaiting is not null)
                {
                    await onWaiting(waiting, cancellationToken);
                    Asked.TrySetResult();
                }

                try
                {
                    await Release.Task.WaitAsync(cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    Cancelled.TrySetResult();
                    throw;
                }
            }

            return Failure is { } failure ? throw failure : Connection;
        }
    }

    private sealed class FakeConnection : IInboxConnection
    {
        private readonly Channel<SessionMessage> _sent = Channel.CreateUnbounded<SessionMessage>();
        private readonly Channel<SessionMessage?> _incoming = Channel.CreateUnbounded<SessionMessage?>();

        public SessionWelcome Welcome { get; set; } = new(1);

        public bool Disposed { get; private set; }

        public void Incoming(SessionMessage message) => _incoming.Writer.TryWrite(message);

        public void CloseFromFolio() => _incoming.Writer.TryWrite(null);

        public Task SendAsync(SessionMessage message, CancellationToken cancellationToken)
        {
            if (Disposed)
            {
                throw new IpcConnectionLostException();
            }

            // Like InboxClient: the message is written again, which refuses one that is not valid or too long.
            _ = SessionBridgeCodec.SerializeToUtf8(message);
            _sent.Writer.TryWrite(message);
            return Task.CompletedTask;
        }

        public async Task<SessionMessage?> ReceiveAsync(CancellationToken cancellationToken) =>
            await _incoming.Reader.ReadAsync(cancellationToken);

        public async Task<SessionMessage> SentAsync() =>
            await _sent.Reader.ReadAsync(Ct).AsTask().WaitAsync(Guard, Ct);

        public bool TryGetSent(out SessionMessage? message) => _sent.Reader.TryRead(out message);

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
