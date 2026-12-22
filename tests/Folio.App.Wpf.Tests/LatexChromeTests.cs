using System.Windows;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Tests.Infrastructure;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>The LaTeX PDF view's WPF chrome (folio-7kw.4, ADR 0203): its brushes exist in every Fluent theme, so light, dark and high contrast all draw it.</summary>
public class LatexChromeTests
{
    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    [InlineData("HC")]
    public void The_bars_and_the_error_panel_use_brushes_every_Fluent_theme_has(string theme)
    {
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack; // registers pack:// without an Application
        Sta.Run(() =>
        {
            // Both controls load their XAML (which also registers the pack:// scheme the Fluent dictionaries are read from).
            Assert.NotNull(new LatexBuildBar().Content);
            Assert.NotNull(new LatexErrorPanel().Content);
            var fluent = new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.{theme}.xaml", UriKind.Absolute),
            };
            string[] missing = [.. LatexBuildBar.ThemeResourceKeys.Concat(LatexErrorPanel.ThemeResourceKeys).Distinct().Where(k => !fluent.Contains(k))];
            Assert.True(missing.Length == 0, $"Fluent.{theme} lacks: {string.Join(", ", missing)}");
        });
    }

    /// <summary>
    /// Every named bar has an automation peer, so screen readers and the window tests find it by its id. A plain Border has none
    /// and is left out of the UI Automation tree: the consent bar was invisible to UIA that way (CI run 49781242550).
    /// </summary>
    [Theory]
    [InlineData("LatexConsentBar")]
    [InlineData("LatexDownloadBar")]
    [InlineData("LatexEngineFailedBar")]
    [InlineData("LatexDeclinedBar")]
    [InlineData("LatexStatusBar")]
    [InlineData("LatexLinkNoticeBar")]
    public void Each_named_bar_is_in_the_automation_tree(string automationId)
    {
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
        Sta.Run(() =>
        {
            var bar = new LatexBuildBar();
            FrameworkElement? named = Find(bar, automationId);
            Assert.NotNull(named);
            System.Windows.Automation.Peers.AutomationPeer? peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(named);
            Assert.NotNull(peer);
            Assert.True(peer.IsControlElement(), $"{automationId} must be a control element");
            Assert.Equal(automationId, peer.GetAutomationId());
        });
    }

    private static FrameworkElement? Find(DependencyObject root, string automationId)
    {
        if (root is FrameworkElement e && System.Windows.Automation.AutomationProperties.GetAutomationId(e) == automationId)
        {
            return e;
        }

        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is DependencyObject d && Find(d, automationId) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
