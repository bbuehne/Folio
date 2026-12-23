using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.WebHost;
using Folio.ViewModels;
using Folio.ViewModels.Focus;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf;

/// <summary>
/// Focus Next Region / Focus Previous Region (F6, Shift+F6; folio-1nw, ADR 0821): finds the region with the keyboard, asks
/// <see cref="FocusRegions"/> for the next shown one and gives it the keyboard. The order and the wrap live in the view
/// model; this part only knows the window's elements.
/// </summary>
public partial class MainWindow
{
    private void WireRegionFocus() => Model.Window.RegionFocusRequested += OnRegionFocusRequested;

    private void UnwireRegionFocus() => Model.Window.RegionFocusRequested -= OnRegionFocusRequested;

    /// <summary>
    /// Runs after the input in flight: a menu or the command palette first gives the keyboard back to where it was (ADR 0136),
    /// and the move starts from there.
    /// </summary>
    private void OnRegionFocusRequested(object? sender, RegionFocusRequest request) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Background, async () =>
        {
            try
            {
                await MoveRegionFocusAsync(request).ConfigureAwait(true);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
            {
                _log.LogWarning(ex, "Moving the keyboard to the {Direction} region failed", request.Forward ? "next" : "previous");
            }
        });

    private async Task MoveRegionFocusAsync(RegionFocusRequest request)
    {
        DocumentTabViewModel? tab = Model.Window.ActiveTab;
        TabEditor? editor = tab is null ? null : EditorHost?.Editors.FirstOrDefault(e => e.Tab == tab && !e.IsReleased);
        bool pageLive = editor is { IsShown: true, Session.IsDocumentOpen: true };

        // Where the keyboard is. A key the page forwarded names its region; the HTML view says it was itself; otherwise WPF
        // focus says, and focus in the editor page is resolved by asking the page.
        FocusRegion? current = request.Origin switch
        {
            RegionFocusOrigin.EditorPage => request.From ?? FocusRegion.Editor,
            RegionFocusOrigin.RenderedView => FocusRegion.Preview,
            _ => ShellRegionOf(Keyboard.FocusedElement as DependencyObject, out bool inPage) ?? (inPage ? FocusRegion.Editor : null),
        };
        // The page is asked when WPF focus is in it, and when the shell took the key from the page (FocusRegions.TakenFromPage).
        bool askFocused = request.Origin == RegionFocusOrigin.Shell && current == FocusRegion.Editor
            || request.Origin == RegionFocusOrigin.EditorPage && request.From is null;

        PageRegionsAnswer? page = pageLive && tab is not null ? await tab.GetPageRegionsAsync().ConfigureAwait(true) : null;
        if (askFocused && page?.Focused is { } focusedInPage)
        {
            current = focusedInPage;
        }

        if (Model.Window.ActiveTab != tab)
        {
            return; // the tab changed while the page answered: a fresh F6 starts from the new state
        }

        FocusLayout layout = FocusRegions.LayoutOf(Model.Window, pageLive, page);
        IReadOnlyList<FocusRegion> visible = FocusRegions.Visible(layout);
        FocusRegion? target = current;
        for (int tries = 0; tries < visible.Count; tries++)
        {
            target = FocusRegions.Next(visible, target, request.Forward, layout.HtmlView);
            if (target is not { } region || region == current && tries > 0)
            {
                return;
            }

            if (FocusRegionNow(region, tab, editor, layout.HtmlView))
            {
                _log.LogDebug("Region focus: {From} to {To}", current?.ToString() ?? "none", region);
                return;
            }
        }
    }

    /// <summary>
    /// The shell region <paramref name="focused"/> is in. Null when it is in none (menu, view toolbar, status bar) or in the
    /// editor page, which <paramref name="inPage"/> then says.
    /// </summary>
    private FocusRegion? ShellRegionOf(DependencyObject? focused, out bool inPage)
    {
        inPage = false;
        for (DependencyObject? node = focused; node is not null; node = ParentOf(node))
        {
            switch (node)
            {
                case HtmlPreviewView or PdfPreviewView:
                    return FocusRegion.Preview;
                case EditorWebView:
                    inPage = true;
                    return null;
                case ExternalChangeBanner:
                    return FocusRegion.ChangeBanner;
                case DefaultAppBanner or RecoveryBanner or SessionPermissionBar or ScreenshotPermissionBar or OpenRequestBar:
                    return FocusRegion.WindowBanner;
                case FindInFilesPanel:
                    return FocusRegion.FindInFiles;
                case HistoryPanel:
                    return FocusRegion.History;
                case CommentsPanel:
                    return FocusRegion.Comments;
                case ActivityPanel:
                    return FocusRegion.Activity;
                case ProblemsPanel:
                    return FocusRegion.Problems;
                case InboxPanel:
                    return FocusRegion.Inbox;
                case TabItem:
                    return FocusRegion.TabStrip;
            }

            if (ReferenceEquals(node, Sidebar))
            {
                return FocusRegion.FolderTree;
            }

            if (ReferenceEquals(node, this))
            {
                break;
            }
        }

        // WPF focus may be on the window itself while the page had the keyboard last (ADR 0136).
        inPage = EditorHost?.Keyboard.PageHadFocus == true && focused is null or Window;
        return null;
    }

