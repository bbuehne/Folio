namespace Folio.Core.Ipc;

/// <summary>A tab's view mode in the display commands (wire values <c>raw</c>, <c>rendered</c>, <c>split</c>, the bridge's names).</summary>
public enum DisplayViewMode
{
    Raw,
    Rendered,
    Split,
}

/// <summary>How the wait for render-complete ended (wire values in <see cref="DisplayWire"/>).</summary>
public enum RenderWaitOutcome
{
    /// <summary>Every visible surface of the tab's window reported render-complete for its newest render (ARCHITECTURE 10.1).</summary>
    Complete,

    /// <summary>The timeout passed first. The tab is open; it may still be rendering (or its window is hidden or minimized).</summary>
    TimedOut,

    /// <summary>Not waited for: the tab is not the selected tab of its window (a hidden page does not render), or the
    /// caller asked for no wait (a timeout of 0).</summary>
    NotWaited,
}

/// <summary>One open tab as the display commands describe it.</summary>
/// <param name="Path">The file's full path; null for an untitled tab.</param>
/// <param name="Title">The tab's title (file name, or "Untitled-N").</param>
/// <param name="WindowId">32 lowercase hex characters naming the window.</param>
/// <param name="WindowNumber">1-based position of the window in the app's window list.</param>
/// <param name="IsActive">True when this is the selected tab of its window.</param>
/// <param name="Format">The format family: <c>markdown</c>, <c>html</c>, <c>csv</c> (also TSV), <c>latex</c> or <c>text</c>.</param>
/// <param name="HasUnsavedChanges">True when the tab holds edits that are not on disk.</param>
public sealed record DisplayTab(
    string? Path,
    string Title,
    string WindowId,
    int WindowNumber,
    bool IsActive,
    DisplayViewMode ViewMode,
    IReadOnlyList<DisplayViewMode> AvailableViewModes,
    string Format,
    bool HasUnsavedChanges,
    bool IsReadOnly);

/// <summary>Validated <c>displayOpen</c>.</summary>
/// <param name="Path">Fully qualified, local (<see cref="DisplayPaths"/>).</param>
/// <param name="Line">1-based line to reveal, or null.</param>
/// <param name="ViewMode">View mode to set, or null to keep the tab's (a new tab starts in its default mode).</param>
/// <param name="Timeout">How long to wait for render-complete.</param>
public sealed record DisplayOpenCommand(string Path, int? Line, DisplayViewMode? ViewMode, TimeSpan Timeout);

/// <summary>Result of <see cref="IDisplayHandler.OpenAsync"/>.</summary>
/// <param name="AlreadyOpen">True when the file was already open and its tab was selected (no second tab).</param>
public sealed record DisplayOpened(DisplayTab Tab, bool AlreadyOpen, RenderWaitOutcome RenderWait);

/// <summary>One problem in a rendered document (ADR 0713).</summary>
/// <param name="Kind"><c>math</c>, <c>mermaid</c>, <c>vega</c>, <c>map</c>, <c>block</c> (another block that failed),
/// <c>render</c> (the whole render failed), <c>image</c> (an image left out or not loaded) or <c>link</c> (a link refused).</param>
/// <param name="Line">1-based source line where the problem's element starts, when the preview knows it.</param>
/// <param name="Message">What went wrong, as the preview shows it (cut to <see cref="DisplayProtocol.MaxProblemText"/>).</param>
/// <param name="Source">The failing source (formula, diagram text) or the refused URL, when known (cut likewise).</param>
public sealed record RenderProblem(string Kind, int? Line, string Message, string? Source);

/// <summary>What the rendered view of a tab shows (ADR 0713).</summary>
/// <param name="State">
/// <c>complete</c>: the preview shows the newest text, fully rendered. <c>pending</c>: a render is still running.
/// <c>notice</c>: the preview shows a notice instead (large file, see <see cref="Notice"/>). <c>hidden</c>: the tab is in raw
/// mode, so nothing is rendered. <c>isolated</c>: an HTML document, rendered in its isolated view, which Folio does not inspect
/// (ADR 0400). <c>none</c>: the format has no rendered view (text, LaTeX). <c>unavailable</c>: the editor page is not loaded
/// (see <see cref="Note"/>).
/// </param>
/// <param name="Version">The page document version the preview shows, when known.</param>
/// <param name="BlockErrors">Blocks shown as an inline error box (the same count as <c>render.completed</c>).</param>
/// <param name="RemoteImagesBlocked">Remote images left out because remote content is not allowed for the document.</param>
/// <param name="ProblemsOmitted">Problems beyond <see cref="DisplayProtocol.MaxProblems"/> that are not listed.</param>
/// <param name="Note">A sentence for the reader when the state needs one, else null.</param>
public sealed record RenderReport(
    string State,
    long? Version,
    int BlockErrors,
    int RemoteImagesBlocked,
    string? Notice,
    IReadOnlyList<RenderProblem> Problems,
    int ProblemsOmitted,
    string? Note);

