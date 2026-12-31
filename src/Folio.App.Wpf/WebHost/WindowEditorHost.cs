using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Folio.App.Wpf.Controls;
using Folio.ViewModels;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Focus;
using Folio.ViewModels.Layout;
using Folio.ViewModels.Search;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// The editors of one window (ADR 0130). Every live editor of the window's tabs sits in the window's
/// <see cref="EditorHostPanel"/> (inside the tab content area); only the active tab's is visible, the others are
/// collapsed and suspended after a delay. The active tab's editor is created when the tab is first shown; editors of
/// tabs that leave the window (closed, moved) are released. UI thread only.
/// </summary>
internal sealed class WindowEditorHost : IDisposable
{
    private static readonly ConditionalWeakTable<Window, WindowEditorHost> Hosts = [];

    private readonly Window _window;
    private readonly WindowViewModel _model;
    private readonly EditorHostService _service;
    private readonly List<TabEditor> _editors = [];
    private readonly Dictionary<TabEditor, FrameworkElement> _failures = [];
    private EditorHostPanel? _panel;
    private EditorWebView? _spare;
    private DocumentTabViewModel? _shown;
    private TabEditor? _keyboardWhenOpen;
    private readonly HashSet<TabEditor> _handingOver = [];
    /// <summary>How long the page may take to get the keyboard from a box: normally a few milliseconds.</summary>
    private static readonly TimeSpan PageFocusLimit = TimeSpan.FromSeconds(1);

    private EarlyKeysBox? _waiting;
    private string? _waitingPath;
    private bool _disposed;

    public WindowEditorHost(Window window, WindowViewModel model, EditorHostService service)
    {
        _window = window;
        _model = model;
        _service = service;
        Keyboard = new EditorKeyboard(window, () => ActiveView);
        Keyboard.StandIn = () => _waiting ?? (_model.ActiveTab is { } active ? _editors.FirstOrDefault(e => e.Tab == active && !e.IsReleased)?.KeyboardStandIn : null);
        Keyboard.CommandRequested += OnPageKeyCommand;
        Hosts.AddOrUpdate(window, this);
        model.PropertyChanged += OnModelPropertyChanged;
        model.ActivityFeed.Follow.PropertyChanged += OnFollowChanged;
        ((INotifyCollectionChanged)model.Tabs).CollectionChanged += OnTabsChanged;
    }

    public WindowViewModel Model => _model;

    /// <summary>Shell keys and focus return for this window's editors (ADR 0136). The window configures its menu on it.</summary>
    public EditorKeyboard Keyboard { get; }

    /// <summary>The live editor of the active tab, or null.</summary>
    public EditorWebView? ActiveView =>
        _model.ActiveTab is { } active ? _editors.FirstOrDefault(e => e.Tab == active && !e.IsReleased)?.View : null;

    /// <summary>The editors placed in this window.</summary>
    public IReadOnlyList<TabEditor> Editors => _editors;

    /// <summary>The pre-warmed spare placed (collapsed) in this window, or null (ADR 0018 amendment).</summary>
    public EditorWebView? Spare => _spare;

    /// <summary>True while this window can hold a spare: not disposed and its editor panel is attached.</summary>
    public bool CanHostSpare => !_disposed && _panel is not null;

    public System.Windows.Threading.Dispatcher Dispatcher => _window.Dispatcher;

    /// <summary>The host of <paramref name="window"/>, or null.</summary>
    public static WindowEditorHost? Find(Window? window) =>
        window is not null && Hosts.TryGetValue(window, out WindowEditorHost? host) ? host : null;

    /// <summary>Uses <paramref name="panel"/> for the editors (moving them from an earlier panel) and shows the active tab.</summary>
    public void AttachPanel(EditorHostPanel panel)
    {
        if (_disposed || ReferenceEquals(panel, _panel))
        {
            return;
        }

        EditorHostPanel? old = _panel;
        _panel = panel;
        if (old is not null) old.ShareMoved -= OnShareMoved;
        panel.ShareMoved += OnShareMoved;
        foreach (TabEditor editor in _editors)
        {
            old?.Children.Remove(editor.View);
            panel.Children.Add(editor.View);
            if (editor.EarlyKeys is { } keys)
            {
                old?.Children.Remove(keys);
                panel.Children.Add(keys);
            }

            if (editor.HtmlView is { } html)
            {
                old?.Children.Remove(html);
                panel.Children.Add(html);
            }

            if (editor.PdfView is { } pdf)
            {
                old?.Children.Remove(pdf);
                panel.Children.Add(pdf);
            }
        }

        if (_spare is not null)
        {
            old?.Children.Remove(_spare);
            panel.Children.Add(_spare);
        }

        foreach (FrameworkElement failure in _failures.Values)
        {
            old?.Children.Remove(failure);
            panel.Children.Add(failure);
        }

        Update();
    }

