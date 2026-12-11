using System.Windows;
using System.Windows.Interop;
using Folio.App.Wpf.Interop;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.Core.CommandLine;
using Folio.Core.Session;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The decisions behind "a primary folio mcp started never takes the foreground" (folio-cat, ADR 0714 amendment), and the
/// window mechanics on real HWNDs of this test process. None of these windows can take the foreground: they are shown
/// with <c>ShowActivated = false</c> and carry <c>WS_EX_NOACTIVATE</c> whenever they are shown, and nothing here sends
/// them input. Whether a real Folio started by folio mcp keeps the person's foreground is checked end to end by
/// <c>Folio.UiTests.QuietStartFocusTests</c>.
/// </summary>
public sealed class QuietStartTests
{

    [Theory]
    [InlineData(QuietStart.WmMouseActivate, 0, false, true)] // a click anywhere on the window
    [InlineData(QuietStart.WmNcLButtonDown, 2, false, true)] // the title bar
    [InlineData(QuietStart.WmNcRButtonDown, 2, false, true)]
    [InlineData(QuietStart.WmLButtonDown, 1, false, true)] // the WPF client area
    [InlineData(QuietStart.WmRButtonDown, 2, false, true)]
    [InlineData(QuietStart.WmMButtonDown, 16, false, true)]
    [InlineData(QuietStart.WmParentNotify, QuietStart.WmLButtonDown, false, true)] // a click in a child window (WebView2 host)
    [InlineData(QuietStart.WmParentNotify, 0x0001, false, false)] // WM_CREATE of a child: Folio's own doing
    [InlineData(QuietStart.WmActivate, 1, true, true)] // became active as the foreground window: taskbar, Alt+Tab
    [InlineData(QuietStart.WmActivate, 2, true, true)] // WA_CLICKACTIVE
    [InlineData(QuietStart.WmActivate, 1, false, false)] // active inside Folio while another app keeps the foreground
    [InlineData(QuietStart.WmActivate, 0, true, false)] // deactivated
    [InlineData(0x0007, 0, true, false)] // WM_SETFOCUS (a WebView2 editor focusing itself)
    [InlineData(0x0018, 1, false, false)] // WM_SHOWWINDOW
    [InlineData(0x0005, 0, false, false)] // WM_SIZE
    public void Only_the_persons_reaching_for_a_window_ends_the_quiet_start(int message, int wParam, bool foreground, bool ends)
    {
        Assert.Equal(ends, QuietStart.EndsOn(message, wParam, foreground));
    }

    [Fact]
    public void A_quiet_window_gets_the_no_activate_style_and_keeps_its_taskbar_button()
    {
        const long caption = 0x00000100; // WS_EX_WINDOWEDGE, as a style that must survive

        Assert.Equal(caption | NativeMethods.WsExNoActivate | QuietStart.WsExAppWindow, QuietStart.QuietStyle(caption, ownTaskbarButton: true));
        Assert.Equal(caption | NativeMethods.WsExNoActivate, QuietStart.QuietStyle(caption, ownTaskbarButton: false));
    }

    [Theory]
    [InlineData(true, false, false)] // a normal start: shown as it is, activated
    [InlineData(true, true, false)] // ... also when maximized (WPF shows it maximized and active)
    [InlineData(false, false, false)] // quiet, normal size
    [InlineData(false, true, true)] // quiet and maximized: WPF refuses that Show, so normal first, then maximized (quietly)
    public void Show_maximizes_after_showing_only_a_window_that_must_not_activate(bool showActivated, bool maximized, bool maximizeAfterShow)
    {
        Assert.Equal(maximizeAfterShow, ShellActivation.PlanShow(showActivated, maximized).MaximizeAfterShow);
    }

    [Fact]
    public async Task A_normal_start_is_not_quiet_and_a_quiet_start_is_until_it_ends()
    {
        // Program configures no-activate mode only for tests; this test process runs Folio's code without it.
        Assert.False(ShellActivation.NoActivate);
        Assert.Null(ShellActivation.CurrentQuietStart);
        Assert.False(ShellActivation.IsQuiet);

        var quiet = new QuietStart();
        Assert.True(quiet.IsActive);
        quiet.End("test");
        Assert.False(quiet.IsActive);
        Assert.Equal("test", await quiet.Ended);
        quiet.End("again"); // idempotent: the first reason stays
        Assert.Equal("test", await quiet.Ended);
    }

