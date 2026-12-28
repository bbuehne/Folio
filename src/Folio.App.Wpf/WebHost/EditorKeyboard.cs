using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// The shell side of keyboard and focus for the editors of one window (ADR 0136). UI thread only.
/// <list type="bullet">
/// <item>Gives every editor of the window the window's <see cref="ShellKeyMap"/> and carries out the keys the
/// editors hand over: Alt+access key opens that menu, a lone Alt or F10 puts the menu bar in menu mode.</item>
/// <item>Remembers whether the page or a WPF element of the window had the keyboard last, and gives the active
/// editor the focus back when the window is activated again (a closed palette, dialog or Settings window, Alt+Tab)
/// or when the menu bar is left (Esc) and the page had it before.</item>
/// </list>
/// </summary>
internal sealed class EditorKeyboard : IDisposable
{
    private readonly Window _window;
    private readonly Func<EditorWebView?> _activeView;
    private readonly HashSet<EditorWebView> _views = [];
    private Menu? _menu;
    private ShellKeyMap _map = ShellKeyMap.Empty;
    private bool _pageHadFocus;
    private bool _restoreOnActivate;
    private bool _menuEnteredFromPage;
    private bool _disposed;

    public EditorKeyboard(Window window, Func<EditorWebView?> activeView)
    {
        _window = window;
        _activeView = activeView;
        _window.Activated += OnWindowActivated;
        _window.Deactivated += OnWindowDeactivated;
        _window.PreviewGotKeyboardFocus += OnWindowPreviewGotKeyboardFocus;
    }

    /// <summary>True while the page (rather than a WPF element of the window) had the keyboard last. For tests and diagnostics.</summary>
    public bool PageHadFocus => _pageHadFocus;

    /// <summary>
    /// The text box that takes the keyboard in place of the active page while that opens its document (ADR 0885) or until the file chosen
    /// in Go to File is shown (ADR 0887), or null.
    /// </summary>
    public Func<EarlyKeysBox?> StandIn { get; set; } = static () => null;

    /// <summary>The current map (empty until <see cref="Configure"/>).</summary>
    public ShellKeyMap Map => _map;

    /// <summary>Raised after the active editor was given the focus back (ADR 0136). For tests and diagnostics.</summary>
    public event Action<EditorWebView>? FocusRestored;

    /// <summary>
    /// A command gesture the shell took from a page because the browser would take it first (F6, Shift+F6; ADR 0821). Raised on
    /// the UI thread with the command id; the window runs it as pressed in the editor page.
    /// </summary>
    public event Action<string>? CommandRequested;

    /// <summary>
    /// Uses <paramref name="menu"/> as the window's menu bar: its top-level access keys, minus those bound to a
    /// command's <c>Alt+X</c> gesture in <paramref name="commandGestures"/>, become shell keys.
    /// </summary>
    /// <param name="paneCommands">Command ids by gesture of commands bound to F6 or Shift+F6, which the shell takes from the page
    /// (<see cref="ShellKeyMap.BrowserPaneGestures"/>, ADR 0821) and hands to <see cref="CommandRequested"/>.</param>
    public void Configure(Menu menu, IEnumerable<string> commandGestures, IReadOnlyDictionary<string, string>? paneCommands = null)
    {
        ArgumentNullException.ThrowIfNull(menu);
        if (_menu is not null)
        {
            _menu.IsKeyboardFocusWithinChanged -= OnMenuFocusWithinChanged;
            _menu.PreviewKeyDown -= OnMenuPreviewKeyDown;
        }

        _menu = menu;
        _menu.IsKeyboardFocusWithinChanged += OnMenuFocusWithinChanged;
        _menu.PreviewKeyDown += OnMenuPreviewKeyDown;
        _map = ShellKeyMap.Create(TopLevelAccessKeys(menu), commandGestures, paneCommands);
        foreach (EditorWebView view in _views) view.ShellKeys = _map;
    }

    /// <summary>Starts routing keys and focus of <paramref name="view"/> (an editor placed in the window).</summary>
    public void Attach(EditorWebView view)
    {
        if (_disposed || !_views.Add(view)) return;
        view.ShellKeys = _map;
        view.ShellKeyRequested += OnShellKeyRequested;
        view.PageGotFocus += OnPageGotFocus;
    }

    /// <summary>Stops routing for <paramref name="view"/> (released or moved out of the window).</summary>
    public void Detach(EditorWebView view)
    {
        if (!_views.Remove(view)) return;
        view.ShellKeys = ShellKeyMap.Empty;
        view.ShellKeyRequested -= OnShellKeyRequested;
        view.PageGotFocus -= OnPageGotFocus;
    }

