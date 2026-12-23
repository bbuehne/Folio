using Folio.Core.Bridge.Protocol;
using Folio.ViewModels.Documents;
using ViewMode = Folio.ViewModels.Documents.ViewMode;

namespace Folio.ViewModels.Focus;

/// <summary>
/// A part of a window that Focus Next Region and Focus Previous Region (F6, Shift+F6) give the keyboard to (folio-1nw,
/// ADR 0821). The values are declared in the cycling order, which is the window's reading order: top to bottom, then left to
/// right, and inside the editor page the page's own order (What changed bar first, as in its Tab order, ADR 0356).
/// </summary>
public enum FocusRegion
{
    /// <summary>A notice across the top of the window: the recovery notice or the default-app offer (the first one shown).</summary>
    WindowBanner = 0,

    /// <summary>The Find in Files panel (it takes the left pane while it is open).</summary>
    FindInFiles,

    /// <summary>The folder tree in the sidebar (left pane, when a folder is open and Find in Files is not).</summary>
    FolderTree,

    /// <summary>The tab strip (the selected tab's header).</summary>
    TabStrip,

    /// <summary>The active tab's "changed on disk" banner (SPEC 5.4), above its editor.</summary>
    ChangeBanner,

    /// <summary>The editor page's What changed bar (ADR 0356), at the top of the page.</summary>
    WhatChanged,

    /// <summary>The editor (Monaco, or the diff view while it is open).</summary>
    Editor,

    /// <summary>The rendered view: the editor page's preview pane, or an HTML tab's isolated view (ADR 0406).</summary>
    Preview,

    /// <summary>The editor page's outline panel, while it is open.</summary>
    Outline,

    /// <summary>
    /// The active tab's History panel (local history, ADR 0833), while it is open. It is drawn to the right of the whole editor
    /// area, an HTML tab's isolated view included, so it comes last.
    /// </summary>
    History,

    /// <summary>The window's Comments panel (ADR 0869), while it is open. It is drawn right of the History panel, left of the Activity panel.</summary>
    Comments,

    /// <summary>
    /// The window's Activity panel (ADR 0835), while it is open. It is drawn to the right of the whole document area, the History
    /// panel included, so it comes last.
    /// </summary>
    Activity,

    /// <summary>
    /// The window's Problems panel (link checker and backlinks, ADR 0845), while it is open. It is drawn right of the Activity panel,
    /// left of the Inbox panel.
    /// </summary>
    Problems,

    /// <summary>
    /// The window's Inbox panel (ADR 0844), while it is open. It is drawn at the right edge of the window, the Activity panel
    /// included, so it comes last.
    /// </summary>
    Inbox,
}

/// <summary>Where Focus Next Region / Focus Previous Region was pressed or chosen (folio-1nw, ADR 0821).</summary>
public enum RegionFocusOrigin
{
    /// <summary>A shell key binding, the menu or the command palette: the shell's keyboard focus says where the user is.</summary>
    Shell = 0,

    /// <summary>The editor page forwarded the key (<c>command.invoke</c> with arguments, ADR 0123).</summary>
    EditorPage,

    /// <summary>The isolated HTML view took the key in its <c>AcceleratorKeyPressed</c> handler (ADR 0406).</summary>
    RenderedView,
}

/// <summary>A request to move keyboard focus to the next or previous region (<see cref="WindowViewModel.RegionFocusRequested"/>).</summary>
/// <param name="Forward">True for Focus Next Region (F6), false for Focus Previous Region (Shift+F6).</param>
/// <param name="Origin">Where the command came from.</param>
/// <param name="From">The page region the editor page said had the keyboard when the key was pressed, if it said.</param>
public sealed record RegionFocusRequest(bool Forward, RegionFocusOrigin Origin, FocusRegion? From = null);

/// <summary>The editor page's answer to <c>view.regions</c>: its regions shown now, and the one with the keyboard.</summary>
/// <param name="Regions">The page regions shown, in page order.</param>
/// <param name="Focused">The region of the page's focused element, if it is in one.</param>
public sealed record PageRegionsAnswer(IReadOnlyList<FocusRegion> Regions, FocusRegion? Focused);

