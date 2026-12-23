using System.Text.Json.Serialization.Metadata;

namespace Folio.Core.Ipc;

/// <summary>
/// Turns on the display commands for an <see cref="InstanceServer"/> (ADR 0711): pass it as
/// <see cref="InstanceServerOptions.Display"/>. Unlike the automation channel it serves the real profile, because
/// <c>folio mcp</c> is a user feature; it is safe there because the pipe admits only the current user at the same elevation
/// (ADR 0041, folio-72m.33), every argument is validated here before the shell sees it, and the shell's handler only shows and
/// reports (it never edits, saves or discards anything).
/// </summary>
public sealed class DisplayEndpoint
{
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan WaitGrace = TimeSpan.FromSeconds(10);

    public DisplayEndpoint(IDisplayHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        Handler = handler;
    }

    internal IDisplayHandler Handler { get; }

    /// <summary>Validates and runs one display request and sends its reply or error. Returns normally after an error reply for
    /// invalid input, but rethrows (for the server's diagnostics hook) an <see cref="IpcException"/> describing a handler
    /// failure. Shutdown cancellation propagates.</summary>
    internal async Task HandleAsync(IpcChannel channel, IpcMessage message, CancellationToken shutdown)
    {
        try
        {
            switch (message.Type)
            {
                case DisplayProtocol.MessageTypes.Open:
                {
                    DisplayOpenCommand command = ValidateOpen(IpcChannel.ParsePayload(message, IpcJsonContext.Default.DisplayOpenPayload));
                    DisplayOpened result = await RunAsync(
                        ct => Handler.OpenAsync(command, ct), DisplayProtocol.CommandTimeout + command.Timeout + WaitGrace, shutdown).ConfigureAwait(false);
                    await ReplyAsync(
                        channel,
                        DisplayProtocol.MessageTypes.Opened,
                        new DisplayOpenedPayload { Tab = ToWire(result.Tab), AlreadyOpen = result.AlreadyOpen, RenderWait = DisplayWire.ToWire(result.RenderWait) },
                        IpcJsonContext.Default.DisplayOpenedPayload).ConfigureAwait(false);
                    break;
                }

                case DisplayProtocol.MessageTypes.ListTabs:
                {
                    IpcChannel.ParsePayload(message, IpcJsonContext.Default.AutomationEmptyPayload);
                    IReadOnlyList<DisplayTab> tabs = await RunAsync(Handler.ListTabsAsync, DisplayProtocol.CommandTimeout, shutdown).ConfigureAwait(false);
                    await ReplyAsync(
                        channel,
                        DisplayProtocol.MessageTypes.Tabs,
                        new DisplayTabsPayload { Tabs = [.. tabs.Select(ToWire)] },
                        IpcJsonContext.Default.DisplayTabsPayload).ConfigureAwait(false);
                    break;
                }

                case DisplayProtocol.MessageTypes.RenderReport:
                {
                    DisplayRenderReportPayload payload = IpcChannel.ParsePayload(message, IpcJsonContext.Default.DisplayRenderReportPayload);
                    string path = ValidatePath(payload.Path);
                    TimeSpan timeout = ValidateTimeout(payload.TimeoutMs);
                    DisplayRenderReport result = await RunAsync(
                        ct => Handler.RenderReportAsync(path, timeout, ct), DisplayProtocol.CommandTimeout + timeout + WaitGrace, shutdown).ConfigureAwait(false);
                    await ReplyAsync(
                        channel,
                        DisplayProtocol.MessageTypes.Report,
                        new DisplayReportPayload { Tab = ToWire(result.Tab), RenderWait = DisplayWire.ToWire(result.RenderWait), Report = ToWire(result.Report) },
                        IpcJsonContext.Default.DisplayReportPayload).ConfigureAwait(false);
                    break;
                }

                case DisplayProtocol.MessageTypes.Close:
                {
                    string path = ValidatePath(IpcChannel.ParsePayload(message, IpcJsonContext.Default.DisplayPathPayload).Path);
                    await RunAsync(
                        async ct =>
                        {
                            await Handler.CloseAsync(path, ct).ConfigureAwait(false);
                            return true;
                        },
                        DisplayProtocol.CommandTimeout,
                        shutdown).ConfigureAwait(false);
                    await ReplyAsync(
                        channel, DisplayProtocol.MessageTypes.Closed, new DisplayPathPayload { Path = path }, IpcJsonContext.Default.DisplayPathPayload).ConfigureAwait(false);
                    break;
                }

                case DisplayProtocol.MessageTypes.Reveal:
                {
                    DisplayRevealPayload payload = IpcChannel.ParsePayload(message, IpcJsonContext.Default.DisplayRevealPayload);
                    string path = ValidatePath(payload.Path);
                    int line = ValidateLine(payload.Line);
                    DisplayTab tab = await RunAsync(ct => Handler.RevealAsync(path, line, ct), DisplayProtocol.CommandTimeout, shutdown).ConfigureAwait(false);
                    await ReplyAsync(
                        channel, DisplayProtocol.MessageTypes.Revealed, new DisplayRevealedPayload { Tab = ToWire(tab) }, IpcJsonContext.Default.DisplayRevealedPayload)
                        .ConfigureAwait(false);
                    break;
                }

                case DisplayProtocol.MessageTypes.Screenshot:
                {
                    DisplayScreenshotCommand command = ValidateScreenshot(IpcChannel.ParsePayload(message, IpcJsonContext.Default.DisplayScreenshotPayload));
                    DisplayScreenshot shot = await RunAsync(
                        ct => Handler.ScreenshotAsync(command, ct), DisplayProtocol.CommandTimeout + ScreenshotConsent.AnswerTimeout + WaitGrace, shutdown)
                        .ConfigureAwait(false);
                    if (shot.Png.Length > ScreenshotLimits.MaxPngBytes)
                    {
                        // The shell must keep to the cap; a larger image would not fit the frame and is never sent.
                        throw new DisplayException($"The screenshot is {shot.Png.Length} bytes, above the {ScreenshotLimits.MaxPngBytes}-byte cap.");
                    }

                    await ReplyAsync(
                        channel,
                        DisplayProtocol.MessageTypes.ScreenshotTaken,
                        new DisplayScreenshotTakenPayload
                        {
                            Tab = ToWire(shot.Tab),
                            Png = shot.Png,
                            Width = shot.Width,
                            Height = shot.Height,
                            CapturedWidth = shot.CapturedWidth,
                            CapturedHeight = shot.CapturedHeight,
                        },
                        IpcJsonContext.Default.DisplayScreenshotTakenPayload).ConfigureAwait(false);
                    break;
                }

                default:
                    throw new IpcProtocolException(
                        DisplayProtocol.MessageTypes.IsKnown(message.Type) ? IpcProtocol.ErrorCodes.ProtocolViolation : IpcProtocol.ErrorCodes.UnknownType,
                        $"Unexpected message type '{message.Type}'.");
            }
        }
        catch (DisplayException ex)
        {
            await TrySendErrorAsync(channel, ex.Code, ex.Message).ConfigureAwait(false);

            // An expected answer (not open, unsaved changes ...) is not a server problem: nothing to report.
            if (ex.Code is IpcProtocol.ErrorCodes.Rejected)
            {
                throw;
            }
        }
        catch (Exception ex) when (ex is not (IpcException or OperationCanceledException))
        {
            await TrySendErrorAsync(channel, IpcProtocol.ErrorCodes.Rejected, $"The '{message.Type}' command failed: {ex.Message}")
                .ConfigureAwait(false);
            throw new IpcException($"The display handler for '{message.Type}' failed.", ex);
        }
    }

