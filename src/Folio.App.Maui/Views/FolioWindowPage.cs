using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Input;
using Folio.App.Maui.WebHost;
using Folio.Core.Changes;
using Folio.ViewModels;
using Folio.ViewModels.Documents;
using Folio.ViewModels.ExternalChanges;

namespace Folio.App.Maui.Views;

/// <summary>
/// What a window shows: the tabs, the view buttons, the notice about the file on disk, the editors on top of each other (one visible)
/// and the status line. The view models hold every state; this only draws it and passes clicks on.
/// </summary>
internal sealed class FolioWindowPage : ContentPage
{
    private readonly HorizontalStackLayout _tabs = new() { Spacing = 4, Padding = new Thickness(8, 6) };
    private readonly HorizontalStackLayout _modes = new() { Spacing = 4, Padding = new Thickness(8, 6), HorizontalOptions = LayoutOptions.End };
    private readonly Grid _bar = new() { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
    private readonly HorizontalStackLayout _notice = new() { Spacing = 8, Padding = new Thickness(12, 8), IsVisible = false };
    private readonly Label _formatNote = new() { Padding = new Thickness(12, 8), FontSize = 14, IsVisible = false, AutomationId = "FormatNote" };
    private readonly Grid _editors = new();
    private readonly VerticalStackLayout _failure = new() { Spacing = 12, Padding = 24, IsVisible = false };
    private readonly Label _empty = new() { Text = "No document is open. Press Command+N for a new one, or Command+O to open a file.", FontSize = 16, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
    private readonly Label _status = new() { Padding = new Thickness(12, 6), FontSize = 13, AutomationId = "Status" };
    private WindowViewModel? _window;
    private EditorPages? _pages;
    private DocumentTabViewModel? _shown;

    public FolioWindowPage()
    {
        _bar.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = _tabs }, 0);
        _bar.Add(_modes, 1);
        var root = new Grid
        {
            RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)],
        };
        root.Add(_bar, 0, 0);
        root.Add(_notice, 0, 1);
        root.Add(_formatNote, 0, 2);
        root.Add(_editors, 0, 3);
        root.Add(_empty, 0, 3);
        root.Add(_failure, 0, 3);
        root.Add(_status, 0, 4);
        Content = root;
        this.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#f3f3f3"), Color.FromArgb("#202020"));
        _notice.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#fff4ce"), Color.FromArgb("#433519"));
        foreach (Label label in new[] { _formatNote, _empty, _status }) SetTextColor(label);
    }

    public void Bind(WindowViewModel window, EditorPages pages)
    {
        _window = window;
        _pages = pages;
        window.PropertyChanged += OnWindowChanged;
        ((INotifyCollectionChanged)window.Tabs).CollectionChanged += OnTabsChanged;
        foreach (DocumentTabViewModel tab in window.Tabs) tab.PropertyChanged += OnTabChanged;
        DrawTabs();
        ShowActive();
    }

    public void Release()
    {
        if (_window is not { } window) return;
        window.PropertyChanged -= OnWindowChanged;
        ((INotifyCollectionChanged)window.Tabs).CollectionChanged -= OnTabsChanged;
        foreach (DocumentTabViewModel tab in window.Tabs)
        {
            tab.PropertyChanged -= OnTabChanged;
            _ = _pages!.ReleaseAsync(tab, drain: !window.IsClosed);
        }

        Follow(null);
        _window = null;
    }

    private void OnWindowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (null or nameof(WindowViewModel.ActiveTab))) return;
        DrawTabs();
        ShowActive();
    }

    private void OnTabsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (DocumentTabViewModel tab in e.NewItems?.OfType<DocumentTabViewModel>() ?? [])
        {
            tab.PropertyChanged -= OnTabChanged;
            tab.PropertyChanged += OnTabChanged;
        }

        if (e.Action != NotifyCollectionChangedAction.Move)
        {
            foreach (DocumentTabViewModel tab in e.OldItems?.OfType<DocumentTabViewModel>() ?? [])
            {
                tab.PropertyChanged -= OnTabChanged;
                if (_pages!.Find(tab) is { } editor) EndRemoved(_pages, editor);
            }
        }

        DrawTabs();
    }

    /// <summary>
    /// Closed, or on its way to another window: the view models remove a tab before they add it there, so which one is known only on the
    /// next turn of the main queue. A moved tab's editor is by then handing over its last edits (<c>TabMoved</c>, or the other window's
    /// <see cref="EditorPages.ShowAsync"/>; ADR 0141). A closed tab's page was already asked for them (ADR 0854).
    /// </summary>
    private void EndRemoved(EditorPages pages, TabEditor editor)
    {
        editor.Hide();
        pages.Dispatcher.Post(() =>
        {
            if (ReferenceEquals(pages.Find(editor.Tab), editor) && _window?.Tabs.Contains(editor.Tab) != true)
            {
                _ = pages.ReleaseAsync(editor.Tab, drain: false);
            }
        });
    }

    private void OnTabChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or nameof(DocumentTabViewModel.Title) or nameof(DocumentTabViewModel.IsDirty)) DrawTabs();
        if (ReferenceEquals(sender, _shown)) DrawDocumentState();
    }

    private void OnNoticeChanged(object? sender, PropertyChangedEventArgs e) => DrawNotice();

    private void DrawTabs()
    {
        _tabs.Clear();
        if (_window is not { } window) return;
        foreach (DocumentTabViewModel tab in window.Tabs)
        {
            bool active = ReferenceEquals(tab, window.ActiveTab);
            string name = tab.IsDirty ? tab.Title + " (edited)" : tab.Title;
            Button open = MakeButton(name, () => window.ActiveTab = tab, active);
            SemanticProperties.SetDescription(open, active ? name + ", selected tab" : name + ", tab");
            ToolTipProperties.SetText(open, tab.TabToolTip);
            Button close = MakeButton("✕", () => _ = window.CloseTabAsync(tab), active);
            SemanticProperties.SetDescription(close, "Close " + tab.Title);
            _tabs.Add(new HorizontalStackLayout { Children = { open, close } });
        }
    }

    private void Follow(DocumentTabViewModel? tab)
    {
        if (_shown is not null) _shown.ExternalChange.PropertyChanged -= OnNoticeChanged;
        _shown = tab;
        if (tab is not null) tab.ExternalChange.PropertyChanged += OnNoticeChanged;
    }

    private async void ShowActive()
    {
        DocumentTabViewModel? tab = _window?.ActiveTab;
        if (!ReferenceEquals(tab, _shown))
        {
            if (_shown is not null) _pages!.Find(_shown)?.Hide();
            Follow(tab);
        }

        _empty.IsVisible = tab is null;
        DrawDocumentState();
        DrawNotice();
        if (tab is null)
        {
            _failure.IsVisible = false;
            return;
        }

        TabEditor? editor = await _pages!.ShowAsync(tab, _editors, OnFailureChanged, () => ReferenceEquals(_shown, tab)).ConfigureAwait(true);
        if (editor is not null) DrawFailure(editor);
    }

    private void OnFailureChanged(TabEditor editor)
    {
        if (!ReferenceEquals(editor.Tab, _shown)) return;
        editor.Show();
        DrawFailure(editor);
    }

    private void DrawFailure(TabEditor editor)
    {
        _failure.Clear();
        _failure.IsVisible = editor.Session.OpenFailure is not null;
        if (editor.Session.OpenFailure is not { } message) return;

        // Only a page that is gone can be loaded again safely (ADR 0865). One that refused the document may hold typing Folio does not have.
        bool stopped = editor.Session.IsPageStopped;
        string text = stopped
            ? $"The editor stopped showing this document. {message}\nFolio has your text, unsaved changes included; Save, Save As and Close work. Details are in the log."
            : $"The editor could not open this document: {message}\nFolio still has the document and anything you typed that it could read; Save, Save As and Close work. "
                + "To edit it again, close the tab and open the document again. Details are in the log.";
        var label = new Label { Text = text, FontSize = 16 };
        SetTextColor(label);
        _failure.Add(label);
        if (stopped) _failure.Add(MakeButton("Try Again", editor.TryAgain));
    }

    private void DrawDocumentState()
    {
        _modes.Clear();
        if (_shown is not { } tab)
        {
            _formatNote.IsVisible = false;
            _status.Text = string.Empty;
            return;
        }

        // The rendered view of LaTeX needs a LaTeX installation and a PDF view, which this version does not have.
        bool sourceOnly = tab.Format.Kind == FormatKind.LaTeX;
        if (sourceOnly && tab.ViewMode != ViewMode.Raw)
        {
            tab.ViewMode = ViewMode.Raw; // comes back here
            return;
        }

        _formatNote.IsVisible = sourceOnly;
        _formatNote.Text = "Folio for Mac shows the text of this file. Its rendered view is not in the Mac version yet.";
        if (!sourceOnly && tab.AvailableViewModes.Count > 1)
        {
            foreach (ViewMode mode in new[] { ViewMode.Raw, ViewMode.Split, ViewMode.Rendered }.Where(tab.AvailableViewModes.Contains))
            {
                Button button = MakeButton(mode.ToString(), () => tab.ViewMode = mode, tab.ViewMode == mode);
                SemanticProperties.SetDescription(button, tab.ViewMode == mode ? $"{mode} view, selected" : $"{mode} view");
                _modes.Add(button);
            }
        }

        string[] parts = [tab.ReadOnlyMessage ?? string.Empty, tab.WordCountDisplay ?? string.Empty, tab.EncodingDisplay, tab.LineEndingDisplay, tab.WatchModeLabel];
        _status.Text = string.Join("     ", parts.Where(p => p.Length > 0));
    }

    private void DrawNotice()
    {
        _notice.Clear();
        ExternalChangeViewModel? change = _shown?.ExternalChange;
        _notice.IsVisible = change?.ShowsBar == true;
        if (change is not { ShowsBar: true }) return;
        string text = change.Detail is { Length: > 0 } detail ? $"{change.Message} {detail}" : change.Message ?? string.Empty;
        var label = new Label { Text = text, FontSize = 14, VerticalOptions = LayoutOptions.Center, AutomationId = "FileNotice" };
        SetTextColor(label);
        _notice.Add(label);
        if (change.Notice is { } notice)
        {
            Offer(ExternalChangeActions.Reload, "Reload", change.ReloadCommand);
            Offer(ExternalChangeActions.ShowChanges, "Show Changes", change.ShowChangesCommand);
            Offer(ExternalChangeActions.KeepMine, "Keep Mine", change.KeepMineCommand);
            Offer(ExternalChangeActions.KeepOpenAsUnsaved, "Keep Open as Unsaved", change.KeepOpenAsUnsavedCommand);
            Offer(ExternalChangeActions.Close, "Close", change.CloseCommand);
            Offer(ExternalChangeActions.Dismiss, "Dismiss", change.DismissCommand);

            void Offer(ExternalChangeActions action, string title, ICommand command)
            {
                if (notice.Allows(action)) _notice.Add(MakeButton(title, () => Run(command)));
            }
        }
        else
        {
            _notice.Add(MakeButton("Resume", () => Run(change.ResumeCommand)));
        }

        static void Run(ICommand command)
        {
            if (command.CanExecute(null)) command.Execute(null);
        }
    }

    internal static Button MakeButton(string text, Action clicked, bool selected = false)
    {
        var button = new Button { Text = text, FontSize = 14, Padding = new Thickness(10, 5), CornerRadius = 5, FontAttributes = selected ? FontAttributes.Bold : FontAttributes.None };
        button.SetAppThemeColor(Button.TextColorProperty, Colors.Black, Colors.White);
        button.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb(selected ? "#c7dff5" : "#e4e4e4"), Color.FromArgb(selected ? "#1f4b73" : "#333333"));
        // The Mac draws its own buttons, all alike; Folio's colours show which tab and view are selected.
        button.HandlerChanged += (_, _) =>
        {
            if (button.Handler?.PlatformView is UIKit.UIButton native) native.PreferredBehavioralStyle = UIKit.UIBehavioralStyle.Pad;
        };
        button.Clicked += (_, _) => clicked();
        return button;
    }

    internal static void SetTextColor(Label label) => label.SetAppThemeColor(Label.TextColorProperty, Colors.Black, Colors.White);
}
