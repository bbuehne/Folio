using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Folio.App.Wpf.Interop;

namespace Folio.App.Wpf.Services;

/// <summary>
/// The quiet start of a primary that <c>folio mcp</c> started for a display command (<c>--quiet-start</c>; ADR 0714
/// amendment, folio-cat). Nobody asked to see Folio, so until the person activates it nothing it shows may take the
/// foreground: every window shown meanwhile (the restored session's windows, a display command's new window, a dialog) is
/// shown with <c>ShowActivated = false</c> and carries <c>WS_EX_NOACTIVATE</c>, so neither showing it nor a WebView2 editor
/// focusing itself inside it can activate it.
/// <para>It ends, once and for every window, when the person activates Folio: a mouse button goes down on one of its
/// windows (<see cref="EndsOn"/>), one of its windows becomes the foreground window by the person's doing (taskbar,
/// Alt+Tab), or Folio is launched (an open request on the pipe, <see cref="PrimaryShell"/>). Then the style is removed from
/// every window it was put on, and the clicked window is activated as a normal click would. Afterwards the primary behaves
/// as any other; later display commands use their own quiet periods (<see cref="ShellActivation.Quiet"/>).</para>
/// UI thread only.
/// </summary>
internal sealed class QuietStart
{
    // Window messages that mean the person is reaching for a Folio window. All are mouse input (or the system reporting
    // that the window is now the foreground window); nothing Folio does by itself sends them.
    internal const int WmActivate = 0x0006;
    internal const int WmMouseActivate = 0x0021;
    internal const int WmParentNotify = 0x0210;
    internal const int WmNcLButtonDown = 0x00A1;
    internal const int WmNcRButtonDown = 0x00A4;
    internal const int WmNcMButtonDown = 0x00A7;
    internal const int WmLButtonDown = 0x0201;
    internal const int WmRButtonDown = 0x0204;
    internal const int WmMButtonDown = 0x0207;
    internal const int WaInactive = 0;

    /// <summary>WS_EX_APPWINDOW: keeps a <c>WS_EX_NOACTIVATE</c> window on the taskbar and in Alt+Tab, where the person can
    /// reach it (a no-activate window is otherwise left out).</summary>
    internal const long WsExAppWindow = 0x00040000;

    private readonly List<nint> _styled = [];
    private readonly TaskCompletionSource<string> _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>True until <see cref="End"/>.</summary>
    public bool IsActive => !_ended.Task.IsCompleted;

    /// <summary>Completes with the reason when the quiet start ends (restore notices wait for it, PrimaryShell).</summary>
    public Task<string> Ended => _ended.Task;

    /// <summary>The windows that carry the style now (tests).</summary>
    internal IReadOnlyList<nint> StyledWindows => _styled;

    /// <summary>
    /// Whether <paramref name="message"/> ends the quiet start: a mouse button down on the window (client or non-client
    /// area, or reported by a child such as the WebView2 host), or the window becoming active while it is the foreground
    /// window (the person used the taskbar or Alt+Tab). An activation that does not make it the foreground window (activation
    /// inside Folio while another application keeps the foreground) does not count. Pure.
    /// </summary>
    internal static bool EndsOn(int message, nint wParam, bool windowIsForeground) => message switch
    {
        WmMouseActivate or WmNcLButtonDown or WmNcRButtonDown or WmNcMButtonDown or WmLButtonDown or WmRButtonDown or WmMButtonDown => true,
        WmParentNotify => (wParam & 0xFFFF) is WmLButtonDown or WmRButtonDown or WmMButtonDown,
        WmActivate => (wParam & 0xFFFF) != WaInactive && windowIsForeground,
        _ => false,
    };

    /// <summary>
    /// The extended style a quiet window gets: <c>WS_EX_NOACTIVATE</c>, plus <c>WS_EX_APPWINDOW</c> for a window that has
    /// a taskbar button of its own (unowned, <see cref="Window.ShowInTaskbar"/>), so it stays on the taskbar. Pure.
    /// </summary>
    internal static long QuietStyle(long style, bool ownTaskbarButton) =>
        style | NativeMethods.WsExNoActivate | (ownTaskbarButton ? WsExAppWindow : 0);

    /// <summary>Prepares <paramref name="window"/> before its first Show: not activated, the style and the hook at
    /// SourceInitialized (or now, if it already has a handle). Does nothing once the quiet start has ended.</summary>
    public void Track(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (!IsActive)
        {
            return;
        }

        window.ShowActivated = false;
        if (new WindowInteropHelper(window).Handle is var hwnd and not 0)
        {
            Apply(window, hwnd);
        }
        else
        {
            window.SourceInitialized += (_, _) => Apply(window, new WindowInteropHelper(window).Handle);
        }
    }

    /// <summary>Ends the quiet start (idempotent): removes <c>WS_EX_NOACTIVATE</c> from every window it was put on.</summary>
    public void End(string reason)
    {
        if (!IsActive)
        {
            return;
        }

        foreach (nint hwnd in _styled)
        {
            long style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GwlExStyle);
            if (style != 0)
            {
                NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GwlExStyle, (nint)(style & ~NativeMethods.WsExNoActivate));
            }
        }

        _styled.Clear();
        _ended.TrySetResult(reason);
    }

    private void Apply(Window window, nint hwnd)
    {
        if (hwnd == 0 || !IsActive)
        {
            return;
        }

        long style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GwlExStyle);
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GwlExStyle, (nint)QuietStyle(style, window.Owner is null && window.ShowInTaskbar));
        _styled.Add(hwnd);
        window.Closed += (_, _) => _styled.Remove(hwnd);
        HwndSource.FromHwnd(hwnd)?.AddHook((IntPtr h, int message, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            if (IsActive && EndsOn(message, wParam, NativeMethods.GetForegroundWindow() == h))
            {
                End(message == WmActivate ? "a Folio window became the foreground window" : "the person clicked a Folio window");
                if (message != WmActivate)
                {
                    // Windows may already have decided this click does not activate (the style was still on when it looked), so
                    // activate the window as the click would have. Allowed: this process received the input.
                    window.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
                    {
                        if (window.IsVisible && window.IsEnabled)
                        {
                            _ = ShellActivation.TryActivate(window); // the quiet start has ended, so this activates
                        }
                    });
                }
            }

            return IntPtr.Zero; // never handled: the click goes on as usual
        });
    }
}
