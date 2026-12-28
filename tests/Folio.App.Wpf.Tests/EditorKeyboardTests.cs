using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The UI-thread side of ADR 0136 on a real WPF window that is never activated (ADR 0072, 0114): a key the page hands
/// over opens the menu through WPF's own access-key path, a lone Alt/F10 puts the menu bar in menu mode, and the
/// active editor gets the focus back after the window is activated again or the menu bar is left. Activation itself
/// is simulated (the window's <c>OnActivated</c>/<c>OnDeactivated</c>) and the "window can take focus" check is
/// replaced, because a test must not take the foreground. No WebView2 page is created here.
/// </summary>
public sealed class EditorKeyboardTests(WpfUiThread ui) : IDisposable
{
    private readonly TestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    [Fact]
    public Task Configure_takes_the_top_level_access_keys_minus_those_bound_to_commands() => ui.RunAsync(async () =>
    {
        await using Fixture f = Fixture.Show(_env, ["Alt+W", "Ctrl+Shift+P"]);
        Assert.Equal(['F', 'V'], f.Keyboard.Map.AccessKeys.Order());
        Assert.True(f.Keyboard.Map.F10ActivatesMenu);
        Assert.Same(f.Keyboard.Map, f.View.ShellKeys);

        f.Keyboard.Detach(f.View);
        Assert.Same(ShellKeyMap.Empty, f.View.ShellKeys);
        Assert.False(TestWindows.ForegroundIsOurs());
    });

    [Fact]
    public Task An_access_key_from_the_page_resolves_to_its_top_level_item_and_clicks_a_command_item() => ui.RunAsync(async () =>
    {
        await using Fixture f = Fixture.Show(_env, []);
        Assert.Same(f.File, f.Keyboard.ResolveAccessKey('F'));
        Assert.Same(f.File, f.Keyboard.ResolveAccessKey('f'));
        Assert.Null(f.Keyboard.ResolveAccessKey('Q'));

        // _View is a command item here (no submenu): its access key clicks it, as Alt+V would. No focus needed.
        Assert.True(f.Keyboard.Execute(new KeyDecision(KeyRoute.ShellAccessKey, 'V')));
        await IdleAsync(); // the automation peer posts the click
        Assert.Equal(1, f.ViewClicks);

        // A key no menu item has does nothing.
        Assert.False(f.Keyboard.Execute(new KeyDecision(KeyRoute.ShellAccessKey, 'Q')));
        await IdleAsync();
        Assert.Equal(1, f.ViewClicks);

        // A disabled item is skipped.
        f.File.IsEnabled = false;
        Assert.Null(f.Keyboard.ResolveAccessKey('F'));
        Assert.False(TestWindows.ForegroundIsOurs());
    });

    [Fact]
    public Task F6_taken_from_the_page_is_handed_to_the_window_as_its_command() => ui.RunAsync(async () =>
    {
        await using Fixture f = Fixture.Show(_env, []);
        f.Keyboard.Configure(f.Menu, ["F6", "Shift+F6"], ShellKeyMap.PaneCommandsOf([("window.focusNextRegion", "F6"), ("window.focusPreviousRegion", "Shift+F6")]));
        Assert.True(f.Keyboard.Map.TryGetPaneCommand(0x75, shift: true, out string bound));
        Assert.Equal("window.focusPreviousRegion", bound);
        Assert.Same(f.Keyboard.Map, f.View.ShellKeys); // the page's router sees the new map

        // Without a listener the key is not claimed as run.
        Assert.False(f.Keyboard.Execute(new KeyDecision(KeyRoute.ShellCommand, CommandId: "window.focusNextRegion")));

        var requested = new List<string>();
        f.Keyboard.CommandRequested += requested.Add;
        Assert.True(f.Keyboard.Execute(new KeyDecision(KeyRoute.ShellCommand, CommandId: "window.focusNextRegion")));
        Assert.False(f.Keyboard.Execute(new KeyDecision(KeyRoute.ShellCommand)));
        Assert.Equal(["window.focusNextRegion"], requested);
        Assert.False(TestWindows.ForegroundIsOurs());
    });

    [Fact]
    public Task A_lone_alt_or_F10_targets_the_first_usable_top_level_item() => ui.RunAsync(async () =>
    {
        // Opening a header (Alt+F) and menu mode both need real keyboard focus, which a never-activated window cannot
        // get: Focus() returns false here. Only the target is checked; the owner checks the rest with real keys.
        await using Fixture f = Fixture.Show(_env, []);
        Assert.Same(f.File, f.Keyboard.MenuModeTarget);
        f.File.IsEnabled = false;
        Assert.NotSame(f.File, f.Keyboard.MenuModeTarget);
        Assert.False(f.File.IsSubmenuOpen);
        Assert.False(TestWindows.ForegroundIsOurs());
    });

