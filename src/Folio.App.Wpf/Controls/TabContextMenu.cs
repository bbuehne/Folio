using System.Windows.Automation;
using System.Windows.Controls;
using Folio.ViewModels;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The document tab's context menu (folio-7s4, ADR 0823): "Tab Color..." opens the Tab Color dialog for the tab that was
/// right-clicked (not necessarily the active one). Rebuilt each time it opens.
/// </summary>
public static class TabContextMenu
{
    /// <summary>The menu's automation id.</summary>
    public const string AutomationId = "TabContextMenu";

    /// <summary>Replaces the items of <paramref name="menu"/> with the ones for <paramref name="tab"/>.</summary>
    public static void Populate(ContextMenu menu, DocumentTabViewModel tab)
    {
        ArgumentNullException.ThrowIfNull(menu);
        ArgumentNullException.ThrowIfNull(tab);
        menu.Items.Clear();
        var color = new MenuItem { Header = "Tab _Color...", IsEnabled = tab.CanShowColorDialog };
        AutomationProperties.SetAutomationId(color, "TabColor");
        color.Click += (_, _) => tab.ShowColorDialog();
        menu.Items.Add(color);

        // Watch for changes (ADR 0838, q49): Live, Monitored or Static for the tab that was right-clicked.
        var watch = new MenuItem { Header = "_Watch for changes" };
        AutomationProperties.SetAutomationId(watch, "TabMenu_WatchMode");
        WatchModeMenu.AddItems(watch, tab, "TabMenu_WatchMode_");
        menu.Items.Add(watch);
    }
}
