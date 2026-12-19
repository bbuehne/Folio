using System.Text.Json.Serialization.Metadata;

namespace Folio.Core.Ipc;

/// <summary>
/// Client for the display commands (ADR 0711), used by <c>folio mcp</c>. Every command opens its own connection
/// (hello/welcome, one request, one reply), so a failed command never leaves a half-used connection behind.
/// </summary>
/// <param name="pipeName">The primary's pipe (<see cref="InstanceIdentity.PipeName"/>).</param>
/// <param name="connectTimeout">How long each connection may wait for the pipe to accept it.</param>
/// <param name="commandTimeout">How long a command may take to be answered, on top of its own render wait.</param>
public sealed class DisplayClient(string pipeName, TimeSpan connectTimeout, TimeSpan commandTimeout)
{
    /// <exception cref="DisplayUnavailableException">The primary is too old to accept display commands.</exception>
    /// <exception cref="IpcRemoteErrorException">The primary answered with an error (code in <see cref="IpcRemoteErrorException.Code"/>).</exception>
    /// <exception cref="TimeoutException">No connection or no reply in time.</exception>
    /// <exception cref="IpcConnectionLostException">The primary closed the connection.</exception>
    public async Task<DisplayOpened> OpenAsync(DisplayOpenCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        IpcMessage reply = await RequestAsync(
            DisplayProtocol.MessageTypes.Open,
            new DisplayOpenPayload
            {
                Path = command.Path,
                Line = command.Line,
                ViewMode = command.ViewMode is { } mode ? DisplayWire.ToWire(mode) : null,
                TimeoutMs = (int)Math.Ceiling(command.Timeout.TotalMilliseconds),
            },
            IpcJsonContext.Default.DisplayOpenPayload,
            DisplayProtocol.MessageTypes.Opened,
            commandTimeout + command.Timeout,
            cancellationToken).ConfigureAwait(false);
        DisplayOpenedPayload opened = IpcChannel.ParsePayload(reply, IpcJsonContext.Default.DisplayOpenedPayload);
        return new DisplayOpened(DisplayEndpoint.FromWire(opened.Tab), opened.AlreadyOpen, DisplayEndpoint.ParseRenderWait(opened.RenderWait));
    }

    public async Task<IReadOnlyList<DisplayTab>> ListTabsAsync(CancellationToken cancellationToken)
    {
        IpcMessage reply = await RequestAsync(
            DisplayProtocol.MessageTypes.ListTabs,
            new AutomationEmptyPayload(),
            IpcJsonContext.Default.AutomationEmptyPayload,
            DisplayProtocol.MessageTypes.Tabs,
            commandTimeout,
            cancellationToken).ConfigureAwait(false);
        DisplayTabsPayload tabs = IpcChannel.ParsePayload(reply, IpcJsonContext.Default.DisplayTabsPayload);
        return [.. tabs.Tabs.Select(DisplayEndpoint.FromWire)];
    }

    public async Task<DisplayRenderReport> RenderReportAsync(string path, TimeSpan timeout, CancellationToken cancellationToken)
    {
        IpcMessage reply = await RequestAsync(
            DisplayProtocol.MessageTypes.RenderReport,
            new DisplayRenderReportPayload { Path = path, TimeoutMs = (int)Math.Ceiling(timeout.TotalMilliseconds) },
            IpcJsonContext.Default.DisplayRenderReportPayload,
            DisplayProtocol.MessageTypes.Report,
            commandTimeout + timeout,
            cancellationToken).ConfigureAwait(false);
        DisplayReportPayload report = IpcChannel.ParsePayload(reply, IpcJsonContext.Default.DisplayReportPayload);
        return new DisplayRenderReport(
            DisplayEndpoint.FromWire(report.Tab), DisplayEndpoint.ParseRenderWait(report.RenderWait), DisplayEndpoint.FromWire(report.Report));
    }

    public async Task CloseAsync(string path, CancellationToken cancellationToken) =>
        await RequestAsync(
            DisplayProtocol.MessageTypes.Close,
            new DisplayPathPayload { Path = path },
            IpcJsonContext.Default.DisplayPathPayload,
            DisplayProtocol.MessageTypes.Closed,
            commandTimeout,
            cancellationToken).ConfigureAwait(false);

    public async Task<DisplayTab> RevealAsync(string path, int line, CancellationToken cancellationToken)
    {
        IpcMessage reply = await RequestAsync(
            DisplayProtocol.MessageTypes.Reveal,
            new DisplayRevealPayload { Path = path, Line = line },
            IpcJsonContext.Default.DisplayRevealPayload,
            DisplayProtocol.MessageTypes.Revealed,
            commandTimeout,
            cancellationToken).ConfigureAwait(false);
        return DisplayEndpoint.FromWire(IpcChannel.ParsePayload(reply, IpcJsonContext.Default.DisplayRevealedPayload).Tab);
    }

    /// <summary>Asks for a screenshot (ADR 0715 amendment). May wait up to <see cref="ScreenshotConsent.AnswerTimeout"/> for the person's
    /// answer on top of the command time.</summary>
    public async Task<DisplayScreenshot> ScreenshotAsync(DisplayScreenshotCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        IpcMessage reply = await RequestAsync(
            DisplayProtocol.MessageTypes.Screenshot,
            new DisplayScreenshotPayload
            {
                Path = command.Path,
                Window = command.WindowNumber,
                ViewMode = command.ViewMode is { } mode ? DisplayWire.ToWire(mode) : null,
                Session = command.Session,
                Client = command.Client,
            },
            IpcJsonContext.Default.DisplayScreenshotPayload,
            DisplayProtocol.MessageTypes.ScreenshotTaken,
            commandTimeout + ScreenshotConsent.AnswerTimeout,
            cancellationToken).ConfigureAwait(false);
        DisplayScreenshotTakenPayload shot = IpcChannel.ParsePayload(reply, IpcJsonContext.Default.DisplayScreenshotTakenPayload);
        if (shot.Png.Length is 0 or > ScreenshotLimits.MaxPngBytes || shot.Width <= 0 || shot.Height <= 0)
        {
            throw new IpcProtocolException(IpcProtocol.ErrorCodes.Malformed, "The screenshot reply is empty or above the size cap.");
        }

        return new DisplayScreenshot(DisplayEndpoint.FromWire(shot.Tab), shot.Png, shot.Width, shot.Height, shot.CapturedWidth, shot.CapturedHeight);
    }

    private async Task<IpcMessage> RequestAsync<T>(
        string type, T payload, JsonTypeInfo<T> typeInfo, string expectedType, TimeSpan timeout, CancellationToken cancellationToken)
    {
        InstanceClient client = await InstanceClient.ConnectAsync(pipeName, connectTimeout, commandTimeout, cancellationToken).ConfigureAwait(false);
        await using (client.ConfigureAwait(false))
        {
            if (!client.ServerCapabilities.Contains(DisplayProtocol.Capability))
            {
                throw new DisplayUnavailableException();
            }

            return await client.RequestAsync(type, payload, typeInfo, expectedType, timeout, cancellationToken).ConfigureAwait(false);
        }
    }
}
