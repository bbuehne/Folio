using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Threading;
using Folio.App.Wpf.Controls;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The shared live-region mechanism (<see cref="LiveAnnounce"/>, folio-927.1, ADR 0860) and a few of the views that use it.
/// <c>AutomationPeer.ListenerExists</c> is false in a test process (no UI Automation client), so the mechanism's test seam
/// (<see cref="LiveAnnounce.TestObserver"/>) stands in for the event; it is null in the product. Elements are hosted in an
/// invisible <see cref="HwndSource"/>: visible to WPF, never shown, never activated. This has not been tried with Narrator or
/// NVDA (folio-t6l): what is shown here is that the event is requested at the right moments, not that a reader speaks.
/// </summary>
public sealed class LiveAnnounceTests
{
    private sealed class Observed : IDisposable
    {
        public readonly List<(TextBlock Block, string Text)> Raised = [];

        /// <param name="politeGap">The quiet time after a polite announcement; none unless the test is about it.</param>
        public Observed(TimeSpan politeGap = default)
        {
            LiveAnnounce.TestPoliteGap = politeGap;
            LiveAnnounce.TestObserver = (block, text) => Raised.Add((block, text));
        }

        public void Dispose()
        {
            LiveAnnounce.TestObserver = null;
            LiveAnnounce.TestPoliteGap = null;
        }

        public string[] TextsOf(TextBlock block) => [.. Raised.Where(r => ReferenceEquals(r.Block, block)).Select(r => r.Text)];
    }

    // Runs the queued Background work: what the mechanism waits for before it raises.
    private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static HwndSource Host(UIElement root)
    {
        var source = new HwndSource(new HwndSourceParameters("folio-live-test") { Width = 300, Height = 300, WindowStyle = 0 }) { RootVisual = root };
        root.Measure(new Size(300, 300));
        root.Arrange(new Rect(0, 0, 300, 300));
        root.UpdateLayout();
        return source;
    }

    private static TextBlock Live(string text = "", AutomationLiveSetting setting = AutomationLiveSetting.Polite)
    {
        var block = new TextBlock { Text = text };
        LiveAnnounce.SetSetting(block, setting);
        return block;
    }