    private static DependencyObject? ParentOf(DependencyObject node) =>
        node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) ?? LogicalTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);

    /// <summary>Gives <paramref name="region"/> the keyboard. False when it cannot take it now (not laid out, nothing focusable).</summary>
    private bool FocusRegionNow(FocusRegion region, DocumentTabViewModel? tab, TabEditor? editor, bool htmlView)
    {
        switch (region)
        {
            case FocusRegion.WindowBanner:
                return FocusFirstIn(SessionPermissionNotice) || FocusFirstIn(ScreenshotPermissionNotice) || FocusFirstIn(OpenRequestNotice) || FocusFirstIn(DefaultAppNotice) || FocusFirstIn(RecoveryNotice) || FocusFirstIn(UpdateDownloadNotice);
            case FocusRegion.FindInFiles:
                return FindPanel.FocusQuery();
            case FocusRegion.FolderTree:
                return FocusTree();
            case FocusRegion.TabStrip:
                return tab is not null && TabHost.ItemContainerGenerator.ContainerFromItem(tab) is TabItem { IsVisible: true } item && item.Focus();
            case FocusRegion.History:
                return Descendants(TabHost).OfType<HistoryPanel>().FirstOrDefault(p => p.IsVisible) is { } history && history.FocusList();
            case FocusRegion.Comments:
                return CommentsPane.FocusPanel();
            case FocusRegion.Activity:
                return ActivityPane.FocusList();
            case FocusRegion.Problems:
                return ProblemsPane.FocusList();
            case FocusRegion.Inbox:
                return InboxPane.FocusPanel();
            case FocusRegion.ChangeBanner:
                return Descendants(TabHost).OfType<ExternalChangeBanner>().FirstOrDefault(b => b.IsVisible) is { } banner && FocusFirstIn(banner);
            case FocusRegion.Preview when htmlView:
                if (editor?.HtmlView is { IsVisible: true } html)
                {
                    html.FocusPage();
                    return true;
                }

                if (editor?.PdfView is { IsVisible: true } pdf)
                {
                    pdf.FocusPage();
                    return true;
                }

                return false;
            default:
                // A region of the editor page: the page gets the system focus, then the region the page's keyboard.
                if (tab is null || editor is not { IsShown: true }) return false;
                editor.View.FocusPage();
                return tab.FocusPageRegion(region);
        }
    }

    /// <summary>The folder tree: its selected row, else its first row, else the tree itself.</summary>
    private bool FocusTree()
    {
        if (!WorkspaceTree.IsVisible) return false;
        TreeViewItem[] rows = [.. Descendants(WorkspaceTree).OfType<TreeViewItem>().Where(i => i.IsVisible)];
        TreeViewItem? row = rows.FirstOrDefault(i => i.IsSelected) ?? rows.FirstOrDefault();
        return row?.Focus() ?? WorkspaceTree.Focus();
    }

    /// <summary>Focuses the first visible, enabled tab stop inside <paramref name="root"/> (a banner's first button).</summary>
    private static bool FocusFirstIn(FrameworkElement root)
    {
        if (!root.IsVisible) return false;
        foreach (UIElement element in Descendants(root).OfType<UIElement>())
        {
            if (element is { Focusable: true, IsVisible: true, IsEnabled: true } && (element is not Control control || control.IsTabStop) && element.Focus())
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The visual descendants of <paramref name="root"/> in document order (depth first, children in order).</summary>
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        var stack = new Stack<DependencyObject>();
        PushChildren(stack, root);
        while (stack.Count > 0)
        {
            DependencyObject node = stack.Pop();
            yield return node;
            PushChildren(stack, node);
        }

        static void PushChildren(Stack<DependencyObject> stack, DependencyObject node)
        {
            int count = node is Visual ? VisualTreeHelper.GetChildrenCount(node) : 0;
            for (int i = count - 1; i >= 0; i--)
            {
                stack.Push(VisualTreeHelper.GetChild(node, i));
            }
        }
    }
}
