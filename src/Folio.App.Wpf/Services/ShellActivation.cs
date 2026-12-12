using System.Windows;
using System.Windows.Interop;
using Folio.App.Wpf.Interop;
using Folio.Core.CommandLine;
using Folio.Core.Session;

namespace Folio.App.Wpf.Services;

/// <summary>
/// Whether this process may take the foreground (ADR 0114). Set once at startup from
/// <see cref="Folio.Core.CommandLine.AutomationLaunchPolicy.NoActivate"/>; in no-activate mode (automation, UI tests)
/// windows and dialogs are shown without activation and are never activated, so test runs do not steal the keyboard
/// from the person at the machine.
/// </summary>
internal static class ShellActivation
{
    public static bool NoActivate { get; private set; }

    /// <summary>The <see cref="TestMonitor.EnvironmentVariable"/> value; used only in no-activate mode (ADR 0377).</summary>
    public static string? TestMonitorValue { get; private set; }

    public static void Configure(bool noActivate, string? testMonitor = null)
    {
        NoActivate = noActivate;
        TestMonitorValue = noActivate ? testMonitor : null;
    }

    /// <summary>The quiet start of a primary started by <c>folio mcp</c> (<see cref="Services.QuietStart"/>), or null.</summary>
    public static QuietStart? CurrentQuietStart { get; private set; }

    /// <summary>
    /// True while nothing may take the foreground: always in no-activate mode (ADR 0114), and during a quiet start
    /// (folio-cat). Then windows are shown without activation, <see cref="MainWindow"/> is never activated, minimized windows
    /// are restored with SW_SHOWNOACTIVATE and errors use the shell's own dialog (a MessageBox always activates).
    /// </summary>
    public static bool IsQuiet => NoActivate || CurrentQuietStart is { IsActive: true };

    /// <summary>
    /// Starts the quiet start (PrimaryShell, before any window exists). Not used in no-activate mode, which is stricter.
    /// <paramref name="testMonitor"/>: the <see cref="TestMonitor.EnvironmentVariable"/> value, passed only with an
    /// overridden data directory, so the focus test's windows open on the test monitor (ADR 0377) although that test
    /// does not use no-activate mode; a real profile never passes it.
    /// </summary>
    public static void BeginQuietStart(QuietStart quietStart, string? testMonitor)
    {
        ArgumentNullException.ThrowIfNull(quietStart);
        CurrentQuietStart = quietStart;
        TestMonitorValue ??= testMonitor;
    }

    /// <summary>Ends the quiet start, if any (the person launched Folio). UI thread.</summary>
    public static void EndQuietStart(string reason) => CurrentQuietStart?.End(reason);

    /// <summary>Prepares a window before its first Show/ShowDialog.</summary>
    public static void PrepareToShow(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (!NoActivate && CurrentQuietStart is { IsActive: true } quietStart)
        {
            quietStart.Track(window);
            PlaceOnTestMonitor(window);
            return;
        }

        if (NoActivate)
        {
            window.ShowActivated = false;
            // ShowActivated only covers Show(). When a tab's WebView2 editor appears, WebView2 focuses its own child
            // window, which activates the top-level window and takes the foreground from the person at the machine
            // (seen 2026-12-10: every UI-test Folio became the foreground as a file opened). WS_EX_NOACTIVATE stops
            // that, as TestWindows.MakeNonActivating already does for in-process test windows.
            if (new WindowInteropHelper(window).Handle is var hwnd and not 0)
            {
                ApplyNoActivateStyle(hwnd);
            }
            else
            {
                window.SourceInitialized += (_, _) => ApplyNoActivateStyle(new WindowInteropHelper(window).Handle);
            }

            PlaceOnTestMonitor(window);
        }
    }