    internal static DisplayOpenCommand ValidateOpen(DisplayOpenPayload payload)
    {
        string path = ValidatePath(payload.Path);
        int? line = payload.Line is { } l ? ValidateLine(l) : null;
        DisplayViewMode? mode = payload.ViewMode is null
            ? null
            : DisplayWire.ViewModeFromWire(payload.ViewMode) ?? throw Invalid($"viewMode '{payload.ViewMode}' is not one of raw, rendered, split.");
        return new DisplayOpenCommand(path, line, mode, ValidateTimeout(payload.TimeoutMs));
    }

    internal static DisplayScreenshotCommand ValidateScreenshot(DisplayScreenshotPayload payload)
    {
        if (payload.Path is not null && payload.Window is not null)
        {
            throw Invalid("Give path or window, not both.");
        }

        string? path = payload.Path is null ? null : ValidatePath(payload.Path);
        int? window = payload.Window is { } w
            ? w is >= 1 and <= DisplayProtocol.MaxWindowNumber ? w : throw Invalid($"window {w} is outside 1..{DisplayProtocol.MaxWindowNumber}.")
            : null;
        DisplayViewMode? mode = payload.ViewMode is null
            ? null
            : DisplayWire.ViewModeFromWire(payload.ViewMode) ?? throw Invalid($"viewMode '{payload.ViewMode}' is not one of raw, rendered, split.");
        if (!IsSessionId(payload.Session))
        {
            throw Invalid("session must be 32 lowercase hexadecimal characters.");
        }

        if (payload.Client.Length > DisplayProtocol.MaxClientLength)
        {
            throw Invalid($"client is longer than {DisplayProtocol.MaxClientLength} characters.");
        }

        return new DisplayScreenshotCommand(path, window, mode, payload.Session, payload.Client);
    }

    /// <summary>True for a session id as <c>folio mcp</c> makes it: 32 lowercase hexadecimal characters.</summary>
    internal static bool IsSessionId(string? session) =>
        session is { Length: 32 } && session.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    internal static string ValidatePath(string path) =>
        DisplayPaths.TryNormalize(path, out string? full, out string? error) ? full! : throw Invalid(error!);

