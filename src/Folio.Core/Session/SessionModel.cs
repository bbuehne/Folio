using Folio.Core.Documents;

namespace Folio.Core.Session;

/// <summary>
/// The persisted session (SPEC 5.2, ADR 0080): windows, their ordered tabs and per-tab view state, plus a reference
/// to the hot-exit buffer of every tab that had unsaved changes. Written to <c>AppPaths.SessionFile</c> by
/// <see cref="SessionStore"/>; returned by <see cref="SessionStore.RestoreAsync"/>.
/// </summary>
/// <param name="SchemaVersion">Schema of the file that was read (the current one is <see cref="CurrentSchemaVersion"/>).</param>
/// <param name="SavedAtUtc">When the session file was written; null if the file did not say.</param>
/// <param name="HotExitEnabled">Whether hot exit was on when the file was written.</param>
/// <param name="Windows">Windows in the order they were created.</param>
/// <param name="ActiveWindowIndex">Index into <paramref name="Windows"/> of the most recently active window (0 when there are none).</param>
public sealed record SessionModel(
    int SchemaVersion,
    DateTimeOffset? SavedAtUtc,
    bool HotExitEnabled,
    IReadOnlyList<SessionWindow> Windows,
    int ActiveWindowIndex)
{
    /// <summary>The schema this build writes.</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>
    /// True when the writer gave new buffers their final <c>.fhx</c> name only after this session was on disk
    /// (<c>"bufferCommit": "afterSession"</c>, ADR 0800 amendment, folio-8gx.12). Then every buffer newer than the
    /// session is referenced by it, and an unreferenced buffer is a leftover that must not be offered as recovered work.
    /// False for files written by older builds (buffers first, then the session).
    /// </summary>
    public bool BuffersCommittedAfterSession { get; init; }
}

/// <summary>One window of a persisted session.</summary>
/// <param name="Placement">Where the window was, or null when unknown (the shell then uses its default placement).</param>
/// <param name="Tabs">Tabs in display order.</param>
/// <param name="ActiveTabIndex">Index into <paramref name="Tabs"/> of the selected tab (0 when there are none).</param>
public sealed record SessionWindow(WindowPlacement? Placement, IReadOnlyList<SessionTab> Tabs, int ActiveTabIndex)
{
    /// <summary>
    /// The folder open as the window's workspace (<c>"workspaceRoot"</c>, ADR 0525 addendum, folio-y2u.8): an absolute path as
    /// the OS gave it, or null when no folder was open, the session was written by an older Folio, or the stored value was
    /// unusable (not a string, not absolute).
    /// </summary>
    public string? WorkspaceRoot { get; init; }
}

/// <summary>One tab of a persisted session. A tab always has a <see cref="Path"/>, a <see cref="Buffer"/>, or both.</summary>
/// <param name="TabId">Opaque id the shell gave the tab; it is also stored inside the tab's hot-exit buffer file.</param>
public sealed record SessionTab(string TabId)
{
    /// <summary>Full path of the file, or null for an untitled tab.</summary>
    public string? Path { get; init; }

    /// <summary>The number in "Untitled-N", kept so restored untitled tabs keep their names. Null for file tabs.</summary>
    public int? UntitledNumber { get; init; }

    /// <summary>The view mode name the shell stored (for example <c>raw</c>, <c>rendered</c>, <c>split</c>); null if none.</summary>
    public string? ViewMode { get; init; }

    /// <summary>Caret, scroll and opaque per-view state.</summary>
    public TabViewState ViewState { get; init; } = TabViewState.Empty;

    /// <summary>The tab's own color id (for example <c>blue</c>, folio-7s4, ADR 0823), or null for none. Folder and project rules are stored elsewhere (<c>TabColorStore</c>).</summary>
    public string? Color { get; init; }

    /// <summary>The tab's watch mode (ADR 0838), or null when the session has none (written by an older Folio, or unknown): the tab then starts with the default.</summary>
    public Changes.WatchMode? WatchMode { get; init; }

    /// <summary>
    /// The per-document "Disable scripts" choice of an HTML tab (<c>"htmlScripts"</c>, ADR 0405 addendum, folio-7kw.8): true runs
    /// scripts, false does not, null follows the <c>html.scriptsEnabledByDefault</c> setting. Null when the tab has no choice, is
    /// not an HTML tab, or the session was written by an older Folio (or stored a value that is not a JSON boolean).
    /// </summary>
    public bool? HtmlScriptsOverride { get; init; }

    /// <summary>
    /// The unsaved text is from before another program's change that Folio had loaded (<c>"undidOutsideChange"</c>, ADR 0853): the
    /// restored tab asks before it saves. False when absent (older session).
    /// </summary>
    public bool UndidOutsideChange { get; init; }

    /// <summary>
    /// What the tab last read from or wrote to disk when the session was written (null for untitled tabs and tabs
    /// never saved). Restore compares the file against it to tell whether it changed while Folio was closed.
    /// </summary>
    public DiskState? Disk { get; init; }

    /// <summary>The hot-exit buffer holding the tab's unsaved text, or null when the tab was clean.</summary>
    public HotExitReference? Buffer { get; init; }
}

