using System.Windows;
using System.Windows.Interop;
using Folio.App.Wpf.Interop;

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

    public static void Configure(bool noActivate) => NoActivate = noActivate;

    /// <summary>Prepares a window before its first Show/ShowDialog.</summary>
    public static void PrepareToShow(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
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
        }
    }

    private static void ApplyNoActivateStyle(nint hwnd)
    {
        long style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GwlExStyle);
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GwlExStyle, (nint)(style | NativeMethods.WsExNoActivate));
    }

    /// <summary>
    /// Shows a top-level window. In no-activate mode a window that should open maximized (session restore,
    /// ADR 0102) is shown normal and maximized right after: WPF refuses Show() when ShowActivated is false and
    /// WindowState is Maximized ("Cannot show Window when ShowActivated is false and WindowState is set to
    /// Maximized"). Maximizing afterwards activates the window within Folio but does not take the foreground from
    /// another process (Windows' foreground lock), so the person at the desktop keeps focus.
    /// </summary>
    public static void Show(Window window)
    {
        PrepareToShow(window);
        bool maximizeAfterShow = NoActivate && window.WindowState == WindowState.Maximized;
        if (maximizeAfterShow)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Show();
        if (maximizeAfterShow)
        {
            window.WindowState = WindowState.Maximized;
        }
    }

    /// <summary>
    /// Restores a minimized window. Normally through WindowState (which activates it); in no-activate mode with
    /// SW_SHOWNOACTIVATE, which restores it without taking the foreground.
    /// </summary>
    public static void Restore(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window.WindowState != WindowState.Minimized)
        {
            return;
        }

        if (NoActivate)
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
}
