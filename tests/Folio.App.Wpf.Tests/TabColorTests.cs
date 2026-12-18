using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.Core.TabColors;
using Folio.ViewModels;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// Tab colors in the shell (folio-7s4, ADR 0823): the stripe's contrast against the real Fluent light and dark brushes, the brush
/// converter (light, dark, high contrast), the stripe and UI Automation text on a rendered tab strip, the Tab Color dialog and the tab's context menu item. Nothing
/// takes focus: windows are off-screen and non-activating, no menu is opened, no real input is sent. Set FOLIO_TABCOLOR_SHOTS to a
/// folder to save the rendered strips and the measured contrast ratios for a look.
/// </summary>
public sealed class TabColorTests
{
    private static readonly string[] Themes = ["Light", "Dark", "HC"];

    private static ResourceDictionary Fluent(string theme) =>
        new() { Source = new Uri($"pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.{theme}.xaml", UriKind.Absolute) };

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

    private static Color Solid(ResourceDictionary theme, string key) => ((SolidColorBrush)theme[key]).Color;

    private static Color Over(Color top, Color bottom)
    {
        double a = top.A / 255.0;
        return Color.FromRgb(
            (byte)Math.Round((top.R * a) + (bottom.R * (1 - a))),
            (byte)Math.Round((top.G * a) + (bottom.G * (1 - a))),
            (byte)Math.Round((top.B * a) + (bottom.B * (1 - a))));
    }

    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void Every_stripe_has_at_least_four_to_one_contrast_on_the_real_Fluent_tab_backgrounds(string theme)
    {
        Sta.Run(() =>
        {
            ResourceDictionary fluent = Fluent(theme);
            Color window = Solid(fluent, "ApplicationBackgroundBrush");
            var backgrounds = new Dictionary<string, Color>
            {
                ["window"] = window,
                ["selected tab"] = Solid(fluent, "SolidBackgroundFillColorBaseBrush"),
                ["hovered tab"] = Over(Solid(fluent, "SubtleFillColorSecondaryBrush"), window),
            };
            bool dark = theme == "Dark";
            Assert.Equal(dark, TabColorBrushes.IsDark(new SolidColorBrush(window)));

            var report = new StringBuilder();
            foreach (TabColorInfo info in TabColorPalette.All)
            {
                string stripe = dark ? info.DarkHex : info.LightHex;
                foreach ((string where, Color background) in backgrounds)
                {
                    double ratio = TabColorPalette.ContrastRatio(stripe, Hex(background));
                    report.AppendLine(CultureInfo.InvariantCulture, $"{theme}\t{info.Name}\t{stripe}\t{where}\t{Hex(background)}\t{ratio:0.00}");
                    Assert.True(ratio >= TabColorPalette.MinimumContrast, $"{info.Name} on the {where} ({Hex(background)}) in {theme}: {ratio:0.00}");
                }
            }

            if (Environment.GetEnvironmentVariable("FOLIO_TABCOLOR_SHOTS") is { } outDir)
            {
                Directory.CreateDirectory(outDir);
                File.WriteAllText(Path.Combine(outDir, $"contrast-{theme.ToLowerInvariant()}.tsv"), report.ToString());
            }
        });
    }

