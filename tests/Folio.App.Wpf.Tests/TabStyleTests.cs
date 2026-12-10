using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.ViewModels;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The selected document tab is visibly different from the others (folio-72m.21, ADR 0183). Colours come from Fluent
/// theme brushes that need a running theme, so the structural signal is checked here (the accent bar belongs to the
/// selected tab only) and the colours were looked at with Folio.Snap in light and dark.
/// </summary>
public sealed class TabStyleTests
{
    /// <summary>The shell's real resource dictionary, read from the source file (there is no Application in tests to resolve a pack URI).</summary>
    private static ResourceDictionary LoadShellResources()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "Folio.App.Wpf", "Themes", "Shell.xaml")))
        {
            dir = dir.Parent;
        }

        string xaml = File.ReadAllText(Path.Combine(dir!.FullName, "src", "Folio.App.Wpf", "Themes", "Shell.xaml"))
            .Replace("clr-namespace:Folio.App.Wpf\"", "clr-namespace:Folio.App.Wpf;assembly=Folio\"", StringComparison.Ordinal);
        return (ResourceDictionary)XamlReader.Parse(xaml);
    }

    [Fact]
    public void Only_the_selected_tab_shows_the_accent_bar()
    {
        Sta.Run(() =>
        {
            using var t = new TestAppViewModel();
            WindowViewModel window = t.App.NewWindow();
            DocumentTabViewModel first = window.NewDocument();
            DocumentTabViewModel second = window.NewDocument();
            ResourceDictionary shell = LoadShellResources();
            var control = new DocumentTabControl
            {
                ItemsSource = window.Tabs,
                ItemContainerStyle = (Style)shell["DocumentTabItemStyle"],
                SelectedItem = first,
            };
            var host = TestWindows.MakeNonActivating(new Window { Content = control, Width = 400, Height = 200 });
            host.Show();
            try
            {
                control.UpdateLayout();
                var firstItem = (TabItem)control.ItemContainerGenerator.ContainerFromItem(first);
                var secondItem = (TabItem)control.ItemContainerGenerator.ContainerFromItem(second);
                FrameworkElement Bar(TabItem item) => (FrameworkElement)item.Template.FindName("SelectedBar", item);

                Assert.Equal(Visibility.Visible, Bar(firstItem).Visibility);
                Assert.Equal(Visibility.Collapsed, Bar(secondItem).Visibility);

                control.SelectedItem = second;
                control.UpdateLayout();

                Assert.Equal(Visibility.Collapsed, Bar(firstItem).Visibility);
                Assert.Equal(Visibility.Visible, Bar(secondItem).Visibility);
            }
            finally
            {
                host.Close();
            }
        });
    }
}
