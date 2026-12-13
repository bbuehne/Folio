using System.Runtime.InteropServices;
using System.Windows;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// Focus between WPF and a real editor page (ADR 0136), in a window that is never activated. What these tests show:
/// Win32 focus arriving on the host window, and <see cref="EditorWebView.FocusPage"/>, give the page focus
/// (<c>document.hasFocus()</c>) on the ADR 0135 thread layout, and the page's focus is reported back to the UI thread.
/// What they cannot show: the focus WPF restores when a real window is reactivated, and real keys (CDP-dispatched
/// and posted key messages do not raise <c>AcceleratorKeyPressed</c>; checked while writing ADR 0136).
/// </summary>
public sealed class EditorFocusTests(WpfUiThread ui) : IDisposable
{
    private const int WmSetFocus = 0x0007;
    private const int WmParentNotify = 0x0210;

    private readonly TestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    [Fact]
    public Task Win32_focus_landing_on_the_host_window_is_passed_to_the_page() => ui.RunAsync(async () =>
    {
        // On reactivation Windows/WPF can restore focus to the host window itself, which takes no input (folio-72m.36).
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, "# focus\n");
        await h.WaitForOpenAsync(1);
        var gotFocus = new EventLog<bool>();
        h.Editor.PageGotFocus += _ => gotFocus.Add(ui.Dispatcher.CheckAccess());
        Assert.False((await h.EvaluateAsync("document.hasFocus()")).GetBoolean());

        SendMessage(h.Editor.HostWindowHandle, WmSetFocus, 0, 0);

        Assert.True(await gotFocus.WaitForAsync(_ => true, EditorHarness.Timeout, "PageGotFocus"), "PageGotFocus is raised on the UI thread");
        await WaitForPageFocusAsync(h);
        Assert.False(TestWindows.ForegroundIsOurs());
    });

    [Fact]
    public Task FocusPage_gives_the_page_the_keyboard() => ui.RunAsync(async () =>
    {
        // What EditorKeyboard.RestorePageFocus calls after the palette, a dialog or the menu bar had the keyboard.
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, "# focus\n");
        await h.WaitForOpenAsync(1);
        Assert.False((await h.EvaluateAsync("document.hasFocus()")).GetBoolean());

        h.Editor.FocusPage();

        await WaitForPageFocusAsync(h);
        Assert.False(TestWindows.ForegroundIsOurs());
    });

    [Fact]
    public Task Tab_into_the_host_window_gives_the_page_the_keyboard() => ui.RunAsync(async () =>
    {
        // WPF's Tab navigation calls TabInto on an HwndHost and skips it when that returns false (folio-1nw, CI run 49069739111).
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, "# focus\n");
        await h.WaitForOpenAsync(1);
        Assert.False((await h.EvaluateAsync("document.hasFocus()")).GetBoolean());

        Assert.True(((System.Windows.Interop.IKeyboardInputSink)h.Editor.Child).TabInto(
            new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.First)));

        await WaitForPageFocusAsync(h);
        Assert.False(TestWindows.ForegroundIsOurs());
    });

    [Fact]
    public Task Mouse_presses_over_the_browser_are_counted_for_the_lone_alt_rule() => ui.RunAsync(async () =>
    {
        var host = new WebViewHostWindow();
        var window = TestWindows.MakeNonActivating(new Window { Width = 200, Height = 100, WindowStyle = WindowStyle.None, Content = host });
        window.Show();
        try
        {
            nint hwnd = await host.Built;
            Assert.Equal(0, host.PointerDowns);
            SendMessage(hwnd, WmParentNotify, 0x0201, 0); // WM_LBUTTONDOWN
            SendMessage(hwnd, WmParentNotify, 0x0246, 0); // WM_POINTERDOWN
            SendMessage(hwnd, WmParentNotify, 0x0001, 0); // WM_CREATE of a child: not a press
            SendMessage(hwnd, WmParentNotify, 0x0202, 0); // WM_LBUTTONUP: not a press
            Assert.Equal(2, host.PointerDowns);
        }
        finally
        {
            window.Close();
        }
    });

    private static async Task WaitForPageFocusAsync(EditorHarness h)
    {
        var deadline = DateTime.UtcNow + EditorHarness.Timeout;
        while (!(await h.EvaluateAsync("document.hasFocus()")).GetBoolean())
        {
            Assert.True(DateTime.UtcNow < deadline, "the page never got focus");
            await Task.Delay(50);
        }
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint hwnd, int message, nint wParam, nint lParam);
}
