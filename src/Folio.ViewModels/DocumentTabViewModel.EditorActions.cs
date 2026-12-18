using Folio.ViewModels.Documents;

namespace Folio.ViewModels;

/// <summary>Names of the actions a tab can ask its editor page to run (<c>editor.action</c> on the bridge, ADR 0243).</summary>
public static class EditorActions
{
    /// <summary>Format the Markdown table at the caret.</summary>
    public const string FormatTable = "formatTable";

    /// <summary>
    /// Prefix of the action that reveals the heading a link fragment names (folio-dz3, ADR 0284): <c>revealFragment:</c> followed by
    /// the decoded fragment, taken as written (it may hold any character). The page resolves it to a heading with the renderer's own
    /// slugs, so the host never slugs a heading itself.
    /// </summary>
    public const string RevealFragmentPrefix = "revealFragment:";

    /// <summary>Go to the next change mark (what F8 does in the page, folio-d64.2.2, ADR 0834).</summary>
    public const string NextChange = "nextChange";

    /// <summary>Go to the previous change mark (Shift+F8).</summary>
    public const string PreviousChange = "previousChange";

    /// <summary>
    /// Go to the first change mark of the document (follow mode after it showed the file, folio-d64.3.2, ADR 0835). The page looks
    /// again for a short while when the marks of the write that made follow switch are not applied yet.
    /// </summary>
    public const string FirstChange = "firstChange";

    /// <summary>Remove the marks of changes other programs made (Esc).</summary>
    public const string ClearChangeMarks = "clearChangeMarks";

    /// <summary>Find in the open document (folio-6ov, ADR 0824); written with its pane and query by <see cref="Search.DocumentFind.ToEditorAction"/>.</summary>
    public const string Find = "find";

    /// <summary>Next match (F3); see <see cref="Find"/>.</summary>
    public const string FindNext = "findNext";

    /// <summary>Previous match (Shift+F3); see <see cref="Find"/>.</summary>
    public const string FindPrevious = "findPrevious";

    /// <summary>Find and replace in the source (Ctrl+H); see <see cref="Find"/>.</summary>
    public const string Replace = "replace";
}

/// <summary>An action the tab asks its editor page to run.</summary>
public sealed class EditorActionEventArgs(string action) : EventArgs
{
    /// <summary>One of <see cref="EditorActions"/>.</summary>
    public string Action { get; } = action;
}

/// <summary>The View > Outline command asks the editor page to toggle its outline panel (<c>view.toggleOutline</c>, ADR 0534).</summary>
public sealed class OutlineToggleEventArgs(bool? open) : EventArgs
{
    /// <summary>Null toggles; true or false opens or closes the panel.</summary>
    public bool? Open { get; } = open;
}

/// <summary>The outline asked to scroll the tab's isolated HTML view to a heading (<c>view.revealPreview</c>, ADR 0533).</summary>
public sealed class PreviewHeadingRevealEventArgs(int headingIndex, int line) : EventArgs
{
    /// <summary>0-based position of the heading among the document's <c>h1</c>-<c>h6</c> elements, in document order.</summary>
    public int HeadingIndex { get; } = headingIndex;

    /// <summary>1-based source line of the heading (for the log).</summary>
    public int Line { get; } = line;
}

public sealed partial class DocumentTabViewModel
{
    /// <summary>
    /// Region cycling (folio-1nw, ADR 0821): which regions the editor page shows and which one has its focused element
    /// (<c>view.regions</c>). Null when no page is attached or it cannot say; the caller then uses
    /// <see cref="Focus.FocusRegions.DefaultPageRegions"/>.
    /// </summary>
    public Task<Focus.PageRegionsAnswer?> GetPageRegionsAsync(CancellationToken cancellationToken = default) =>
        PageLink is { } page ? page.GetPageRegionsAsync(cancellationToken) : Task.FromResult<Focus.PageRegionsAnswer?>(null);

    /// <summary>
    /// Region cycling (folio-1nw, ADR 0821): gives a region of the editor page the keyboard inside the page
    /// (<c>view.focusRegion</c>); the shell gives the page itself the system focus. False when no page is attached.
    /// </summary>
    public bool FocusPageRegion(Focus.FocusRegion region) => PageLink is { } page && page.FocusPageRegion(region);

    private int _changeMarkCount;

    /// <summary>
    /// How many places the page marks as changed by another program (<c>changeMarks.count</c>, folio-d64.2.2, ADR 0834); 0 when
    /// there are none, in the flash-only mode, and without a page. The status bar shows it while it is above 0.
    /// </summary>
    public int ChangeMarkCount
    {
        get => _changeMarkCount;
        private set
        {
            if (SetProperty(ref _changeMarkCount, value))
            {
                OnPropertyChanged(nameof(ChangeMarksDisplay));
                OnPropertyChanged(nameof(ChangeMarksAccessibleName));
            }
        }
    }

    /// <summary>"1 change" / "N changes" for the status bar; empty at 0 (the item is hidden).</summary>
    public string ChangeMarksDisplay => _changeMarkCount switch
    {
        <= 0 => string.Empty,
        1 => "1 change",
        var n => $"{n} changes",
    };

    /// <summary>The status item's accessible name: "Changes from outside Folio: N".</summary>
    public string ChangeMarksAccessibleName => $"Changes from outside Folio: {_changeMarkCount}";

