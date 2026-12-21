using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// Tab and Shift+Tab into the editor page (folio-1nw, CI run 49069739111). WPF's tab navigation calls
/// <see cref="IKeyboardInputSink.TabInto"/> on an <see cref="HwndHost"/> and goes on to the next element when it returns
/// false, which is what <see cref="HwndHost"/> returns by default. So Tab went from the tab header to the status bar.
/// These tests run WPF's own navigation (<see cref="UIElement.MoveFocus"/>) in a never-activated window, with the same
/// layout as the shell: a tab control whose selected content holds the editor, then a button below. A never-activated window
/// cannot take WPF keyboard focus (<c>Focus()</c> returns false). So each test checks that navigation entered the host
/// (<see cref="WebViewHostWindow.FocusEntered"/>, which hands the keyboard to the browser) rather than where WPF focus ended
/// up. No page is needed: the host window exists once the view is shown.
/// </summary>
public sealed class EditorTabOrderTests(WpfUiThread ui) : IDisposable
{
    private readonly TestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    [Fact]
    public Task The_host_window_accepts_tab_into_from_either_end() => ui.RunAsync(async () =>
    {
        await using Fixture f = await Fixture.ShowAsync(_env);
        IKeyboardInputSink sink = f.Host;
        Assert.True(sink.TabInto(new TraversalRequest(FocusNavigationDirection.First)));
        Assert.True(sink.TabInto(new TraversalRequest(FocusNavigationDirection.Last)));
        Assert.Equal([CoreWebView2MoveFocusReason.Next, CoreWebView2MoveFocusReason.Previous], f.Entered);
        Assert.False(TestWindows.ForegroundIsOurs());
    });

    [Fact]
    public Task Tab_from_the_tab_header_enters_the_page_at_its_first_element_and_shift_tab_from_below_at_its_last() => ui.RunAsync(async () =>
    {
        // WPF's own navigation: Next reaches the host as TabInto(First), Previous as TabInto(Last) (folio-hi5).
        await using Fixture f = await Fixture.ShowAsync(_env);

        Assert.True(f.Header.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)));
        Assert.Equal([CoreWebView2MoveFocusReason.Next], f.Entered);

        Assert.True(f.After.MoveFocus(new TraversalRequest(FocusNavigationDirection.Previous)));
        Assert.Equal([CoreWebView2MoveFocusReason.Next, CoreWebView2MoveFocusReason.Previous], f.Entered);
        Assert.False(TestWindows.ForegroundIsOurs());
    });

    [Theory]
    [InlineData(FocusNavigationDirection.First, CoreWebView2MoveFocusReason.Next)]
    [InlineData(FocusNavigationDirection.Next, CoreWebView2MoveFocusReason.Next)]
    [InlineData(FocusNavigationDirection.Last, CoreWebView2MoveFocusReason.Previous)]
    [InlineData(FocusNavigationDirection.Previous, CoreWebView2MoveFocusReason.Previous)]
    [InlineData(FocusNavigationDirection.Left, CoreWebView2MoveFocusReason.Programmatic)]
    [InlineData(FocusNavigationDirection.Right, CoreWebView2MoveFocusReason.Programmatic)]
    [InlineData(FocusNavigationDirection.Up, CoreWebView2MoveFocusReason.Programmatic)]
    [InlineData(FocusNavigationDirection.Down, CoreWebView2MoveFocusReason.Programmatic)]
    public void Tab_into_maps_the_traversal_direction_to_a_move_focus_reason(FocusNavigationDirection direction, CoreWebView2MoveFocusReason expected)
    {
        // Window-free: the mapping alone. Tab gives the page's first element, Shift+Tab its last, an arrow key the last-focused one.
        Assert.Equal(expected, WebViewHostWindow.TabIntoReason(direction));
    }

    [Fact]
    public Task Win32_focus_on_the_host_window_still_restores_the_last_focused_element() => ui.RunAsync(async () =>
    {
        // Focus restored on reactivation lands on the host window itself (folio-72m.36): not Tab, so the page element that
        // had the keyboard last (ADR 0136). FocusPage (F6, palette and dialog closing) calls MoveFocus(Programmatic) itself.
        await using Fixture f = await Fixture.ShowAsync(_env);
        SendMessage(f.Host.Handle, WmSetFocus, 0, 0);
        Assert.Equal([CoreWebView2MoveFocusReason.Programmatic], f.Entered);
        Assert.False(TestWindows.ForegroundIsOurs());
    });

    private const int WmSetFocus = 0x0007;

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint hwnd, int message, nint wParam, nint lParam);

    private sealed class Fixture : IAsyncDisposable
    {
        private Fixture(Window window, TabItem header, EditorWebView view, Button after)
        {
            Window = window;
            Header = header;
            View = view;
            After = after;
            Host.FocusEntered += Entered.Add;
        }

        public Window Window { get; }

        public TabItem Header { get; }

        public EditorWebView View { get; }

        public Button After { get; }

        /// <summary>The view's host window element (what WPF focuses for the page).</summary>
        public WebViewHostWindow Host => (WebViewHostWindow)View.Child;

        /// <summary>Each time navigation handed the keyboard to the page, with the <c>MoveFocus</c> reason it asked for.</summary>
        public List<CoreWebView2MoveFocusReason> Entered { get; } = [];

        public static async Task<Fixture> ShowAsync(TestEnvironment env)
        {
            // Never initialized: no page, so entering only raises FocusEntered and posts to a missing controller.
            var view = new EditorWebView(env.Environment, new EditorWebViewOptions { Hello = (_, _) => throw new InvalidOperationException() });
            var header = new TabItem { Header = "notes.md", Content = view };
            var tabs = new TabControl { Height = 250 };
            tabs.Items.Add(header);
            tabs.SelectedIndex = 0;
            var after = new Button { Content = "Status bar stand-in" };
            var panel = new DockPanel();
            DockPanel.SetDock(after, Dock.Bottom);
            panel.Children.Add(after);
            panel.Children.Add(tabs);
            Window window = TestWindows.MakeNonActivating(new Window { Width = 400, Height = 400, WindowStyle = WindowStyle.None, Content = panel });
            window.Show();
            await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
            return new Fixture(window, header, view, after);
        }

        public async ValueTask DisposeAsync()
        {
            await View.DisposeAsync();
            Window.Close();
        }
    }
}