/// <summary>What of a window is shown, as far as region cycling is concerned (<see cref="FocusRegions.Visible"/>).</summary>
public sealed record FocusLayout
{
    /// <summary>A notice is shown across the top of the window (recovery notice or default-app offer).</summary>
    public bool WindowBanner { get; init; }

    /// <summary>The Find in Files panel is open.</summary>
    public bool FindInFiles { get; init; }

    /// <summary>The folder tree is shown.</summary>
    public bool FolderTree { get; init; }

    /// <summary>The window has tabs.</summary>
    public bool TabStrip { get; init; }

    /// <summary>The active tab shows its "changed on disk" banner.</summary>
    public bool ChangeBanner { get; init; }

    /// <summary>
    /// The page regions of the active tab's editor page that are shown, or empty when the page is not shown (no tab, an HTML
    /// tab in Rendered mode, an editor that could not start).
    /// </summary>
    public IReadOnlyList<FocusRegion> PageRegions { get; init; } = [];

    /// <summary>The active HTML tab's isolated rendered view is shown (it is the <see cref="FocusRegion.Preview"/> region).</summary>
    public bool HtmlView { get; init; }

    /// <summary>The active tab's History panel is open (ADR 0833); it is the last region.</summary>
    public bool History { get; init; }

    /// <summary>The window's Comments panel is open (ADR 0869); it comes after the History panel.</summary>
    public bool Comments { get; init; }

    /// <summary>The window's Activity panel is open (ADR 0835); it is the last region.</summary>
    public bool Activity { get; init; }

    /// <summary>The window's Problems panel is open (ADR 0845); it comes after the Activity panel.</summary>
    public bool Problems { get; init; }

    /// <summary>The window's Inbox panel is open (ADR 0844); it is the last region.</summary>
    public bool Inbox { get; init; }
}

/// <summary>
/// The order logic of Focus Next Region / Focus Previous Region (folio-1nw, ADR 0821): which regions a window shows, and which
/// one comes next. Pure; the shell finds where the keyboard is and moves it.
/// </summary>
public static class FocusRegions
{
    private static readonly FocusRegion[] PageOrder = [FocusRegion.WhatChanged, FocusRegion.Editor, FocusRegion.Preview, FocusRegion.Outline];

    /// <summary>Every region in cycling order.</summary>
    public static IReadOnlyList<FocusRegion> Order { get; } = Enum.GetValues<FocusRegion>();

    /// <summary>True for a region that lives in the editor page (<see cref="FocusRegion.WhatChanged"/>, editor, preview, outline).</summary>
    public static bool IsPageRegion(FocusRegion region) => Array.IndexOf(PageOrder, region) >= 0;

    /// <summary>
    /// The regions <paramref name="layout"/> shows, in cycling order, each once. An HTML tab's isolated view is drawn to the
    /// right of the whole editor page (ADR 0406), outline included, so it comes last; the page's own preview is then never
    /// listed (an HTML tab's page always lays out as Raw).
    /// </summary>
    public static IReadOnlyList<FocusRegion> Visible(FocusLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var shown = new HashSet<FocusRegion>();
        if (layout.WindowBanner) shown.Add(FocusRegion.WindowBanner);
        if (layout.FindInFiles) shown.Add(FocusRegion.FindInFiles);
        if (layout.FolderTree && !layout.FindInFiles) shown.Add(FocusRegion.FolderTree); // they share the left pane
        if (layout.TabStrip) shown.Add(FocusRegion.TabStrip);
        if (layout.TabStrip && layout.ChangeBanner) shown.Add(FocusRegion.ChangeBanner);
        foreach (FocusRegion page in layout.PageRegions)
        {
            if (IsPageRegion(page) && !(layout.HtmlView && page == FocusRegion.Preview)) shown.Add(page);
        }

        List<FocusRegion> ordered = [.. Order.Where(shown.Contains)];
        if (layout.HtmlView) ordered.Add(FocusRegion.Preview);
        if (layout.History && layout.TabStrip) ordered.Add(FocusRegion.History);
        if (layout.Comments) ordered.Add(FocusRegion.Comments);
        if (layout.Activity) ordered.Add(FocusRegion.Activity);
        if (layout.Problems) ordered.Add(FocusRegion.Problems);
        if (layout.Inbox) ordered.Add(FocusRegion.Inbox);
        return ordered;
    }