    [Fact]
    public Task Focus_tracking_follows_the_page_and_wpf_elements_but_ignores_the_menu() => ui.RunAsync(async () =>
    {
        await using Fixture f = Fixture.Show(_env, []);
        Assert.False(f.Keyboard.PageHadFocus);
        f.Keyboard.OnPageGotFocus(f.View); // what EditorWebView.PageGotFocus delivers
        Assert.True(f.Keyboard.PageHadFocus);

        f.Keyboard.OnWpfFocusChanged(f.File); // the menu bar is transient
        Assert.True(f.Keyboard.PageHadFocus);
        f.Keyboard.OnWpfFocusChanged(null); // the window lost the keyboard (another window, or the browser took it)
        Assert.True(f.Keyboard.PageHadFocus);

        f.Keyboard.OnWpfFocusChanged(f.Button); // a WPF element of the window (a tab header)
        Assert.False(f.Keyboard.PageHadFocus);
        f.Keyboard.OnWpfFocusChanged(f.HostWindow); // WPF focus on the editor's host window counts as the page
        Assert.True(f.Keyboard.PageHadFocus);
    });

    [Fact]
    public Task Reactivating_the_window_gives_the_active_editor_the_focus_back_if_the_page_had_it() => ui.RunAsync(async () =>
    {
        // The palette, a dialog, the Settings window or Alt+Tab: the window is deactivated, then activated again.
        await using Fixture f = Fixture.Show(_env, []);
        f.Keyboard.OnPageGotFocus(f.View);
        f.Window.RaiseDeactivated();
        // WPF's own restore on activation moves focus to the element it last knew (not the page) before ours runs.
        f.Keyboard.OnWpfFocusChanged(f.Button);
        f.Window.RaiseActivated();
        await IdleAsync();
        Assert.Equal([f.View], f.Restored);
        Assert.True(f.Keyboard.PageHadFocus);

        // Once only: a second activation without a new deactivation does nothing.
        f.Window.RaiseActivated();
        await IdleAsync();
        Assert.Single(f.Restored);
        Assert.False(TestWindows.ForegroundIsOurs());
    });

    [Fact]
    public Task Reactivating_the_window_leaves_focus_alone_if_a_wpf_element_had_it() => ui.RunAsync(async () =>
    {
        await using Fixture f = Fixture.Show(_env, []);
        f.Keyboard.OnPageGotFocus(f.View);
        f.Keyboard.OnWpfFocusChanged(f.Button);
        f.Window.RaiseDeactivated();
        f.Window.RaiseActivated();
        await IdleAsync();
        Assert.Empty(f.Restored);
    });

    [Fact]
    public Task No_restore_while_the_window_cannot_take_focus() => ui.RunAsync(async () =>
    {
        // A modal dialog runs, or a command opened another window: RestorePageFocus must not pull focus back.
        await using Fixture f = Fixture.Show(_env, []);
        f.CanTakeFocus = false;
        f.Keyboard.OnPageGotFocus(f.View);
        f.Window.RaiseDeactivated();
        f.Window.RaiseActivated();
        await IdleAsync();
        Assert.Empty(f.Restored);
        Assert.False(f.Keyboard.RestorePageFocus());
    });

    [Fact]
    public Task No_restore_without_a_visible_active_editor() => ui.RunAsync(async () =>
    {
        await using Fixture f = Fixture.Show(_env, []);
        f.View.Visibility = Visibility.Collapsed;
        Assert.False(f.Keyboard.RestorePageFocus());
        Assert.Empty(f.Restored);
    });

    [Fact]
    public Task Leaving_the_menu_bar_gives_the_page_the_focus_back_if_the_page_had_it_before() => ui.RunAsync(async () =>
    {
        await using Fixture f = Fixture.Show(_env, []);
        f.Keyboard.OnPageGotFocus(f.View);
        f.Keyboard.OnMenuFocusWithin(true); // Alt, F10, Alt+F or a click on the menu bar
        f.Keyboard.OnWpfFocusChanged(f.File);
        // Esc: WPF's menu first restores the element it had before, which is not the page.
        f.Keyboard.OnWpfFocusChanged(f.Button);
        f.Keyboard.OnMenuFocusWithin(false);
        await IdleAsync();
        Assert.Equal([f.View], f.Restored);
        Assert.False(TestWindows.ForegroundIsOurs());
    });

