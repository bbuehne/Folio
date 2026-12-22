using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Folio.App.Wpf.Settings;
using Folio.Core.Paths;
using Folio.Core.Settings;
using Folio.ViewModels.Settings;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The redesigned settings window's structure (folio-5l5, ADR 0808), checked without showing it: every catalogue row has
/// exactly one card, every binding resolves (including the <c>Rows[key]</c> lookups), only the current page is shown, a
/// search shows the matching pages, and the narrow layout swaps the page list for a picker.
/// </summary>
public sealed class SettingsWindowStructureTests
{
    private static void WithWindow(Action<SettingsViewModel, SettingsWindow> test)
    {
        string dir = Path.Combine(Path.GetTempPath(), "folio-wpf-tests", Guid.NewGuid().ToString("N"));
        AppPaths paths = AppPaths.Resolve(dir, _ => null, _ => dir);
        try
        {
            Sta.Run(() =>
            {
                using var store = new SettingsStore(paths);
                using var model = new SettingsViewModel(store, new InlineDispatcher(), new NoDialogs());
                var window = new SettingsWindow(model);
                Lay(window);
                test(model, window);
            });
        }
        finally
        {
            if (Directory.Exists(dir)) { Directory.Delete(dir, recursive: true); }
        }
    }

    /// <summary>Measures and arranges the content (templates apply, bindings run) without creating a window handle.</summary>
    private static void Lay(SettingsWindow window, double width = 900, double height = 640)
    {
        var root = (FrameworkElement)window.Content;
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, width, height));
        root.UpdateLayout();
    }

    private static IEnumerable<DependencyObject> Logical(DependencyObject root)
    {
        yield return root;
        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is DependencyObject d)
            {
                foreach (DependencyObject x in Logical(d))
                {
                    yield return x;
                }
            }
        }
    }

    private static T ById<T>(DependencyObject root, string id)
        where T : DependencyObject =>
        Logical(root).OfType<T>().First(e => AutomationProperties.GetAutomationId(e) == id);

    [Fact]
    public void Every_catalogue_row_has_exactly_one_card()
    {
        WithWindow((model, window) =>
        {
            var cards = Logical(window).OfType<SettingCard>().ToList();
            foreach (SettingRowViewModel row in model.AllRows)
            {
                Assert.True(cards.Count(c => ReferenceEquals(c.Row, row)) == 1, $"Row {row.Id} has {cards.Count(c => ReferenceEquals(c.Row, row))} cards");
            }

            Assert.All(cards, c => Assert.NotNull(c.Row));
            Assert.Equal(model.AllRows.Count, cards.Count);
        });
    }

    /// <summary>The Files page has the Search group with the skipped folders list (search.excludedFolders, folio-y2u.12) and its controls have ids.</summary>
    [Fact]
    public void The_skipped_folders_row_is_on_the_files_page_with_its_list_controls()
    {
        WithWindow((model, window) =>
        {
            model.SelectedPage = model.Pages.First(p => p.Id == "files");
            Lay(window);

            SettingRowViewModel row = model.Rows["search.excludedFolders"];
            Assert.Equal("files", row.Info.PageId);
            Assert.Equal(1, Logical(window).OfType<SettingCard>().Count(c => ReferenceEquals(c.Row, row)));
            Assert.Equal(Visibility.Visible, ById<StackPanel>(window, "SettingsContent_files").Visibility);
            Assert.Equal("Add folder to the skipped folders", AutomationProperties.GetName(ById<Button>(window, "Settings_SearchExcludedAdd")));
            ById<TextBox>(window, "Settings_SearchExcludedNew");
            ById<TextBlock>(window, "Settings_SearchExcludedSummary");
        });
    }

    /// <summary>The Privacy and security page lists the sites whose links open without asking (html.openLinksWithoutAsking, ADR 0857).</summary>
    [Fact]
    public void The_sites_opened_without_asking_are_on_the_privacy_page_with_their_list_controls()
    {
        WithWindow((model, window) =>
        {
            model.SelectedPage = model.Pages.First(p => p.Id == "privacy");
            Lay(window);

            SettingRowViewModel row = model.Rows["html.openLinksWithoutAsking"];
            Assert.Equal("privacy", row.Info.PageId);
            Assert.Equal(1, Logical(window).OfType<SettingCard>().Count(c => ReferenceEquals(c.Row, row)));
            Assert.Equal("Add site to the sites opened without asking", AutomationProperties.GetName(ById<Button>(window, "Settings_LinkSitesAdd")));
            ById<TextBox>(window, "Settings_LinkSitesNew");
            ById<TextBlock>(window, "Settings_LinkSitesSummary");
        });
    }

    [Fact]
    public void Every_page_has_a_content_section()
    {
        WithWindow((model, window) =>
        {
            foreach (SettingsPageViewModel page in model.Pages)
            {
                ById<StackPanel>(window, "SettingsContent_" + page.Id);
            }
        });
    }

    [Fact]
    public void Bindings_resolve_with_no_errors()
    {
        var errors = new List<string>();
        var listener = new CollectingListener(errors);
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Listeners.Add(listener);
        SourceLevels before = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        try
        {
            WithWindow((model, window) =>
            {
                // Visit every page so each section's templates apply, then a search and the Changed filter.
                foreach (SettingsPageViewModel page in model.Pages)
                {
                    model.SelectedPage = page;
                    Lay(window);
                }

                model.SearchText = "a";
                Lay(window);
                model.SearchText = string.Empty;
                model.ChangedOnly = true;
                Lay(window);
                window.ApplyLayoutMode(500);
                Lay(window, 500, 640);

                // The Rows[key] lookups resolve (keys contain dots): the switch is named by its row's label.
                Assert.Equal(model.Rows["editor.wordWrap"].Label, AutomationProperties.GetName(ById<CheckBox>(window, "Setting_WordWrap")));
                Assert.Equal(model.Rows["print.orientation"].Label, AutomationProperties.GetName(ById<ChoiceGroupPanel>(window, "Setting_PrintOrientation")));
            });
        }
        finally
        {
            PresentationTraceSources.DataBindingSource.Listeners.Remove(listener);
            PresentationTraceSources.DataBindingSource.Switch.Level = before;
        }

        Assert.Empty(errors);
    }

    /// <summary>
    /// Every number field has an AutomationId and its spin buttons get their own (<c>&lt;id&gt;_Increase</c>, <c>&lt;id&gt;_Decrease</c>),
    /// unique in the window: without one UI Automation falls back to the command name, and a page with several fields had duplicate
    /// ids (the CI accessibility audit, after the three Local history fields joined the Files page).
    /// </summary>
    [Fact]
    public void Every_number_fields_spin_buttons_have_ids_of_their_own()
    {
        WithWindow((model, window) =>
        {
            foreach (SettingsPageViewModel page in model.Pages)
            {
                model.SelectedPage = page;
                Lay(window);
            }

            model.Pages[1].IsAdvancedExpanded = true; // the Files page's Advanced section holds the large file limit
            model.SelectedPage = model.Pages[1];
            Lay(window);

            var fields = Logical(window).OfType<NumberField>().ToList();
            Assert.True(fields.Count >= 7, $"{fields.Count} number fields");
            var ids = new List<string>();
            foreach (NumberField field in fields)
            {
                string id = AutomationProperties.GetAutomationId(field);
                Assert.False(string.IsNullOrEmpty(id), "a number field without an AutomationId");
                field.ApplyTemplate();
                var buttons = Visual(field).OfType<System.Windows.Controls.Primitives.RepeatButton>().ToList();
                Assert.Equal(2, buttons.Count);
                Assert.Equal(["Increase", "Decrease"], buttons.Select(AutomationProperties.GetName));
                Assert.Equal([id + "_Increase", id + "_Decrease"], buttons.Select(AutomationProperties.GetAutomationId));
                ids.AddRange(buttons.Select(AutomationProperties.GetAutomationId));
            }

            Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
        });
    }

    private static IEnumerable<DependencyObject> Visual(DependencyObject root)
    {
        yield return root;
        int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            foreach (DependencyObject x in Visual(System.Windows.Media.VisualTreeHelper.GetChild(root, i)))
            {
                yield return x;
            }
        }
    }

    [Fact]
    public void Only_the_current_page_is_shown_and_a_search_shows_matching_pages()
    {
        WithWindow((model, window) =>
        {
            UIElement Section(string id) => ById<StackPanel>(window, "SettingsContent_" + id);

            Assert.Equal("appearance", model.CurrentPage.Id);
            Assert.Equal(Visibility.Visible, Section("appearance").Visibility);
            Assert.All(model.Pages.Skip(1), p => Assert.Equal(Visibility.Collapsed, Section(p.Id).Visibility));

            model.ShowPage("print");
            Assert.Equal(Visibility.Visible, Section("print").Visibility);
            Assert.Equal(Visibility.Collapsed, Section("appearance").Visibility);

            model.SearchText = "word wrap";
            Lay(window);
            Assert.Equal(Visibility.Visible, Section("editor").Visibility);
            Assert.Equal(Visibility.Collapsed, Section("print").Visibility);
            SettingCard wrap = Logical(window).OfType<SettingCard>().Single(c => c.Row!.Id == "editor.wordWrap");
            SettingCard minimap = Logical(window).OfType<SettingCard>().Single(c => c.Row!.Id == "editor.minimap");
            Assert.Equal(Visibility.Visible, wrap.Visibility);
            Assert.Equal(Visibility.Collapsed, minimap.Visibility);
        });
    }

    [Fact]
    public void The_narrow_layout_replaces_the_page_list_with_a_picker()
    {
        WithWindow((model, window) =>
        {
            window.ApplyLayoutMode(900);
            Assert.False(window.IsNarrowLayout);
            Assert.Equal(Visibility.Visible, window.NavPane.Visibility);
            Assert.Equal(Visibility.Collapsed, window.TopBar.Visibility);

            window.ApplyLayoutMode(SettingsLayout.NarrowWidth - 1);
            Assert.True(window.IsNarrowLayout);
            Assert.Equal(Visibility.Collapsed, window.NavPane.Visibility);
            Assert.Equal(Visibility.Visible, window.TopBar.Visibility);
            Assert.Same(window.NarrowSearchBox, window.ActiveSearchBox);
            Assert.True(SettingCard.GetIsNarrow(Logical(window).OfType<SettingCard>().First()));

            window.ApplyLayoutMode(SettingsLayout.NarrowWidth);
            Assert.False(window.IsNarrowLayout);
            Assert.False(SettingCard.GetIsNarrow(Logical(window).OfType<SettingCard>().First()));
        });
    }

    [Fact]
    public void At_175_percent_the_minimum_window_is_narrow_and_the_default_one_is_not()
    {
        // The width comes from the window (not its content, which can be wider than the window it is in).
        Assert.False(SettingsLayout.IsNarrow(SettingsLayout.EffectiveWidth(920 * 1.75, 1.75)));
        Assert.True(SettingsLayout.IsNarrow(SettingsLayout.EffectiveWidth(560 * 1.75, 1.75)));
        Assert.True(SettingsLayout.IsNarrow(SettingsLayout.EffectiveWidth(1100, 2.0)));
        Assert.Equal(900, SettingsLayout.EffectiveWidth(900, 0));
    }

    /// <summary>
    /// folio-npm: the rule at every monitor DPI and interface size. A window <c>dips</c> wide at interface scale
    /// <c>scale</c> (InterfaceScaling grows the window's DIP size by the scale) covers <c>dips * scale * dpi / 96</c>
    /// device pixels; WPF hands the window that width back as DIPs (<c>device * 96 / dpi</c>), which is what
    /// <see cref="SettingsLayout.EffectiveWidth"/> takes. So the minimum window (MinWidth 560 in SettingsWindow.xaml) is narrow
    /// and the default one (Width 920) is wide on any monitor, and the breakpoint sits at 720 effective pixels.
    /// </summary>
    [Theory]
    [InlineData(96u, 1.0)]
    [InlineData(144u, 1.0)]
    [InlineData(192u, 1.0)]
    [InlineData(96u, 1.75)]
    [InlineData(144u, 1.75)]
    [InlineData(192u, 1.75)]
    public void The_layout_depends_on_effective_width_at_every_monitor_dpi_and_interface_size(uint dpi, double scale)
    {
        double Effective(double designDips)
        {
            double device = designDips * scale * dpi / 96.0; // what the monitor shows
            double windowDips = device * 96.0 / dpi; // Window.ActualWidth
            return SettingsLayout.EffectiveWidth(windowDips, scale);
        }

        Assert.True(SettingsLayout.IsNarrow(Effective(560)), "the minimum window is narrow");
        Assert.True(SettingsLayout.IsNarrow(Effective(600)), "the UI test's 600 DIP window is narrow");
        Assert.True(SettingsLayout.IsNarrow(Effective(SettingsLayout.NarrowWidth - 1)));
        Assert.False(SettingsLayout.IsNarrow(Effective(SettingsLayout.NarrowWidth)));
        Assert.False(SettingsLayout.IsNarrow(Effective(920)), "the default window is wide");
        Assert.Equal(600, Effective(600), precision: 9);
    }

    /// <summary>
    /// folio-npm, the case seen on a 150% monitor: a DPI-unaware UI Automation Resize clamped the window to 1260 device
    /// pixels (840 DIPs, its 560 DIP minimum scaled twice). That window really is 840 effective pixels wide, so the wide layout
    /// was right; the fix is in the test's resize (Folio.UiTests WindowSizing), not in this rule.
    /// </summary>
    [Fact]
    public void A_window_1260_device_pixels_wide_at_150_percent_is_840_effective_pixels_and_wide()
    {
        double windowDips = 1260 * 96.0 / 144;
        Assert.Equal(840, windowDips, precision: 9);
        Assert.False(SettingsLayout.IsNarrow(SettingsLayout.EffectiveWidth(windowDips, 1.0)));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(500, true)]
    [InlineData(719.9, true)]
    [InlineData(720, false)]
    [InlineData(1200, false)]
    public void The_layout_is_narrow_below_720_effective_pixels(double width, bool narrow) =>
        Assert.Equal(narrow, SettingsLayout.IsNarrow(width));

    [Fact]
    public void A_number_field_steps_within_its_range_and_leaves_bad_text_alone()
    {
        Sta.Run(() =>
        {
            var field = new NumberField { Step = 1, Minimum = 6, Maximum = 72, Text = "71" };
            Assert.True(field.StepBy(+1));
            Assert.Equal("72", field.Text);
            Assert.True(field.StepBy(+1));
            Assert.Equal("72", field.Text);
            field.Text = "6.5";
            Assert.True(field.StepBy(-1));
            Assert.Equal("6", field.Text);
            field.Text = "abc";
            Assert.False(field.StepBy(+1));
            Assert.Equal("abc", field.Text);
        });
    }

    [Fact]
    public void A_number_field_with_a_commit_command_commits_on_a_step_and_when_left_but_not_while_typing()
    {
        Sta.Run(() =>
        {
            int commits = 0;
            var field = new NumberField
            {
                Step = 1,
                Minimum = 1,
                Maximum = 100,
                CommitCommand = new CommunityToolkit.Mvvm.Input.RelayCommand(() => commits++),
            };
            var other = new System.Windows.Controls.Button();
            var panel = new System.Windows.Controls.StackPanel();
            System.Windows.Input.FocusManager.SetIsFocusScope(panel, true);
            panel.Children.Add(field);
            panel.Children.Add(other);
            System.Windows.Input.FocusManager.SetFocusedElement(panel, field);
            Assert.True(field.IsFocused);

            field.Text = "1";
            field.Text = "15";
            field.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            Assert.Equal(0, commits);

            Assert.True(field.StepBy(+1));
            Assert.Equal(1, commits);

            System.Windows.Input.FocusManager.SetFocusedElement(panel, other);
            Assert.Equal(2, commits);

            field.Text = "20"; // set from outside (UI Automation) while the focus is elsewhere
            field.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            Assert.Equal(3, commits);
        });
    }

    [Fact]
    public void The_history_limits_are_not_written_while_they_are_typed()
    {
        WithWindow((model, window) =>
        {
            foreach (SettingsPageViewModel page in model.Pages)
            {
                model.SelectedPage = page;
                Lay(window);
            }

            var limits = Logical(window).OfType<NumberField>()
                .Where(f => AutomationProperties.GetAutomationId(f).StartsWith("Setting_HistoryMax", StringComparison.Ordinal)).ToList();
            Assert.Equal(3, limits.Count);
            Assert.All(limits, f => Assert.Same(model.CommitHistoryLimitsCommand, f.CommitCommand));
        });
    }

    private sealed class CollectingListener(List<string> errors) : TraceListener
    {
        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message)
        {
            if (message is not null)
            {
                lock (errors)
                {
                    errors.Add(message);
                }
            }
        }
    }
}
