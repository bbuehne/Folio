using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Folio.ViewModels.Search;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// The find bar of the isolated HTML view (folio-6ov, ADR 0824). The user's page gets no bridge and no script of Folio's
/// (ADR 0407, 0820), so the bar is WPF, above the page, and the finding is WebView2's own Find API (stable since SDK 1.0.3405.78,
/// Runtime 139) with its built-in find dialog suppressed. A Runtime without the API makes the bar say so (Raw and Split can still
/// search the source).
/// </summary>
public sealed partial class HtmlPreviewView
{
    private TextBox? _findInput;          // UI thread
    private CoreWebView2Find? _find;      // WebView2 thread: the page's find object once its events are hooked

    /// <summary>The bar's text box (UI thread): for tests and automation.</summary>
    internal TextBox? FindInput => _findInput;

    private UIElement BuildFindBar()
    {
        var input = new TextBox { Width = 240, Margin = new Thickness(8, 4, 6, 4), VerticalContentAlignment = VerticalAlignment.Center };
        input.SetBinding(TextBox.TextProperty, new Binding("Find.Query") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        AutomationProperties.SetAutomationId(input, "HtmlFindInput");
        AutomationProperties.SetName(input, "Find");
        AutomationProperties.SetHelpText(input, "Text to find in the rendered HTML. Enter: next match, Shift+Enter: previous, Escape: close.");
        _findInput = input;

        var count = new TextBlock { MinWidth = 72, Margin = new Thickness(2, 4, 8, 4), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        count.SetBinding(TextBlock.TextProperty, new Binding("Find.StatusText") { NotifyOnTargetUpdated = true });
        count.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        AutomationProperties.SetAutomationId(count, "HtmlFindCount");
        AutomationProperties.SetName(count, "Matches");
        // A screen reader hears the count change without leaving the text box.
        AutomationProperties.SetLiveSetting(count, AutomationLiveSetting.Polite);
        count.TargetUpdated += (_, _) => AutomationPeerFor(count)?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);

        ToggleButton matchCase = Toggle("Aa", "Find.MatchCase", "HtmlFindMatchCase", "Match case");
        var wholeWordText = new TextBlock { Text = "ab", TextDecorations = TextDecorations.Underline };
        ToggleButton wholeWord = Toggle(wholeWordText, "Find.WholeWord", "HtmlFindWholeWord", "Whole word");
        Button previous = IconButton("", "Find.PreviousCommand", "HtmlFindPrevious", "Previous match", "Previous match (Shift+Enter, Shift+F3)");
        Button next = IconButton("", "Find.NextCommand", "HtmlFindNext", "Next match", "Next match (Enter, F3)");
        Button close = IconButton("", "Find.CloseCommand", "HtmlFindClose", "Close find", "Close (Escape)");

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(input);
        row.Children.Add(count);
        row.Children.Add(matchCase);
        row.Children.Add(wholeWord);
        row.Children.Add(previous);
        row.Children.Add(next);
        row.Children.Add(close);

        var bar = new Border { Child = row, BorderThickness = new Thickness(0, 0, 0, 1) };
        bar.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        bar.SetBinding(VisibilityProperty, new Binding("Find.IsOpen") { Converter = new BooleanToVisibilityConverter() });
        AutomationProperties.SetAutomationId(bar, "HtmlFindBar");
        AutomationProperties.SetName(bar, "Find in rendered HTML");
        bar.PreviewKeyDown += OnFindBarKeyDown;
        return bar;
    }

    private static System.Windows.Automation.Peers.AutomationPeer? AutomationPeerFor(UIElement element) =>
        System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(element);

    private static ToggleButton Toggle(object content, string path, string automationId, string name)
    {
        var toggle = new ToggleButton { Content = content, MinWidth = 28, Height = 26, Padding = new Thickness(4, 0, 4, 0), Margin = new Thickness(2, 0, 0, 0), FontSize = 12, ToolTip = name };
        toggle.SetBinding(ToggleButton.IsCheckedProperty, new Binding(path) { Mode = BindingMode.TwoWay });
        AutomationProperties.SetAutomationId(toggle, automationId);
        AutomationProperties.SetName(toggle, name);
        return toggle;
    }

    private static Button IconButton(string glyph, string commandPath, string automationId, string name, string toolTip)
    {
        var button = new Button
        {
            Content = glyph,
            FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 12,
            Width = 28,
            Height = 26,
            Margin = new Thickness(2, 0, 0, 0),
            Padding = new Thickness(0),
            ToolTip = toolTip,
        };
        button.SetBinding(Button.CommandProperty, new Binding(commandPath));
        AutomationProperties.SetAutomationId(button, automationId);
        AutomationProperties.SetName(button, name);
        return button;
    }

    private void OnFindBarKeyDown(object sender, KeyEventArgs e)
    {
        HtmlFindViewModel find = _session.Find;
        switch (e.Key)
        {
            case Key.Enter when Keyboard.Modifiers == ModifierKeys.Shift:
                find.Previous();
                e.Handled = true;
                break;
            case Key.Enter when Keyboard.Modifiers == ModifierKeys.None:
                find.Next();
                e.Handled = true;
                break;
            case Key.Escape when Keyboard.Modifiers == ModifierKeys.None:
                find.Close();
                FocusPage();
                e.Handled = true;
                break;
        }
    }

    // ---- Find requests (UI thread to the WebView2 thread) -------------------------------------------------------------------

    private void OnFindCommand(object? sender, HtmlFindCommand command)
    {
        if (_disposed) return;
        if (command.Operation == HtmlFindOperation.FocusInput)
        {
            // After the bar is laid out (it may have just become visible).
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (_disposed || _findInput is not { } input) return;
                input.Focus();
                input.SelectAll();
            });
            return;
        }

