using CoreGraphics;
using Folio.ViewModels;
using Foundation;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>The menu of a tab, by a right click on it. It acts on that tab, which need not be the one in front.</summary>
/// <param name="tabAt">The tab at a point of the row, or null.</param>
/// <param name="color">Opens Tab Color for a tab.</param>
internal sealed class TabMenu(Func<CGPoint, DocumentTabViewModel?> tabAt, Action<DocumentTabViewModel> color) : NSObject, IUIContextMenuInteractionDelegate
{
    [Export("contextMenuInteraction:configurationForMenuAtLocation:")]
    public UIContextMenuConfiguration? GetConfigurationForMenu(UIContextMenuInteraction interaction, CGPoint location)
    {
        if (tabAt(location) is not { CanShowColorDialog: true } tab) return null;
        return UIContextMenuConfiguration.Create(null, null, _ => UIMenu.Create([UIAction.Create("Tab Color...", null, null, _ => color(tab))]));
    }
}