    /// <summary>
    /// Called by <see cref="EditorHostService.Acquire"/>: puts a new editor in this window, hidden. An editor built on
    /// this window's spare is already in the panel; it stops being the spare.
    /// </summary>
    public void Place(TabEditor editor)
    {
        editor.Owner = this;
        editor.View.Visibility = Visibility.Collapsed;
        _editors.Add(editor);
        Keyboard.Attach(editor.View);
        editor.LayoutChanged += OnEditorLayoutChanged;
        editor.View.PageGotFocus += OnEditorPageGotFocus;
        editor.Session.DocumentOpened += OnEditorDocumentOpened;
        editor.Session.TypedAhead += OnEditorTypedAhead;
        if (editor.EarlyKeys is { } keys) _panel?.Children.Add(keys);
        if (ReferenceEquals(editor.View, _spare))
        {
            _spare = null;
        }
        else
        {
            _panel?.Children.Add(editor.View);
        }

        editor.RegisterSurface(_window);
    }

    /// <summary>
    /// Called by <see cref="EditorHostService"/>: puts the spare in this window's panel, collapsed, so WebView2 can
    /// initialize it (it needs a parent window) without showing it or giving it focus.
    /// </summary>
    public void PlaceSpare(EditorWebView spare)
    {
        if (_spare is not null) throw new InvalidOperationException("This window already holds a spare.");
        spare.Visibility = Visibility.Collapsed;
        _spare = spare;
        _panel?.Children.Add(spare);
    }

    /// <summary>Called by <see cref="EditorHostService"/>: takes the spare out of this window before it is disposed.</summary>
    public void UnplaceSpare(EditorWebView spare)
    {
        if (!ReferenceEquals(_spare, spare)) return;
        _spare = null;
        _panel?.Children.Remove(spare);
    }

    /// <summary>Called by <see cref="EditorHostService.ReleaseAsync"/>: takes an editor out of this window.</summary>
    public void Unplace(TabEditor editor)
    {
        _editors.Remove(editor);
        Keyboard.Detach(editor.View);
        editor.LayoutChanged -= OnEditorLayoutChanged;
        editor.View.PageGotFocus -= OnEditorPageGotFocus;
        editor.Session.DocumentOpened -= OnEditorDocumentOpened;
        editor.Session.TypedAhead -= OnEditorTypedAhead;
        if (editor.EarlyKeys is { } keys) _panel?.Children.Remove(keys);
        if (_keyboardWhenOpen == editor) _keyboardWhenOpen = null;
        _panel?.Children.Remove(editor.View);
        if (editor.HtmlView is { } html)
        {
            UnwireHtml(html);
            _panel?.Children.Remove(html);
        }
        if (editor.PdfView is { } pdf)
        {
            UnwirePdf(pdf);
            _panel?.Children.Remove(pdf);
        }
        if (_failures.Remove(editor, out FrameworkElement? failure))
        {
            _panel?.Children.Remove(failure);
        }

        editor.Owner = null;
    }

    /// <summary>Shows why an editor could not start, in place of it.</summary>
    public void ShowFailure(TabEditor editor, string message) => AddFailure(editor,
        "The editor could not start: " + message + Environment.NewLine +
        "The document is still open in Folio; Save, Revert and Close work. Details are in the log.");

    /// <summary>Shows in place of the page that it could not open the document (after one retry, ADR 0854).</summary>
    public void ShowOpenFailure(TabEditor editor, string message) => AddFailure(editor,
        "The editor could not open this document: " + message + Environment.NewLine +
        "Folio still has the document and anything you typed that it could read; Save, Save As and Close work. " +
        "To edit it again, close the tab and open the document again. Details are in the log.");

    /// <summary>Shows in place of the page that it crashed too often and offers to load it again (ADR 0865).</summary>
    public void ShowPageStopped(TabEditor editor, string message) => PlaceFailure(editor, new PageStoppedNotice("EditorStopped", () => TryAgain(editor))
    {
        Text = "The editor stopped showing this document. " + message + Environment.NewLine +
            "Folio has your text, unsaved changes included; Save, Save As and Close work. Details are in the log.",
    });