    /// <summary>Carries out a key the page handed to the shell. Returns true if a menu took it.</summary>
    public bool Execute(KeyDecision decision)
    {
        if (_disposed || _menu is null || !_window.IsVisible) return false;
        switch (decision.Route)
        {
            case KeyRoute.ShellCommand:
                if (decision.CommandId is not { Length: > 0 } commandId || CommandRequested is not { } handler) return false;
                handler(commandId);
                return true;
            case KeyRoute.ShellAccessKey:
                if (ResolveAccessKey(decision.AccessKey) is not { } item) return false;
                if (!item.HasItems)
                {
                    // A top-level command item: click it, as its access key would.
                    return Invoke(item);
                }

                // What WPF's MenuItem.OnAccessKey does for a top-level header (OpenSubmenuWithKeyboard): focus it (menu
                // mode), open it and select its first item. WPF's own access-key path is not used: AccessKeyManager
                // checks the live Alt state, which may already be released when this post runs.
                if (!item.Focus()) return false;
                item.IsSubmenuOpen = true;
                item.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
                {
                    if (item.IsSubmenuOpen) FirstUsable(item.Items)?.Focus();
                });
                return true;
            case KeyRoute.ShellActivateMenu:
                if (_menu.IsKeyboardFocusWithin) return true;
                return FirstUsable(_menu.Items) is { } first && first.Focus();
            default:
                return false;
        }
    }

    /// <summary>The item a lone Alt or F10 gives the keyboard: the first enabled, visible top-level item.</summary>
    internal MenuItem? MenuModeTarget => _menu is null ? null : FirstUsable(_menu.Items);

    /// <summary>The enabled, visible top-level menu item whose access key is <paramref name="key"/>, or null.</summary>
    internal MenuItem? ResolveAccessKey(char key) =>
        _menu?.Items.OfType<MenuItem>().FirstOrDefault(i =>
            i.IsEnabled && i.IsVisible && i.Header is string header &&
            AccessKeyOf(header) is { } c && char.ToUpperInvariant(c) == char.ToUpperInvariant(key));

    private static MenuItem? FirstUsable(ItemCollection items) =>
        items.OfType<MenuItem>().FirstOrDefault(i => i.IsEnabled && i.IsVisible);

    private static bool Invoke(MenuItem item)
    {
        var peer = new System.Windows.Automation.Peers.MenuItemAutomationPeer(item);
        if (peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke) is not System.Windows.Automation.Provider.IInvokeProvider invoke)
        {
            return false;
        }

        invoke.Invoke();
        return true;
    }

    /// <summary>Gives the active editor the keyboard (ADR 0136). Returns false if there is none or the window cannot take focus now.</summary>
    public bool RestorePageFocus()
    {
        if (_disposed || !(CanTakeFocus ?? WindowCanTakeFocus)()) return false;
        EditorWebView? view = _activeView() is { IsVisible: true } shown ? shown : null;
        if (StandIn() is { IsVisible: true } box) box.Focus();
        else if (view is not null) view.FocusPage();
        else return false;
        _pageHadFocus = true;
        if (view is not null) FocusRestored?.Invoke(view);
        return true;
    }

    /// <summary>
    /// Has the page of the active editor take the keyboard while <paramref name="box"/> still has it. The page has it once
    /// <see cref="EditorWebView.PageGotFocus"/> is raised. Returns false if it cannot take it now.
    /// </summary>
    public bool PassToPage(EarlyKeysBox box)
    {
        if (_disposed || !box.IsKeyboardFocused || !(CanTakeFocus ?? WindowCanTakeFocus)()) return false;
        if (_activeView() is not { IsVisible: true } view) return false;
        view.TakeKeyboard();
        FocusRestored?.Invoke(view);
        return true;
    }

    /// <summary>
    /// Whether the keyboard goes along when another tab is shown (ADR 0885): the page of the tab shown until now had it, or no tab was
    /// shown (<paramref name="fromNoTab"/>) and nothing in the window has it. The folder tree, a tab header or a panel keeps it.
    /// </summary>
    public bool FollowsTheTab(bool fromNoTab) =>
        !_disposed && (_pageHadFocus || (fromNoTab && Keyboard.FocusedElement is null or Window));

    /// <summary>
    /// Another tab is shown and the keyboard goes along (ADR 0885). Returns true if the active editor got it. When it cannot take it (no
    /// tab, or a notice stands in its place), the window does: a browser window that is only hidden keeps the system focus, and
    /// everything typed would still go into the document the user left.
    /// </summary>
    public bool MoveToActivePage()
    {
        if (RestorePageFocus()) return true;
        if (!_disposed && (CanTakeFocus ?? WindowCanTakeFocus)()) Keyboard.Focus(_window);
        return false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _window.Activated -= OnWindowActivated;
        _window.Deactivated -= OnWindowDeactivated;
        _window.PreviewGotKeyboardFocus -= OnWindowPreviewGotKeyboardFocus;
        if (_menu is not null)
        {
            _menu.IsKeyboardFocusWithinChanged -= OnMenuFocusWithinChanged;
            _menu.PreviewKeyDown -= OnMenuPreviewKeyDown;
        }

        foreach (EditorWebView view in _views.ToArray()) Detach(view);
    }

    /// <summary>The access-key characters of the top-level items of <paramref name="menu"/> (<c>_File</c> gives F).</summary>
    internal static IEnumerable<char> TopLevelAccessKeys(Menu menu)
    {
        foreach (MenuItem item in menu.Items.OfType<MenuItem>())
        {
            if (item.Header is string header && AccessKeyOf(header) is { } key) yield return key;
        }
    }

    /// <summary>The character after the first single underscore (<c>__</c> is a literal underscore), or null.</summary>
    internal static char? AccessKeyOf(string header)
    {
        for (int i = 0; i < header.Length - 1; i++)
        {
            if (header[i] != '_') continue;
            if (header[i + 1] == '_')
            {
                i++;
                continue;
            }

            return header[i + 1];
        }

        return null;
    }

    // ---- Focus tracking ------------------------------------------------------------------------------

    internal void OnPageGotFocus(EditorWebView view) => _pageHadFocus = true;

    private void OnShellKeyRequested(EditorWebView view, KeyDecision decision) => Execute(decision);

    private void OnWindowPreviewGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => OnWpfFocusChanged(e.NewFocus);

    /// <summary>WPF keyboard focus is moving to <paramref name="newFocus"/> inside the window.</summary>
    internal void OnWpfFocusChanged(IInputElement? newFocus)
    {
        // Focus inside the menu bar or its submenus is transient: leaving the menu gives the page the focus back.
        if (newFocus is not DependencyObject target || IsInMenu(target)) return;
        _pageHadFocus = target is WebViewHostWindow or EarlyKeysBox;
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        // Taken now, before reactivation: WPF's own focus restore on activation may move focus to a WPF element first.
        _restoreOnActivate = _pageHadFocus;
    }

    private void OnWindowActivated(object? sender, EventArgs e)
    {
        if (!_restoreOnActivate) return;
        _restoreOnActivate = false;
        // After WPF's own restore (it runs on WM_SETFOCUS, after Activated), and before input already queued.
        _window.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => RestorePageFocus());
    }

    private void OnMenuFocusWithinChanged(object sender, DependencyPropertyChangedEventArgs e) => OnMenuFocusWithin((bool)e.NewValue);

    /// <summary>The menu bar got (<paramref name="within"/>) or lost the keyboard.</summary>
    internal void OnMenuFocusWithin(bool within)
    {
        if (within)
        {
            _menuEnteredFromPage = _pageHadFocus;
            return;
        }

        if (!_menuEnteredFromPage) return;
        _menuEnteredFromPage = false;
        // The menu bar was left (Esc, a command, a click elsewhere). WPF's menu first restores focus to the element it
        // had before, which is not the page (WPF never knew the page had it). A command that opens a window or dialog
        // deactivates this one, and RestorePageFocus does nothing in an inactive or disabled window.
        _window.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (_menu is { IsKeyboardFocusWithin: false }) RestorePageFocus();
        });
    }

    private void OnMenuPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None && LeaveMenuToPage()) e.Handled = true;
    }

    /// <summary>
    /// Esc inside the menu bar (a submenu open or not) when the menu was entered from the page: closes every submenu,
    /// leaves menu mode and gives the active editor the keyboard, in one press. WPF's own first Esc only closes the
    /// submenu and keeps the header focused in menu mode, so the next key reopened the menu (owner keyboard check,
    /// folio-72m.36). Returns false, leaving Esc to WPF, when the menu was entered from a WPF element or the page
    /// cannot take the keyboard now.
    /// </summary>
    internal bool LeaveMenuToPage()
    {
        if (_disposed || _menu is null || !_menuEnteredFromPage) return false;
        if (!(CanTakeFocus ?? WindowCanTakeFocus)() || _activeView() is not { IsVisible: true }) return false;
        // Cleared first: the focus loss below raises OnMenuFocusWithin(false), which must not restore a second time.
        _menuEnteredFromPage = false;
        foreach (MenuItem item in _menu.Items.OfType<MenuItem>()) item.IsSubmenuOpen = false;
        return RestorePageFocus();
    }

    /// <summary>
    /// Test seam: replaces the "window is active, enabled and no modal dialog runs" check. Tests never activate a
    /// window (ADR 0072, 0114), so without it a restore could not be exercised.
    /// </summary>
    internal Func<bool>? CanTakeFocus { get; set; }

    private bool WindowCanTakeFocus() =>
        _window.IsActive && _window.IsEnabled && !System.Windows.Interop.ComponentDispatcher.IsThreadModal;

    private static bool IsInMenu(DependencyObject target)
    {
        for (DependencyObject? node = target; node is not null; node = Parent(node))
        {
            if (node is MenuBase or MenuItem) return true;
        }

        return false;
    }

    private static DependencyObject? Parent(DependencyObject node) =>
        node is Visual or System.Windows.Media.Media3D.Visual3D
            ? VisualTreeHelper.GetParent(node) ?? LogicalTreeHelper.GetParent(node) ?? (node as FrameworkElement)?.TemplatedParent ?? PopupParent(node)
            : LogicalTreeHelper.GetParent(node);

    private static DependencyObject? PopupParent(DependencyObject node) => node is FrameworkElement { Parent: Popup popup } ? popup : null;
}
