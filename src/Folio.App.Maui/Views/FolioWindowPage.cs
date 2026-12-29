using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Input;
using Folio.App.Maui.WebHost;
using Folio.Core.Changes;
using Folio.Core.Paths;
using Folio.Core.TabColors;
using Folio.ViewModels;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Documents;
using Folio.ViewModels.ExternalChanges;
using Folio.ViewModels.History;
using Folio.ViewModels.Workspace;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Shapes;

namespace Folio.App.Maui.Views;

/// <summary>
/// What a window shows: the tabs, the view buttons, the notice about the file on disk, the editors on top of each other (one visible)
/// and the status line. The view models hold every state; this only draws it and passes clicks on.
/// </summary>
internal sealed partial class FolioWindowPage : ContentPage
{
    private const double StripeHeight = 4;

    private static readonly IValueConverter Exists = new PresentConverter();

    private readonly HorizontalStackLayout _tabs = new() { Spacing = 4, Padding = new Thickness(8, 6, 8, 2) };
    private readonly ScrollView _tabRow;
    private readonly HorizontalStackLayout _modes = new() { Spacing = 4, Padding = new Thickness(8, 6), HorizontalOptions = LayoutOptions.End };
    private readonly Grid _bar = new() { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
    private readonly HorizontalStackLayout _notice = new() { Spacing = 8, Padding = new Thickness(12, 8), IsVisible = false };
    private readonly Grid _editors = new();
    private readonly VerticalStackLayout _failure = new() { Spacing = 12, Padding = 24, IsVisible = false };
    private readonly Label _empty = new() { Text = "No document is open. Press Command+N for a new one, or Command+O to open a file.", FontSize = 16, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
    private readonly Label _status = new() { Padding = new Thickness(12, 6), FontSize = 13, AutomationId = "Status" };
    private readonly Grid _folder = new() { RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star)], IsVisible = false };
    private readonly ColumnDefinition _folderColumn = new(0);
    private readonly ColumnDefinition _historyColumn = new(0);
    private readonly ColumnDefinition _commentsColumn = new(0);
    private readonly ColumnDefinition _activityColumn = new(0);
    private readonly ColumnDefinition _problemsColumn = new(0);
    private readonly ColumnDefinition _inboxColumn = new(0);
    private readonly Grid _root;
    private readonly TabMenu _tabMenu;
    private readonly Grid _frame; // the question of a session, and below it everything else
    private FolderTree? _tree;
    private SearchPanel? _search;
    private HistoryPanel? _history;
    private HistoryPanelViewModel? _historyModel;
    private WindowViewModel? _window;
    private EditorPages? _pages;
    private DocumentTabViewModel? _shown;
    private EarlyKeys? _between;
    private EarlyKeys? _held; // for the shown tab, while its earlier page is still closing
    private DocumentTabViewModel? _revealed; // the tab last brought into view in the row of tabs
    private bool _textTakesKeyboard; // the shown tab's, once it is there

