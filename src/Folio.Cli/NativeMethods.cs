using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Folio.Cli;

/// <summary>Win32 calls of the launcher. CreateProcessW directly, so the command line and the handles are exactly ours.</summary>
internal static partial class NativeMethods
{
    public const int AttachParentProcess = -1;
    private const int StdInputHandle = -10;
    private const int StdOutputHandle = -11;
    private const int StdErrorHandle = -12;
    private const uint FileTypeUnknown = 0;
    private const uint StartfUseStdHandles = 0x00000100;
    private const uint Infinite = 0xFFFFFFFF;
    private const uint WaitFailed = 0xFFFFFFFF;

    /// <summary>The raw command line of this process.</summary>
    public static string CommandLine() => Marshal.PtrToStringUni(GetCommandLineW()) ?? string.Empty;

    /// <summary>True when the caller gave this process a usable stdin, stdout or stderr (a pipe, a file or a console).</summary>
    public static bool HasRedirectedStandardHandle() =>
        IsUsable(GetStdHandle(StdInputHandle)) || IsUsable(GetStdHandle(StdOutputHandle)) || IsUsable(GetStdHandle(StdErrorHandle));

    /// <summary>Starts <paramref name="application"/>, waits for it and returns its exit code. Throws <see cref="Win32Exception"/>.</summary>
    public static unsafe int RunAndWait(string application, string commandLine, bool passStandardHandles)
    {
        var startup = new StartupInfo { cb = (uint)sizeof(StartupInfo) };
        if (passStandardHandles)
        {
            startup.dwFlags = StartfUseStdHandles;
            startup.hStdInput = GetStdHandle(StdInputHandle);
            startup.hStdOutput = GetStdHandle(StdOutputHandle);
            startup.hStdError = GetStdHandle(StdErrorHandle);
        }

        // CreateProcessW may write into the command line buffer: give it a private, terminated copy.
        char[] buffer = new char[commandLine.Length + 1];
        commandLine.CopyTo(0, buffer, 0, commandLine.Length);
        ProcessInformation info;
        fixed (char* app = application)
        fixed (char* cmd = buffer)
        {
            if (!CreateProcessW(app, cmd, 0, 0, passStandardHandles ? 1 : 0, 0, 0, 0, &startup, &info))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
        }

        try
        {
            if (WaitForSingleObject(info.hProcess, Infinite) == WaitFailed || !GetExitCodeProcess(info.hProcess, out uint code))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            return unchecked((int)code);
        }
        finally
        {
            CloseHandle(info.hThread);
            CloseHandle(info.hProcess);
        }
    }

    private static bool IsUsable(nint handle) => handle != 0 && handle != -1 && GetFileType(handle) != FileTypeUnknown;

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public uint cb;
        public nint lpReserved;
        public nint lpDesktop;
        public nint lpTitle;
        public uint dwX;
        public uint dwY;
        public uint dwXSize;
        public uint dwYSize;
        public uint dwXCountChars;
        public uint dwYCountChars;
        public uint dwFillAttribute;
        public uint dwFlags;
        public ushort wShowWindow;
        public ushort cbReserved2;
        public nint lpReserved2;
        public nint hStdInput;
        public nint hStdOutput;
        public nint hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public nint hProcess;
        public nint hThread;
        public uint dwProcessId;
        public uint dwThreadId;
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCommandLineW();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint GetStdHandle(int nStdHandle);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetFileType(nint hFile);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AttachConsole(int dwProcessId);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool CreateProcessW(
        char* lpApplicationName, char* lpCommandLine, nint lpProcessAttributes, nint lpThreadAttributes, int bInheritHandles,
        uint dwCreationFlags, nint lpEnvironment, nint lpCurrentDirectory, StartupInfo* lpStartupInfo, ProcessInformation* lpProcessInformation);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial uint WaitForSingleObject(nint hHandle, uint dwMilliseconds);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetExitCodeProcess(nint hProcess, out uint lpExitCode);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint hObject);
}
