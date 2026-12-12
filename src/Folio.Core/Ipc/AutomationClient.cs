namespace Folio.Core.Ipc;

/// <summary>
/// Client for the automation commands (ADR 0110), used by Folio.Snap. Every command opens its own connection
/// (hello/welcome, one request, one reply), so a failed command never leaves a half-used connection behind.
/// </summary>
/// <param name="pipeName">The primary's pipe (<see cref="InstanceIdentity.PipeName"/> for the automation data directory).</param>
/// <param name="connectTimeout">How long each connection may wait for the pipe to accept it.</param>
/// <param name="commandTimeout">How long a command other than <see cref="WaitRenderedAsync"/> may take to be answered.</param>
public sealed class AutomationClient(string pipeName, TimeSpan connectTimeout, TimeSpan commandTimeout)
{
    private static readonly TimeSpan WaitRenderedReplyGrace = TimeSpan.FromSeconds(15);

    /// <exception cref="AutomationUnavailableException">The primary does not accept automation.</exception>
    /// <exception cref="AutomationConnectionRefusedException">The pipe failed the current-user identity check; nothing was sent.</exception>
    /// <exception cref="IpcRemoteErrorException">The primary answered with an error (code in <see cref="IpcRemoteErrorException.Code"/>).</exception>
    /// <exception cref="TimeoutException">No connection or no reply in time.</exception>
    /// <exception cref="IpcConnectionLostException">The primary closed the connection.</exception>
    public async Task<AutomationWindowOpened> OpenWindowAsync(AutomationOpenWindow command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        IpcMessage reply = await RequestAsync(
            AutomationProtocol.MessageTypes.OpenWindow,
            new AutomationOpenWindowPayload
            {
                Paths = [.. command.Paths],
                ViewMode = command.ViewMode is { } mode ? AutomationEndpoint.ToWire(mode) : null,
                Width = command.Width,
                Height = command.Height,
            },
            IpcJsonContext.Default.AutomationOpenWindowPayload,
            AutomationProtocol.MessageTypes.WindowOpened,
            commandTimeout,
            cancellationToken).ConfigureAwait(false);
        AutomationWindowOpenedPayload opened = IpcChannel.ParsePayload(reply, IpcJsonContext.Default.AutomationWindowOpenedPayload);
        return new AutomationWindowOpened(opened.WindowId, opened.TabCount, AutomationEndpoint.FromWire(opened.ActiveViewMode));
    }

    public async Task SetThemeAsync(AutomationTheme theme, CancellationToken cancellationToken) =>
        await RequestAsync(
            AutomationProtocol.MessageTypes.SetTheme,
            new AutomationSetThemePayload { Theme = theme == AutomationTheme.Dark ? "dark" : "light" },
            IpcJsonContext.Default.AutomationSetThemePayload,
            AutomationProtocol.MessageTypes.Done,
            commandTimeout,
            cancellationToken).ConfigureAwait(false);

    /// <param name="timeout">Sent to the server as <c>timeoutMs</c>; the reply is awaited a little longer so the
    /// server's own <c>error timeout</c> (with its message) arrives instead of a local timeout.</param>
    public async Task<AutomationRendered> WaitRenderedAsync(string windowId, TimeSpan timeout, CancellationToken cancellationToken)
    {
        IpcMessage reply = await RequestAsync(
            AutomationProtocol.MessageTypes.WaitRendered,
            new AutomationWaitRenderedPayload { WindowId = windowId, TimeoutMs = (int)Math.Ceiling(timeout.TotalMilliseconds) },
            IpcJsonContext.Default.AutomationWaitRenderedPayload,
            AutomationProtocol.MessageTypes.Rendered,
            timeout + WaitRenderedReplyGrace,
            cancellationToken).ConfigureAwait(false);
        AutomationRenderedPayload rendered = IpcChannel.ParsePayload(reply, IpcJsonContext.Default.AutomationRenderedPayload);
        return new AutomationRendered(rendered.WindowId, rendered.SurfaceCount);
    }

    public async Task<AutomationCaptured> CaptureAsync(string windowId, CancellationToken cancellationToken)
    {
        IpcMessage reply = await RequestAsync(
            AutomationProtocol.MessageTypes.Capture,
            new AutomationWindowPayload { WindowId = windowId },
            IpcJsonContext.Default.AutomationWindowPayload,
            AutomationProtocol.MessageTypes.Captured,
            commandTimeout,
            cancellationToken).ConfigureAwait(false);
        AutomationCapturedPayload captured = IpcChannel.ParsePayload(reply, IpcJsonContext.Default.AutomationCapturedPayload);
        return new AutomationCaptured(captured.Path, captured.PixelWidth, captured.PixelHeight, captured.Stable);
    }