        _webThread.Post(() => _ = RunFindAsync(command));
    }

    /// <summary>Carries out one find request on the page (WebView2 thread). Never throws.</summary>
    private async Task RunFindAsync(HtmlFindCommand command)
    {
        if (_core is not { } core || _coreEnvironment is not { } environment) return;
        try
        {
            CoreWebView2Find find = HookFind(core);
            switch (command.Operation)
            {
                case HtmlFindOperation.Start:
                    // Stop first: Start with the same options would continue the old session instead of beginning at the top.
                    find.Stop();
                    CoreWebView2FindOptions options = environment.CreateFindOptions();
                    options.FindTerm = command.Query;
                    options.IsCaseSensitive = command.MatchCase;
                    options.ShouldMatchWord = command.WholeWord;
                    options.ShouldHighlightAllMatches = true;
                    options.SuppressDefaultFindDialog = true; // the bar is Folio's (WPF), not the browser's
                    await find.StartAsync(options).ConfigureAwait(true);
                    break;
                case HtmlFindOperation.Next:
                    find.FindNext();
                    break;
                case HtmlFindOperation.Previous:
                    find.FindPrevious();
                    break;
                case HtmlFindOperation.Stop:
                    find.Stop();
                    break;
            }

            if (ReferenceEquals(_find, find)) ReportFind(find);
        }
        catch (Exception e) when (e is NotImplementedException or InvalidCastException or EntryPointNotFoundException)
        {
            // This WebView2 Runtime predates the Find API (Runtime 139).
            _ui.Post(() => _session.Find.ReportUnavailable());
        }
        catch (Exception e) when (e is InvalidOperationException or COMException or ArgumentException)
        {
            // The page is closing or the browser process is gone; the next load answers the next request.
        }
    }

    /// <summary>The page's find object with Folio's handlers on it (WebView2 thread).</summary>
    private CoreWebView2Find HookFind(CoreWebView2 core)
    {
        if (_find is { } hooked) return hooked;
        CoreWebView2Find find = core.Find;
        find.MatchCountChanged += OnFindCountChanged;
        find.ActiveMatchIndexChanged += OnFindCountChanged;
        _find = find;
        return find;
    }

    /// <summary>Takes Folio's handlers off the page's find object (WebView2 thread, at teardown).</summary>
    private void UnhookFind()
    {
        if (_find is not { } find) return;
        _find = null;
        Try(() =>
        {
            find.MatchCountChanged -= OnFindCountChanged;
            find.ActiveMatchIndexChanged -= OnFindCountChanged;
        });
    }

    private void OnFindCountChanged(object? sender, object e)
    {
        if (sender is CoreWebView2Find find) ReportFind(find);
    }

    private void ReportFind(CoreWebView2Find find)
    {
        int count = 0;
        int active = -1;
        Try(() =>
        {
            count = find.MatchCount;
            active = find.ActiveMatchIndex;
        });
        _ui.Post(() =>
        {
            if (!_disposed) _session.Find.ReportMatches(count, active);
        });
    }
}