    /// <summary>The user wants the page of <paramref name="editor"/> back: takes the notice away and loads the page.</summary>
    private static void TryAgain(TabEditor editor)
    {
        if (editor.IsReleased)
        {
            return;
        }

        editor.Session.NotifyPageRetried(); // removes the notice and shows the view
        editor.View.TryAgain();
        if (editor.Owner is not { } owner || !owner.Keyboard.RestorePageFocus()) editor.View.FocusPage();
    }

    /// <summary>Removes the failure text: a later try opened the document.</summary>
    public void ClearFailure(TabEditor editor)
    {
        if (_failures.Remove(editor, out FrameworkElement? failure))
        {
            _panel?.Children.Remove(failure);
            Update();
        }
    }

    private void AddFailure(TabEditor editor, string message)
    {
        var text = new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(24),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(text, "EditorFailure");
        text.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        PlaceFailure(editor, text);
    }

    private void PlaceFailure(TabEditor editor, FrameworkElement notice)
    {
        if (!_editors.Contains(editor) || _failures.ContainsKey(editor))
        {
            return;
        }

        _failures[editor] = notice;
        _panel?.Children.Add(notice);
        Update();
    }

    /// <summary>Shows the active tab's editor (creating it on first show) and hides the others.</summary>
    public void Update()
    {
        if (_disposed || _panel is null)
        {
            return;
        }

        DocumentTabViewModel? active = _model.ActiveTab;
        // Asked before anything is hidden: WPF moves its own focus off an element that goes.
        bool keyboardFollows = active != _shown && Keyboard.FollowsTheTab(fromNoTab: _shown is null);
        if (active != _shown) _keyboardWhenOpen = null;
        _shown = active;
        foreach (TabEditor editor in _editors.ToArray())
        {
            if (editor.Tab != active)
            {
                editor.Hide();
                if (editor.EarlyKeys is { } hidden) hidden.Visibility = Visibility.Collapsed;
            }

            if (_failures.TryGetValue(editor, out FrameworkElement? failure))
            {
                failure.Visibility = editor.Tab == active ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        if (active is not null)
        {
            TabEditor editor = _service.Acquire(active, this);
            PlaceHtmlView(editor);
            PlacePdfView(editor);
            editor.Show();
            ApplyLayout(editor);
            if (editor.EarlyKeys is { } keys)
            {
                // The notice of a failure stands in place of the page: nobody could see what they type.
                if (editor.Session.OpenFailure is not null && keys.IsKeyboardFocused) System.Windows.Input.Keyboard.Focus(_window);
                keys.Visibility = editor.Session.OpenFailure is null ? Visibility.Visible : Visibility.Collapsed;
            }

            EarlyKeysBox? waited = IsWaitingFor(active) ? GiveWaitingTextTo(editor) : null;
            if (keyboardFollows && Keyboard.MoveToActivePage()) _keyboardWhenOpen = editor;
            if (waited is not null) _panel.Children.Remove(waited); // last, as in EndHandOverAsync
        }
        else
        {
            ApplyLayout(null);
            if (keyboardFollows) Keyboard.MoveToActivePage();
        }
    }

    /// <summary>The page of an editor opened its document, at the first try or a later one. Its next message waits for the next turn.</summary>
    private void OnEditorDocumentOpened(object? sender, EventArgs e) => _window.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
    {
        if (_editors.FirstOrDefault(editor => ReferenceEquals(editor.Session, sender)) is { } editor) _ = HandOverKeyboardAsync(editor);
    });

    /// <summary>
    /// The page gets what was typed while it opened, also when its tab is hidden by now, and then the keyboard if that came with its tab.
    /// </summary>
    private async Task HandOverKeyboardAsync(TabEditor editor)
    {
        EarlyKeysBox? keys = editor.EarlyKeys;
        if (keys is not null)
        {
            if (!_handingOver.Add(editor)) return; // opened again meanwhile: the first handover goes on
            try
            {
                await keys.HandOverAsync(editor.Session, CancellationToken.None).ConfigureAwait(true);
            }
            finally
            {
                _handingOver.Remove(editor);
            }

            editor.EarlyKeys = null;
        }

        await (editor.Owner ?? this).EndHandOverAsync(editor, keys).ConfigureAwait(true); // the tab may have moved to another window meanwhile
    }

    private async Task EndHandOverAsync(TabEditor editor, EarlyKeysBox? keys)
    {
        bool wanted = _keyboardWhenOpen == editor || keys is { IsKeyboardFocused: true };
        if (_keyboardWhenOpen == editor) _keyboardWhenOpen = null;
        // The user went elsewhere meanwhile (a panel, the menu, another tab): the keyboard stays there.
        if (wanted && !_disposed && !editor.IsReleased && editor.Tab == _model.ActiveTab && Keyboard.PageHadFocus)
        {
            bool rendered = editor.Tab.ViewMode == Folio.ViewModels.Documents.ViewMode.Rendered;
            if (!rendered && keys is { IsKeyboardFocused: true }) await PassKeyboardAsync(editor, keys).ConfigureAwait(true);
            else if (Keyboard.RestorePageFocus()) editor.Tab.FocusPageRegion(rendered ? FocusRegion.Preview : FocusRegion.Editor);
        }

        if (keys?.Parent is Panel parent) parent.Children.Remove(keys); // last: a focused element that goes hands its focus to WPF
    }

    /// <summary>
    /// The page of <paramref name="editor"/> takes the keyboard straight from <paramref name="box"/>, which keeps it until then: with
    /// the keyboard on neither of them in between, a key was lost (ADR 0887). What still got into the box is entered after that.
    /// Not for a tab in the rendered view, where nobody types.
    /// </summary>
    private async Task PassKeyboardAsync(TabEditor editor, EarlyKeysBox box)
    {
        // The page's editor has to be its focused element first: a key that reaches the page before that is lost as well. The answer to
        // the second message says that the page has carried out the first. The box is emptied again, so the order of the keys stays.
        editor.Tab.FocusPageRegion(FocusRegion.Editor);
        await editor.Tab.GetPageRegionsAsync().ConfigureAwait(true);
        await box.HandOverAsync(editor.Session, CancellationToken.None).ConfigureAwait(true);
        await box.HandOverBehindAKeyAsync(() => box.HandOverAsync(editor.Session, CancellationToken.None)).ConfigureAwait(true);
        // A key can get in between the end of a wait and this line. Left in the box, it would reach the page behind the next ones (ADR 0910).
        for (int attempt = 0; box.Text.Length > 0 && attempt < EarlyKeysBox.MoveAttempts; attempt++)
        {
            await box.HandOverAsync(editor.Session, CancellationToken.None).ConfigureAwait(true);
        }


        var taken = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnTaken(EditorWebView view) => taken.TrySetResult();
        // At once: the next key goes to the page itself, and this one belongs in front of it (ADR 0910).
        void OnLateKey() => box.GiveNow(editor.Session);
        editor.View.PageGotFocus += OnTaken;
        box.LateKeyEntered += OnLateKey;
        try
        {
            if (Keyboard.PassToPage(box)) await Task.WhenAny(taken.Task, Task.Delay(PageFocusLimit)).ConfigureAwait(true);
        }
        finally
        {
            editor.View.PageGotFocus -= OnTaken;
        }

        await box.HandOverAsync(editor.Session, CancellationToken.None).ConfigureAwait(true);
        box.LateKeyEntered -= OnLateKey;
        if (!_disposed && box.IsKeyboardFocused) Keyboard.MoveToActivePage(); // the page did not take it
    }

    // ---- Typing behind a command that takes the keyboard elsewhere (ADR 0887) ---------------------------------------

    /// <summary>A key pressed behind New File, Go to File or the command palette while the page of the tab left still had the keyboard.</summary>
    private void OnEditorTypedAhead(object? sender, TypedAheadEventArgs e)
    {
        switch (e.CommandId)
        {
            case CommandIds.AppQuickOpen:
                _window.OwnedWindows.OfType<QuickOpen.QuickOpenWindow>().FirstOrDefault(w => w.IsVisible)?.TypeAhead(e.Text);
                break;
            case CommandIds.AppCommandPalette:
                _window.OwnedWindows.OfType<CommandPalette.CommandPaletteWindow>().FirstOrDefault(w => w.IsVisible)?.TypeAhead(e.Text);
                break;
            default:
                // Never back into the tab it was typed in: the user had asked for another one.
                if (_editors.FirstOrDefault(ed => ed.Tab == _model.ActiveTab && !ed.IsReleased) is { } editor && !ReferenceEquals(editor.Session, sender))
                {
                    EnterAhead(editor, e.Text);
                }

                break;
        }
    }

    /// <summary>Enters <paramref name="text"/> in a tab that was just shown: in front of what its box has, or in its page when that has taken over.</summary>
    private static void EnterAhead(TabEditor editor, string text)
    {
        if (editor.Tab.ViewMode == Folio.ViewModels.Documents.ViewMode.Rendered) return; // nobody types in the rendered view
        if (editor.EarlyKeys is { } keys) HeldTyping.Put(keys, text);
        else if (text != "\b") _ = editor.Session.TypeAsync(text, CancellationToken.None);
    }

    /// <summary>
    /// A file was chosen in Go to File: until its tab is shown, what is typed goes into a box of the window and not into the document
    /// the user is leaving. <see cref="EndWaitingAsync"/> ends it in any case.
    /// </summary>
    public void WaitForFile(string path)
    {
        if (_disposed || _panel is null || _waiting is not null) return;
        _waitingPath = path;
        _waiting = new EarlyKeysBox { Visibility = Visibility.Visible };
        _panel.Children.Add(_waiting);
        _panel.UpdateLayout(); // so that it can take the keyboard at once
    }

    /// <summary>The file was opened, or could not be. Text for a file that is not shown here is dropped: it was meant for no other document.</summary>
    public async Task EndWaitingAsync()
    {
        if (_waiting is not { } box) return;
        if (_model.ActiveTab is { } active && IsWaitingFor(active) && active.ViewMode != Folio.ViewModels.Documents.ViewMode.Rendered
            && _editors.FirstOrDefault(e => e.Tab == active && !e.IsReleased) is { } editor)
        {
            // Its page was open already: it takes the text, then the keyboard. A page still opening has a box of its own.
            if (editor.EarlyKeys is not null) EnterAhead(editor, box.Text);
            else await box.HandOverAsync(editor.Session, CancellationToken.None).ConfigureAwait(true);
        }

        if (!ReferenceEquals(_waiting, box)) return;
        _waiting = null;
        if (box.IsKeyboardFocused)
        {
            if (_editors.FirstOrDefault(e => e.Tab == _model.ActiveTab && !e.IsReleased) is { EarlyKeys: null } shown && IsPathOf(shown.Tab)
                && shown.Tab.ViewMode != Folio.ViewModels.Documents.ViewMode.Rendered)
            {
                await PassKeyboardAsync(shown, box).ConfigureAwait(true);
            }
            else
            {
                Keyboard.MoveToActivePage();
            }
        }

        (box.Parent as Panel)?.Children.Remove(box);
    }

    private bool IsWaitingFor(DocumentTabViewModel tab) =>
        _waiting is not null && IsPathOf(tab);

    private bool IsPathOf(DocumentTabViewModel tab) => string.Equals(tab.FilePath, _waitingPath, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The tab of the chosen file is shown now. Its own box goes on with the text. Returns the window's box, to be removed once the
    /// keyboard has moved, or null when the page is already open: then <see cref="EndWaitingAsync"/> hands the text over.
    /// </summary>
    private EarlyKeysBox? GiveWaitingTextTo(TabEditor editor)
    {
        if (_waiting is not { } box || (editor.EarlyKeys is null && editor.Tab.ViewMode != Folio.ViewModels.Documents.ViewMode.Rendered)) return null;
        if (box.Text.Length > 0) EnterAhead(editor, box.Text);
        _waiting = null;
        return box;
    }

    // ---- The isolated HTML view beside the editor (SPEC 5.6, ADR 0406) ----------------------------------------------

    /// <summary>Creates (or drops) the tab's HTML view as its format and mode need, and puts a new one in the panel's second column.</summary>
    private void PlaceHtmlView(TabEditor editor)
    {
        HtmlPreviewView? created = editor.EnsureHtmlView();
        if (created is null || _panel is null)
        {
            return;
        }

        Grid.SetColumn(created, EditorHostPanel.SideViewColumn);
        created.Visibility = Visibility.Collapsed;
        created.ShellKeysSource = () => Keyboard.Map;
        created.ShellKeyRequested += OnHtmlShellKey;
        created.CommandRequested += OnHtmlCommand;
        created.PageGotFocus += OnHtmlPageGotFocus;
        created.IsKeyboardFocusWithinChanged += OnHtmlKeyboardFocusWithinChanged;
        created.UserScrolled += OnHtmlUserScrolled;
        created.SetScrollWatch(_model.ActivityFeed.Follow.IsOn);
        _panel.Children.Add(created);
        _ = _service.InitializeHtmlViewAsync(editor, created);
    }

    // ---- The PDF view of a LaTeX tab beside the editor (SPEC 5.5, ADR 0203) ------------------------------------------------------

    /// <summary>Creates (or drops) the tab's PDF view as its format and mode need, and puts a new one in the panel's second column.</summary>
    private void PlacePdfView(TabEditor editor)
    {
        PdfPreviewView? created = editor.EnsurePdfView();
        if (created is null || _panel is null)
        {
            return;
        }

        Grid.SetColumn(created, EditorHostPanel.SideViewColumn);
        created.Visibility = Visibility.Collapsed;
        created.ShellKeysSource = () => Keyboard.Map;
        created.ShellKeyRequested += OnPdfShellKey;
        created.CommandRequested += OnPdfCommand;
        created.PageGotFocus += OnPdfPageGotFocus;
        created.IsKeyboardFocusWithinChanged += OnPdfKeyboardFocusWithinChanged;
        created.Session.EditorFocusRequested += OnPdfEditorFocusRequested;
        _panel.Children.Add(created);
        _ = _service.InitializePdfViewAsync(editor, created);
    }

    private void UnwirePdf(PdfPreviewView pdf)
    {
        pdf.ShellKeysSource = static () => ShellKeyMap.Empty;
        pdf.ShellKeyRequested -= OnPdfShellKey;
        pdf.CommandRequested -= OnPdfCommand;
        pdf.PageGotFocus -= OnPdfPageGotFocus;
        pdf.IsKeyboardFocusWithinChanged -= OnPdfKeyboardFocusWithinChanged;
        pdf.Session.EditorFocusRequested -= OnPdfEditorFocusRequested;
    }

    private void OnPdfShellKey(PdfPreviewView view, KeyDecision decision) => Keyboard.Execute(decision);

    /// <summary>A registry gesture pressed in the PDF view: as in the HTML view, region cycling and find are told where it came from.</summary>
    private void OnPdfCommand(PdfPreviewView view, string commandId) =>
        _ = _service.ExecuteCommandAsync(commandId, TakesOrigin(commandId) ? FocusRegion.Preview : null);

    private void OnPdfPageGotFocus(PdfPreviewView view) => NotePdfPane(view);

    private void OnPdfKeyboardFocusWithinChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is PdfPreviewView view && e.NewValue is true)
        {
            NotePdfPane(view);
        }
    }