    [Fact]
    public Task Leaving_the_menu_bar_entered_from_a_wpf_element_does_not_move_focus_to_the_page() => ui.RunAsync(async () =>
    {
        await using Fixture f = Fixture.Show(_env, []);
        f.Keyboard.OnWpfFocusChanged(f.Button);
        f.Keyboard.OnMenuFocusWithin(true);
        f.Keyboard.OnMenuFocusWithin(false);
        await IdleAsync();
        Assert.Empty(f.Restored);
    });

    [Fact]
    public Task One_Esc_in_a_menu_entered_from_the_page_closes_it_and_gives_the_page_the_focus_back() => ui.RunAsync(async () =>
    {
        // Owner keyboard check (folio-72m.36): Alt+F, Esc closed the submenu but left File focused in menu mode, and
        // the next key reopened File. The Esc is routed through the menu as a real key event would be.
        await using Fixture f = Fixture.Show(_env, []);
        f.Keyboard.OnPageGotFocus(f.View);
        f.Keyboard.OnMenuFocusWithin(true);
        f.File.IsSubmenuOpen = true;

        bool handled = PressEscape(f.File);

        Assert.True(handled, "Esc is taken by the keyboard, not left to WPF's menu");
        Assert.False(f.File.IsSubmenuOpen);
        Assert.Equal([f.View], f.Restored);

        // The menu losing focus afterwards does not restore a second time.
        f.Keyboard.OnMenuFocusWithin(false);
        await IdleAsync();
        Assert.Equal([f.View], f.Restored);
        Assert.False(TestWindows.ForegroundIsOurs());
    });

    [Fact]
    public Task The_keyboard_goes_along_with_the_shown_tab_only_if_the_page_or_nothing_had_it() => ui.RunAsync(async () =>
    {
        await using Fixture f = Fixture.Show(_env, []);

        // Nothing in the window has the keyboard: the first tab takes it, a change of tabs does not.
        Assert.True(f.Keyboard.FollowsTheTab(fromNoTab: true));
        Assert.False(f.Keyboard.FollowsTheTab(fromNoTab: false));

        // The page had it: typing after New File must not go on in the document that was left (folio-uli7).
        f.Keyboard.OnPageGotFocus(f.View);
        Assert.True(f.Keyboard.FollowsTheTab(fromNoTab: false));
        Assert.True(f.Keyboard.MoveToActivePage());
        Assert.Equal([f.View], f.Restored);

        // The folder tree, a tab header or a panel keeps it.
        f.Keyboard.OnWpfFocusChanged(f.Button);
        Assert.False(f.Keyboard.FollowsTheTab(fromNoTab: false));

        // A window that is not active takes no focus.
        f.Keyboard.OnPageGotFocus(f.View);
        f.CanTakeFocus = false;
        Assert.False(f.Keyboard.MoveToActivePage());
        Assert.Single(f.Restored);
        Assert.False(TestWindows.ForegroundIsOurs());
    });

    [Fact]
    public Task The_box_for_early_keys_takes_the_keyboard_in_place_of_the_page_and_counts_as_the_page() => ui.RunAsync(async () =>
    {
        await using Fixture f = Fixture.Show(_env, []);
        var box = new EarlyKeysBox { Visibility = Visibility.Visible };
        ((Panel)f.Window.Content).Children.Insert(0, box);
        f.Window.UpdateLayout();
        f.Keyboard.StandIn = () => box;

        Assert.True(f.Keyboard.RestorePageFocus());
        Assert.Same(box, FocusManager.GetFocusedElement(f.Window));

        f.Keyboard.OnWpfFocusChanged(f.Button);
        f.Keyboard.OnWpfFocusChanged(box);
        Assert.True(f.Keyboard.PageHadFocus); // so the keyboard follows to the next tab

        // The page is asked to take the keyboard from a box that has it, and only then (with real keys: KeyboardFollowsTabTests).
        int restored = f.Restored.Count;
        Assert.Equal(box.IsKeyboardFocused, f.Keyboard.PassToPage(box));
        f.CanTakeFocus = false;
        Assert.False(f.Keyboard.PassToPage(box));
        f.CanTakeFocus = true;
        Assert.False(f.Keyboard.PassToPage(new EarlyKeysBox()));
        Assert.Equal(restored + (box.IsKeyboardFocused ? 1 : 0), f.Restored.Count);

        // Hidden, as after a failure: the page.
        box.Visibility = Visibility.Collapsed;
        FocusManager.SetFocusedElement(f.Window, f.Button);
        Assert.True(f.Keyboard.RestorePageFocus());
        Assert.NotSame(box, FocusManager.GetFocusedElement(f.Window));
        Assert.False(TestWindows.ForegroundIsOurs());
    });

