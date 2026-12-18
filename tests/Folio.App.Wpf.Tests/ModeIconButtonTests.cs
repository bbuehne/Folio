using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Xml.Linq;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.ViewModels;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Documents;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The view-mode switcher: three ghost icon buttons at the right end of the tab row (folio-fqz, ADR 0837, owner choice q46 option D).
/// The structure is read from MainWindow.xaml; the real XAML of the toolbar is then loaded with the shell's resources and the
/// Fluent theme, wired as the window wires it, and bound to a real window with real tabs (no WebView2, off-screen, never activated).
/// </summary>
public sealed class ModeIconButtonTests : IDisposable
{
    private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "folio-wpf-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
            // Best effort.
        }
    }

    private static string RepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Folio.slnx")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir ?? throw new InvalidOperationException("Folio.slnx not found above the test folder.");
    }

    private static XElement MainWindowXaml() => XDocument.Load(Path.Combine(RepoRoot(), "src", "Folio.App.Wpf", "MainWindow.xaml")).Root!;

    private static string? AutomationId(XElement e) =>
        e.Attributes().FirstOrDefault(a => a.Name.LocalName == "AutomationProperties.AutomationId")?.Value;

    private static XElement ToolbarElement(XElement? root = null) =>
        (root ?? MainWindowXaml()).Descendants().Single(e => AutomationId(e) == "ViewToolbar");

    [Fact]
    public void The_switcher_is_three_icon_buttons_in_the_tab_row_and_the_strip_above_the_document_is_gone()
    {
        XElement root = MainWindowXaml();
        XElement toolbar = ToolbarElement(root);

        // Not a docked strip any more: a Region held by the tab control as its HeaderEnd (the control puts it into its template's grid, after the
        // headers and before the document) and drawn over the tab row.
        Assert.Null(toolbar.Attribute(Wpf + "DockPanel.Dock") ?? toolbar.Attributes().FirstOrDefault(a => a.Name.LocalName == "DockPanel.Dock"));
        XElement tabHost = root.Descendants().Single(e => e.Attribute(Xaml + "Name")?.Value == "TabHost");
        Assert.Equal("DocumentTabControl.HeaderEnd", toolbar.Parent!.Name.LocalName);
        Assert.Same(tabHost, toolbar.Parent.Parent);
        // Folio-fnl: not a sibling of the tab control (that puts it before or after headers and document together), and no TabIndex hack.
        Assert.DoesNotContain(toolbar.Descendants(), e => e.Attributes().Any(a => a.Name.LocalName is "TabIndex" or "KeyboardNavigation.TabIndex"));
        Assert.Equal("1", toolbar.Attributes().Single(a => a.Name.LocalName == "Panel.ZIndex").Value);
        Assert.Equal("Right", (string?)toolbar.Attribute("HorizontalAlignment"));
        Assert.Equal("Top", (string?)toolbar.Attribute("VerticalAlignment"));

        // The tab row keeps clear of the buttons by their measured width, so a fourth button needs no other change.
        Assert.Equal("{Binding ActualWidth, ElementName=ViewToolbar}", (string?)tabHost.Attribute("HeaderEndInset"));

        XElement[] buttons = [.. toolbar.Descendants().Where(e => e.Name.LocalName == "ModeToggleButton")];
        Assert.Equal(["view.raw", "view.rendered", "view.split"], buttons.Select(b => (string?)b.Attribute("Tag")).ToArray());
        Assert.Equal(["", "", ""], buttons.Select(b => (string?)b.Attribute("Content")).ToArray());
        Assert.All(buttons, b => Assert.Equal("{StaticResource ModeIconButtonStyle}", (string?)b.Attribute("Style")));

        // Nothing else lived in the old strip and nothing of it is left above the document.
        Assert.DoesNotContain(root.Descendants(Wpf + "DockPanel").First().Elements(), e => AutomationId(e) == "ViewToolbar");
    }

    private sealed record Shell(WindowViewModel Window);

    /// <summary>The toolbar's real XAML, resolved against the shell's resources and the Fluent theme, bound to <paramref name="window"/> and wired like MainWindow wires it.</summary>
    private static (Region Toolbar, ModeToggleButton[] Buttons, Window Host) Build(AppViewModel app, WindowViewModel window, string theme = "Light")
    {
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack;

        // One document: the toolbar's XAML under a Grid that carries the shell's resources, so its static references (the converters,
        // the button style) resolve at parse time exactly as in the window. ToString() declares only the prefixes an element names
        // itself with, so the namespace declarations of both source files are carried over to the Grid.
        XElement shellRoot = XElement.Parse(File.ReadAllText(Path.Combine(RepoRoot(), "src", "Folio.App.Wpf", "Themes", "Shell.xaml")));
        var resources = new XElement(Wpf + "Grid.Resources", new XElement(Wpf + "ResourceDictionary", shellRoot.Elements()));
        XElement toolbarElement = ToolbarElement();
        var grid = new XElement(Wpf + "Grid", resources, toolbarElement);
        foreach (XAttribute declaration in shellRoot.Attributes().Concat(MainWindowXaml().Attributes()).Where(a => a.IsNamespaceDeclaration))
        {
            grid.SetAttributeValue(declaration.Name, declaration.Value);
        }
        grid.SetAttributeValue(XNamespace.Xmlns + "wpf", Wpf.NamespaceName);
        string xaml = grid.ToString();
        // The reader resolves an unprefixed attached property (Panel.ZIndex, AutomationProperties.Name) in the element's own namespace, which the
        // compiled XAML does not; name the owner's namespace explicitly.
        xaml = System.Text.RegularExpressions.Regex.Replace(xaml, @"(?<= )([A-Z]\w+\.[A-Z]\w+)=", "wpf:$1=");
        xaml = xaml
            .Replace("clr-namespace:Folio.App.Wpf\"", "clr-namespace:Folio.App.Wpf;assembly=Folio\"", StringComparison.Ordinal)
            .Replace("clr-namespace:Folio.App.Wpf.Controls\"", "clr-namespace:Folio.App.Wpf.Controls;assembly=Folio\"", StringComparison.Ordinal);
        var root = (Grid)XamlReader.Parse(xaml);
        var toolbar = root.Children.OfType<Region>().Single();

        var host = TestWindows.MakeNonActivating(new Window { Width = 400, Height = 120, Content = root, DataContext = new Shell(window) });
        host.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.{theme}.xaml", UriKind.Absolute),
        });

        ModeToggleButton[] buttons = [.. ((StackPanel)toolbar.Child).Children.OfType<ModeToggleButton>()];
        foreach (ModeToggleButton button in buttons)
        {
            Assert.True(app.Commands.TryGet((string)button.Tag, out FolioCommand? command));
            ToolbarButtonWiring.Apply(button, command!);
        }

        return (toolbar, buttons, host);
    }

    private static string ToggleState(ModeToggleButton button) =>
        ((IToggleProvider)new ToggleButtonAutomationPeer(button).GetPattern(PatternInterface.Toggle)!).ToggleState.ToString();

    [Fact]
    public void The_buttons_are_named_with_tooltips_that_show_the_shortcut_and_the_toggle_state_follows_the_view_mode()
    {
        Directory.CreateDirectory(_dir);
        string markdown = Path.Combine(_dir, "a.md");
        File.WriteAllText(markdown, "# a\n");
        Sta.Run(() =>
        {
            using var t = new TestAppViewModel();
            WindowViewModel window = t.App.NewWindow();
            DocumentTabViewModel tab = window.OpenDocumentAsync(markdown).GetAwaiter().GetResult().Tab!;
            (Region toolbar, ModeToggleButton[] buttons, Window host) = Build(t.App, window);
            host.Show();
            try
            {
                host.UpdateLayout();

                Assert.Equal(["Toolbar_view.raw", "Toolbar_view.rendered", "Toolbar_view.split"], buttons.Select(b => AutomationProperties.GetAutomationId(b)).ToArray());
                Assert.Equal(["Raw View", "Rendered View", "Split View"], buttons.Select(b => AutomationProperties.GetName(b)).ToArray());
                Assert.Equal(["Raw View (Ctrl+1)", "Rendered View (Ctrl+2)", "Split View (Ctrl+3)"], buttons.Select(b => (string)b.ToolTip).ToArray());
                Assert.Equal(["Ctrl+1", "Ctrl+2", "Ctrl+3"], buttons.Select(b => AutomationProperties.GetAcceleratorKey(b)).ToArray());
                Assert.Equal("ViewToolbar", AutomationProperties.GetAutomationId(toolbar));

                // Icon buttons: a square 28 px target each, the glyph drawn in the icon font at 16 px.
                Assert.All(buttons, b =>
                {
                    Assert.Equal(28, b.ActualWidth);
                    Assert.Equal(28, b.ActualHeight);
                    Assert.Equal(16, b.FontSize);
                    Assert.Contains("Segoe", b.FontFamily.Source, StringComparison.Ordinal);
                    Assert.IsType<ToggleButtonAutomationPeer>(UIElementAutomationPeer.CreatePeerForElement(b));
                });

                foreach (ViewMode mode in new[] { ViewMode.Raw, ViewMode.Rendered, ViewMode.Split, ViewMode.Raw })
                {
                    tab.ViewMode = mode;
                    host.UpdateLayout();
                    for (int i = 0; i < 3; i++)
                    {
                        Assert.Equal(i == (int)ModeIndex(mode) ? "On" : "Off", ToggleState(buttons[i]));
                    }
                }

                // The toggle pattern (screen readers, UI tests) and a click both select the mode; the state stays the binding's.
                ((IToggleProvider)new ToggleButtonAutomationPeer(buttons[2]).GetPattern(PatternInterface.Toggle)!).Toggle();
                Assert.Equal(ViewMode.Split, tab.ViewMode);
                Assert.Equal("On", ToggleState(buttons[2]));
                Assert.Equal("Off", ToggleState(buttons[0]));

                // Choosing the active mode again changes nothing.
                ((IToggleProvider)new ToggleButtonAutomationPeer(buttons[2]).GetPattern(PatternInterface.Toggle)!).Toggle();
                Assert.Equal(ViewMode.Split, tab.ViewMode);
                Assert.Equal("On", ToggleState(buttons[2]));
            }
            finally
            {
                host.Close();
            }
        });
    }

    private static int ModeIndex(ViewMode mode) => mode switch { ViewMode.Raw => 0, ViewMode.Rendered => 1, _ => 2 };

    [Fact]
    public void A_format_that_only_has_a_raw_view_leaves_the_other_buttons_disabled()
    {
        Directory.CreateDirectory(_dir);
        string text = Path.Combine(_dir, "notes.txt");
        File.WriteAllText(text, "plain\n");
        Sta.Run(() =>
        {
            using var t = new TestAppViewModel();
            WindowViewModel window = t.App.NewWindow();
            _ = window.OpenDocumentAsync(text).GetAwaiter().GetResult().Tab!;
            (_, ModeToggleButton[] buttons, Window host) = Build(t.App, window);
            host.Show();
            try
            {
                host.UpdateLayout();
                Assert.Equal([true, false, false], buttons.Select(b => b.IsEnabled).ToArray());
                Assert.Equal("On", ToggleState(buttons[0]));
            }
            finally
            {
                host.Close();
            }
        });
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    [InlineData("HC")]
    public void The_active_button_differs_from_the_others_and_every_brush_the_style_uses_exists_in_the_theme(string theme)
    {
        Sta.Run(() =>
        {
            using var t = new TestAppViewModel();
            WindowViewModel window = t.App.NewWindow();
            window.NewDocument();
            (_, ModeToggleButton[] buttons, Window host) = Build(t.App, window, theme);
            host.Show();
            try
            {
                host.UpdateLayout();
                var fluent = new ResourceDictionary
                {
                    Source = new Uri($"pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.{theme}.xaml", UriKind.Absolute),
                };
                string[] used = ["TextFillColorPrimaryBrush", "TextFillColorSecondaryBrush", "SubtleFillColorSecondaryBrush", "SubtleFillColorTertiaryBrush", "AccentFillColorDefaultBrush"];
                Assert.All(used, k => Assert.True(fluent.Contains(k), $"Fluent.{theme} lacks {k}"));

                ModeToggleButton active = buttons.Single(b => b.IsChecked == true);
                ModeToggleButton other = buttons.First(b => b.IsChecked != true);
                FrameworkElement Part(ModeToggleButton b, string name) => (FrameworkElement)b.Template.FindName(name, b);
                Assert.Equal(Visibility.Visible, Part(active, "ActiveBar").Visibility);
                Assert.Equal(Visibility.Collapsed, Part(other, "ActiveBar").Visibility);
                Assert.NotEqual(((Border)Part(active, "Chrome")).Background, ((Border)Part(other, "Chrome")).Background);
                Assert.Equal(Brushes.Transparent, ((Border)Part(other, "Chrome")).Background); // ghost: no fill until hovered or active
            }
            finally
            {
                host.Close();
            }
        });
    }

    [Fact]
    public void Tab_headers_come_first_then_the_buttons_then_the_document_in_the_tree()
    {
        // Tab and the UI Automation tree follow the element order of the control's template grid (folio-fnl, WCAG 2.4.3).
        // No window is shown: the template is applied only.
        Sta.Run(() =>
        {
            using var t = new TestAppViewModel();
            WindowViewModel window = t.App.NewWindow();
            DocumentTabViewModel first = window.NewDocument();
            var buttons = new Region { Child = new ModeToggleButton() };
            var control = new DocumentTabControl { ItemsSource = window.Tabs, SelectedItem = first, HeaderEnd = buttons };
            control.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.Light.xaml", UriKind.Absolute),
            });
            control.Style = (Style)control.FindResource(typeof(TabControl)); // as MainWindow.xaml does
            control.ApplyTemplate();

            TabPanel panel = FindPanel(control)!;
            var grid = Assert.IsType<Grid>(panel.Parent);
            Assert.Same(grid, System.Windows.Media.VisualTreeHelper.GetParent(buttons));

            DependencyObject contentHost = (DependencyObject)control.Template.FindName("PART_SelectedContentHost", control);
            DependencyObject document = contentHost;
            while (System.Windows.Media.VisualTreeHelper.GetParent(document) != grid)
            {
                document = System.Windows.Media.VisualTreeHelper.GetParent(document);
            }

            int headers = grid.Children.IndexOf(panel);
            int icons = grid.Children.IndexOf(buttons);
            int content = grid.Children.IndexOf((UIElement)document);
            Assert.True(headers >= 0 && headers < icons && icons < content, $"headers {headers}, buttons {icons}, document {content}");

            // Same row as the headers, and it follows a template change without leaving two copies behind.
            Assert.Equal(Grid.GetRow(panel), Grid.GetRow(buttons));
            control.Template = control.Template;
            control.ApplyTemplate();
            Assert.Single(((Grid)FindPanel(control)!.Parent).Children.OfType<Region>());
        });

        static TabPanel? FindPanel(DependencyObject node)
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(node); i++)
            {
                DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(node, i);
                if (child is TabPanel { IsItemsHost: true } panel)
                {
                    return panel;
                }

                if (FindPanel(child) is { } nested)
                {
                    return nested;
                }
            }

            return null;
        }
    }

    [Fact]
    public void The_automation_tree_lists_the_tab_items_then_the_toolbar_with_its_buttons()
    {
        // folio-fnl: the template-hosted toolbar must stay in the UI Automation tree (the default tab control peer lists only the items).
        Sta.Run(() =>
        {
            using var t = new TestAppViewModel();
            WindowViewModel window = t.App.NewWindow();
            DocumentTabViewModel first = window.NewDocument();
            window.NewDocument();
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < 3; i++)
            {
                buttons.Children.Add(new ModeToggleButton { Width = 28, Height = 28 });
            }

            var toolbar = new Region { Child = buttons };
            AutomationProperties.SetAutomationId(toolbar, "ViewToolbar");
            var control = new DocumentTabControl { ItemsSource = window.Tabs, SelectedItem = first, HeaderEnd = toolbar };
            control.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.Light.xaml", UriKind.Absolute),
            });
            control.Style = (Style)control.FindResource(typeof(TabControl));
            control.ApplyTemplate();
            control.Measure(new Size(400, 200));
            control.Arrange(new Rect(0, 0, 400, 200));
            control.UpdateLayout();
            toolbar.Visibility = Visibility.Visible;

            AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(control);
            List<AutomationPeer> children = peer.GetChildren();
            Assert.Equal(3, children.Count);
            Assert.All(children.Take(2), c => Assert.Equal(AutomationControlType.TabItem, c.GetAutomationControlType()));
            AutomationPeer toolbarPeer = children[2];
            Assert.Equal("ViewToolbar", toolbarPeer.GetAutomationId());
            Assert.Equal(AutomationControlType.Pane, toolbarPeer.GetAutomationControlType());
            Assert.Equal(3, toolbarPeer.GetChildren().Count);
            Assert.All(toolbarPeer.GetChildren(), b => Assert.Equal(AutomationControlType.Button, b.GetAutomationControlType()));
        });
    }

    [Fact]
    public void The_tab_row_keeps_clear_of_the_buttons_by_the_inset()
    {
        Sta.Run(() =>
        {
            using var t = new TestAppViewModel();
            WindowViewModel window = t.App.NewWindow();
            DocumentTabViewModel first = window.NewDocument();
            var control = new DocumentTabControl { ItemsSource = window.Tabs, SelectedItem = first, HeaderEndInset = 100 };
            var host = TestWindows.MakeNonActivating(new Window { Content = control, Width = 400, Height = 200 });
            host.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.Light.xaml", UriKind.Absolute),
            });
            host.Show();
            try
            {
                control.UpdateLayout();
                TabPanel panel = FindPanel(control)!;
                double before = panel.Margin.Right;
                Assert.True(before >= 100, "the inset is part of the header panel's right margin");
                control.HeaderEndInset = 130;
                control.UpdateLayout();
                Assert.Equal(before + 30, panel.Margin.Right);
                Assert.True(panel.ActualWidth <= control.ActualWidth - 130 + 0.5);
            }
            finally
            {
                host.Close();
            }
        });

        static TabPanel? FindPanel(DependencyObject node)
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(node); i++)
            {
                DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(node, i);
                if (child is TabPanel { IsItemsHost: true } panel)
                {
                    return panel;
                }

                if (FindPanel(child) is { } nested)
                {
                    return nested;
                }
            }

            return null;
        }
    }
}
