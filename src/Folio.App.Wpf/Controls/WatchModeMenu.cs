using System.Windows.Automation;
using System.Windows.Controls;
using Folio.Core.Changes;
using Folio.ViewModels;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The three watch-mode choices of a tab (ADR 0838, owner decision q49): Live, Monitored, Static, as checkable menu items with the
/// current mode checked. The tab's right-click menu and the status bar item build their items here; the Changes menu has the same
/// three as registry commands (<c>view.watchLive</c> and so on). Selecting one runs the tab's <c>SetWatchModeCommand</c>.
/// </summary>
public static class WatchModeMenu
{
    /// <summary>The modes in the order the menus list them.</summary>
    public static readonly WatchMode[] Modes = [WatchMode.Live, WatchMode.Monitored, WatchMode.Static];

    /// <summary>
    /// Adds one item per mode to <paramref name="parent"/>. The automation id of each is <paramref name="idPrefix"/> + the mode's
    /// name (for example <c>TabMenu_WatchMode_Live</c>).
    /// </summary>
    public static void AddItems(ItemsControl parent, DocumentTabViewModel tab, string idPrefix)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(tab);
        foreach (WatchMode mode in Modes)
        {
            var item = new MenuItem
            {
                Header = "_" + DocumentTabViewModel.LabelFor(mode),
                IsChecked = tab.WatchMode == mode,
                Command = tab.SetWatchModeCommand,
                CommandParameter = mode,
                ToolTip = DocumentTabViewModel.DescribeWatchMode(mode),
            };
            AutomationProperties.SetAutomationId(item, idPrefix + mode);
            AutomationProperties.SetHelpText(item, DocumentTabViewModel.DescribeWatchMode(mode));
            parent.Items.Add(item);
        }
    }
}
