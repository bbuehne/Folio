using System.Text.Json.Serialization.Metadata;
using Folio.Core.CommandLine;
using Folio.Core.Paths;

namespace Folio.Core.Ipc;

/// <summary>
/// Turns on the automation commands for an <see cref="InstanceServer"/> (ADR 0110): pass it as
/// <see cref="InstanceServerOptions.Automation"/>. It can only be created for an overridden data directory, so a
/// primary serving the user's real profile can never accept automation, whatever the shell does.
/// </summary>
public sealed class AutomationEndpoint
{
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan WaitRenderedGrace = TimeSpan.FromSeconds(10);

    private AutomationEndpoint(IAutomationHandler handler)
    {
        Handler = handler;
    }

    internal IAutomationHandler Handler { get; }

    /// <exception cref="InvalidOperationException"><paramref name="paths"/> is the real user profile
    /// (no <c>--data-dir</c> / <c>FOLIO_DATA_DIR</c> override).</exception>
    public static AutomationEndpoint Create(AppPaths paths, IAutomationHandler handler)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(handler);
        if (!paths.IsOverridden)
        {
            throw new InvalidOperationException(
                "The automation channel is only available with an overridden data directory (--data-dir or FOLIO_DATA_DIR).");
        }

        return new AutomationEndpoint(handler);
    }

    /// <summary>Validates and runs one automation request and sends its reply or error. Returns normally after an
    /// error reply for invalid input or a handler failure, but rethrows (for the server's diagnostics hook) an
    /// <see cref="IpcException"/> describing a handler failure. Shutdown cancellation propagates.</summary>
    internal async Task HandleAsync(IpcChannel channel, IpcMessage message, CancellationToken shutdown)
    {
        try
        {
            switch (message.Type)
            {
                case AutomationProtocol.MessageTypes.OpenWindow:
                {
                    AutomationOpenWindow command = ValidateOpenWindow(
                        IpcChannel.ParsePayload(message, IpcJsonContext.Default.AutomationOpenWindowPayload));
                    AutomationWindowOpened result = await RunAsync(
                        ct => Handler.OpenWindowAsync(command, ct), AutomationProtocol.CommandTimeout, shutdown).ConfigureAwait(false);
                    await ReplyAsync(
                        channel,
                        AutomationProtocol.MessageTypes.WindowOpened,
                        new AutomationWindowOpenedPayload
                        {
                            WindowId = result.WindowId,
                            TabCount = result.TabCount,
                            ActiveViewMode = result.ActiveViewMode is { } mode ? ToWire(mode) : null,
                        },
                        IpcJsonContext.Default.AutomationWindowOpenedPayload).ConfigureAwait(false);
                    break;
                }

                case AutomationProtocol.MessageTypes.SetTheme:
                {
                    AutomationTheme theme = ValidateTheme(
                        IpcChannel.ParsePayload(message, IpcJsonContext.Default.AutomationSetThemePayload));
                    await RunAsync(
                        async ct =>
                        {
                            await Handler.SetThemeAsync(theme, ct).ConfigureAwait(false);
                            return true;
                        },
                        AutomationProtocol.CommandTimeout,
                        shutdown).ConfigureAwait(false);
                    await ReplyDoneAsync(channel).ConfigureAwait(false);
                    break;
                }

                case AutomationProtocol.MessageTypes.WaitRendered:
                {
                    (string windowId, TimeSpan timeout) = ValidateWaitRendered(
                        IpcChannel.ParsePayload(message, IpcJsonContext.Default.AutomationWaitRenderedPayload));
                    AutomationRendered result = await RunAsync(
                        ct => Handler.WaitRenderedAsync(windowId, timeout, ct), timeout + WaitRenderedGrace, shutdown).ConfigureAwait(false);
                    await ReplyAsync(
                        channel,
                        AutomationProtocol.MessageTypes.Rendered,
                        new AutomationRenderedPayload { WindowId = result.WindowId, SurfaceCount = result.SurfaceCount },
                        IpcJsonContext.Default.AutomationRenderedPayload).ConfigureAwait(false);
                    break;
                }

                case AutomationProtocol.MessageTypes.Capture:
                {
                    string windowId = ValidateWindow(IpcChannel.ParsePayload(message, IpcJsonContext.Default.AutomationWindowPayload));
                    AutomationCaptured result = await RunAsync(
                        ct => Handler.CaptureAsync(windowId, ct), AutomationProtocol.CommandTimeout, shutdown).ConfigureAwait(false);
                    await ReplyAsync(
                        channel,
                        AutomationProtocol.MessageTypes.Captured,
                        new AutomationCapturedPayload
                        {
                            Path = result.Path,
                            PixelWidth = result.PixelWidth,
                            PixelHeight = result.PixelHeight,
                            Stable = result.Stable,
                        },
                        IpcJsonContext.Default.AutomationCapturedPayload).ConfigureAwait(false);
                    break;
                }

                case AutomationProtocol.MessageTypes.CaptureDialog:
                {
                    TimeSpan timeout = ValidateTimeout(IpcChannel.ParsePayload(message, IpcJsonContext.Default.AutomationDialogPayload).TimeoutMs);
                    AutomationCaptured result = await RunAsync(
                        ct => Handler.CaptureDialogAsync(timeout, ct), timeout + WaitRenderedGrace, shutdown).ConfigureAwait(false);
                    await ReplyAsync(
                        channel,
                        AutomationProtocol.MessageTypes.Captured,
                        new AutomationCapturedPayload
                        {
                            Path = result.Path,
                            PixelWidth = result.PixelWidth,
                            PixelHeight = result.PixelHeight,
                            Stable = result.Stable,
                        },
                        IpcJsonContext.Default.AutomationCapturedPayload).ConfigureAwait(false);
                    break;
                }

                case AutomationProtocol.MessageTypes.DismissDialog:
                {
                    IpcChannel.ParsePayload(message, IpcJsonContext.Default.AutomationEmptyPayload);
                    await RunAsync(
                        async ct =>
                        {
                            await Handler.DismissDialogAsync(ct).ConfigureAwait(false);
                            return true;
                        },
                        AutomationProtocol.CommandTimeout,
                        shutdown).ConfigureAwait(false);
                    await ReplyDoneAsync(channel).ConfigureAwait(false);
                    break;
                }

                case AutomationProtocol.MessageTypes.RunCommand:
                {
                    (string windowId, string commandId) = ValidateRunCommand(
                        IpcChannel.ParsePayload(message, IpcJsonContext.Default.AutomationRunCommandPayload));
                    await RunAsync(
                        async ct =>
                        {
                            await Handler.RunCommandAsync(windowId, commandId, ct).ConfigureAwait(false);
                            return true;
                        },
                        AutomationProtocol.CommandTimeout,
                        shutdown).ConfigureAwait(false);
                    await ReplyDoneAsync(channel).ConfigureAwait(false);
                    break;
                }

                case AutomationProtocol.MessageTypes.ShowToolTip:
                {
                    (string windowId, string automationId, string? name) = ValidateShowToolTip(
                        IpcChannel.ParsePayload(message, IpcJsonContext.Default.AutomationShowToolTipPayload));
                    await RunAsync(
                        async ct =>
                        {
                            await Handler.ShowToolTipAsync(windowId, automationId, name, ct).ConfigureAwait(false);
                            return true;
                        },
                        AutomationProtocol.CommandTimeout,
                        shutdown).ConfigureAwait(false);
                    await ReplyDoneAsync(channel).ConfigureAwait(false);
                    break;
                }

                case AutomationProtocol.MessageTypes.CaptureOwned:
                {
                    (string windowId, string automationId, TimeSpan timeout) = ValidateCaptureOwned(
                        IpcChannel.ParsePayload(message, IpcJsonContext.Default.AutomationCaptureOwnedPayload));
                    AutomationCaptured result = await RunAsync(
                        ct => Handler.CaptureOwnedWindowAsync(windowId, automationId, timeout, ct), timeout + WaitRenderedGrace, shutdown).ConfigureAwait(false);
                    await ReplyAsync(
                        channel,
                        AutomationProtocol.MessageTypes.Captured,
                        new AutomationCapturedPayload
                        {
                            Path = result.Path,
                            PixelWidth = result.PixelWidth,
                            PixelHeight = result.PixelHeight,
                            Stable = result.Stable,
                        },
                        IpcJsonContext.Default.AutomationCapturedPayload).ConfigureAwait(false);
                    break;
                }

                case AutomationProtocol.MessageTypes.CloseWindow:
                {
                    string windowId = ValidateWindow(IpcChannel.ParsePayload(message, IpcJsonContext.Default.AutomationWindowPayload));
                    await RunAsync(
                        async ct =>
                        {
                            await Handler.CloseWindowAsync(windowId, ct).ConfigureAwait(false);
                            return true;
                        },
                        AutomationProtocol.CommandTimeout,
                        shutdown).ConfigureAwait(false);
                    await ReplyDoneAsync(channel).ConfigureAwait(false);
                    break;
                }

                case AutomationProtocol.MessageTypes.Quit:
                {
                    // The payload must still be an object ({}), like every other message.
                    IpcChannel.ParsePayload(message, IpcJsonContext.Default.AutomationEmptyPayload);
                    await RunAsync(
                        async ct =>
                        {
                            await Handler.QuitAsync(ct).ConfigureAwait(false);
                            return true;
                        },
                        AutomationProtocol.CommandTimeout,
                        shutdown).ConfigureAwait(false);
                    await ReplyDoneAsync(channel).ConfigureAwait(false);
                    break;
                }

                default:
                    throw new IpcProtocolException(
                        AutomationProtocol.MessageTypes.IsKnown(message.Type) ? IpcProtocol.ErrorCodes.ProtocolViolation : IpcProtocol.ErrorCodes.UnknownType,
                        $"Unexpected message type '{message.Type}'.");
            }
        }
        catch (AutomationException ex)
        {
            await TrySendErrorAsync(channel, ex.Code, ex.Message).ConfigureAwait(false);
            throw;
        }
        catch (Exception ex) when (ex is not (IpcException or OperationCanceledException))
        {
            await TrySendErrorAsync(channel, IpcProtocol.ErrorCodes.Rejected, $"The '{message.Type}' command failed: {ex.Message}")
                .ConfigureAwait(false);
            throw new IpcException($"The automation handler for '{message.Type}' failed.", ex);
        }
    }

    internal static AutomationOpenWindow ValidateOpenWindow(AutomationOpenWindowPayload payload)
    {
        if (payload.Paths.Length > AutomationProtocol.MaxPaths)
        {
            throw Invalid($"paths has {payload.Paths.Length} entries; at most {AutomationProtocol.MaxPaths} are allowed.");
        }

        var paths = new List<string>(payload.Paths.Length);
        foreach (string? path in payload.Paths)
        {
            if (path is null)
            {
                throw Invalid("paths must not contain null.");
            }

            if (path.Length > AutomationProtocol.MaxPathLength)
            {
                throw Invalid($"A path is longer than {AutomationProtocol.MaxPathLength} characters.");
            }

            // Automation paths are never resolved against anything: the client sends them fully qualified.
            if (!Path.IsPathFullyQualified(path))
            {
                throw Invalid($"The path '{path}' is not fully qualified.");
            }

            if (!CommandLineParser.TryResolvePath(path, Path.GetPathRoot(path)!, out string? full, out string? error))
            {
                throw Invalid(error!);
            }

            paths.Add(full!);
        }

        AutomationViewMode? viewMode = payload.ViewMode switch
        {
            null => null,
            "raw" => AutomationViewMode.Raw,
            "rendered" => AutomationViewMode.Rendered,
            "split" => AutomationViewMode.Split,
            _ => throw Invalid($"viewMode '{payload.ViewMode}' is not one of raw, rendered, split."),
        };

        if (payload.Width is < AutomationProtocol.MinWindowWidth or > AutomationProtocol.MaxWindowWidth)
        {
            throw Invalid($"width {payload.Width} is outside {AutomationProtocol.MinWindowWidth}..{AutomationProtocol.MaxWindowWidth}.");
        }

        if (payload.Height is < AutomationProtocol.MinWindowHeight or > AutomationProtocol.MaxWindowHeight)
        {
            throw Invalid($"height {payload.Height} is outside {AutomationProtocol.MinWindowHeight}..{AutomationProtocol.MaxWindowHeight}.");
        }

        return new AutomationOpenWindow(paths, viewMode, payload.Width, payload.Height);
    }

    internal static AutomationTheme ValidateTheme(AutomationSetThemePayload payload) => payload.Theme switch
    {
        "light" => AutomationTheme.Light,
        "dark" => AutomationTheme.Dark,
        _ => throw Invalid($"theme '{payload.Theme}' is not one of light, dark."),
    };

    internal static (string WindowId, TimeSpan Timeout) ValidateWaitRendered(AutomationWaitRenderedPayload payload) =>
        (ValidateWindowId(payload.WindowId), ValidateTimeout(payload.TimeoutMs));

    internal static TimeSpan ValidateTimeout(int timeoutMs)
    {
        if (timeoutMs is < 1 or > AutomationProtocol.MaxWaitTimeoutMs)
        {
            throw Invalid($"timeoutMs {timeoutMs} is outside 1..{AutomationProtocol.MaxWaitTimeoutMs}.");
        }

        return TimeSpan.FromMilliseconds(timeoutMs);
    }

    internal static (string WindowId, string CommandId) ValidateRunCommand(AutomationRunCommandPayload payload) =>
        (ValidateWindowId(payload.WindowId), ValidateIdentifier(payload.CommandId, "commandId"));

    internal static (string WindowId, string AutomationId, string? Name) ValidateShowToolTip(AutomationShowToolTipPayload payload)
    {
        if (payload.Name is { Length: 0 or > AutomationProtocol.MaxNameLength })
        {
            throw Invalid($"name must be 1 to {AutomationProtocol.MaxNameLength} characters when given.");
        }

        return (ValidateWindowId(payload.WindowId), ValidateIdentifier(payload.AutomationId, "automationId"), payload.Name);
    }

    internal static (string WindowId, string AutomationId, TimeSpan Timeout) ValidateCaptureOwned(AutomationCaptureOwnedPayload payload) =>
        (ValidateWindowId(payload.WindowId), ValidateIdentifier(payload.AutomationId, "automationId"), ValidateTimeout(payload.TimeoutMs));

    /// <summary>A command id (<c>view.toggleOutline</c>) or an AutomationId (<c>QuickOpen</c>): an ASCII letter, then letters,
    /// digits, <c>.</c>, <c>_</c> and <c>-</c>, at most <see cref="AutomationProtocol.MaxIdLength"/> characters.</summary>
    internal static string ValidateIdentifier(string value, string field)
    {
        if (!AutomationProtocol.IsValidIdentifier(value))
        {
            throw Invalid($"{field} must start with a letter and contain only letters, digits, '.', '_' and '-' (at most {AutomationProtocol.MaxIdLength} characters).");
        }

        return value;
    }

    internal static string ValidateWindow(AutomationWindowPayload payload) => ValidateWindowId(payload.WindowId);

    internal static string ToWire(AutomationViewMode mode) => mode switch
    {
        AutomationViewMode.Raw => "raw",
        AutomationViewMode.Rendered => "rendered",
        AutomationViewMode.Split => "split",
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
    };

    internal static AutomationViewMode? FromWire(string? wire) => wire switch
    {
        "raw" => AutomationViewMode.Raw,
        "rendered" => AutomationViewMode.Rendered,
        "split" => AutomationViewMode.Split,
        _ => null,
    };

    private static string ValidateWindowId(string windowId)
    {
        if (windowId.Length != 32 || !windowId.All(c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f'))
        {
            throw Invalid("windowId must be 32 lowercase hex characters.");
        }

        return windowId;
    }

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
            throw new AutomationException(IpcProtocol.ErrorCodes.Timeout, $"The command did not finish within {limit.TotalSeconds:0} s.");
        }
    }

    private static Task ReplyDoneAsync(IpcChannel channel) =>
        ReplyAsync(channel, AutomationProtocol.MessageTypes.Done, new AutomationEmptyPayload(), IpcJsonContext.Default.AutomationEmptyPayload);

    // Like the open ack: the shell has done the work, so the reply goes out even if shutdown has begun (quit).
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