    private void NotePdfPane(PdfPreviewView view)
    {
        if (_editors.FirstOrDefault(e => ReferenceEquals(e.PdfView, view)) is { } editor)
        {
            editor.Tab.NoteKeyboardPane(FindPane.Preview);
        }
    }

    /// <summary>The error panel jumped to a line of this tab: the editor gets the keyboard once it is laid out (Split).</summary>
    private void OnPdfEditorFocusRequested(object? sender, EventArgs e)
    {
        if (_editors.FirstOrDefault(ed => ReferenceEquals(ed.PdfView?.Session, sender)) is not { } editor || editor.Tab != _model.ActiveTab)
        {
            return;
        }

        _window.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (!editor.IsReleased && editor.IsShown) editor.View.FocusPage();
        });
    }

    private void UnwireHtml(HtmlPreviewView html)
    {
        html.ShellKeysSource = static () => ShellKeyMap.Empty;
        html.ShellKeyRequested -= OnHtmlShellKey;
        html.CommandRequested -= OnHtmlCommand;
        html.PageGotFocus -= OnHtmlPageGotFocus;
        html.IsKeyboardFocusWithinChanged -= OnHtmlKeyboardFocusWithinChanged;
        html.UserScrolled -= OnHtmlUserScrolled;
        html.SetScrollWatch(false);
    }

    /// <summary>The reader scrolled an isolated HTML view: follow mode holds its switches (ADR 0835).</summary>
    private void OnHtmlUserScrolled(object? sender, EventArgs e) =>
        _model.ActivityFeed.Follow.NoteUserActivity(Folio.ViewModels.Activity.FollowUserActivity.Scrolling);

    /// <summary>Follow mode went on or off: the isolated HTML views read their scroll position only while it is on.</summary>
    private void OnFollowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(Folio.ViewModels.Activity.FollowModeViewModel.IsOn))
        {
            return;
        }

        bool on = _model.ActivityFeed.Follow.IsOn;
        foreach (TabEditor editor in _editors)
        {
            editor.HtmlView?.SetScrollWatch(on);
        }
    }

    /// <summary>
    /// Splits the panel between the editor page and the view beside it for the active tab: Raw editor only, Rendered the
    /// other view only (the page stays alive at zero width, so it keeps its undo and the bridge), Split both, by the tab's share.
    /// Every non-HTML tab uses column 0 alone; its page lays out its own preview.
    /// </summary>
    private void ApplyLayout(TabEditor? editor)
    {
        if (_panel is null)
        {
            return;
        }

        (bool showEditor, bool showHtml) = editor is { SideView: not null } ? editor.Panes : (true, false);
        if (!showEditor && !showHtml)
        {
            showEditor = true;
        }

        _panel.SetColumns(showEditor, showHtml, editor?.Tab.SplitShare ?? SplitShare.Default);
    }

    /// <summary>The user moved the divider: the tab keeps its place (ADR 0877).</summary>
    private void OnShareMoved(double share)
    {
        if (_model.ActiveTab is { } active) active.SplitShare = share;
    }

    private void OnEditorLayoutChanged(TabEditor editor)
    {
        if (_disposed || editor.IsReleased || editor.Tab != _model.ActiveTab)
        {
            // A hidden tab's layout is applied when it is shown; a stale HTML view of a tab that is no longer HTML goes now.
            if (!editor.IsHtml && editor.HtmlView is { } stale) UnwireHtml(stale);
            if (!editor.IsHtml) editor.EnsureHtmlView();
            if (!editor.IsLatex && editor.PdfView is { } stalePdf) UnwirePdf(stalePdf);
            if (!editor.IsLatex) editor.EnsurePdfView();
            return;
        }

        bool editorHadFocus = editor.View.IsKeyboardFocusWithin;
        bool htmlHadFocus = (editor.HtmlView?.IsPageFocused ?? false) || (editor.PdfView?.IsPageFocused ?? false);
        if (!editor.IsHtml && editor.HtmlView is { } old) UnwireHtml(old);
        if (!editor.IsLatex && editor.PdfView is { } oldPdf) UnwirePdf(oldPdf);
        PlaceHtmlView(editor);
        PlacePdfView(editor);
        editor.Show();
        ApplyLayout(editor);

        // Keep the keyboard on a pane that is still shown.
        (bool showEditor, bool showHtml) = editor.SideView is null ? (true, false) : editor.Panes;
        if (editorHadFocus && !showEditor && editor.HtmlView is { } html)
        {
            html.FocusPage();
        }
        else if (editorHadFocus && !showEditor && editor.PdfView is { } pdf)
        {
            pdf.FocusPage();
        }
        else if (htmlHadFocus && !showHtml)
        {
            editor.View.FocusPage();
        }
    }

    /// <summary>The editor page took the keyboard while its tab shows only the HTML view (a focus restore): pass it on.</summary>
    private void OnEditorPageGotFocus(EditorWebView view)
    {
        if (_editors.FirstOrDefault(e => ReferenceEquals(e.View, view)) is not { } editor)
        {
            return;
        }

        if (editor.Tab != _model.ActiveTab)
        {
            // A request from before the tab was hidden came late: a page nobody sees must not keep the keyboard (ADR 0885).
            Keyboard.RestorePageFocus();
            return;
        }

        if (editor is { HtmlView: { } html } && editor.Tab == _model.ActiveTab && editor.Panes is (false, true))
        {
            html.FocusPage();
            return;
        }

        if (editor is { PdfView: { } pdf } && editor.Tab == _model.ActiveTab && editor.Panes is (false, true))
        {
            pdf.FocusPage();
            return;
        }

        // An HTML tab in Split: Find from the menu or the palette acts on the pane the keyboard was in last (folio-6ov, ADR 0824).
        editor.Tab.NoteKeyboardPane(FindPane.Editor);
    }

    /// <summary>The isolated HTML view (its page or its find bar) took the keyboard: Find from the menu acts on it (ADR 0824).</summary>
    private void OnHtmlPageGotFocus(HtmlPreviewView view) => NoteHtmlPane(view);

    private void OnHtmlKeyboardFocusWithinChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is HtmlPreviewView view && e.NewValue is true)
        {
            NoteHtmlPane(view);
        }
    }

    private void NoteHtmlPane(HtmlPreviewView view)
    {
        if (_editors.FirstOrDefault(e => ReferenceEquals(e.HtmlView, view)) is { } editor)
        {
            editor.Tab.NoteKeyboardPane(FindPane.Preview);
        }
    }

    private void OnHtmlShellKey(HtmlPreviewView view, KeyDecision decision) => Keyboard.Execute(decision);

    /// <summary>
    /// A registry gesture pressed in an HTML view (ADR 0406). Focus Next/Previous Region (ADR 0821) and the find commands (ADR 0824)
    /// are told the key came from the rendered view; every other command gets no argument, as from a key binding.
    /// </summary>
    private void OnHtmlCommand(HtmlPreviewView view, string commandId) =>
        _ = _service.ExecuteCommandAsync(commandId, TakesOrigin(commandId) ? FocusRegion.Preview : null);

    /// <summary>The commands that act on where their key was pressed: region cycling (ADR 0821) and find (ADR 0824).</summary>
    internal static bool TakesOrigin(string commandId) => commandId is CommandIds.WindowFocusNextRegion or CommandIds.WindowFocusPreviousRegion
        or CommandIds.SearchFind or CommandIds.SearchFindNext or CommandIds.SearchFindPrevious or CommandIds.SearchReplace;

    /// <summary>
    /// A command key the shell took from the editor page (F6, Shift+F6; ADR 0821). The page did not see the key, so it did
    /// not name its region: the region commands get <see cref="FocusRegions.TakenFromPage"/> and ask the page.
    /// </summary>
    private void OnPageKeyCommand(string commandId) =>
        _ = _service.ExecuteCommandAsync(
            commandId,
            commandId is CommandIds.WindowFocusNextRegion or CommandIds.WindowFocusPreviousRegion ? FocusRegions.TakenFromPage : null);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_panel is not null) _panel.ShareMoved -= OnShareMoved;
        Keyboard.CommandRequested -= OnPageKeyCommand;
        Keyboard.Dispose();
        _model.PropertyChanged -= OnModelPropertyChanged;
        _model.ActivityFeed.Follow.PropertyChanged -= OnFollowChanged;
        ((INotifyCollectionChanged)_model.Tabs).CollectionChanged -= OnTabsChanged;
        Hosts.Remove(_window);
        _service.OnHostDisposed(this);
        foreach (TabEditor editor in _editors.ToArray())
        {
            // Editors already being released (a moved tab's, draining) are left to finish; the rest belong to tabs
            // that closed with the window, whose pages were drained before the user was asked (CloseGuard, ADR 0854).
            _ = _service.ReleaseAsync(editor, drain: false);
        }
    }

    /// <summary>
    /// Completes when every editor still placed in this window that is being released (a moved tab's editor handing its
    /// last edits to Core, ADR 0141) has been disposed. The window manager keeps a closing window alive, hidden, until then.
    /// </summary>
    public Task WhenDrainedAsync()
    {
        Task[] pending = [.. _editors.Select(e => e.Releasing).OfType<Task>().Where(t => !t.IsCompleted)];
        return pending.Length == 0 ? Task.CompletedTask : Task.WhenAll(pending);
    }

    /// <summary>
    /// The window manager calls this when <paramref name="tab"/> moved to another window (<c>IWindowManager.TabMoved</c>):
    /// its editor here hands its last edits to Core and is then disposed (ADR 0141). The target window creates a new one
    /// when it shows the tab (ADR 0130); if it already did, this editor is being released already.
    /// </summary>
    public void ReleaseMovedTab(DocumentTabViewModel tab)
    {
        foreach (TabEditor editor in _editors.Where(e => e.Tab == tab && !e.IsReleased).ToArray())
        {
            _ = _service.ReleaseAsync(editor, drain: true);
        }
    }

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WindowViewModel.ActiveTab))
        {
            Update();
        }
    }

    private void OnTabsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Closed or moved to another window: the WebView goes. Which one is not known yet (the view models remove the
        // tab before adding it to its new window), so decide on the next dispatcher turn. A moved tab's editor is by then
        // being drained and released (ReleaseMovedTab, or the target window's Acquire; ADR 0141) and gets a new editor in
        // its new window from Core's text and saved view state (ADR 0130). A closed tab's editor is disposed at once: closing already
        // asked its page for the last edits (CloseGuard, ADR 0854), and what happens to them is decided.
        foreach (TabEditor editor in _editors.Where(ed => !ed.IsReleased && !_model.Tabs.Contains(ed.Tab)).ToArray())
        {
            editor.Hide();
            _window.Dispatcher.BeginInvoke(DispatcherPriority.Normal, () =>
            {
                if (!editor.IsReleased && !_model.Tabs.Contains(editor.Tab))
                {
                    _ = _service.ReleaseAsync(editor, drain: false);
                }
            });
        }
    }
}
