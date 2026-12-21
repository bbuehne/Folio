using System.Runtime.InteropServices;

namespace Folio.App.Wpf.Interop;

/// <summary>The few Win32 calls the shell needs. Shell-only (ARCHITECTURE 2): nothing here belongs in Core.</summary>
internal static partial class NativeMethods
{
    /// <summary>AttachConsole: attach to the console of the parent process.</summary>
    public const int AttachParentProcess = -1;

    public const int StdInputHandle = -10;
    public const int StdOutputHandle = -11;
    public const int StdErrorHandle = -12;

    /// <summary>GetFileType result for an invalid or unknown handle.</summary>
    public const uint FileTypeUnknown = 0;

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AttachConsole(int processId);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial nint GetStdHandle(int stdHandle);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial uint GetFileType(nint handle);

    /// <summary>Lets <paramref name="processId"/> take the foreground (the primary bringing its window forward, ADR 0041).</summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AllowSetForegroundWindow(int processId);

    /// <summary>ShutdownBlockReasonCreate: the reason Windows shows while <paramref name="window"/>'s app holds a sign-out or shutdown
    /// (ADR 0856). Only from the window's own thread.</summary>
    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ShutdownBlockReasonCreate(nint window, string reason);

    /// <summary>ShutdownBlockReasonDestroy: takes the reason back.</summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ShutdownBlockReasonDestroy(nint window);

    /// <summary>FLASHWINFO.dwFlags: stop flashing and restore the window's normal state.</summary>
    public const uint FlashwStop = 0;

    /// <summary>FLASHWINFO.dwFlags: flash the taskbar button.</summary>
    public const uint FlashwTray = 0x00000002;

    /// <summary>FLASHWINFO.dwFlags: flash continuously until the window comes to the foreground.</summary>
    public const uint FlashwTimerNoFg = 0x0000000C;

    /// <summary>FLASHWINFO (winuser.h).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct FlashWindowInfo
    {
        public uint Size;
        public nint Hwnd;
        public uint Flags;
        public uint Count;
        public uint Timeout;
    }

    /// <summary>FlashWindowEx: flashes a window's caption or taskbar button. It never activates the window. The return value is
    /// the window's state before the call, not an error.</summary>
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FlashWindowEx(ref FlashWindowInfo info);

    /// <summary>GetWindowLongPtr index of the extended window style.</summary>
    public const int GwlExStyle = -20;

    /// <summary>WS_EX_NOACTIVATE: the window (and so a WebView2 child focusing itself) never becomes the foreground window.</summary>
    public const long WsExNoActivate = 0x08000000;

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    public static partial nint GetWindowLongPtr(nint hwnd, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    public static partial nint SetWindowLongPtr(nint hwnd, int index, nint value);

    /// <summary>ShowWindow command: show in the most recent size and position without activating (restores a minimized window).</summary>
    public const int SwShowNoActivate = 4;

    /// <summary>ShowWindow; the return value is the previous visibility, not an error.</summary>
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ShowWindow(nint hwnd, int command);

    /// <summary>ShowWindow command: minimize without activating any window.</summary>
    public const int SwShowMinNoActive = 7;

    /// <summary>WINDOWPLACEMENT flag: a minimized window is restored maximized.</summary>
    public const uint WpfRestoreToMaximized = 0x0002;

    /// <summary>WINDOWPLACEMENT (winuser.h): restore bounds in workspace coordinates.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct WindowPlacementInfo
    {
        public uint Length;
        public uint Flags;
        public uint ShowCmd;
        public int MinX;
        public int MinY;
        public int MaxX;
        public int MaxY;
        public WindowRect NormalPosition;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetWindowPlacement(nint hwnd, ref WindowPlacementInfo placement);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPlacement(nint hwnd, in WindowPlacementInfo placement);

    /// <summary>SetWindowPos flags: keep the size and z-order, do not activate.</summary>
    public const uint SwpNoSize = 0x0001;
    public const uint SwpNoZOrder = 0x0004;
    public const uint SwpNoActivate = 0x0010;

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowRect", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetWindowRectangle(nint hwnd, out WindowRect rect);

    /// <summary>A RECT in device pixels.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct WindowRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    /// <summary>GetAncestor flag: the root window (walks parents, not owners).</summary>
    public const uint GaRoot = 2;

    /// <summary>The window at a screen point (device pixels), topmost first, as the user sees it (tab drag hit-testing, ADR 0140).</summary>
    public static nint WindowFromScreenPoint(double x, double y) =>
        WindowFromPoint(new NativePoint { X = (int)Math.Round(x), Y = (int)Math.Round(y) });

    [LibraryImport("user32.dll")]
    public static partial nint GetAncestor(nint hwnd, uint flags);

    /// <summary>The window the user is working in (any process), or 0 (display commands, ADR 0714).</summary>
    [LibraryImport("user32.dll")]
    public static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial nint WindowFromPoint(NativePoint point);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    /// <summary>First private window message (WM_APP).</summary>
    public const int WmApp = 0x8000;

    /// <summary>Parent of a message-only window (HWND_MESSAGE).</summary>
    public static readonly nint HwndMessage = -3;

    /// <summary>PostMessageW: queue a message for the thread that owns <paramref name="hwnd"/> without waiting.</summary>
    [LibraryImport("user32.dll", EntryPoint = "PostMessageW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PostMessage(nint hwnd, int message, nint wParam, nint lParam);
}
