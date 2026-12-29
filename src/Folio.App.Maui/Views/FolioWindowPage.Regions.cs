using Folio.App.Maui.WebHost;
using Folio.ViewModels;
using Folio.ViewModels.Focus;
using Microsoft.Extensions.Logging;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>
/// Focus Next Region and Focus Previous Region (F6, Shift+F6; ADR 0821, 0898): finds the part of the window with the keyboard, asks
/// <see cref="FocusRegions"/> for the next one shown and gives it the keyboard.
/// </summary>
internal sealed partial class FolioWindowPage
{
    /// <summary>After the key in flight: a menu or the command palette first gives the keyboard back.</summary>
    private void OnRegionFocusRequested(object? sender, RegionFocusRequest request) => _pages!.Dispatcher.Post(async () =>
    {
        try
        {
            await MoveKeyboardAsync(request).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
            _pages.Log.LogWarning(ex, "Moving the keyboard to the {Direction} region failed", request.Forward ? "next" : "previous");
        }
    });

    private async Task MoveKeyboardAsync(RegionFocusRequest request)
    {
        // While a file is being opened, that file has the keyboard.
        if (_window is not { } window || _between is not null) return;
        DocumentTabViewModel? tab = window.ActiveTab;
        TabEditor? editor = ActiveEditor;
        bool pageLive = editor is { IsPageLive: true };

        // The page names its part when the key came from it. Otherwise the view with the keyboard says, and the page is asked which part.
        FocusRegion? current = request.From ?? (request.Origin == RegionFocusOrigin.EditorPage ? FocusRegion.Editor : RegionWithKeyboard(editor));
        PageRegionsAnswer? page = pageLive ? await tab!.GetPageRegionsAsync().ConfigureAwait(true) : null;
        if (_window != window || window.ActiveTab != tab || _between is not null) return; // the next press starts from the new state
        if (request.From is null && current == FocusRegion.Editor && page?.Focused is { } inPage) current = inPage;

        FocusLayout layout = FocusRegions.LayoutOf(window, pageLive, page);
        IReadOnlyList<FocusRegion> shown = FocusRegions.Visible(layout);
        FocusRegion? target = current;
        for (int tries = 0; tries < shown.Count; tries++)
        {
            target = FocusRegions.Next(shown, target, request.Forward, layout.HtmlView);
            if (target is not { } region || (region == current && tries > 0) || GiveKeyboard(region, editor)) return;
        }
    }

    /// <summary>Null when no part has it: then the first one, or the last, is next.</summary>
    private FocusRegion? RegionWithKeyboard(TabEditor? editor)
    {
        if (Handler?.PlatformView is not UIView root || Holder(root) is not { } holder) return null;
        if (Has(_search)) return FocusRegion.FindInFiles;
        if (Has(_tree)) return FocusRegion.FolderTree;
        if (Has(_history)) return FocusRegion.History;
        if (Has(_comments)) return FocusRegion.Comments;
        if (Has(_activity)) return FocusRegion.Activity;
        if (Has(_problems)) return FocusRegion.Problems;
        if (Has(_inbox)) return FocusRegion.Inbox;
        return editor?.RegionOf(holder);

        bool Has(View? view) => view?.Handler?.PlatformView is UIView native && holder.IsDescendantOfView(native);
    }

    private static UIView? Holder(UIView view)
    {
        if (view.IsFirstResponder) return view;
        foreach (UIView child in view.Subviews)
        {
            if (Holder(child) is { } found) return found;
        }

        return null;
    }

    /// <summary>
    /// False for a part that cannot have the keyboard: the next one is tried. The tabs and the buttons of a notice are buttons of the Mac,
    /// which take the keyboard only by the Mac's own keyboard navigation.
    /// </summary>
    private bool GiveKeyboard(FocusRegion region, TabEditor? editor)
    {
        switch (region)
        {
            case FocusRegion.FindInFiles when _search is { IsVisible: true } search:
                search.TakeKeyboard();
                return true;
            case FocusRegion.FolderTree when _tree is { } tree && _folder.IsVisible:
                tree.TakeKeyboard();
                return true;
            case FocusRegion.History when _history is { } history:
                history.TakeKeyboard();
                return true;
            case FocusRegion.Comments when _comments is { } comments:
                return comments.TakeKeyboard();
            case FocusRegion.Activity when _activity is { } activity:
                activity.TakeKeyboard();
                return true;
            case FocusRegion.Problems when _problems is { } problems:
                problems.TakeKeyboard();
                return true;
            case FocusRegion.Inbox when _inbox is { } inbox:
                inbox.TakeKeyboard();
                return true;
            default:
                return (region == FocusRegion.Preview || FocusRegions.IsPageRegion(region)) && editor?.Focus(region) == true;
        }
    }
}