/// <summary>Result of <see cref="IDisplayHandler.RenderReportAsync"/>.</summary>
public sealed record DisplayRenderReport(DisplayTab Tab, RenderWaitOutcome RenderWait, RenderReport Report);

/// <summary>
/// The shell's side of the display commands (ADR 0711). Called by <see cref="InstanceServer"/> on a threadpool thread with
/// already validated arguments; the shell marshals to its UI thread itself. Throw <see cref="DisplayException"/> to answer
/// with a specific code (<see cref="DisplayProtocol.ErrorCodes"/> or <see cref="IpcProtocol.ErrorCodes"/>); any other
/// exception becomes <c>error rejected</c>. No member may edit, save or discard a document, or take the foreground.
/// </summary>
public interface IDisplayHandler
{
    Task<DisplayOpened> OpenAsync(DisplayOpenCommand command, CancellationToken cancellationToken);

    Task<IReadOnlyList<DisplayTab>> ListTabsAsync(CancellationToken cancellationToken);

    /// <summary>Waits up to <paramref name="timeout"/> for render-complete of the file's tab, then reports. Throw
    /// <see cref="DisplayProtocol.ErrorCodes.NotOpen"/> when the file is not open.</summary>
    Task<DisplayRenderReport> RenderReportAsync(string path, TimeSpan timeout, CancellationToken cancellationToken);

    /// <summary>Closes the file's tab. Throw <see cref="DisplayProtocol.ErrorCodes.UnsavedChanges"/> for a tab with unsaved
    /// changes (it stays open, nothing is asked) and <see cref="DisplayProtocol.ErrorCodes.NotOpen"/> when it is not open.</summary>
    Task CloseAsync(string path, CancellationToken cancellationToken);

    Task<DisplayTab> RevealAsync(string path, int line, CancellationToken cancellationToken);
}

/// <summary>A failure the display client should see with a specific <see cref="Code"/>.</summary>
public sealed class DisplayException : IpcException
{
    public DisplayException()
        : this(IpcProtocol.ErrorCodes.Rejected, "The display command failed.")
    {
    }

    public DisplayException(string message)
        : this(IpcProtocol.ErrorCodes.Rejected, message)
    {
    }

    public DisplayException(string message, Exception innerException)
        : base(message, innerException)
    {
        Code = IpcProtocol.ErrorCodes.Rejected;
    }

    public DisplayException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}

/// <summary>The primary does not accept the display commands (an older Folio): <c>welcome.capabilities</c> lacks
/// <see cref="DisplayProtocol.Capability"/>.</summary>
public sealed class DisplayUnavailableException : IpcException
{
    public DisplayUnavailableException()
        : base("The running Folio does not accept display commands. It is probably an older version; restart Folio and try again.")
    {
    }

    public DisplayUnavailableException(string message)
        : base(message)
    {
    }

    public DisplayUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Wire names of the display enums.</summary>
public static class DisplayWire
{
    public static string ToWire(DisplayViewMode mode) => mode switch
    {
        DisplayViewMode.Raw => "raw",
        DisplayViewMode.Rendered => "rendered",
        DisplayViewMode.Split => "split",
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
    };

    public static DisplayViewMode? ViewModeFromWire(string? wire) => wire switch
    {
        "raw" => DisplayViewMode.Raw,
        "rendered" => DisplayViewMode.Rendered,
        "split" => DisplayViewMode.Split,
        _ => null,
    };

    public static string ToWire(RenderWaitOutcome outcome) => outcome switch
    {
        RenderWaitOutcome.Complete => "complete",
        RenderWaitOutcome.TimedOut => "timeout",
        RenderWaitOutcome.NotWaited => "not_waited",
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, null),
    };

    public static RenderWaitOutcome? RenderWaitFromWire(string? wire) => wire switch
    {
        "complete" => RenderWaitOutcome.Complete,
        "timeout" => RenderWaitOutcome.TimedOut,
        "not_waited" => RenderWaitOutcome.NotWaited,
        _ => null,
    };
}