    [Fact]
    public void A_tracked_window_is_shown_without_activation_and_the_style_comes_off_when_the_quiet_start_ends()
    {
        Sta.Run(() =>
        {
            var quiet = new QuietStart();
            var window = new Window
            {
                Width = 300,
                Height = 200,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -32000,
                Top = -32000,
                Title = "Folio quiet start test",
            };
            quiet.Track(window);
            Assert.False(window.ShowActivated);

            window.Show();
            try
            {
                nint hwnd = new WindowInteropHelper(window).Handle;
                long style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GwlExStyle);
                Assert.True(TestWindows.IsShown(hwnd));
                Assert.NotEqual(0, style & NativeMethods.WsExNoActivate);
                Assert.Equal(0, style & QuietStart.WsExAppWindow); // ShowInTaskbar = false: no taskbar button to keep
                Assert.Equal([hwnd], quiet.StyledWindows);
                Assert.False(window.IsActive);
                Assert.False(TestWindows.ForegroundIsOurs());

                quiet.End("the person clicked a Folio window");

                Assert.Equal(0, NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GwlExStyle) & NativeMethods.WsExNoActivate);
                Assert.Empty(quiet.StyledWindows);
                Assert.True(quiet.Ended.IsCompletedSuccessfully);
                Assert.True(TestWindows.IsShown(hwnd));

                // After the end a window is shown as on any start: Track leaves it alone (it is not shown here, because
                // a window allowed to activate could take the foreground).
                var later = new Window();
                quiet.Track(later);
                Assert.True(later.ShowActivated);
                later.Close();
            }
            finally
            {
                window.Close();
            }

            Assert.False(TestWindows.ForegroundIsOurs());
        });
    }

    [Fact]
    public void A_tracked_window_that_closes_is_forgotten()
    {
        Sta.Run(() =>
        {
            var quiet = new QuietStart();
            var window = new Window { Width = 200, Height = 100, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000 };
            quiet.Track(window);
            window.Show();
            Assert.Single(quiet.StyledWindows);

            window.Close();

            Assert.Empty(quiet.StyledWindows);
            quiet.End("done"); // nothing left to touch
        });
    }

    /// <summary>
    /// Setting WindowState to Maximized activates a window within its thread even with WS_EX_NOACTIVATE (a process allowed to
    /// set the foreground then takes it). The quiet maximize does not. Placed on the test monitor (ADR 0377): a maximized
    /// window fills the monitor it is on.
    /// </summary>
    [Fact]
    public void A_window_that_must_not_activate_is_maximized_without_activation()
    {
        PlacementRect area = TestArea();
        Sta.Run(() =>
        {
            Window window = OnTestMonitor(area, "Folio quiet maximize test");
            window.WindowState = WindowState.Maximized; // as session restore sets it before Show (ADR 0102)
            ShellActivation.Show(window); // ShowActivated is false: shown normal, then maximized quietly
            try
            {
                Assert.Equal(WindowState.Maximized, window.WindowState);
                Assert.True(TestWindows.IsShown(new WindowInteropHelper(window).Handle));
                Assert.False(window.IsActive);
                Assert.False(TestWindows.ForegroundIsOurs());
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>
    /// ADR 0714's minimized path (left unverified there): a display command restores a minimized window with
    /// SW_SHOWNOACTIVATE. The window comes back in its previous state, maximized included, and does not activate.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_minimized_window_is_restored_to_its_previous_state_without_activation(bool wasMaximized)
    {
        PlacementRect area = TestArea();
        Sta.Run(() =>
        {
            Window window = OnTestMonitor(area, "Folio minimized restore test");
            window.Show();
            try
            {
                nint hwnd = new WindowInteropHelper(window).Handle;
                if (wasMaximized)
                {
                    ShellActivation.MaximizeWithoutActivation(window);
                    Assert.Equal(WindowState.Maximized, window.WindowState);
                }

                NativeMethods.ShowWindow(hwnd, NativeMethods.SwShowMinNoActive);
                Assert.Equal(WindowState.Minimized, window.WindowState);
                Assert.False(window.IsActive);

                ShellActivation.RestoreWithoutActivation(window);

                Assert.Equal(wasMaximized ? WindowState.Maximized : WindowState.Normal, window.WindowState);
                Assert.True(TestWindows.IsShown(hwnd));
                Assert.False(window.IsActive);
                Assert.False(TestWindows.ForegroundIsOurs());
            }
            finally
            {
                window.Close();
            }
        });
    }

    private static PlacementRect TestArea() =>
        TestMonitor.Choose(TestMonitor.HarnessDefault, MonitorInterop.GetWorkAreasInDevicePixels())
        ?? throw new InvalidOperationException("No monitor found.");

    /// <summary>A window that cannot activate (TestWindows), moved onto the test monitor before it is first shown.</summary>
    private static Window OnTestMonitor(PlacementRect area, string title)
    {
        Window window = TestWindows.MakeNonActivating(new Window { Width = 400, Height = 300, Title = title });
        window.Left = double.NaN; // no position of its own, as ShellActivation places test windows
        window.Top = double.NaN;
        window.SourceInitialized += (_, _) => NativeMethods.SetWindowPos(
            new WindowInteropHelper(window).Handle, 0, (int)(area.Left + 40), (int)(area.Top + 40), 0, 0,
            NativeMethods.SwpNoSize | NativeMethods.SwpNoZOrder | NativeMethods.SwpNoActivate);
        return window;
    }
}
