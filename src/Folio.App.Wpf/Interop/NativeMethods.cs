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
}
