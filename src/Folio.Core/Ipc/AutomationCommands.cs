namespace Folio.Core.Ipc;

/// <summary>View mode requested for the tabs of an automation window (wire values <c>raw</c>, <c>rendered</c>,
/// <c>split</c>; the same names as the bridge's <c>ViewMode</c>).</summary>
public enum AutomationViewMode
{
    Raw,
    Rendered,
    Split,
}

/// <summary>Theme forced by <c>automationSetTheme</c>.</summary>
public enum AutomationTheme
{
    Light,
    Dark,
}

/// <summary>Validated <c>automationOpenWindow</c>: fully qualified <see cref="Paths"/> (may be empty for an empty
/// window), an optional view mode, and the window size in device-independent pixels.</summary>
public sealed record AutomationOpenWindow(IReadOnlyList<string> Paths, AutomationViewMode? ViewMode, int Width, int Height);

/// <summary>Result of <see cref="IAutomationHandler.OpenWindowAsync"/>.</summary>
/// <param name="WindowId">32 lowercase hex characters, used by the later commands.</param>
public sealed record AutomationWindowOpened(string WindowId, int TabCount, AutomationViewMode? ActiveViewMode);

/// <summary>Result of <see cref="IAutomationHandler.WaitRenderedAsync"/>.</summary>
/// <param name="SurfaceCount">How many web surfaces reported render-complete (0 while the shell hosts none).</param>
public sealed record AutomationRendered(string WindowId, int SurfaceCount);

/// <summary>Result of <see cref="IAutomationHandler.CaptureAsync"/>.</summary>
/// <param name="Path">The PNG, inside <see cref="Paths.AppPaths.AutomationCapturesDirectory"/>.</param>
/// <param name="Stable">True when two consecutive frames were identical before the capture was taken.</param>
public sealed record AutomationCaptured(string Path, int PixelWidth, int PixelHeight, bool Stable);

/// <summary>
/// The shell's side of the automation commands (ADR 0110). Called by <see cref="InstanceServer"/> on a threadpool
/// thread with already validated arguments; the shell marshals to its UI thread itself. Throw
/// <see cref="AutomationException"/> to answer with a specific error code; any other exception becomes
/// <c>error rejected</c>. <paramref name="cancellationToken"/> is cancelled at server shutdown or when the
/// command exceeds <see cref="AutomationProtocol.CommandTimeout"/>.
/// </summary>
public interface IAutomationHandler
{
    Task<AutomationWindowOpened> OpenWindowAsync(AutomationOpenWindow command, CancellationToken cancellationToken);

    Task SetThemeAsync(AutomationTheme theme, CancellationToken cancellationToken);

    /// <summary>Completes when the window has rendered (see ADR 0110 for the exact contract). Throw
    /// <see cref="AutomationException"/> with <see cref="IpcProtocol.ErrorCodes.Timeout"/> after <paramref name="timeout"/>.</summary>
    Task<AutomationRendered> WaitRenderedAsync(string windowId, TimeSpan timeout, CancellationToken cancellationToken);

    Task<AutomationCaptured> CaptureAsync(string windowId, CancellationToken cancellationToken);

    /// <summary>Waits up to <paramref name="timeout"/> for a modal shell dialog (the session-restore notice, an error) and
    /// captures it. Throw <see cref="AutomationException"/> with <see cref="IpcProtocol.ErrorCodes.Timeout"/> when none appears.</summary>
    Task<AutomationCaptured> CaptureDialogAsync(TimeSpan timeout, CancellationToken cancellationToken);

    /// <summary>Closes the open shell dialog as if its cancel button was pressed.</summary>
    Task DismissDialogAsync(CancellationToken cancellationToken);

    /// <summary>Runs the registry command <paramref name="commandId"/> (already checked to be a plausible id) for the window,
    /// which must be the most recently used one. Throw <see cref="AutomationException"/> with
    /// <see cref="IpcProtocol.ErrorCodes.InvalidRequest"/> for an unknown or disabled command or a window that is not current.</summary>
    Task RunCommandAsync(string windowId, string commandId, CancellationToken cancellationToken);

    /// <summary>Opens the tooltip of the first element of the window with the AutomationId (and, when given, the exact accessible
    /// name) and leaves it open below the element. Throw <see cref="AutomationException"/> with
    /// <see cref="IpcProtocol.ErrorCodes.InvalidRequest"/> when there is no such element or it has no tooltip.</summary>
    Task ShowToolTipAsync(string windowId, string automationId, string? name, CancellationToken cancellationToken);

    /// <summary>Waits up to <paramref name="timeout"/> for a window owned by the window with the given AutomationId (Quick Open:
    /// <c>QuickOpen</c>) and captures it. Throw <see cref="AutomationException"/> with <see cref="IpcProtocol.ErrorCodes.Timeout"/>
    /// when none appears.</summary>
    Task<AutomationCaptured> CaptureOwnedWindowAsync(string windowId, string automationId, TimeSpan timeout, CancellationToken cancellationToken);

    Task CloseWindowAsync(string windowId, CancellationToken cancellationToken);

    /// <summary>Starts exiting Folio and returns without waiting for it: the reply must still reach the client.</summary>
    Task QuitAsync(CancellationToken cancellationToken);
}

/// <summary>A failure the automation client should see with a specific <see cref="Code"/>
/// (one of <see cref="IpcProtocol.ErrorCodes"/>).</summary>
public sealed class AutomationException : IpcException
{
    public AutomationException()
        : this(IpcProtocol.ErrorCodes.Rejected, "The automation command failed.")
    {
    }

    public AutomationException(string message)
        : this(IpcProtocol.ErrorCodes.Rejected, message)
    {
    }

    public AutomationException(string message, Exception innerException)
        : base(message, innerException)
    {
        Code = IpcProtocol.ErrorCodes.Rejected;
    }

    public AutomationException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}

/// <summary>The pipe at the automation address was refused by the identity check (<see cref="CurrentUserPipe"/>): it belongs to
/// another user or lets others in, so nothing was sent to it (folio-lt8). Replaces the raw <see cref="UnauthorizedAccessException"/>
/// of the connect; the original is the inner exception.</summary>
public sealed class AutomationConnectionRefusedException : IpcException
{
    public AutomationConnectionRefusedException()
        : base("The pipe is not Folio's: it does not belong only to the current user, so it was not used.")
    {
    }

    public AutomationConnectionRefusedException(string message)
        : base(message)
    {
    }

    public AutomationConnectionRefusedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>The primary does not accept automation commands (it was not started with <c>--automation</c>, or is
/// an older build): <c>welcome.capabilities</c> lacks <see cref="AutomationProtocol.Capability"/>.</summary>
public sealed class AutomationUnavailableException : IpcException
{
    public AutomationUnavailableException()
        : base("The Folio instance does not accept automation commands; start it with --automation --data-dir <dir>.")
    {
    }

    public AutomationUnavailableException(string message)
        : base(message)
    {
    }

    public AutomationUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
