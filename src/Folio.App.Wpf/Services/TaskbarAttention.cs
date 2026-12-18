using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Folio.App.Wpf.Interop;
using Folio.ViewModels.Shell;

namespace Folio.App.Wpf.Services;

/// <summary>
/// <see cref="ITaskbarAttention"/> on Windows (ADR 0844 amendment): <c>FlashWindowEx</c> with <c>FLASHW_TRAY | FLASHW_TIMERNOFG</c>
/// on the most recently active Folio window, so its taskbar button flashes until the person brings that window forward themselves.
/// FlashWindowEx never activates, restores or focuses a window (Win32 FLASHWINFO docs); nothing here calls anything that does.
/// UI thread only.
/// </summary>
internal sealed class TaskbarAttention(Func<Window?> target) : ITaskbarAttention
{
    private readonly Func<Window?> _target = target ?? throw new ArgumentNullException(nameof(target));
    private nint _flashing;

    public void Flash()
    {
        if (_target() is not { } window)
        {
            return;
        }

        nint hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == 0)
        {
            return;
        }

        if (_flashing != 0 && _flashing != hwnd)
        {
            Send(_flashing, NativeMethods.FlashwStop);
        }

        _flashing = hwnd;
        Send(hwnd, NativeMethods.FlashwTray | NativeMethods.FlashwTimerNoFg);
    }

    public void Stop()
    {
        if (_flashing == 0)
        {
            return;
        }

        Send(_flashing, NativeMethods.FlashwStop);
        _flashing = 0;
    }

    /// <summary>The FLASHWINFO for <paramref name="flags"/> (count 0, default rate); window-free, so tests can check it.</summary>
    internal static NativeMethods.FlashWindowInfo Info(nint hwnd, uint flags) => new()
    {
        Size = (uint)Marshal.SizeOf<NativeMethods.FlashWindowInfo>(),
        Hwnd = hwnd,
        Flags = flags,
        Count = 0,
        Timeout = 0,
    };

    private static void Send(nint hwnd, uint flags)
    {
        NativeMethods.FlashWindowInfo info = Info(hwnd, flags);
        _ = NativeMethods.FlashWindowEx(ref info); // returns the previous state, not an error
    }
}