    /// <summary>
    /// The region after (or, with <paramref name="forward"/> false, before) <paramref name="current"/> among
    /// <paramref name="visible"/>, wrapping at the ends. A <paramref name="current"/> that is not shown (it just closed) counts
    /// from its place in the fixed order; no current region starts at the first (or last) one. Null when nothing is shown.
    /// </summary>
    /// <param name="visible">The shown regions (<see cref="Visible"/>).</param>
    /// <param name="current">The region with the keyboard, or null when it is in none.</param>
    /// <param name="forward">True for Focus Next Region.</param>
    /// <param name="htmlView">The layout's <see cref="FocusLayout.HtmlView"/>: the preview then ranks after the outline.</param>
    public static FocusRegion? Next(IReadOnlyList<FocusRegion> visible, FocusRegion? current, bool forward, bool htmlView = false)
    {
        ArgumentNullException.ThrowIfNull(visible);
        if (visible.Count == 0)
        {
            return null;
        }

        if (current is not { } from)
        {
            return forward ? visible[0] : visible[^1];
        }

        int index = IndexOf(visible, from);
        if (index >= 0)
        {
            return visible[((index + (forward ? 1 : -1)) % visible.Count + visible.Count) % visible.Count];
        }

        // Not shown (it just closed): the first shown region after (or before) its place in the fixed order, wrapping. The
        // list is in that order (an HTML view ranks last).
        int rank = Rank(from, htmlView);
        if (forward)
        {
            return visible.Where(r => Rank(r, htmlView) > rank).Cast<FocusRegion?>().FirstOrDefault() ?? visible[0];
        }

        return visible.Where(r => Rank(r, htmlView) < rank).Cast<FocusRegion?>().LastOrDefault() ?? visible[^1];
    }

    /// <summary>
    /// The page regions an editor page shows for <paramref name="tab"/> when the page cannot say (not loaded yet, busy): the
    /// editor and the preview by view mode. An HTML tab's page always lays out as Raw (ADR 0406): its preview is the isolated view.
    /// </summary>
    public static IReadOnlyList<FocusRegion> DefaultPageRegions(DocumentTabViewModel tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        if (tab.Format.HasIsolatedRenderedView)
        {
            return [FocusRegion.Editor];
        }

        return tab.ViewMode switch
        {
            ViewMode.Rendered => [FocusRegion.Preview],
            ViewMode.Split => [FocusRegion.Editor, FocusRegion.Preview],
            _ => [FocusRegion.Editor],
        };
    }

    /// <summary>
    /// The layout of <paramref name="window"/> from its view models. <paramref name="pageLive"/> says whether the active tab
    /// has a live editor page; <paramref name="page"/> is its answer to <c>view.regions</c>, or null to use
    /// <see cref="DefaultPageRegions"/>. An HTML tab's page is shown only in Raw and Split (in Rendered it has no width, ADR
    /// 0406), and it never has a preview of its own; its preview is the isolated view, shown in Rendered and Split.
    /// </summary>
    public static FocusLayout LayoutOf(WindowViewModel window, bool pageLive, PageRegionsAnswer? page)
    {
        ArgumentNullException.ThrowIfNull(window);
        AppViewModel app = window.App;
        DocumentTabViewModel? tab = window.ActiveTab;
        IReadOnlyList<FocusRegion> pageRegions = [];
        bool htmlView = false;
        if (tab is not null)
        {
            bool html = tab.Format.HasIsolatedRenderedView;
            bool version = tab.IsHistoryViewOpen || tab.IsDiffViewOpen; // a version or a diff shows the page alone (ADR 0833, 0868)
            bool pageShown = pageLive && (!html || version || tab.ViewMode != ViewMode.Rendered);
            if (pageShown)
            {
                IReadOnlyList<FocusRegion> reported = page?.Regions ?? DefaultPageRegions(tab);
                pageRegions = html ? [.. reported.Where(r => r != FocusRegion.Preview)] : reported;
            }

            htmlView = html && !version && tab.ViewMode is ViewMode.Rendered or ViewMode.Split;
        }

        return new FocusLayout
        {
            WindowBanner = app.DefaultApp is { IsNoticeVisible: true } || app.RecoveryNotice is { IsNoticeVisible: true } || app.UpdateDownload.IsVisible
                || (app.SessionPermission is { HasRequest: true } && ReferenceEquals(app.MostRecentWindow, window))
                || (app.ScreenshotPermission is { HasRequest: true } && ReferenceEquals(app.MostRecentWindow, window)),
            FindInFiles = window.FindInFiles.IsOpen,
            FolderTree = window.ShowsWorkspaceTree,
            TabStrip = window.Tabs.Count > 0,
            ChangeBanner = tab?.ExternalChange.HasNotice ?? false,
            PageRegions = pageRegions,
            HtmlView = htmlView,
            History = tab?.IsHistoryPanelOpen ?? false,
            Comments = window.IsCommentsPanelOpen,
            Activity = window.IsActivityPanelOpen,
            Problems = window.IsProblemsPanelOpen,
            Inbox = window.IsInboxPanelOpen,
        };
    }