    [Fact]
    public void A_text_that_changes_to_something_is_announced_after_layout_not_at_once() => Sta.Run(() =>
    {
        using var seen = new Observed();
        TextBlock block = Live();
        var panel = new StackPanel();
        panel.Children.Add(block);
        using HwndSource host = Host(panel);
        Pump();
        Assert.Empty(seen.Raised);

        block.Text = "3 of 12";
        Assert.Empty(seen.Raised); // queued behind layout and binding, not raised inside the change
        Pump();
        Assert.Equal(["3 of 12"], seen.TextsOf(block));
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(block));
    });

    [Fact]
    public void An_assertive_text_keeps_its_setting() => Sta.Run(() =>
    {
        TextBlock block = Live("x", AutomationLiveSetting.Assertive);
        Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(block));
    });

    [Fact]
    public void Empty_text_announces_nothing_whether_it_was_cleared_or_never_set() => Sta.Run(() =>
    {
        using var seen = new Observed();
        TextBlock block = Live("Saved");
        var panel = new StackPanel();
        panel.Children.Add(block);
        using HwndSource host = Host(panel);
        Pump();
        seen.Raised.Clear();

        block.Text = "";
        Pump();
        block.Text = null;
        Pump();
        Assert.Empty(seen.Raised);
    });

    [Fact]
    public void Hidden_text_announces_nothing_until_it_is_shown_with_content_and_then_once() => Sta.Run(() =>
    {
        using var seen = new Observed();
        TextBlock block = Live();
        block.Visibility = Visibility.Collapsed;
        var panel = new StackPanel();
        panel.Children.Add(block);
        using HwndSource host = Host(panel);
        Pump();

        block.Text = "Could not save";
        Pump();
        Assert.Empty(seen.Raised); // changed while hidden

        block.Visibility = Visibility.Visible;
        Pump();
        Assert.Equal(["Could not save"], seen.TextsOf(block)); // a text that already has content became visible

        block.Visibility = Visibility.Collapsed;
        block.Text = "";
        block.Visibility = Visibility.Visible;
        Pump();
        Assert.Single(seen.Raised); // visible but empty: nothing
    });

    [Fact]
    public void A_text_in_a_hidden_parent_is_not_announced() => Sta.Run(() =>
    {
        using var seen = new Observed();
        TextBlock block = Live();
        var parent = new Border { Child = block, Visibility = Visibility.Collapsed };
        var panel = new StackPanel();
        panel.Children.Add(parent);
        using HwndSource host = Host(panel);

        block.Text = "Hidden by its parent";
        Pump();
        Assert.Empty(seen.Raised);

        parent.Visibility = Visibility.Visible;
        Pump();
        Assert.Equal(["Hidden by its parent"], seen.TextsOf(block));
    });

    [Fact]
    public void Many_changes_before_the_queued_work_runs_are_one_announcement_of_the_last_text() => Sta.Run(() =>
    {
        using var seen = new Observed();
        TextBlock block = Live();
        var panel = new StackPanel();
        panel.Children.Add(block);
        using HwndSource host = Host(panel);
        Pump();

        for (int i = 1; i <= 200; i++)
        {
            block.Text = $"{i} matches";
        }

        Pump();
        Assert.Equal(["200 matches"], seen.TextsOf(block));

        block.Text = "201 matches";
        Pump();
        Assert.Equal(["200 matches", "201 matches"], seen.TextsOf(block)); // the next change is announced again
    });

    [Fact]
    public void Progress_that_keeps_changing_is_read_once_and_then_its_latest_value_after_the_gap() => Sta.Run(() =>
    {
        using var seen = new Observed(TimeSpan.FromMilliseconds(400));
        TextBlock block = Live();
        TextBlock error = Live(setting: AutomationLiveSetting.Assertive);
        var panel = new StackPanel();
        panel.Children.Add(block);
        panel.Children.Add(error);
        using HwndSource host = Host(panel);
        Pump();

        long start = Environment.TickCount64;
        for (int i = 1; i <= 20; i++)
        {
            block.Text = $"Searching... {i} files so far.";
            Pump(); // each change has its own turn of the dispatcher, as real progress does
        }

        error.Text = "First error";
        Pump();
        error.Text = "Second error";
        Pump();
        Assert.Equal(["First error", "Second error"], seen.TextsOf(error)); // an error does not wait
        if (Environment.TickCount64 - start < 400)
        {
            Assert.Equal(["Searching... 1 files so far."], seen.TextsOf(block));
        }

        block.Text = "12 matches";
        var frame = new DispatcherFrame();
        var end = new DispatcherTimer(TimeSpan.FromMilliseconds(900), DispatcherPriority.ApplicationIdle, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        end.Stop();
        Assert.Equal("12 matches", seen.TextsOf(block)[^1]); // the outcome is never lost
        Assert.InRange(seen.TextsOf(block).Length, 2, 3);
    });

    [Fact]
    public void Text_cleared_before_the_queued_work_runs_is_not_announced() => Sta.Run(() =>
    {
        using var seen = new Observed();
        TextBlock block = Live();
        var panel = new StackPanel();
        panel.Children.Add(block);
        using HwndSource host = Host(panel);

        block.Text = "Checking";
        block.Text = "";
        Pump();
        Assert.Empty(seen.Raised);
    });

    [Fact]
    public void Switching_it_off_stops_the_announcements_and_the_live_setting() => Sta.Run(() =>
    {
        using var seen = new Observed();
        TextBlock block = Live();
        var panel = new StackPanel();
        panel.Children.Add(block);
        using HwndSource host = Host(panel);

        LiveAnnounce.SetSetting(block, AutomationLiveSetting.Off);
        block.Text = "quiet";
        Pump();
        Assert.Empty(seen.Raised);
        Assert.Equal(AutomationLiveSetting.Off, AutomationProperties.GetLiveSetting(block));
    });

    [Fact]
    public void Setting_it_on_something_that_is_not_a_TextBlock_fails_loudly() => Sta.Run(() =>
    {
        Assert.Throws<InvalidOperationException>(() => LiveAnnounce.SetSetting(new Border(), AutomationLiveSetting.Polite));
    });

    [Fact]
    public void A_text_built_from_bound_runs_is_announced_when_a_run_changes() => Sta.Run(() =>
    {
        using var seen = new Observed();
        var model = new Model { Text = "" };
        var block = new TextBlock();
        block.Inlines.Add(new Run("Replaced "));
        var bound = new Run();
        bound.SetBinding(Run.TextProperty, new System.Windows.Data.Binding(nameof(Model.Text)) { Source = model });
        block.Inlines.Add(bound);
        block.Inlines.Add(new Span(new Run(" files")));
        LiveAnnounce.SetSetting(block, AutomationLiveSetting.Polite);
        var panel = new StackPanel();
        panel.Children.Add(block);
        using HwndSource host = Host(panel);
        Pump();
        Assert.Equal("", block.Text); // TextBlock.Text is not the runs: the reason runs are watched themselves
        seen.Raised.Clear();

        model.Text = "12";
        Pump();
        Assert.Equal(["Replaced 12 files"], seen.TextsOf(block));
        model.Text = "13";
        model.Text = "14";
        Pump();
        Assert.Equal(["Replaced 12 files", "Replaced 14 files"], seen.TextsOf(block));
    });

    [Fact]
    public void A_text_in_a_style_a_data_template_and_a_list_follows_its_item() => Sta.Run(() =>
    {
        using var seen = new Observed();
        var items = new ObservableCollection<Model> { new() { Text = "" }, new() { Text = "" } };
        var list = new ItemsControl
        {
            ItemsSource = items,
            ItemTemplate = (DataTemplate)XamlReader.Parse(
                "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
                "xmlns:c=\"clr-namespace:Folio.App.Wpf.Controls;assembly=Folio\">" +
                "<TextBlock Text=\"{Binding Text}\" c:LiveAnnounce.Setting=\"Polite\" /></DataTemplate>"),
        };
        using HwndSource host = Host(list);
        Pump();
        Assert.Empty(seen.Raised);

        items[1].Text = "second changed";
        Pump();
        Assert.Equal(["second changed"], [.. seen.Raised.Select(r => r.Text)]);
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(seen.Raised[0].Block));

        var styled = new TextBlock { Style = (Style)XamlReader.Parse(
            "<Style xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
            "xmlns:c=\"clr-namespace:Folio.App.Wpf.Controls;assembly=Folio\" TargetType=\"TextBlock\">" +
            "<Setter Property=\"c:LiveAnnounce.Setting\" Value=\"Assertive\" /></Style>") };
        var panel = new StackPanel();
        panel.Children.Add(styled);
        using HwndSource styledHost = Host(panel);
        styled.Text = "from a style";
        Pump();
        Assert.Equal(["from a style"], seen.TextsOf(styled));
        Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(styled));
    });

    [Fact]
    public void Nothing_keeps_a_removed_text_alive() => Sta.Run(() =>
    {
        // A DependencyPropertyDescriptor.AddValueChanged or a static event would keep every one of these in memory.
        var panel = new StackPanel();
        using HwndSource host = Host(panel);
        WeakReference[] weak = Create(panel, 50);
        Pump();
        panel.Children.Clear();
        Pump();
        for (int i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.Equal(0, weak.Count(w => w.IsAlive));
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] Create(StackPanel panel, int count)
    {
        var weak = new WeakReference[count];
        for (int i = 0; i < count; i++)
        {
            var model = new Model { Text = "a" };
            var block = new TextBlock();
            block.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(Model.Text)) { Source = model });
            LiveAnnounce.SetSetting(block, AutomationLiveSetting.Polite);
            panel.Children.Add(block);
            model.Text = "b"; // queues an announcement, which must not hold the block past its run
            weak[i] = new WeakReference(block);
        }

        return weak;
    }

    [Fact]
    public void The_status_line_of_the_history_panel_is_announced_when_it_gets_text() => Sta.Run(() =>
    {
        using var seen = new Observed();
        var model = new StatusModel();
        var panel = new HistoryPanel { DataContext = model };
        panel.Resources.MergedDictionaries.Add(Fluent());
        using HwndSource host = Host(panel);
        Pump();
        seen.Raised.Clear();

        model.StatusText = "Restored version 3";
        model.NoteText = "History is off for this folder";
        Pump();
        string[] texts = [.. seen.Raised.Select(r => r.Text)];
        Assert.Contains("Restored version 3", texts);
        Assert.Contains("History is off for this folder", texts);
        Assert.Equal(texts.Length, texts.Distinct().Count());
    });

    [Fact]
    public void The_status_line_of_the_activity_panel_is_announced_when_it_gets_text() => Sta.Run(() =>
    {
        using var seen = new Observed();
        var model = new StatusModel();
        var panel = new ActivityPanel { DataContext = model };
        panel.Resources.MergedDictionaries.Add(Fluent());
        using HwndSource host = Host(panel);
        Pump();
        seen.Raised.Clear();

        model.StatusText = "No outside write of a.md is in local history yet.";
        Pump();
        Assert.Equal(["No outside write of a.md is in local history yet."], [.. seen.Raised.Select(r => r.Text)]);
        TextBlock status = seen.Raised[0].Block;
        Assert.Equal("ActivityStatus", AutomationProperties.GetAutomationId(status));
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(status));
    });

    [Fact]
    public void The_error_text_of_the_settings_style_is_assertive_and_announced() => Sta.Run(() =>
    {
        using var seen = new Observed();
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack; // registers pack:// without an Application
        var resources = new ResourceDictionary { Source = new Uri("pack://application:,,,/Folio;component/Themes/SettingsControls.xaml", UriKind.Absolute) };
        var block = new TextBlock { Style = (Style)resources["SettingsErrorText"] };
        var panel = new StackPanel();
        panel.Children.Add(block);
        using HwndSource host = Host(panel);

        block.Text = "Enter a number from 10 to 400.";
        Pump();
        Assert.Equal(["Enter a number from 10 to 400."], seen.TextsOf(block));
        Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(block));
    });

    [Fact]
    public void The_count_of_the_isolated_find_bar_uses_the_mechanism() => Sta.Run(() =>
    {
        using var seen = new Observed();
        var model = new FindModel();
        Border bar = Folio.App.Wpf.WebHost.IsolatedFindBar.Build("Test", "Find in test", "help", out _);
        bar.DataContext = model;
        using HwndSource host = Host(bar);
        Pump();
        seen.Raised.Clear();

        model.Find.StatusText = "3 of 12";
        model.Find.StatusText = "4 of 12";
        Pump();
        Assert.Equal(["4 of 12"], [.. seen.Raised.Select(r => r.Text)]);
        Assert.Equal("TestFindCount", AutomationProperties.GetAutomationId(seen.Raised[0].Block));
    });

    private static ResourceDictionary Fluent()
    {
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
        return new ResourceDictionary { Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.Light.xaml", UriKind.Absolute) };
    }

    private class Notifying : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    private sealed class Model : Notifying
    {
        private string? _text;

        public string? Text
        {
            get => _text;
            set => Set(ref _text, value);
        }
    }

    /// <summary>Stands in for the view models of the panels: only the text properties the live texts bind.</summary>
    private sealed class StatusModel : Notifying
    {
        private string _statusText = "";
        private string _noteText = "";
        private string _viewStatusText = "";

        public string StatusText
        {
            get => _statusText;
            set => Set(ref _statusText, value);
        }

        public string NoteText
        {
            get => _noteText;
            set => Set(ref _noteText, value);
        }

        public string ViewStatusText
        {
            get => _viewStatusText;
            set => Set(ref _viewStatusText, value);
        }
    }

    private sealed class FindModel
    {
        public FindText Find { get; } = new();
    }

    private sealed class FindText : Notifying
    {
        private string _statusText = "";

        public string Query { get; set; } = "";

        public string StatusText
        {
            get => _statusText;
            set => Set(ref _statusText, value);
        }
    }
}
