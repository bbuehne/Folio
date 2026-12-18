using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Folio.App.Wpf.Welcome;
using Folio.Core.Integration;
using Folio.Core.Paths;
using Folio.Core.Settings;
using Folio.ViewModels.Welcome;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// Loads the first-run Welcome's XAML without showing it (no window, no focus; ADR 0731): resources resolve, every choice
/// has a named control bound to the model, and the boxes start unchecked on a fresh install.
/// </summary>
public sealed class WelcomeWindowLoadTests
{
    private static readonly WelcomeInstallInfo Install = new(
        @"C:\Users\Ada\AppData\Local\FolioApp",
        @"C:\Users\Ada\AppData\Local\FolioApp\current\bin",
        "Folio",
        new Uri("https://github.com/bbuehne/Folio/releases"),
        Simulated: true);

    private static Dictionary<string, DependencyObject> Index(DependencyObject root)
    {
        var found = new Dictionary<string, DependencyObject>();
        void Walk(DependencyObject node)
        {
            string id = AutomationProperties.GetAutomationId(node);
            if (id.Length > 0)
            {
                found.TryAdd(id, node);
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

    [Fact]
    public void The_window_loads_with_every_choice_unchecked_and_named()
    {
        string dir = Path.Combine(Path.GetTempPath(), "folio-wpf-tests", Guid.NewGuid().ToString("N"));
        AppPaths paths = AppPaths.Resolve(dir, _ => null, _ => dir);
        try
        {
            Sta.Run(() =>
            {
                using var store = new SettingsStore(paths);
                var model = new WelcomeViewModel(store, Install);
                var window = new WelcomeWindow(model);
                Dictionary<string, DependencyObject> ids = Index(window);

                Assert.Equal("WelcomeWindow", AutomationProperties.GetAutomationId(window));
                foreach (string id in new[] { "Welcome_AddToPath", "Welcome_AssociateMarkdown", "Welcome_AssociateHtml", "Welcome_AssociateLatex", "Welcome_AssociateText", "Welcome_AssociateFolders" })
                {
                    var box = Assert.IsType<CheckBox>(ids[id]);
                    Assert.False(box.IsChecked, $"{id} must start unchecked");
                    Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(box)), $"{id} has no accessible name");
                }

                Assert.True(Assert.IsType<CheckBox>(ids["Welcome_CheckForUpdates"]).IsChecked);
                Assert.Equal(Install.InstallRoot, Assert.IsType<TextBox>(ids["Welcome_InstallFolder"]).Text);
                Assert.Equal("_Done", Assert.IsType<Button>(ids["Welcome_Done"]).Content);
                Assert.True(Assert.IsType<Button>(ids["Welcome_Done"]).IsDefault);
                Assert.True(Assert.IsType<Button>(ids["Welcome_NotNow"]).IsCancel);
                Assert.Contains("Settings", Assert.IsType<TextBlock>(ids["Welcome_ChangeLater"]).Text, StringComparison.Ordinal);
                Assert.Equal(Visibility.Visible, ((UIElement)ids["Welcome_SimulatedNote"]).Visibility);

                // The boxes are bound to the model, and the model writes nothing until Done.
                Assert.IsType<CheckBox>(ids["Welcome_AddToPath"]).IsChecked = true;
                Assert.True(model.AddToPath);
                Assert.False(File.Exists(paths.SettingsFile));
            });
        }
        finally
        {
            if (Directory.Exists(dir)) { Directory.Delete(dir, recursive: true); }
        }
    }
}