    /// <summary>
    /// Reads the origin of a Focus Next Region / Focus Previous Region command from its argument: the editor page sends
    /// <c>command.invoke</c> with <c>args</c> (<c>from</c>: the page region with the keyboard, ADR 0821); the HTML view's key
    /// handler passes <see cref="FocusRegion.Preview"/>; a key binding, menu or the palette passes nothing.
    /// </summary>
    public static RegionFocusRequest RequestFrom(object? argument, bool forward) => argument switch
    {
        FocusRegion region => new RegionFocusRequest(forward, region == FocusRegion.Preview ? RegionFocusOrigin.RenderedView : RegionFocusOrigin.Shell, region),
        IReadOnlyDictionary<string, string> args => new RegionFocusRequest(
            forward,
            RegionFocusOrigin.EditorPage,
            args.TryGetValue(FromArgument, out string? wire) && PageRegionWire.TryParse(wire, out PageRegion pageRegion) ? FromPage(pageRegion) : null),
        _ => new RegionFocusRequest(forward, RegionFocusOrigin.Shell),
    };

    /// <summary>The <c>command.invoke</c> argument the editor page names its focused region with.</summary>
    public const string FromArgument = "from";

    /// <summary>
    /// The argument of a region command whose key the shell took from the editor page before the page saw it (F6 in windowed
    /// WebView2 hosting, ADR 0821): an editor page request without a region, so the move asks the page where its keyboard is.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> TakenFromPage = new Dictionary<string, string>();

    /// <summary>The region of a bridge <see cref="PageRegion"/>.</summary>
    public static FocusRegion FromPage(PageRegion region) => region switch
    {
        PageRegion.WhatChanged => FocusRegion.WhatChanged,
        PageRegion.Preview => FocusRegion.Preview,
        PageRegion.Outline => FocusRegion.Outline,
        _ => FocusRegion.Editor,
    };

    /// <summary>The bridge <see cref="PageRegion"/> of a page region; null for a shell region.</summary>
    public static PageRegion? ToPage(FocusRegion region) => region switch
    {
        FocusRegion.WhatChanged => PageRegion.WhatChanged,
        FocusRegion.Editor => PageRegion.Editor,
        FocusRegion.Preview => PageRegion.Preview,
        FocusRegion.Outline => PageRegion.Outline,
        _ => null,
    };

    private static int Rank(FocusRegion region, bool htmlView) => region switch
    {
        FocusRegion.Inbox => int.MaxValue, // the right edge of the window, the Activity and Problems panels included
        FocusRegion.Problems => int.MaxValue - 1, // right of the Activity panel
        FocusRegion.Activity => int.MaxValue - 2, // right of the document area, the History panel included
        FocusRegion.Comments => int.MaxValue - 3, // between the History and Activity panels
        FocusRegion.History => int.MaxValue - 4, // right of the editor area, an HTML tab's isolated view included
        FocusRegion.Preview when htmlView => int.MaxValue - 5,
        _ => (int)region,
    };

    private static int IndexOf(IReadOnlyList<FocusRegion> list, FocusRegion region)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] == region) return i;
        }

        return -1;
    }
}