/// <summary>
/// Points at one hot-exit buffer file in <c>AppPaths.HotExitDirectory</c>. Buffer files are content-addressed: the
/// file name is the SHA-256 of the file's bytes plus <c>.fhx</c>, so a file is never rewritten in place (ADR 0080).
/// </summary>
/// <param name="FileName">File name only (no folder): 64 lowercase hex characters and <c>.fhx</c>.</param>
/// <param name="Sha256">SHA-256 of the whole file, 64 lowercase hex characters (equal to the file name stem).</param>
/// <param name="Length">Size of the file in bytes.</param>
public sealed record HotExitReference(string FileName, string Sha256, long Length);

/// <summary>
/// Caret, scroll and opaque per-view state of a tab. All values are optional. <see cref="Blobs"/> lets a view keep
/// its own state (for example Monaco's <c>saveViewState()</c> JSON) without Core understanding it; blobs are bounded
/// by <see cref="SessionStoreOptions.MaxViewStateBlobChars"/> and <see cref="SessionStoreOptions.MaxViewStateBlobs"/>.
/// </summary>
public sealed record TabViewState
{
    private static readonly IReadOnlyDictionary<string, string> NoBlobs = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>No state.</summary>
    public static TabViewState Empty { get; } = new();

    /// <summary>1-based caret line (Monaco coordinates, ADR 0015).</summary>
    public int? CaretLine { get; init; }

    /// <summary>1-based caret column in UTF-16 code units.</summary>
    public int? CaretColumn { get; init; }

    /// <summary>1-based first visible line of the editor.</summary>
    public int? FirstVisibleLine { get; init; }

    /// <summary>Opaque state per view, keyed by a view name the shell chooses (for example <c>monaco</c>, <c>preview</c>).</summary>
    public IReadOnlyDictionary<string, string> Blobs { get; init; } = NoBlobs;
}

/// <summary>A rectangle in device-independent pixels in virtual-screen coordinates.</summary>
public readonly record struct PlacementRect(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;

    public double Bottom => Top + Height;

    /// <summary>True when all values are finite and the size is positive.</summary>
    public bool IsValid =>
        double.IsFinite(Left) && double.IsFinite(Top) && double.IsFinite(Width) && double.IsFinite(Height)
        && Width > 0 && Height > 0;

    /// <summary>The area shared with <paramref name="other"/> (0 when they do not overlap).</summary>
    public double IntersectionArea(PlacementRect other)
    {
        double width = Math.Min(Right, other.Right) - Math.Max(Left, other.Left);
        double height = Math.Min(Bottom, other.Bottom) - Math.Max(Top, other.Top);
        return width > 0 && height > 0 ? width * height : 0;
    }
}

/// <summary>
/// Where a window was, independent of which monitors exist at restore time (ADR 0081): its normal (restored) bounds,
/// whether it was maximized, and the work area of the monitor it was on, all in device-independent pixels.
/// <see cref="FitTo"/> moves it onto a monitor that exists now.
/// </summary>
/// <param name="Bounds">The normal bounds (for a maximized window, the bounds it returns to when restored).</param>
/// <param name="IsMaximized">True when the window was maximized.</param>
/// <param name="WorkArea">Work area of the monitor the window was on, or null when unknown.</param>
public sealed record WindowPlacement(PlacementRect Bounds, bool IsMaximized, PlacementRect? WorkArea = null)
{
    /// <summary>
    /// Returns a placement that is fully visible on one of <paramref name="workAreas"/> (the first is the primary
    /// monitor). A window that overlaps a work area is moved and, if needed, shrunk to fit inside the one it overlaps
    /// most. A window on a monitor that no longer exists keeps its offset relative to its old work area and goes to
    /// the work area of the same size and position if there is one, else to the primary. An empty list returns this
    /// placement unchanged.
    /// </summary>
    public WindowPlacement FitTo(IReadOnlyList<PlacementRect> workAreas)
    {
        ArgumentNullException.ThrowIfNull(workAreas);
        PlacementRect[] areas = [.. workAreas.Where(a => a.IsValid)];
        if (areas.Length == 0 || !Bounds.IsValid)
        {
            return this;
        }

        PlacementRect best = areas[0];
        double bestArea = 0;
        foreach (PlacementRect area in areas)
        {
            double shared = Bounds.IntersectionArea(area);
            if (shared > bestArea)
            {
                best = area;
                bestArea = shared;
            }
        }

        PlacementRect bounds = Bounds;
        if (bestArea == 0)
        {
            // Off every monitor: its monitor is gone (or it was dragged off-screen). Keep the offset inside the old
            // work area so a window on the right half of an old monitor lands on the right half of the new one.
            PlacementRect? old = WorkArea is { IsValid: true } w ? w : null;
            PlacementRect target = old is { } o && areas.Contains(o) ? o : areas[0];
            bounds = old is { } from
                ? bounds with { Left = target.Left + (bounds.Left - from.Left), Top = target.Top + (bounds.Top - from.Top) }
                : bounds with { Left = target.Left, Top = target.Top };
            best = target;
        }

        double width = Math.Min(bounds.Width, best.Width);
        double height = Math.Min(bounds.Height, best.Height);
        double left = Math.Clamp(bounds.Left, best.Left, best.Right - width);
        double top = Math.Clamp(bounds.Top, best.Top, best.Bottom - height);
        return this with { Bounds = new PlacementRect(left, top, width, height), WorkArea = best };
    }
}