    /// <summary>
    /// In no-activate mode with <see cref="TestMonitor.EnvironmentVariable"/> set (ADR 0377), a window with no owner and
    /// no position of its own (a new window, or one Windows or WPF would centre on the primary screen) is centred on the
    /// chosen monitor instead, before it is first shown. Windows placed explicitly (session restore, tab tear-off,
    /// owned dialogs centred on their owner) keep their position.
    /// </summary>
    private static void PlaceOnTestMonitor(Window window)
    {
        if (TestMonitorValue is null || window.Owner is not null)
        {
            return;
        }

        bool unplaced = window.WindowStartupLocation == WindowStartupLocation.CenterScreen
            || (window.WindowStartupLocation == WindowStartupLocation.Manual && (double.IsNaN(window.Left) || double.IsNaN(window.Top)));
        if (!unplaced || new WindowInteropHelper(window).Handle != 0)
        {
            return;
        }

        if (TestMonitor.Choose(TestMonitorValue, MonitorInterop.GetWorkAreasInDevicePixels()) is not { } area)
        {
            return;
        }

        // Manual with no Left/Top keeps WPF from re-centring on the primary screen after the move below.
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.SourceInitialized += (_, _) => MoveInto(new WindowInteropHelper(window).Handle, area);
    }

    private static void MoveInto(nint hwnd, PlacementRect area)
    {
        if (hwnd == 0 || !NativeMethods.GetWindowRectangle(hwnd, out NativeMethods.WindowRect rect))
        {
            return;
        }

        (double left, double top) = TestMonitor.CentreIn(area, rect.Right - rect.Left, rect.Bottom - rect.Top);
        NativeMethods.SetWindowPos(hwnd, 0, (int)Math.Round(left), (int)Math.Round(top), 0, 0,
            NativeMethods.SwpNoSize | NativeMethods.SwpNoZOrder | NativeMethods.SwpNoActivate);
    }

