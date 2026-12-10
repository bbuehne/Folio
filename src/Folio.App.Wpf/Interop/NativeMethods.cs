using System.Runtime.InteropServices;

namespace Folio.App.Wpf.Interop;

/// <summary>The few Win32 calls the shell needs. Shell-only (ARCHITECTURE 2): nothing here belongs in Core.</summary>
internal static partial class NativeMethods
{
    /// <summary>AttachConsole: attach to the console of the parent process.</summary>
    public const int AttachParentProcess = -1;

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

    /// <summary>ShowWindow command: show in the most recent size and position without activating (restores a minimized window).</summary>
    public const int SwShowNoActivate = 4;

    /// <summary>ShowWindow; the return value is the previous visibility, not an error.</summary>
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ShowWindow(nint hwnd, int command);

    /// <summary>First private window message (WM_APP).</summary>
    public const int WmApp = 0x8000;

    /// <summary>Parent of a message-only window (HWND_MESSAGE).</summary>
    public static readonly nint HwndMessage = -3;

    /// <summary>PostMessageW: queue a message for the thread that owns <paramref name="hwnd"/> without waiting.</summary>
    [LibraryImport("user32.dll", EntryPoint = "PostMessageW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PostMessage(nint hwnd, int message, nint wParam, nint lParam);
}