    [Fact]
    public Task Esc_in_a_menu_entered_from_a_wpf_element_is_left_to_wpf() => ui.RunAsync(async () =>
    {
        await using Fixture f = Fixture.Show(_env, []);
        f.Keyboard.OnWpfFocusChanged(f.Button);
        f.Keyboard.OnMenuFocusWithin(true);
        f.File.IsSubmenuOpen = true;

        Assert.False(PressEscape(f.File));
        Assert.Empty(f.Restored);

        // Nor while the window cannot take focus (a dialog runs): WPF's own Esc applies.
        f.Keyboard.OnPageGotFocus(f.View);
        f.Keyboard.OnMenuFocusWithin(true);
        f.CanTakeFocus = false;
        Assert.False(PressEscape(f.File));
        Assert.Empty(f.Restored);
        await Task.Yield();
    });

    [Fact]
    public Task Top_level_access_keys_come_from_the_menu_headers() => ui.RunAsync(async () =>
    {
        await Task.Yield();
        var menu = (Menu)System.Windows.Markup.XamlReader.Parse(
            "<Menu xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>" +
            "<MenuItem Header='_File'><MenuItem Header='_Open'/></MenuItem><MenuItem Header='_View'/><MenuItem Header='No key'/>" +
            "<Separator/><MenuItem Header='_Window'/></Menu>");
        Assert.Equal(['F', 'V', 'W'], EditorKeyboard.TopLevelAccessKeys(menu).Order());
    });

    /// <summary>Raises a routed Esc (preview, then bubbling) on <paramref name="target"/>; returns whether it was handled.</summary>
    private static bool PressEscape(UIElement target)
    {
        PresentationSource source = PresentationSource.FromVisual(target) ?? throw new InvalidOperationException("not in a window");
        var preview = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Escape) { RoutedEvent = UIElement.PreviewKeyDownEvent };
        target.RaiseEvent(preview);
        return preview.Handled;
    }

    private static async Task IdleAsync() =>
        await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

    /// <summary>A window whose activation events a test can raise without activating it.</summary>
    private sealed class ActivationWindow : Window
    {
        public void RaiseActivated() => OnActivated(EventArgs.Empty);

        public void RaiseDeactivated() => OnDeactivated(EventArgs.Empty);
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private Fixture(ActivationWindow window, Menu menu, MenuItem file, Button button, EditorWebView view, EditorKeyboard keyboard)
        {
            Window = window;
            Menu = menu;
            File = file;
            Button = button;
            View = view;
            Keyboard = keyboard;
        }

        public ActivationWindow Window { get; }

        public Menu Menu { get; }

        public MenuItem File { get; }

        public Button Button { get; }

        public EditorWebView View { get; }

        public EditorKeyboard Keyboard { get; }

        /// <summary>The view's host window element (what WPF focuses for the page).</summary>
        public IInputElement HostWindow => (IInputElement)View.Child;

        public int ViewClicks { get; private set; }

        public bool CanTakeFocus { get; set; } = true;

        public List<EditorWebView> Restored { get; } = [];

        public static Fixture Show(TestEnvironment env, string[] gestures)
        {
            var file = new MenuItem { Header = "_File" };
            file.Items.Add(new MenuItem { Header = "_Open" });
            var viewItem = new MenuItem { Header = "_View" };
            var window = new MenuItem { Header = "_Window" };
            var menu = new Menu();
            menu.Items.Add(file);
            menu.Items.Add(viewItem);
            menu.Items.Add(window);
            var button = new Button { Content = "Tab header stand-in" };
            // Never initialized: no page, so FocusPage only moves WPF focus and posts to a missing controller.
            var view = new EditorWebView(env.Environment, new EditorWebViewOptions { Hello = (_, _) => throw new InvalidOperationException() });
            var panel = new DockPanel();
            DockPanel.SetDock(menu, Dock.Top);
            DockPanel.SetDock(button, Dock.Top);
            panel.Children.Add(menu);
            panel.Children.Add(button);
            panel.Children.Add(view);
            var w = TestWindows.MakeNonActivating(new ActivationWindow { Width = 600, Height = 400, WindowStyle = WindowStyle.None, Content = panel });
            w.Show();
            var keyboard = new EditorKeyboard(w, () => view);
            var fixture = new Fixture(w, menu, file, button, view, keyboard);
            viewItem.Click += (_, _) => fixture.ViewClicks++;
            keyboard.Configure(menu, gestures);
            keyboard.Attach(view);
            keyboard.CanTakeFocus = () => fixture.CanTakeFocus;
            keyboard.FocusRestored += v => fixture.Restored.Add(v);
            return fixture;
        }

        public async ValueTask DisposeAsync()
        {
            Keyboard.Dispose();
            await View.DisposeAsync();
            Window.Close();
        }
    }
}