    private static void ApplyNoActivateStyle(nint hwnd)
    {
        long style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GwlExStyle);
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GwlExStyle, (nint)(style | NativeMethods.WsExNoActivate));
        WatchActivation(hwnd);
    }

    // ---- The single choke point for activation (folio-8gx.7) ----------------------------------------------------------
    // Every call in the shell that could give a Folio window the foreground goes through here, so no-activate mode (ADR 0114)
    // and a quiet start (folio-cat) are honoured in one place. Code outside this class must not call Window.Activate,
    // AllowSetForegroundWindow or MessageBox.Show directly (checked by ActivationChokePointTests).

    /// <summary>Whether <see cref="AllowForegroundFor(int, bool, Func{int, bool})"/> let the other process take the foreground.</summary>
    internal enum ForegroundGrant
    {
        /// <summary>Not asked: nothing may take the foreground (no-activate mode, a quiet start).</summary>
        Skipped,
        Granted,
        Failed,
    }

    /// <summary>
    /// Activates <paramref name="window"/> (brings it to the foreground) unless nothing may take the foreground
    /// (<see cref="IsQuiet"/>). Returns whether it was activated; a caller that keeps track of the window in use records it
    /// itself when this returns false. UI thread.
    /// </summary>
    public static bool TryActivate(Window window) => TryActivate(window, IsQuiet, static w => w.Activate());

    /// <summary>The decision behind <see cref="TryActivate(Window)"/>, with the activation passed in (tests). Pure apart from <paramref name="activate"/>.</summary>
    internal static bool TryActivate(Window window, bool quiet, Action<Window> activate)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(activate);
        if (quiet)
        {
            return false;
        }

        activate(window);
        return true;
    }

    /// <summary>
    /// A second launch handing its request to the primary lets the primary bring its window forward (Windows lets only the
    /// foreground process do that, ADR 0041); never in no-activate mode, where the primary must not take the foreground either.
    /// </summary>
    public static ForegroundGrant AllowForegroundFor(int processId) =>
        AllowForegroundFor(processId, IsQuiet, NativeMethods.AllowSetForegroundWindow);

    /// <summary>The decision behind <see cref="AllowForegroundFor(int)"/>, with the Win32 call passed in (tests).</summary>
    internal static ForegroundGrant AllowForegroundFor(int processId, bool quiet, Func<int, bool> allow)
    {
        ArgumentNullException.ThrowIfNull(allow);
        if (quiet)
        {
            return ForegroundGrant.Skipped;
        }

        return allow(processId) ? ForegroundGrant.Granted : ForegroundGrant.Failed;
    }

    /// <summary>
    /// Shows an error message. A MessageBox always activates, so when nothing may take the foreground (<see cref="IsQuiet"/>)
    /// the shell's own dialog (shown without activation, with an <c>OkButton</c> UI tests can press) is used instead.
    /// <paramref name="owner"/> is used only when it is loaded. UI thread.
    /// </summary>
    public static void ShowError(Window? owner, string title, string message)
    {
        if (IsQuiet)
        {
            Dialogs.ShellDialog.Show(owner, title, message, null, [new Dialogs.DialogButton("OK", "OkButton", true, IsDefault: true, IsCancel: true)]);
            return;
        }

        if (owner is { IsLoaded: true })
        {
            MessageBox.Show(owner, message, title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        else
        {
            MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Puts a maximized or minimized window back to its normal size (a tab move placing a window, ADR 0140). Setting
    /// <see cref="Window.WindowState"/> (SW_RESTORE) activates the window; when nothing may take the foreground the
    /// placement is changed with SW_SHOWNOACTIVATE instead, which restores without activating. UI thread.
    /// </summary>
    public static void RestoreToNormal(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window.WindowState == WindowState.Normal)
        {
            return;
        }

        nint hwnd = new WindowInteropHelper(window).Handle;
        if (IsQuiet && hwnd != 0)
        {
            var placement = new NativeMethods.WindowPlacementInfo { Length = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.WindowPlacementInfo>() };
            if (NativeMethods.GetWindowPlacement(hwnd, ref placement))
            {
                placement.Flags &= ~NativeMethods.WpfRestoreToMaximized;
                placement.ShowCmd = NativeMethods.SwShowNoActivate;
                if (NativeMethods.SetWindowPlacement(hwnd, placement))
                {
                    return;
                }
            }
        }

        window.WindowState = WindowState.Normal;
    }

    // ---- Diagnostics: a no-activate window that is activated anyway (folio-8gx.7) ---------------------------------------

    internal const int WmActivateMessage = 0x0006;
    internal const int WmActivateAppMessage = 0x001C;

    private static Action<string>? _activationReport;

    /// <summary>
    /// Where a no-activate window's activation is reported (Program: a warning in Folio's log). In no-activate mode every
    /// window prepared by <see cref="PrepareToShow"/> is watched: if it is activated anyway, the report names the message,
    /// the foreground window and the managed stack, so the cause of a foreground theft the UI tests' ForegroundGuard sees
    /// can be read from the test Folio's log (a stack of only the message loop means another process activated it).
    /// </summary>
    public static void ReportActivationsTo(Action<string> report) => _activationReport = report;

    /// <summary>What an activation message means for a no-activate window, or null when it is not an activation. Pure.</summary>
    internal static string? DescribeActivation(int message, nint wParam) => message switch
    {
        WmActivateAppMessage when wParam != 0 => "WM_ACTIVATEAPP (Folio became the foreground application)",
        WmActivateMessage when (wParam & 0xFFFF) == 2 => "WM_ACTIVATE (WA_CLICKACTIVE)",
        WmActivateMessage when (wParam & 0xFFFF) != 0 => "WM_ACTIVATE (WA_ACTIVE)",
        _ => null,
    };

    private static void WatchActivation(nint hwnd)
    {
        if (hwnd == 0)
        {
            return;
        }

        HwndSource.FromHwnd(hwnd)?.AddHook((IntPtr h, int message, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            if (_activationReport is { } report && DescribeActivation(message, wParam) is { } what)
            {
                report($"No-activate mode, yet window 0x{h:X} got {what}; foreground window 0x{NativeMethods.GetForegroundWindow():X}. Stack:{Environment.NewLine}{Environment.StackTrace}");
            }

            return IntPtr.Zero;
        });
    }

    /// <summary>
    /// Shows a top-level window. A window shown with <c>ShowActivated = false</c> (no-activate mode, a quiet start, a
    /// display command's new window) that should open maximized (session restore, ADR 0102) is shown normal and maximized
    /// right after: WPF refuses Show() when ShowActivated is false and WindowState is Maximized ("Cannot show Window when
    /// ShowActivated is false and WindowState is set to Maximized"). The maximize is <see cref="MaximizeWithoutActivation"/>:
    /// setting WindowState would activate the window within Folio (folio-cat).
    /// </summary>
    public static void Show(Window window)
    {
        PrepareToShow(window);
        bool maximizeAfterShow = PlanShow(window.ShowActivated, window.WindowState == WindowState.Maximized).MaximizeAfterShow;
        if (maximizeAfterShow)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Show();
        if (maximizeAfterShow)
        {
            MaximizeWithoutActivation(window);
        }
    }

    /// <summary>
    /// Maximizes a shown window without activating it. Setting <see cref="Window.WindowState"/> (SW_SHOWMAXIMIZED) always
    /// activates the window within Folio, even with WS_EX_NOACTIVATE (seen 2026-12-11, QuietStartTests); a process allowed to
    /// set the foreground then takes it. There is no maximize-without-activation ShowWindow command, so the window is
    /// minimized without activation with "restore to maximized" set, then restored with SW_SHOWNOACTIVATE, which brings it
    /// back maximized and leaves activation alone (folio-cat).
    /// </summary>
    internal static void MaximizeWithoutActivation(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        nint hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == 0 || window.WindowState == WindowState.Maximized)
        {
            return;
        }

        var placement = new NativeMethods.WindowPlacementInfo { Length = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.WindowPlacementInfo>() };
        if (!NativeMethods.GetWindowPlacement(hwnd, ref placement))
        {
            return;
        }

        placement.Flags |= NativeMethods.WpfRestoreToMaximized;
        placement.ShowCmd = NativeMethods.SwShowMinNoActive;
        if (NativeMethods.SetWindowPlacement(hwnd, placement))
        {
            NativeMethods.ShowWindow(hwnd, NativeMethods.SwShowNoActivate);
        }
    }

    /// <summary>How <see cref="Show"/> shows a window (pure; folio-cat).</summary>
    internal readonly record struct ShowPlan(bool MaximizeAfterShow);

    /// <summary>
    /// WPF refuses Show() for a maximized window with <c>ShowActivated = false</c>, so such a window is shown normal and
    /// maximized right after; a window that may activate is shown as it is.
    /// </summary>
    internal static ShowPlan PlanShow(bool showActivated, bool maximized) => new(!showActivated && maximized);

    /// <summary>
    /// Restores a minimized window. Normally through WindowState (which activates it); in no-activate mode and during a
    /// quiet start with SW_SHOWNOACTIVATE, which restores it without taking the foreground.
    /// </summary>
    public static void Restore(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window.WindowState != WindowState.Minimized)
        {
            return;
        }

        if (IsQuiet)
        {
            nint hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd != 0)
            {
                NativeMethods.ShowWindow(hwnd, NativeMethods.SwShowNoActivate);
                return;
            }
        }

        window.WindowState = WindowState.Normal;
    }

    /// <summary>
    /// A quiet period for a window the display commands (<c>folio mcp</c>, ADR 0714) are working in: while it lasts the window
    /// carries WS_EX_NOACTIVATE, so the WebView2 editor focusing itself as a tab appears (or a reveal moving the caret) cannot
    /// activate the window and take the foreground from the person at the machine. Dispose ends it and takes the style off
    /// again, so the user can click into the window as usual. Nothing is done for a window that is already the foreground
    /// window (the person is working in Folio), or in no-activate mode, where the style is permanent (ADR 0114). UI thread.
    /// </summary>
    public static IDisposable Quiet(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        nint hwnd = new WindowInteropHelper(window).Handle;
        if (NoActivate || hwnd == 0 || NativeMethods.GetForegroundWindow() == hwnd)
        {
            return NoQuiet.Instance;
        }

        long style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GwlExStyle);
        if ((style & NativeMethods.WsExNoActivate) != 0)
        {
            return NoQuiet.Instance; // someone else's quiet period: theirs ends it
        }

        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GwlExStyle, (nint)(style | NativeMethods.WsExNoActivate));
        return new QuietPeriod(hwnd);
    }

    /// <summary>Restores a minimized window without activating it, in every mode (display commands, ADR 0714).</summary>
    public static void RestoreWithoutActivation(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        nint hwnd = new WindowInteropHelper(window).Handle;
        if (window.WindowState == WindowState.Minimized && hwnd != 0)
        {
            NativeMethods.ShowWindow(hwnd, NativeMethods.SwShowNoActivate);
        }
    }

    private sealed class NoQuiet : IDisposable
    {
        public static readonly NoQuiet Instance = new();

        public void Dispose()
        {
        }
    }

    private sealed class QuietPeriod(nint hwnd) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            long style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GwlExStyle);
            if (style != 0)
            {
                NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GwlExStyle, (nint)(style & ~NativeMethods.WsExNoActivate));
            }
        }
    }
}
