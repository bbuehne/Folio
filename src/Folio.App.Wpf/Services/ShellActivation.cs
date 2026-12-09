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
