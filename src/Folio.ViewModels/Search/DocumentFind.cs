using Folio.ViewModels.Focus;

namespace Folio.ViewModels.Search;

/// <summary>What a find command asks for in the open document (folio-6ov, ADR 0824).</summary>
public enum FindAction
{
    /// <summary>Open (or focus) the find bar of the target view.</summary>
    Find = 0,

    /// <summary>Go to the next match (F3), opening the find bar when nothing was searched yet.</summary>
    FindNext,

    /// <summary>Go to the previous match (Shift+F3).</summary>
    FindPrevious,

    /// <summary>Open the editor's find bar with replace; always the source (Monaco), never a rendered view.</summary>
    Replace,
}

/// <summary>Which view of a tab a find command acts on (folio-6ov, ADR 0824).</summary>
public enum FindPane
{
    /// <summary>The source editor (Monaco, or the diff view while it is open).</summary>
    Editor = 0,

    /// <summary>The rendered view: the editor page's preview, or an HTML tab's isolated view.</summary>
    Preview,
}

/// <summary>
/// One find command for a tab, after its target was decided (<see cref="DocumentFind.Resolve"/>).
/// </summary>
/// <param name="Action">What to do.</param>
/// <param name="Pane">The view it acts on, or null when the editor page decides from where its keyboard was last (Split view
/// of a page-rendered document, chosen from a menu or the palette).</param>
/// <param name="Query">Text to search for (scripts, tests and Folio.Snap pass it as the command argument), or null to keep
/// the bar's own query or seed it from the selection.</param>
public sealed record FindRequest(FindAction Action, FindPane? Pane, string? Query = null);

/// <summary>
/// The routing rules of the find commands (folio-6ov, ADR 0824). Pure: the tab supplies its view mode, format and the pane the
/// keyboard was in last; the rules say which view the command acts on.
/// </summary>
public static class DocumentFind
{
    /// <summary>Why Replace is not available for a read-only document (ADR 0016, 0180).</summary>
    public const string ReadOnlyReplaceReason = "Replace is not available: this document is read-only.";

    /// <summary>
    /// The origin of a command from its argument: the editor page forwards keys with <c>args.from</c> (the page region with the
    /// keyboard, ADR 0821), the HTML view's key handler passes <see cref="FocusRegion.Preview"/>, a key binding, the menu or the
    /// palette pass nothing. A string argument is a query. Returns the pane named, if any, and the query, if any.
    /// </summary>
    public static (FindPane? Pane, string? Query) ReadArgument(object? argument) => argument switch
    {
        string query => (null, query),
        FocusRegion region => (PaneOf(region), null),
        IReadOnlyDictionary<string, string> args when args.TryGetValue(FocusRegions.FromArgument, out string? from) => (PaneOfWire(from), null),
        _ => (null, null),
    };

    /// <summary>
    /// The view a find command acts on.
    /// </summary>
    /// <param name="action">The command.</param>
    /// <param name="mode">The tab's view mode (after Replace switched a rendered-only tab to Split).</param>
    /// <param name="htmlView">True for an HTML document, whose rendered view is the isolated HTML view (ADR 0406).</param>
    /// <param name="named">The pane the command's origin named, if it did.</param>
    /// <param name="lastKeyboardPane">The pane the keyboard was in last for an HTML tab (the shell notes it), if known.</param>
    /// <returns>The pane, or null when the editor page decides (a page-rendered document in Split with no pane named).</returns>
    public static FindPane? Resolve(FindAction action, Documents.ViewMode mode, bool htmlView, FindPane? named, FindPane? lastKeyboardPane)
    {
        if (action == FindAction.Replace || mode == Documents.ViewMode.Raw)
        {
            return FindPane.Editor;
        }

        if (mode == Documents.ViewMode.Rendered)
        {
            return FindPane.Preview;
        }

        // Split: where the user last had the keyboard.
        if (named is { } pane)
        {
            return pane;
        }

        return htmlView ? lastKeyboardPane ?? FindPane.Editor : null;
    }

    /// <summary>
    /// The <c>editor.action</c> text for a request to the editor page: <c>find</c>, <c>findNext</c>, <c>findPrevious</c> or
    /// <c>replace</c>, then <c>:</c> and the pane (<c>editor</c>, <c>preview</c> or empty for "the page decides"), then, with a
    /// query, <c>:</c> and the query as written (it may hold any character, colons included).
    /// </summary>
    public static string ToEditorAction(FindRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        string verb = request.Action switch
        {
            FindAction.FindNext => EditorActions.FindNext,
            FindAction.FindPrevious => EditorActions.FindPrevious,
            FindAction.Replace => EditorActions.Replace,
            _ => EditorActions.Find,
        };
        string pane = request.Pane switch
        {
            FindPane.Editor => "editor",
            FindPane.Preview => "preview",
            _ => string.Empty,
        };
        return request.Query is null ? $"{verb}:{pane}" : $"{verb}:{pane}:{request.Query}";
    }

    private static FindPane? PaneOf(FocusRegion region) => region switch
    {
        FocusRegion.Editor => FindPane.Editor,
        FocusRegion.Preview => FindPane.Preview,
        _ => null,
    };

    private static FindPane? PaneOfWire(string? from) => from switch
    {
        "editor" => FindPane.Editor,
        "preview" => FindPane.Preview,
        _ => null, // the outline, the What changed bar or the page body: the page decides by where its keyboard was before
    };
}