    /// <param name="timeout">How long the shell waits for a dialog to appear (sent as <c>timeoutMs</c>; the reply is awaited a
    /// little longer so the server's own <c>error timeout</c> arrives).</param>
    public async Task<AutomationCaptured> CaptureDialogAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        IpcMessage reply = await RequestAsync(
            AutomationProtocol.MessageTypes.CaptureDialog,
            new AutomationDialogPayload { TimeoutMs = (int)Math.Ceiling(timeout.TotalMilliseconds) },
            IpcJsonContext.Default.AutomationDialogPayload,
            AutomationProtocol.MessageTypes.Captured,
            timeout + WaitRenderedReplyGrace,
            cancellationToken).ConfigureAwait(false);
        AutomationCapturedPayload captured = IpcChannel.ParsePayload(reply, IpcJsonContext.Default.AutomationCapturedPayload);
        return new AutomationCaptured(captured.Path, captured.PixelWidth, captured.PixelHeight, captured.Stable);
    }

    /// <summary>Runs the registry command with that id for the window (the most recently used one).</summary>
    public async Task RunCommandAsync(string windowId, string commandId, CancellationToken cancellationToken) =>
        await RequestAsync(
            AutomationProtocol.MessageTypes.RunCommand,
            new AutomationRunCommandPayload { WindowId = windowId, CommandId = commandId },
            IpcJsonContext.Default.AutomationRunCommandPayload,
            AutomationProtocol.MessageTypes.Done,
            commandTimeout,
            cancellationToken).ConfigureAwait(false);

    /// <summary>Opens the tooltip of an element of the window (see <see cref="AutomationProtocol.MessageTypes.ShowToolTip"/>).</summary>
    public async Task ShowToolTipAsync(string windowId, string automationId, string? name, CancellationToken cancellationToken) =>
        await RequestAsync(
            AutomationProtocol.MessageTypes.ShowToolTip,
            new AutomationShowToolTipPayload { WindowId = windowId, AutomationId = automationId, Name = name },
            IpcJsonContext.Default.AutomationShowToolTipPayload,
            AutomationProtocol.MessageTypes.Done,
            commandTimeout,
            cancellationToken).ConfigureAwait(false);

    /// <param name="timeout">How long the shell waits for the owned window to appear (sent as <c>timeoutMs</c>).</param>
    public async Task<AutomationCaptured> CaptureOwnedWindowAsync(
        string windowId, string automationId, TimeSpan timeout, CancellationToken cancellationToken)
    {
        IpcMessage reply = await RequestAsync(
            AutomationProtocol.MessageTypes.CaptureOwned,
            new AutomationCaptureOwnedPayload { WindowId = windowId, AutomationId = automationId, TimeoutMs = (int)Math.Ceiling(timeout.TotalMilliseconds) },
            IpcJsonContext.Default.AutomationCaptureOwnedPayload,
            AutomationProtocol.MessageTypes.Captured,
            timeout + WaitRenderedReplyGrace,
            cancellationToken).ConfigureAwait(false);
        AutomationCapturedPayload captured = IpcChannel.ParsePayload(reply, IpcJsonContext.Default.AutomationCapturedPayload);
        return new AutomationCaptured(captured.Path, captured.PixelWidth, captured.PixelHeight, captured.Stable);
    }

    public async Task DismissDialogAsync(CancellationToken cancellationToken) =>
        await RequestAsync(
            AutomationProtocol.MessageTypes.DismissDialog,
            new AutomationEmptyPayload(),
            IpcJsonContext.Default.AutomationEmptyPayload,
            AutomationProtocol.MessageTypes.Done,
            commandTimeout,
            cancellationToken).ConfigureAwait(false);

    public async Task CloseWindowAsync(string windowId, CancellationToken cancellationToken) =>
        await RequestAsync(
            AutomationProtocol.MessageTypes.CloseWindow,
            new AutomationWindowPayload { WindowId = windowId },
            IpcJsonContext.Default.AutomationWindowPayload,
            AutomationProtocol.MessageTypes.Done,
            commandTimeout,
            cancellationToken).ConfigureAwait(false);

    public async Task QuitAsync(CancellationToken cancellationToken) =>
        await RequestAsync(
            AutomationProtocol.MessageTypes.Quit,
            new AutomationEmptyPayload(),
            IpcJsonContext.Default.AutomationEmptyPayload,
            AutomationProtocol.MessageTypes.Done,
            commandTimeout,
            cancellationToken).ConfigureAwait(false);

    private async Task<IpcMessage> RequestAsync<T>(
        string type,
        T payload,
        System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo,
        string expectedType,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        InstanceClient client;
        try
        {
            client = await InstanceClient.ConnectAsync(pipeName, connectTimeout, commandTimeout, cancellationToken).ConfigureAwait(false);
        }
        catch (UnauthorizedAccessException ex)
        {
            // The identity check refused the server (another user's pipe, or one that lets others in): a defined error, not a raw one.
            throw new AutomationConnectionRefusedException($"The automation pipe was refused: {ex.Message}", ex);
        }

        await using (client.ConfigureAwait(false))
        {
            if (!client.ServerCapabilities.Contains(AutomationProtocol.Capability))
            {
                throw new AutomationUnavailableException();
            }

            return await client.RequestAsync(type, payload, typeInfo, expectedType, timeout, cancellationToken).ConfigureAwait(false);
        }
    }
}
