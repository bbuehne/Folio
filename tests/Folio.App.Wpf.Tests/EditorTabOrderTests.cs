using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;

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
        Assert.Equal(2, f.Entered);
        Assert.False(TestWindows.ForegroundIsOurs());
    });

    [Fact]
    public Task Tab_from_the_tab_header_enters_the_page_and_shift_tab_from_below_does_too() => ui.RunAsync(async () =>
    {
        await using Fixture f = await Fixture.ShowAsync(_env);

        Assert.True(f.Header.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)));
        Assert.Equal(1, f.Entered);

        Assert.True(f.After.MoveFocus(new TraversalRequest(FocusNavigationDirection.Previous)));
        Assert.Equal(2, f.Entered);
        Assert.False(TestWindows.ForegroundIsOurs());
    });

    private sealed class Fixture : IAsyncDisposable
    {
        private Fixture(Window window, TabItem header, EditorWebView view, Button after)
        {
            Window = window;
            Header = header;
            View = view;
            After = after;
            Host.FocusEntered += () => Entered++;
        }

        public Window Window { get; }

        public TabItem Header { get; }

        public EditorWebView View { get; }

        public Button After { get; }

        /// <summary>The view's host window element (what WPF focuses for the page).</summary>
        public WebViewHostWindow Host => (WebViewHostWindow)View.Child;

        /// <summary>How often navigation handed the keyboard to the page.</summary>
        public int Entered { get; private set; }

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