    internal static int ValidateLine(int line) =>
        line is >= 1 and <= DisplayProtocol.MaxLine ? line : throw Invalid($"line {line} is outside 1..{DisplayProtocol.MaxLine}.");

    internal static TimeSpan ValidateTimeout(int timeoutMs) =>
        timeoutMs is >= 0 and <= DisplayProtocol.MaxTimeoutMs
            ? TimeSpan.FromMilliseconds(timeoutMs)
            : throw Invalid($"timeoutMs {timeoutMs} is outside 0..{DisplayProtocol.MaxTimeoutMs}.");

    internal static DisplayTabPayload ToWire(DisplayTab tab) => new()
    {
        Path = tab.Path,
        Title = tab.Title,
        WindowId = tab.WindowId,
        WindowNumber = tab.WindowNumber,
        IsActive = tab.IsActive,
        ViewMode = DisplayWire.ToWire(tab.ViewMode),
        AvailableViewModes = [.. tab.AvailableViewModes.Select(DisplayWire.ToWire)],
        Format = tab.Format,
        HasUnsavedChanges = tab.HasUnsavedChanges,
        IsReadOnly = tab.IsReadOnly,
        UpdatesOnHold = tab.UpdatesOnHold,
    };

    /// <exception cref="IpcProtocolException">A view mode is not a known wire name.</exception>
    internal static DisplayTab FromWire(DisplayTabPayload tab) => new(
        tab.Path,
        tab.Title,
        tab.WindowId,
        tab.WindowNumber,
        tab.IsActive,
        ParseMode(tab.ViewMode),
        [.. tab.AvailableViewModes.Select(ParseMode)],
        tab.Format,
        tab.HasUnsavedChanges,
        tab.IsReadOnly,
        tab.UpdatesOnHold);

    internal static RenderReportBodyPayload ToWire(RenderReport report) => new()
    {
        State = report.State,
        Version = report.Version,
        BlockErrors = report.BlockErrors,
        RemoteImagesBlocked = report.RemoteImagesBlocked,
        Notice = report.Notice,
        Problems = [.. report.Problems.Take(DisplayProtocol.MaxProblems).Select(p => new RenderProblemPayload
        {
            Kind = p.Kind,
            Line = p.Line,
            Message = Cut(p.Message)!,
            Source = Cut(p.Source),
        })],
        ProblemsOmitted = report.ProblemsOmitted + Math.Max(0, report.Problems.Count - DisplayProtocol.MaxProblems),
        Note = report.Note,
    };

    internal static RenderReport FromWire(RenderReportBodyPayload report) => new(
        report.State,
        report.Version,
        report.BlockErrors,
        report.RemoteImagesBlocked,
        report.Notice,
        [.. report.Problems.Select(p => new RenderProblem(p.Kind, p.Line, p.Message, p.Source))],
        report.ProblemsOmitted,
        report.Note);

    internal static RenderWaitOutcome ParseRenderWait(string wire) =>
        DisplayWire.RenderWaitFromWire(wire) ?? throw new IpcProtocolException(IpcProtocol.ErrorCodes.Malformed, $"renderWait '{wire}' is not known.");

    private static DisplayViewMode ParseMode(string wire) =>
        DisplayWire.ViewModeFromWire(wire) ?? throw new IpcProtocolException(IpcProtocol.ErrorCodes.Malformed, $"viewMode '{wire}' is not known.");

    private static string? Cut(string? text) =>
        text is { Length: > DisplayProtocol.MaxProblemText } long_ ? long_[..DisplayProtocol.MaxProblemText] + "…" : text;

    private static IpcProtocolException Invalid(string message) => new(IpcProtocol.ErrorCodes.InvalidRequest, message);

    private static async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> run, TimeSpan limit, CancellationToken shutdown)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
        linked.CancelAfter(limit);
        try
        {
            // WaitAsync: a handler that ignores the token must not block shutdown or hold the client forever.
            return await run(linked.Token).WaitAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!shutdown.IsCancellationRequested && linked.IsCancellationRequested)
        {
            throw new DisplayException(IpcProtocol.ErrorCodes.Timeout, $"Folio did not finish the command within {limit.TotalSeconds:0} s.");
        }
    }

    private static async Task ReplyAsync<T>(IpcChannel channel, string type, T payload, JsonTypeInfo<T> typeInfo)
    {
        using var timeout = new CancellationTokenSource(ReplyTimeout);
        await channel.SendAsync(type, payload, typeInfo, timeout.Token).ConfigureAwait(false);
    }

    private static async Task TrySendErrorAsync(IpcChannel channel, string code, string message)
    {
        try
        {
            using var timeout = new CancellationTokenSource(ReplyTimeout);
            await channel.SendErrorAsync(code, message, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IpcException or OperationCanceledException)
        {
            // Best effort: the client may already be gone.
        }
    }
}
