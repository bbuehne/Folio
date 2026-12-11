using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Folio.App.Wpf.Controls;
using Folio.Core.Integration;
using Folio.Core.Paths;
using Folio.Core.Settings;
using Folio.ViewModels.Integration;
using Folio.ViewModels.Shell;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The "Make Folio the default" bar (folio-4x5.14, ADR 0735), loaded without showing a window: collapsed without a model or a
/// notice, the offer's buttons while offering, Check again while waiting, and a named automation pane. Fakes only: nothing
/// reads the real defaults or opens Windows Settings.
/// </summary>
public sealed class DefaultAppBannerTests
{
    private static readonly string[] OfferButtons = ["DefaultApp_MakeDefault", "DefaultApp_NotNow", "DefaultApp_DontAskAgain"];

    private static Dictionary<string, FrameworkElement> Index(DependencyObject root)
    {
        var found = new Dictionary<string, FrameworkElement>();
        void Walk(DependencyObject node)
        {
            if (node is FrameworkElement element && AutomationProperties.GetAutomationId(element) is { Length: > 0 } id)
            {
                found.TryAdd(id, element);
            }

            foreach (object child in LogicalTreeHelper.GetChildren(node))
            {
                if (child is DependencyObject d)
                {
                    Walk(d);
                }
            }
        }

        Walk(root);
        return found;
    }

    private static void Pump() =>
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);

    [Fact]
    public void The_bar_follows_the_notice_and_shows_the_buttons_of_each_state()
    {
        string dir = Path.Combine(Path.GetTempPath(), "folio-wpf-tests", Guid.NewGuid().ToString("N"));
        AppPaths paths = AppPaths.Resolve(dir, _ => null, _ => dir);
        Directory.CreateDirectory(Path.GetDirectoryName(paths.SettingsFile)!);
        File.WriteAllText(paths.SettingsFile, """{ "fileAssociations": { "markdown": true } }""");
        try
        {
            Sta.Run(() =>
            {
                using var store = new SettingsStore(paths);
                using var model = new DefaultAppViewModel(store, new OtherApp(), exePath: null, new NoLauncher(), new InlineDispatcher());
                var banner = new DefaultAppBanner();
                Assert.Equal(Visibility.Collapsed, banner.Visibility); // no model (dev and test builds)

                banner.DataContext = model;
                Assert.Equal(Visibility.Collapsed, banner.Visibility); // no notice yet

                Assert.True(model.OfferAtStart());
                Pump();
                Assert.Equal(Visibility.Visible, banner.Visibility);
                Dictionary<string, FrameworkElement> ids = Index(banner);
                Assert.All(OfferButtons, id => Assert.Equal(Visibility.Visible, ids[id].Visibility));
                Assert.Equal(Visibility.Collapsed, ids["DefaultApp_CheckAgain"].Visibility);
                Assert.Equal("Make Folio the default for Markdown files?", ((TextBlock)ids["DefaultApp_Message"]).Text);
                Assert.Equal("Open Default apps", AutomationProperties.GetName(ids["DefaultApp_MakeDefault"]));

                model.MakeDefaultCommand.Execute(null);
                Pump();
                Assert.All(OfferButtons, id => Assert.Equal(Visibility.Collapsed, ids[id].Visibility));
                Assert.Equal(Visibility.Visible, ids["DefaultApp_CheckAgain"].Visibility);

                model.DismissCommand.Execute(null);
                Pump();
                Assert.Equal(Visibility.Collapsed, banner.Visibility);

                AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(banner);
                Assert.Equal(AutomationControlType.Pane, peer.GetAutomationControlType());
                Assert.Equal("DefaultAppBanner", peer.GetAutomationId());
            });
        }
        finally
        {
            if (Directory.Exists(dir)) { Directory.Delete(dir, recursive: true); }
        }
    }

    private sealed class OtherApp : IAssociationQuery
    {
        public string? DefaultProgId(string extension) => "Other.App";

        public string? DefaultExecutable(string extension) => null;
    }

    private sealed class NoLauncher : IDefaultAppsLauncher
    {
        public string? Open(Uri settingsPage) => null;
    }
}
