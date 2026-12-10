using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>
/// Test windows must never take keyboard focus from the person using the machine: WebView2 only
/// needs its host window shown, not active. Every window a test shows goes through
/// <see cref="MakeNonActivating"/>.
/// </summary>
internal static class TestWindows
{
    private const int GwlExStyle = -20;
    private const long WsExNoActivate = 0x08000000;
    private const long WsExToolWindow = 0x00000080;

    /// <summary>
    /// Off-screen, not in the taskbar, not activated on show, and <c>WS_EX_NOACTIVATE</c> (the
    /// window, and so its WebView2 child, cannot become the foreground window). Call before Show().
    /// </summary>
    public static T MakeNonActivating<T>(T window) where T : Window
    {
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -32000;
        window.Top = -32000;
        window.SourceInitialized += (_, _) =>
        {
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            long style = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
            SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(style | WsExNoActivate | WsExToolWindow));
        };
        return window;
    }

    /// <summary>True if the foreground window belongs to this (test) process: a focus theft.</summary>
    public static bool ForegroundIsOurs()
    {
        IntPtr foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero) return false;
        _ = GetWindowThreadProcessId(foreground, out uint pid);
        return pid == (uint)Environment.ProcessId;
    }

    /// <summary>True if <paramref name="hwnd"/> and all its parents have <c>WS_VISIBLE</c> (IsWindowVisible).</summary>
    public static bool IsShown(IntPtr hwnd) => IsWindowVisible(hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
}