    [Fact]
    public void The_converter_picks_the_theme_variant_and_the_system_highlight_in_high_contrast()
    {
        Sta.Run(() =>
        {
            var converter = new TabColorBrushConverter();
            var light = new SolidColorBrush(Color.FromRgb(0xF3, 0xF3, 0xF3));
            var dark = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20));

            Assert.Null(converter.Convert([null!, light], typeof(Brush), null, CultureInfo.InvariantCulture));
            Assert.Null(converter.Convert([DependencyProperty.UnsetValue, light], typeof(Brush), null, CultureInfo.InvariantCulture));
            Assert.Equal("#0063B1", Hex(TabColorBrushes.For(TabColor.Blue, light, highContrast: false) is SolidColorBrush b1 ? b1.Color : default));
            Assert.Equal("#6CB8FF", Hex(TabColorBrushes.For(TabColor.Blue, dark, highContrast: false) is SolidColorBrush b2 ? b2.Color : default));
            Assert.Equal("#0063B1", Hex(TabColorBrushes.For(TabColor.Blue, null, highContrast: false) is SolidColorBrush b3 ? b3.Color : default));
            Assert.Same(SystemColors.HighlightBrush, TabColorBrushes.For(TabColor.Blue, dark, highContrast: true));
            Assert.True(TabColorBrushes.For(TabColor.Red, dark: true).IsFrozen);
            if (!SystemParameters.HighContrast)
            {
                var brush = (SolidColorBrush)converter.Convert([TabColor.Pink, dark], typeof(Brush), null, CultureInfo.InvariantCulture)!;
                Assert.Equal("#FF8AC4", Hex(brush.Color));
            }
        });
    }

    [Fact]
    public void A_colored_tab_shows_the_stripe_and_says_its_color_in_UI_Automation_in_every_theme()
    {
        Sta.Run(() =>
        {
            using var t = new TestAppViewModel();
            WindowViewModel window = t.App.NewWindow();
            DocumentTabViewModel blue = window.NewDocument();
            DocumentTabViewModel plain = window.NewDocument();
            DocumentTabViewModel yellow = window.NewDocument();
            DocumentTabViewModel teal = window.NewDocument();
            blue.OwnColor = TabColor.Blue;
            yellow.OwnColor = TabColor.Yellow;
            teal.OwnColor = TabColor.Teal;
            string? outDir = Environment.GetEnvironmentVariable("FOLIO_TABCOLOR_SHOTS");

            foreach (string theme in Themes)
            {
                ResourceDictionary shell = LoadShellResources();
                var control = new DocumentTabControl
                {
                    ItemsSource = window.Tabs,
                    ItemContainerStyle = (Style)shell["DocumentTabItemStyle"],
                    SelectedItem = blue,
                    ItemTemplate = (DataTemplate)XamlReader.Parse(
                        "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><TextBlock Text=\"{Binding Title}\" /></DataTemplate>"),
                };
                var host = new Window { Content = control, Width = 560, Height = 90 };
                host.Resources.MergedDictionaries.Add(Fluent(theme));
                host.Resources.MergedDictionaries.Add(shell);
                host.Background = (Brush)host.FindResource("ApplicationBackgroundBrush");
                host.Foreground = (Brush)host.FindResource("TextFillColorPrimaryBrush");
                TestWindows.MakeNonActivating(host).Show();
                try
                {
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    control.UpdateLayout();
                    TabItem Item(DocumentTabViewModel tab) => (TabItem)control.ItemContainerGenerator.ContainerFromItem(tab);
                    Border Stripe(DocumentTabViewModel tab) => (Border)Item(tab).Template.FindName("ColorStripe", Item(tab));

                    bool darkTheme = TabColorBrushes.IsDark(host.Background);
                    if (theme != "HC")
                    {
                        Assert.Equal(theme == "Dark", darkTheme);
                    }

                    Brush expected = SystemParameters.HighContrast ? SystemColors.HighlightBrush : TabColorBrushes.For(TabColor.Blue, darkTheme);
                    Assert.Same(expected, Stripe(blue).Background);
                    Assert.Null(Stripe(plain).Background);
                    Assert.True(Stripe(blue).ActualHeight > 0);

                    // At 100 % scaling the stripe of an unselected tab is 3 solid pixels, as thick as the selected tab's accent bar
                    // and no thicker (orchestrator review: it must read clearly without outranking the accent).
                    var accent = (Border)Item(blue).Template.FindName("SelectedBar", Item(blue));
                    Assert.Equal(accent.ActualHeight, Stripe(yellow).ActualHeight);
                    if (!SystemParameters.HighContrast)
                    {
                        Color stripeColor = ((SolidColorBrush)TabColorBrushes.For(TabColor.Yellow, darkTheme)).Color;
                        Assert.Equal(3, SolidRowsAt96Dpi(control, Stripe(yellow), stripeColor));
                    }

                    Assert.Equal("Color: Blue", AutomationProperties.GetItemStatus(Item(blue)));
                    Assert.Equal(string.Empty, AutomationProperties.GetItemStatus(Item(plain)) ?? string.Empty);
                    var peer = UIElementAutomationPeer.CreatePeerForElement(Item(blue));
                    Assert.Equal("Color: Blue", peer.GetItemStatus());
                    Assert.Equal($"Unsaved document{Environment.NewLine}Color: Blue", Item(blue).ToolTip);

                    // Live: a change on the view model redraws the stripe without rebuilding the tab.
                    plain.OwnColor = TabColor.Red;
                    control.UpdateLayout();
                    Assert.NotNull(Stripe(plain).Background);
                    Assert.Equal("Color: Red", AutomationProperties.GetItemStatus(Item(plain)));

                    if (outDir is not null)
                    {
                        Directory.CreateDirectory(outDir);
                        Save(host, Path.Combine(outDir, $"tab-colors-strip-{theme.ToLowerInvariant()}.png"));
                    }

                    plain.OwnColor = null;
                }
                finally
                {
                    host.Close();
                }
            }
        });
    }

    private sealed class CapturePresenter : Folio.ViewModels.Shell.ITabColorDialogPresenter
    {
        public Folio.ViewModels.TabColors.TabColorDialogViewModel? Last { get; private set; }

        public void Show(Folio.ViewModels.TabColors.TabColorDialogViewModel viewModel) => Last = viewModel;
    }

    [Fact]
    public void The_Tab_Color_dialog_shows_the_path_swatches_and_UI_Automation_names_collapsed_and_expanded_in_every_theme()
    {
        string root = Path.Combine(Path.GetTempPath(), "folio-wpf-tests", Guid.NewGuid().ToString("N"));
        string repo = Path.Combine(root, "work", "Folio");
        Directory.CreateDirectory(Path.Combine(repo, ".git")); // a real repository marker
        Directory.CreateDirectory(Path.Combine(repo, "docs"));
        string file = Path.Combine(repo, "docs", "guide.md");
        File.WriteAllText(file, "# Guide\n");
        string? outDir = Environment.GetEnvironmentVariable("FOLIO_TABCOLOR_SHOTS");
        try
        {
            Sta.Run(() =>
            {
                using var t = new TestAppViewModel();
                WindowViewModel window = t.App.NewWindow();
                DocumentTabViewModel tab = Task.Run(async () => (await window.OpenDocumentAsync(file, CancellationToken.None)).Tab!).GetAwaiter().GetResult();
                var presenter = new CapturePresenter();
                t.App.AttachTabColorDialog(presenter);
                t.App.TabColors.Store.SetRule(repo, TabColor.Teal);
                t.App.TabColors.Store.SetRule(file, TabColor.Pink);

                foreach (string theme in Themes)
                {
                    tab.ShowColorDialog();
                    var model = presenter.Last!;
                    var dialog = new Folio.App.Wpf.TabColors.TabColorDialog(model) { Left = -10000, Top = -10000 };
                    dialog.Resources.MergedDictionaries.Add(Fluent(theme));
                    dialog.Background = (Brush)dialog.FindResource("ApplicationBackgroundBrush");
                    TestWindows.MakeNonActivating(dialog).Show();
                    try
                    {
                        Idle();
                        RadioButton[] segments = [.. Descendants<RadioButton>(dialog).Where(r => r.GroupName == "TabColorSegments")];
                        RadioButton[] swatches = [.. Descendants<RadioButton>(dialog).Where(r => r.GroupName == "TabColorSwatches")];
                        Button expand = Descendants<Button>(dialog).Single(b => AutomationProperties.GetAutomationId(b) == "TabColorExpand");

                        // Collapsed: the repository root and below; the levels above behind "...".
                        Assert.Equal(Visibility.Visible, expand.Visibility);
                        Assert.Equal(3, segments.Count(s => s.IsVisible)); // Folio, docs, guide.md
                        RadioButton repoSegment = segments.Single(s => s.IsChecked == true);
                        Assert.Equal("Folio", repoSegment.Content);
                        Assert.StartsWith("Folder Folio, level ", AutomationProperties.GetName(repoSegment), StringComparison.Ordinal);
                        Assert.Contains("repository root, color Teal, selected, will be Teal", AutomationProperties.GetName(repoSegment), StringComparison.Ordinal);
                        Assert.Contains("File guide.md", AutomationProperties.GetName(segments[^1]), StringComparison.Ordinal);
                        Assert.Contains("color Pink", AutomationProperties.GetName(segments[^1]), StringComparison.Ordinal);
                        Assert.Equal(9, swatches.Length);
                        Assert.Equal("Teal, color set 1", AutomationProperties.GetName(swatches.Single(s => s.IsChecked == true)));
                        Assert.Equal("TabColorDialog", AutomationProperties.GetAutomationId(dialog));
                        if (outDir is not null)
                        {
                            Directory.CreateDirectory(outDir);
                            SaveWindow(dialog, Path.Combine(outDir, $"tab-color-dialog-collapsed-{theme.ToLowerInvariant()}.png"));
                        }

                        // Expanded, set 2, a pick previewed on the selected level.
                        Click(expand);
                        model.ToggleSet();
                        model.SelectSwatch(model.Swatches.Single(s => s.Name == "Indigo"));
                        Idle();
                        Assert.Equal(Visibility.Collapsed, expand.Visibility);
                        Assert.True(segments.All(s => s.IsVisible) || Descendants<RadioButton>(dialog).Count(r => r.GroupName == "TabColorSegments" && r.IsVisible) == model.Segments.Count);
                        swatches = [.. Descendants<RadioButton>(dialog).Where(r => r.GroupName == "TabColorSwatches")];
                        Assert.Equal("Indigo, color set 2", AutomationProperties.GetName(swatches.Single(s => s.IsChecked == true)));
                        Assert.Equal("Show color set 1", AutomationProperties.GetName(Descendants<Button>(dialog).Single(b => AutomationProperties.GetAutomationId(b) == "TabColorSetToggle")));
                        if (outDir is not null)
                        {
                            SaveWindow(dialog, Path.Combine(outDir, $"tab-color-dialog-expanded-{theme.ToLowerInvariant()}.png"));
                        }
                    }
                    finally
                    {
                        dialog.Close();
                    }
                }

                // Apply from the view: the rule at the selected level, then the dialog closes.
                tab.ShowColorDialog();
                var applied = new Folio.App.Wpf.TabColors.TabColorDialog(presenter.Last!) { Left = -10000, Top = -10000 };
                TestWindows.MakeNonActivating(applied).Show();
                Idle();
                // UI Automation picks a swatch the way Snap and screen readers do (SelectionItem.Select), then Apply.
                RadioButton green = Descendants<RadioButton>(applied).Single(r => AutomationProperties.GetAutomationId(r) == "TabColorSwatch_Green");
                var selection = (System.Windows.Automation.Provider.ISelectionItemProvider)UIElementAutomationPeer.CreatePeerForElement(green)
                    .GetPattern(PatternInterface.SelectionItem);
                selection.Select();
                Assert.Equal("Green", presenter.Last!.SelectedSwatch.Name);
                Assert.Equal(TabColor.Green, presenter.Last.SelectedSegment!.DisplayColor);
                Click(Descendants<Button>(applied).Single(b => AutomationProperties.GetAutomationId(b) == "TabColorApply"));
                Assert.False(applied.IsVisible);
                Assert.Equal(TabColor.Green, t.App.TabColors.Store.RuleAt(repo)!.Color);
                Assert.Equal(TabColor.Pink, tab.EffectiveColor); // the file's own rule still wins

                // Cancel closes the modeless dialog without applying (IsCancel alone closes only ShowDialog windows).
                tab.ShowColorDialog();
                var cancelled = new Folio.App.Wpf.TabColors.TabColorDialog(presenter.Last!) { Left = -10000, Top = -10000 };
                TestWindows.MakeNonActivating(cancelled).Show();
                Idle();
                RadioButton blue = Descendants<RadioButton>(cancelled).Single(r => AutomationProperties.GetAutomationId(r) == "TabColorSwatch_Blue");
                ((System.Windows.Automation.Provider.ISelectionItemProvider)UIElementAutomationPeer.CreatePeerForElement(blue)
                    .GetPattern(PatternInterface.SelectionItem)).Select();
                Click(Descendants<Button>(cancelled).Single(b => AutomationProperties.GetAutomationId(b) == "TabColorCancel"));
                Idle();
                Assert.False(cancelled.IsVisible);
                Assert.Equal(TabColor.Green, t.App.TabColors.Store.RuleAt(repo)!.Color); // nothing applied
            });
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
                // best effort
            }
        }
    }

    [Fact]
    public void The_tab_context_menu_opens_the_dialog_for_the_right_clicked_tab()
    {
        Sta.Run(() =>
        {
            using var t = new TestAppViewModel();
            WindowViewModel window = t.App.NewWindow();
            DocumentTabViewModel first = window.NewDocument();
            _ = window.NewDocument();
            var menu = new ContextMenu();
            TabContextMenu.Populate(menu, first);
            // Tab Color... first, then the Watch for changes submenu (folio-q81.2, ADR 0838).
            Assert.Equal(2, menu.Items.Count);
            MenuItem item = Assert.IsType<MenuItem>(menu.Items[0]);
            Assert.Equal("Tab _Color...", item.Header);
            Assert.Equal("TabColor", AutomationProperties.GetAutomationId(item));
            Assert.True(item.IsEnabled);

            var presenter = new CapturePresenter();
            t.App.AttachTabColorDialog(presenter);
            Click(item);
            Assert.Same(first, presenter.Last!.Tab);
            TabContextMenu.Populate(menu, first); // rebuilt on each open
            Assert.Equal(2, menu.Items.Count);
        });
    }

    // Renders the control at 96 DPI and counts the pixel rows that are exactly the stripe's color down the middle of the stripe.
    private static int SolidRowsAt96Dpi(FrameworkElement control, FrameworkElement stripe, Color color)
    {
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(control.ActualWidth), (int)Math.Ceiling(control.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(control);
        Point mid = stripe.TranslatePoint(new Point(stripe.ActualWidth / 2, 0), control);
        int x = (int)mid.X;
        int height = bitmap.PixelHeight;
        var pixels = new byte[4 * height];
        bitmap.CopyPixels(new Int32Rect(x, 0, 1, height), pixels, 4, 0);
        int rows = 0;
        for (int y = 0; y < height; y++)
        {
            if (pixels[4 * y] == color.B && pixels[(4 * y) + 1] == color.G && pixels[(4 * y) + 2] == color.R && pixels[(4 * y) + 3] == 255)
            {
                rows++;
            }
        }

        return rows;
    }

    private static void Idle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static IEnumerable<T> Descendants<T>(DependencyObject node)
        where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(node, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (T inner in Descendants<T>(child))
            {
                yield return inner;
            }
        }
    }

    private static void SaveWindow(Window window, string file)
    {
        // The whole window's visual tree (its client area): the content's own bounds miss its margin and the window template's offset.
        Visual element = window;
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        var backdrop = new DrawingVisual();
        using (DrawingContext context = backdrop.RenderOpen())
        {
            context.DrawRectangle(window.Background, null, new Rect(0, 0, bitmap.Width, bitmap.Height));
        }

        bitmap.Render(backdrop);
        bitmap.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using FileStream stream = File.Create(file);
        encoder.Save(stream);
    }

    private static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));

    private static void Click(MenuItem item) => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item));

    private static void Save(Window host, string file)
    {
        var element = (FrameworkElement)host.Content;
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth), (int)Math.Ceiling(element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        var backdrop = new DrawingVisual();
        using (DrawingContext context = backdrop.RenderOpen())
        {
            context.DrawRectangle(host.Background, null, new Rect(0, 0, bitmap.Width, bitmap.Height));
        }

        bitmap.Render(backdrop);
        bitmap.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using FileStream stream = File.Create(file);
        encoder.Save(stream);
    }
}
