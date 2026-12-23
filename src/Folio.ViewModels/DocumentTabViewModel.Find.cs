using Folio.ViewModels.Documents;
using Folio.ViewModels.Search;

namespace Folio.ViewModels;

/// <summary>An HTML tab's find request for its isolated rendered view (folio-6ov, ADR 0824).</summary>
public sealed class HtmlFindEventArgs(FindRequest request) : EventArgs
{
    /// <summary>The request; its pane is always <see cref="FindPane.Preview"/>.</summary>
    public FindRequest Request { get; } = request;
}

/// <summary>
/// Find and Replace in the open document (folio-6ov, ADR 0824). The commands (Find, Find Next, Find Previous, Replace) come here;
/// the tab decides which of its views they act on (<see cref="DocumentFind.Resolve"/>) and asks that view: the editor page through
/// <c>editor.action</c> (Monaco's find widget, or the page's find bar over the rendered Markdown or CSV view), or, for an
/// HTML tab's rendered view, its <see cref="Editor.HtmlPreviewSession"/> (WebView2's own Find API; no script in user content).
/// </summary>
public sealed partial class DocumentTabViewModel
{
    private FindPane? _lastKeyboardPane;

    /// <summary>Raised when a find command targets an HTML tab's isolated rendered view. <see cref="Editor.HtmlPreviewSession"/> handles it.</summary>
    public event EventHandler<HtmlFindEventArgs>? HtmlFindRequested;

    /// <summary>True when Find, Find Next and Find Previous can run: every open document but a picture has an editor that can search.</summary>
    public bool CanFind => IsText;

    /// <summary>True when Replace can run: the document can be edited (not read-only, ADR 0016, 0180).</summary>
    public bool CanReplace => !IsReadOnly;

    /// <summary>Why Replace is not available, or null when it is (menus show it as the disabled item's tooltip).</summary>
    public string? ReplaceUnavailableReason => CanReplace ? null : DocumentFind.ReadOnlyReplaceReason;

    /// <summary>
    /// The pane of an HTML tab that had the keyboard last (the shell notes it when the editor page or the isolated view takes the
    /// keyboard): in Split, a find command from the menu or the palette acts on it. Null until either took the keyboard.
    /// </summary>
    public FindPane? LastKeyboardPane => _lastKeyboardPane;

    /// <summary>The shell saw the keyboard go to <paramref name="pane"/> of this tab (UI thread).</summary>
    public void NoteKeyboardPane(FindPane pane) => _lastKeyboardPane = pane;

    /// <summary>
    /// Runs a find command on this tab (folio-6ov, ADR 0824). <paramref name="argument"/> is the command's: <c>args.from</c> from
    /// the editor page, <see cref="Focus.FocusRegion.Preview"/> from the HTML view, a string query from scripts, or nothing from a key
    /// binding, the menu or the palette. Replace on a read-only document does nothing (the command is disabled); Replace in Rendered
    /// view switches to Split first, so the source it edits is on screen. Returns the request that was sent, or null.
    /// </summary>
    public FindRequest? RunFind(FindAction action, object? argument = null)
    {
        if (action == FindAction.Replace && !CanReplace)
        {
            return null;
        }

        (FindPane? named, string? query) = DocumentFind.ReadArgument(argument);
        if (named is { } pane)
        {
            _lastKeyboardPane = pane;
        }

        if (action == FindAction.Replace && _viewMode == ViewMode.Rendered && _format.AvailableViewModes.Contains(ViewMode.Split))
        {
            ViewMode = ViewMode.Split;
        }

        bool html = _format.HasIsolatedRenderedView; // HTML's isolated view, or the PDF view of LaTeX (folio-7kw.4)
        FindPane? target = DocumentFind.Resolve(action, _viewMode, html, named, _lastKeyboardPane);
        var request = new FindRequest(action, target, query);
        if (html && target == FindPane.Preview)
        {
            HtmlFindRequested?.Invoke(this, new HtmlFindEventArgs(request));
        }
        else
        {
            RequestEditorAction(DocumentFind.ToEditorAction(request));
        }

        return request;
    }
}