    public FolioWindowPage()
    {
        _tabRow = new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = _tabs };
        _tabRow.SizeChanged += (_, _) => RevealActiveTab();
        _tabMenu = new TabMenu(TabAt, ShowTabColor);
        _tabs.HandlerChanged += (_, _) => (_tabs.Handler?.PlatformView as UIKit.UIView)?.AddInteraction(new UIKit.UIContextMenuInteraction(_tabMenu));
        _bar.Add(_tabRow, 0);
        _bar.Add(_modes, 1);
        _root = new Grid
        {
            RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)],
            ColumnDefinitions = [_folderColumn, new(GridLength.Star), _historyColumn, _commentsColumn, _activityColumn, _problemsColumn, _inboxColumn],
        };
        _root.Add(_folder, 0, 0);
        _root.SetRowSpan(_folder, 4);
        _root.Add(_bar, 1, 0);
        _root.Add(_notice, 1, 1);
        _root.Add(_editors, 1, 2);
        _root.Add(_empty, 1, 2);
        _root.Add(_failure, 1, 2);
        _root.Add(_status, 1, 3);
        foreach (View wide in new View[] { _bar, _notice, _status }) _root.SetColumnSpan(wide, 2);
        _frame = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)] };
        _frame.Add(_root, 0, 1);
        Content = _frame;
        this.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#f3f3f3"), Color.FromArgb("#202020"));
        _notice.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#fff4ce"), Color.FromArgb("#433519"));
        _folder.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#e9e9e9"), Color.FromArgb("#2a2a2a"));
        foreach (Label label in new[] { _empty, _status }) SetTextColor(label);
        _editors.HandlerChanged += (_, _) => WatchReader();
    }

    /// <summary>The user works in this window, though the Mac may not have said so yet.</summary>
    public event EventHandler? Used;

    /// <summary>Whether macOS gives this window the keyboard now. UIKit does not know: it has a key window in every scene.</summary>
    public Func<bool> HasMacKeyboard { get; set; } = () => true;

    public void Bind(WindowViewModel window, EditorPages pages)
    {
        _window = window;
        _pages = pages;
        window.PropertyChanged += OnWindowChanged;
        window.RegionFocusRequested += OnRegionFocusRequested;
        window.ProblemsPanelFocusRequested += OnProblemsFocusRequested;
        window.ActivityPanelFocusRequested += OnActivityFocusRequested;
        window.InboxPanelFocusRequested += OnInboxFocusRequested;
        window.InboxItemFocusRequested += OnInboxItemFocusRequested;
        window.ActivityFeed.Follow.Announced += OnFollowAnnounced;
        FollowApp(MacShell.Current?.App);
        ((INotifyCollectionChanged)window.Tabs).CollectionChanged += OnTabsChanged;
        foreach (DocumentTabViewModel tab in window.Tabs) tab.PropertyChanged += OnTabChanged;
        DrawTabs();
        DrawFolder();
        DrawActivity();
        DrawProblems();
        DrawInbox();
        ShowActive(); // also the comments, which are the tab's
    }

    public void Release()
    {
        if (_window is not { } window) return;
        window.PropertyChanged -= OnWindowChanged;
        window.RegionFocusRequested -= OnRegionFocusRequested;
        window.ProblemsPanelFocusRequested -= OnProblemsFocusRequested;
        window.ActivityPanelFocusRequested -= OnActivityFocusRequested;
        window.InboxPanelFocusRequested -= OnInboxFocusRequested;
        window.InboxItemFocusRequested -= OnInboxItemFocusRequested;
        window.ActivityFeed.Follow.Announced -= OnFollowAnnounced;
        FollowApp(null);
        ((INotifyCollectionChanged)window.Tabs).CollectionChanged -= OnTabsChanged;
        foreach (DocumentTabViewModel tab in window.Tabs)
        {
            tab.PropertyChanged -= OnTabChanged;
            _ = _pages!.ReleaseAsync(tab, drain: !window.IsClosed);
        }

        Follow(null);
        DrawHistory();
        EndTree();
        EndSearch();
        EndComments();
        EndActivity();
        EndProblems();
        EndInbox();
        _window = null;
    }

    private void OnWindowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or nameof(WindowViewModel.Workspace) or nameof(WindowViewModel.ShowsWorkspaceTree)) DrawFolder();
        if (e.PropertyName is null or nameof(WindowViewModel.IsActivityPanelOpen)) DrawActivity();
        if (e.PropertyName is null or nameof(WindowViewModel.IsProblemsPanelOpen)) DrawProblems();
        if (e.PropertyName is null or nameof(WindowViewModel.IsInboxPanelOpen)) DrawInbox();
        if (e.PropertyName is null or nameof(WindowViewModel.IsCommentsPanelOpen)) DrawComments();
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
        if (e.PropertyName is null or nameof(DocumentTabViewModel.Title) or nameof(DocumentTabViewModel.IsDirty) or nameof(DocumentTabViewModel.ColorResolution)) DrawTabs();
        if (!ReferenceEquals(sender, _shown)) return;
        if (e.PropertyName is nameof(DocumentTabViewModel.ViewState) or nameof(DocumentTabViewModel.LatexStatusDisplay)) DrawStatus(); // with every move of the caret
        else DrawDocumentState();
        if (e.PropertyName is null or nameof(DocumentTabViewModel.IsHistoryPanelOpen)) DrawHistory();
        if (e.PropertyName is nameof(DocumentTabViewModel.ViewMode)) FitPanes();
        if (e.PropertyName is nameof(DocumentTabViewModel.CommentNoticeText)) CommentsPanel.Announce(_shown!.CommentNoticeText);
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
            Button open = MakeButton(name, () => GoTo(tab), active);
            SemanticProperties.SetDescription(open, (active ? name + ", selected tab" : name + ", tab") + (tab.EffectiveColor is { } said ? ", color " + TabColorPalette.Get(said).Name : string.Empty));
            ToolTipProperties.SetText(open, tab.TabHoverText);
            Button close = MakeButton("✕", () => _ = window.CloseTabAsync(tab), active);
            SemanticProperties.SetDescription(close, "Close " + tab.Title);
            // The stripe is below the tab, on the window's own ground, where every color of the palette can be seen. Its place is kept free
            // on a tab without one: the text must not move when a tab gets a color.
            var shown = new Grid { RowDefinitions = [new(GridLength.Auto), new(StripeHeight)], RowSpacing = 2 };
            shown.Add(new HorizontalStackLayout { Children = { open, close } }, 0, 0);
            if (tab.EffectiveColor is { } color)
            {
                var stripe = new Border { StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = StripeHeight / 2 }, InputTransparent = true };
                TabColorPaint.Fill(stripe, color);
                shown.Add(stripe, 0, 1);
            }

            _tabs.Add(shown);
        }

        // Not with every "(edited)": the user may have scrolled the row to look for another tab.
        if (ReferenceEquals(_revealed, window.ActiveTab)) return;
        _revealed = window.ActiveTab;
        _pages?.Dispatcher.Post(RevealActiveTab);
    }

    /// <summary>With more tabs than fit, the row scrolls to the one in front: it may have come there by the keyboard or by Follow Changes.</summary>
    private void RevealActiveTab()
    {
        if (_window is not { ActiveTab: { } active } window) return;
        int index = window.Tabs.IndexOf(active);
        if (index < 0 || index >= _tabs.Count || _root.Handler?.PlatformView is not UIKit.UIView root) return;
        root.LayoutIfNeeded(); // the tabs were just drawn: without this they have no place yet
        _ = _tabRow.ScrollToAsync((Element)_tabs[index], ScrollToPosition.MakeVisible, animated: false);
    }

    /// <summary>The tab whose place in the row holds the point.</summary>
    private DocumentTabViewModel? TabAt(CoreGraphics.CGPoint point)
    {
        if (_window is not { } window) return null;
        int index = _tabs.ToList().FindIndex(t => (t.Handler?.PlatformView as UIKit.UIView)?.Frame.Contains(point) == true);
        return index >= 0 && index < window.Tabs.Count ? window.Tabs[index] : null;
    }

    /// <summary>A right click does not bring its window to the front, but the panel needs the keyboard.</summary>
    private void ShowTabColor(DocumentTabViewModel tab)
    {
        if (_window is { } window && !HasMacKeyboard()) MacShell.Current?.Windows.ActivateWindow(window);
        tab.ShowColorDialog();
    }

    /// <summary>A click on the tab that Follow Changes brought to the front selects nothing new, but the user wants to be in it.</summary>
    private void GoTo(DocumentTabViewModel tab)
    {
        if (ReferenceEquals(_window?.ActiveTab, tab)) TakeKeyboard();
        else if (_window is not null) _window.ActiveTab = tab;
    }

    private void DrawFolder()
    {
        _folder.IsVisible = _window is { ShowsWorkspaceTree: true };
        DrawSearch();
        FitPanes();
        if (ReferenceEquals(_tree?.Workspace, _window?.Workspace)) return;
        EndTree();
        if (_window?.Workspace is not { } workspace) return;

        var name = new Label { Text = workspace.Name, FontSize = 14, FontAttributes = FontAttributes.Bold, Padding = new Thickness(12, 12, 12, 8), LineBreakMode = LineBreakMode.MiddleTruncation, AutomationId = "FolderName" };
        ToolTipProperties.SetText(name, workspace.Root);
        SetTextColor(name);
        var problem = new Label { FontSize = 14, Padding = new Thickness(12, 0, 12, 8), AutomationId = "FolderProblem" };
        problem.SetBinding(Label.TextProperty, new Binding(nameof(WorkspaceViewModel.Error), source: workspace));
        problem.SetBinding(IsVisibleProperty, new Binding(nameof(WorkspaceViewModel.Error), source: workspace, converter: Exists));
        SetTextColor(problem);
        _tree = new FolderTree
        {
            Workspace = workspace,
            Rows = new WorkspaceTreeRows(workspace, _pages!.Dispatcher),
            Commands = _pages.Commands,
            Run = RunHere,
            Open = OpenFromFolder,
            TookKeyboard = TookKeyboard,
        };
        _folder.Add(name, 0, 0);
        _folder.Add(problem, 0, 1);
        _folder.Add(_tree, 0, 2);
    }

    /// <summary>
    /// Find in Files takes the place of the folder's files while it is open (ADR 0507). Closed, it stays: it has the results and the place in
    /// them for the next time.
    /// </summary>
    private void DrawSearch()
    {
        bool shown = _window is { FindInFiles.IsOpen: true };
        if (_search is null)
        {
            if (!shown) return;
            _search = new SearchPanel(_window!.FindInFiles, OpenKeepingKeysAsync, () => RunHere(CommandIds.WorkspaceOpenFolder), TookKeyboard, _pages!.Dispatcher, _pages.Log);
            _search.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#e9e9e9"), Color.FromArgb("#2a2a2a"));
            _root.Add(_search, 0, 0);
            _root.SetRowSpan(_search, 4);
        }

        bool hadKeyboard = !shown && _search.IsVisible && _search.HasKeyboard;
        _search.IsVisible = shown;
        if (!hadKeyboard) return;
        _search.GiveUpKeyboard();
        TakeKeyboard();
    }

    private void EndSearch()
    {
        if (_search is not { } search) return;
        _root.Remove(search);
        search.Dispose();
        _search = null;
    }

    /// <summary>
    /// The keyboard went from the document to a panel beside it. A panel also does this by itself, when the row that had the keyboard is
    /// gone. If the user is in another window then, in Settings for example, this one must not count as the window in use: Command+W would
    /// close a tab in it. After a click macOS says itself that the window has the keyboard.
    /// </summary>
    private void TookKeyboard()
    {
        if (HasMacKeyboard()) Used?.Invoke(this, EventArgs.Empty);
        LeaveKeyboard();
    }

    /// <summary>The user went on to a view of the Mac's own. A page that is not there yet will not take the keyboard from it.</summary>
    public void LeaveKeyboard()
    {
        if (_held is { } held)
        {
            _textTakesKeyboard = false;
            held.Release();
        }

        ActiveEditor?.LeaveKeyboard();
    }

    /// <summary>The versions of the shown tab's file, while the user has them open for that tab.</summary>
    private void DrawHistory()
    {
        HistoryPanelViewModel? model = _shown is { IsHistoryPanelOpen: true } tab ? tab.HistoryPanel : null;
        if (ReferenceEquals(model, _historyModel)) return;
        if (_history is { } old)
        {
            bool hadKeyboard = old.HasKeyboard;
            _historyModel!.FocusRequested -= OnHistoryFocusRequested;
            _root.Remove(old);
            old.Dispose();
            _history = null;
            if (hadKeyboard) TakeKeyboard();
        }

        _historyModel = model;
        if (model is not null)
        {
            _history = new HistoryPanel(model, TookKeyboard, TakeKeyboard);
            _root.Add(_history, 2, 2);
            model.FocusRequested += OnHistoryFocusRequested;
        }

        FitPanes();
    }

    /// <summary>The user opened the panel: the list gets the keyboard once it is laid out.</summary>
    private void OnHistoryFocusRequested(object? sender, EventArgs e) => _pages!.Dispatcher.Post(() => _history?.TakeKeyboard());

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        FitPanes();
    }

    private void EndTree()
    {
        _tree?.Rows.Dispose();
        _tree?.Handler?.DisconnectHandler();
        _tree = null;
        _folder.Clear();
    }

    public TabEditor? ActiveEditor => _shown is null ? null : _pages?.Find(_shown);

    /// <summary>The text gets the keyboard, unless a file is being opened: that one will have it.</summary>
    public void TakeKeyboard()
    {
        if (_between is not null) return;
        _textTakesKeyboard = true;
        _held?.Take();
        ActiveEditor?.TakeKeyboard();
    }

    /// <summary>
    /// Opens the file <paramref name="path"/>. The user may type on at once: what comes before the file is there goes to that file, and never
    /// to the document shown until then. When the file does not open, it is dropped.
    /// </summary>
    public async Task OpenKeepingKeysAsync(Func<Task> open, string path)
    {
        if (_between is not null || Handler?.PlatformView is not UIKit.UIView room)
        {
            await open().ConfigureAwait(true);
            return;
        }

        var keys = new EarlyKeys();
        _between = keys;
        keys.Begin(room);
        ActiveEditor?.LeaveKeyboard();
        keys.Take();
        try
        {
            await open().ConfigureAwait(true);
        }
        finally
        {
            string text = keys.TakeText();
            keys.End();
            _between = null;
            TakeKeyboard();
            if (text.Length > 0 && _shown?.FilePath is { } opened && PathIdentity.Equals(opened, path))
            {
                if (_held is { } held) held.Prepend(text);
                else ActiveEditor?.TypeFirst(text);
            }
        }
    }

    /// <summary>A command acts on the window used last: that is this one, also when the Mac has not said so yet.</summary>
    private void RunHere(string id)
    {
        Used?.Invoke(this, EventArgs.Empty);
        MacShell.Current?.RunCommand(id);
    }

    private async void OpenFromFolder(WorkspaceItemViewModel item)
    {
        if (_window?.Workspace is not { } workspace || _pages is not { } pages) return;
        try
        {
            if (item.IsFolder) await workspace.OpenAsync(item).ConfigureAwait(true);
            else await OpenKeepingKeysAsync(() => workspace.OpenAsync(item), item.FullPath).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            pages.Log.LogError(ex, "Opening a file from the folder failed");
            await pages.Dialogs.ShowErrorAsync($"Could not open {item.Name}", ex.Message).ConfigureAwait(true);
        }
    }

    private void Follow(DocumentTabViewModel? tab)
    {
        if (_shown is not null) _shown.ExternalChange.PropertyChanged -= OnNoticeChanged;
        if (!ReferenceEquals(tab, _shown)) DropHeldKeys(); // they were meant for the tab the user left
        _shown = tab;
        if (tab is not null) tab.ExternalChange.PropertyChanged += OnNoticeChanged;
    }

    private async void ShowActive()
    {
        DocumentTabViewModel? tab = _window?.ActiveTab;
        bool followed = _window is { IsFollowSelecting: true };
        _textTakesKeyboard = !followed || !IsKeyboardBesideText();
        if (!ReferenceEquals(tab, _shown))
        {
            if (_shown is not null) _pages!.Find(_shown)?.Hide();
            Follow(tab);
            _tabSwitched = true;
        }

        _empty.IsVisible = tab is null;
        DrawDocumentState();
        DrawNotice();
        DrawHistory();
        DrawComments(stay: followed);
        FitPanes(); // text and preview side by side need more room than one of them
        if (tab is null)
        {
            _failure.IsVisible = false;
            return;
        }

        Task<TabEditor?> showing = _pages!.ShowAsync(tab, _editors, OnFailureChanged, () => ReferenceEquals(_shown, tab), () => _textTakesKeyboard);
        if (!showing.IsCompleted) HoldKeys();
        TabEditor? editor = await showing.ConfigureAwait(true);
        if (editor is null || !ReferenceEquals(_shown, tab)) return;
        if (_held is { } held)
        {
            string text = held.TakeText();
            DropHeldKeys();
            if (text.Length > 0) editor.TypeFirst(text);
        }

        DrawFailure(editor);
    }

    /// <summary>
    /// The tab has no page until its earlier one, here or in another window, has handed over its last edits: without this, what the user
    /// types meanwhile would be lost (ADR 0905).
    /// </summary>
    private void HoldKeys()
    {
        if (_held is not null) return;
        _held = new EarlyKeys();
        PlaceHeldKeys();
        if (_textTakesKeyboard && _between is null) _held.Take();
    }

    /// <summary>A new window shows its first tab before it has a view of the Mac's own. That tab may have come from another window.</summary>
    private void PlaceHeldKeys()
    {
        if (Handler?.PlatformView is UIKit.UIView room) _held?.Begin(room);
    }

    protected override void OnHandlerChanged()
    {
        base.OnHandlerChanged();
        PlaceHeldKeys();
    }

    private void DropHeldKeys()
    {
        _held?.End();
        _held = null;
    }

    private void OnFailureChanged(TabEditor editor)
    {
        if (!ReferenceEquals(editor.Tab, _shown)) return;
        editor.Show(editor.WantsKeyboard);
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
            DrawStatus();
            return;
        }

        if (tab.AvailableViewModes.Count > 1)
        {
            foreach (ViewMode mode in new[] { ViewMode.Raw, ViewMode.Split, ViewMode.Rendered }.Where(tab.AvailableViewModes.Contains))
            {
                Button button = MakeButton(mode.ToString(), () => tab.ViewMode = mode, tab.ViewMode == mode);
                SemanticProperties.SetDescription(button, tab.ViewMode == mode ? $"{mode} view, selected" : $"{mode} view");
                _modes.Add(button);
            }
        }

        DrawStatus();
    }

    private void DrawStatus()
    {
        string?[] parts = _shown is not { } tab
            ? []
            :
            [
                tab.CommentNoticeText, tab.WhatChangedText, tab.ReadOnlyMessage, tab.ViewState is { CaretLine: { } line } at ? $"Ln {line}, Col {at.CaretColumn}" : null,
                tab.LatexStatusDisplay, tab.ChangeMarksDisplay, tab.WordCountDisplay, tab.EncodingDisplay, tab.LineEndingDisplay, tab.WatchModeLabel, tab.GitStatusText,
            ];
        string? waiting = _app?.InboxNotifications is { HasBadge: true } inbox ? inbox.AccessibleText : null;
        if (_shown?.GitStatusDescription is { Length: > 0 } git) ToolTipProperties.SetText(_status, git);
        else _status.ClearValue(ToolTipProperties.TextProperty);
        _status.Text = string.Join("     ", parts.Append(waiting).Where(p => !string.IsNullOrEmpty(p)));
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
        var button = new Button { Text = text, FontSize = 14, Padding = new Thickness(10, 5), CornerRadius = 5 };
        button.SetAppThemeColor(Button.TextColorProperty, Colors.Black, Colors.White);
        SetSelected(button, selected);
        // The Mac draws its own buttons, all alike; Folio's colours show which tab and view are selected.
        button.HandlerChanged += (_, _) =>
        {
            if (button.Handler?.PlatformView is UIKit.UIButton native) native.PreferredBehavioralStyle = UIKit.UIBehavioralStyle.Pad;
        };
        button.Clicked += (_, _) => clicked();
        return button;
    }

    internal static void SetSelected(Button button, bool selected)
    {
        button.FontAttributes = selected ? FontAttributes.Bold : FontAttributes.None;
        button.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb(selected ? "#c7dff5" : "#e4e4e4"), Color.FromArgb(selected ? "#1f4b73" : "#333333"));
    }

    internal static void SetTextColor(Label label) => label.SetAppThemeColor(Label.TextColorProperty, Colors.Black, Colors.White);

    private sealed class PresentConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => value is not null;

        public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
    }
}