    /// <summary>The page's mark count changed, or the editor page went away (<see cref="Editor.BridgeSession"/>, UI thread).</summary>
    internal void NoteChangeMarkCount(int count) => ChangeMarkCount = Math.Max(0, count);

    /// <summary>Raised when something asks the page to run an editor action (the command palette's "Format Markdown Table").
    /// <see cref="Editor.BridgeSession"/> forwards it; the page edits like a user, so the change comes back as <c>doc.changed</c>.</summary>
    public event EventHandler<EditorActionEventArgs>? EditorActionRequested;

    /// <summary>True when "Format Markdown Table" can run: a writable Markdown document whose editor is on screen.</summary>
    public bool CanFormatMarkdownTable => _format.Kind == FormatKind.Markdown && !IsReadOnly && _viewMode != ViewMode.Rendered;

    /// <summary>
    /// Raised when the editor page says the user is working in it (wheel, keys, pointer; <c>view.userActive</c>, ADR 0835). The window
    /// turns it into follow mode's "the user is scrolling" hold.
    /// </summary>
    public event EventHandler? UserActive;

    /// <summary>The editor page reported the user's own input (<see cref="Editor.BridgeSession"/>, UI thread).</summary>
    internal void NoteUserActive() => UserActive?.Invoke(this, EventArgs.Empty);

    /// <summary>Asks the editor page to run <paramref name="action"/> (one of <see cref="EditorActions"/>). Does nothing without a page.</summary>
    public void RequestEditorAction(string action)
    {
        ArgumentException.ThrowIfNullOrEmpty(action);
        EditorActionRequested?.Invoke(this, new EditorActionEventArgs(action));
    }

    /// <summary>
    /// A link fragment (decoded, without <c>#</c>) the page should reveal as a heading once this tab's document is open (folio-dz3,
    /// ADR 0284), or null. Set by <see cref="RequestRevealFragment"/>; the editor page link consumes it and sets it back to null.
    /// </summary>
    public string? PendingRevealFragment
    {
        get => _pendingRevealFragment;
        set => SetProperty(ref _pendingRevealFragment, value);
    }

    /// <summary>
    /// Asks the page to reveal the heading <paramref name="fragment"/> names, in the editor and the preview, when it next can
    /// (immediately for a tab whose document is open in a page, otherwise once it is). Only Markdown documents have headings
    /// the page resolves; for any other format it does nothing (an HTML document's isolated view handles its own fragments).
    /// A fragment that matches no heading leaves the document where it is. Always raises, so a repeat is revealed again.
    /// </summary>
    public void RequestRevealFragment(string fragment)
    {
        ArgumentException.ThrowIfNullOrEmpty(fragment);
        if (_format.Kind != FormatKind.Markdown)
        {
            return;
        }

        _pendingRevealFragment = fragment;
        OnPropertyChanged(nameof(PendingRevealFragment));
    }

    private string? _pendingRevealFragment;

    /// <summary>Raised when the View > Outline command asks the editor page to toggle its outline panel (folio-y2u.7, ADR 0534).
    /// <see cref="Editor.BridgeSession"/> forwards it as <c>view.toggleOutline</c>.</summary>
    public event EventHandler<OutlineToggleEventArgs>? OutlineToggleRequested;

    /// <summary>True when the document has an outline: Markdown, HTML and LaTeX (ADR 0530, folio-06s.4; the page decides by the same language ids).</summary>
    public bool HasOutline => _format.Kind is FormatKind.Markdown or FormatKind.Html or FormatKind.LaTeX;

    /// <summary>
    /// The View > Outline command (folio-y2u.7, ADR 0534): asks the editor page to toggle its outline panel. The panel lives in the
    /// editor page, which an HTML or LaTeX tab in Rendered mode does not show (ADR 0406), so such a tab switches to Split first and the
    /// panel is opened rather than toggled. Does nothing for a document without an outline or without a page.
    /// </summary>
    public void ToggleOutline()
    {
        if (!HasOutline)
        {
            return;
        }

        bool? open = null;
        if (_format.HasIsolatedRenderedView && _viewMode == ViewMode.Rendered)
        {
            ViewMode = ViewMode.Split;
            open = true;
        }

        OutlineToggleRequested?.Invoke(this, new OutlineToggleEventArgs(open));
    }

    /// <summary>Raised when the editor page's outline asks to scroll the isolated HTML view to a heading (folio-y2u.7, ADR 0533).
    /// <see cref="Editor.HtmlPreviewSession"/> handles it.</summary>
    public event EventHandler<PreviewHeadingRevealEventArgs>? PreviewHeadingRevealRequested;

    /// <summary>
    /// The page's outline picked the <paramref name="headingIndex"/>-th heading (0-based, document order) of this HTML document:
    /// the isolated rendered view should scroll it to the top (<c>view.revealPreview</c>, ADR 0533). Ignored for other formats.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is negative or above <see cref="Folio.Core.Preview.UserContentScripts.MaxHeadingIndex"/>, or the line is less than 1.</exception>
    public void RequestPreviewHeadingReveal(int headingIndex, int line)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(headingIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(headingIndex, Folio.Core.Preview.UserContentScripts.MaxHeadingIndex);
        ArgumentOutOfRangeException.ThrowIfLessThan(line, 1);
        if (_format.Kind == FormatKind.Html)
        {
            PreviewHeadingRevealRequested?.Invoke(this, new PreviewHeadingRevealEventArgs(headingIndex, line));
        }
    }
}
