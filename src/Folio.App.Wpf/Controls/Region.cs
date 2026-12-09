using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// A <see cref="Border"/> that appears in the UI Automation tree as a Pane, so a named area of the window (the editor
/// host, the status bar, the empty-window message) can be found by screen readers and UI tests. A plain Border or
/// Panel has no automation peer and is invisible to UIA.
/// </summary>
public sealed class Region : Border
{
    protected override AutomationPeer OnCreateAutomationPeer() => new RegionAutomationPeer(this);

    private sealed class RegionAutomationPeer(Region owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override string GetClassNameCore() => nameof(Region);

        protected override bool IsControlElementCore() => true;
    }
}
