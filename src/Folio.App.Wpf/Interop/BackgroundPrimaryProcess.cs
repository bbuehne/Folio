using System.Collections;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Microsoft.Win32.SafeHandles;

namespace Folio.App.Wpf.Interop;

/// <summary>
/// Starts the background primary for a <c>--wait</c> launch that found no running Folio (ADR 0150): this same exe with
/// <c>--background-primary</c> and the launch's <c>--data-dir</c>.
/// <para>It is created with <c>CreateProcess(bInheritHandles: FALSE)</c>, because <c>Process.Start</c> always lets the
/// child inherit every inheritable handle, including the standard handles the waiting launch got from its caller.
/// git waits for the editor's output pipe to close; a long-lived primary holding it would keep git waiting after the
/// launch exited. Further: no console (<c>DETACHED_PROCESS</c>), its own process group (Ctrl+C in the caller's console
/// is not its concern), out of the caller's job when the job allows it (a job that kills its processes on close must
/// not take the user's Folio with it), the exe's folder as working directory (it never pins the caller's folder),
/// and the environment Windows gives a program the person starts themselves, not the caller's (see <see cref="StartEnvironment"/>).</para>
/// </summary>
internal sealed partial class BackgroundPrimaryProcess : IStartedPrimary
{
    private const uint CreateBreakawayFromJob = 0x01000000;
    private const uint CreateDefaultErrorMode = 0x04000000;
    private const uint CreateNewProcessGroup = 0x00000200;
    private const uint CreateUnicodeEnvironment = 0x00000400;
    private const uint DetachedProcess = 0x00000008;
    private const int ErrorAccessDenied = 5;
    private const uint TokenDuplicate = 0x0002;
    private const uint TokenQuery = 0x0008;
    private const uint WaitObject0 = 0;

    private readonly SafeProcessHandle _process;

    private BackgroundPrimaryProcess(SafeProcessHandle process, int processId)
    {
        _process = process;
        ProcessId = processId;
    }

    public int ProcessId { get; }

    public bool HasExited => WaitForSingleObject(_process, 0) == WaitObject0;

    public int ExitCode => GetExitCodeProcess(_process, out uint code) ? unchecked((int)code) : -1;

    /// <summary>Starts the background primary for <paramref name="options"/> (a <c>--wait</c> launch).</summary>
    /// <exception cref="Win32Exception">The process could not be created.</exception>
    public static BackgroundPrimaryProcess Start(LaunchOptions options)
    {
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("The path of Folio.exe is unknown.");
        string commandLine = WindowsCommandLine.Build(exe, BackgroundPrimaryLaunch.Arguments(options));
        string environment = BackgroundPrimaryLaunch.EnvironmentBlock(StartEnvironment());
        string workingDirectory = Path.GetDirectoryName(exe) ?? AppContext.BaseDirectory;

        const uint flags = DetachedProcess | CreateNewProcessGroup | CreateUnicodeEnvironment | CreateDefaultErrorMode;
        if (TryCreate(exe, commandLine, flags | CreateBreakawayFromJob, environment, workingDirectory, out BackgroundPrimaryProcess? started, out int error)
            || (error == ErrorAccessDenied && TryCreate(exe, commandLine, flags, environment, workingDirectory, out started, out error)))
        {
            // ERROR_ACCESS_DENIED with the breakaway flag means the caller's job forbids breaking away; then the
            // primary stays in that job (documented in ADR 0150).
            return started!;
        }

        throw new Win32Exception(error, $"Folio could not start its background instance ({new Win32Exception(error).Message}).");
    }

    public void Dispose() => _process.Dispose();

    /// <summary>
    /// The user's environment as Windows builds it, plus the caller's Folio variables. When Windows cannot build it, the
    /// caller's own environment: a Folio that starts with that is better than none.
    /// </summary>
    internal static IReadOnlyCollection<KeyValuePair<string, string>> StartEnvironment()
    {
        KeyValuePair<string, string>[] caller = [.. Environment.GetEnvironmentVariables().Cast<DictionaryEntry>()
            .Select(e => new KeyValuePair<string, string>((string)e.Key, e.Value as string ?? string.Empty))];
        return UserEnvironmentBlock() is { } block
            ? BackgroundPrimaryLaunch.StartEnvironment(BackgroundPrimaryLaunch.ParseEnvironmentBlock(block), caller)
            : caller;
    }

    private static unsafe string? UserEnvironmentBlock()
    {
        if (!OpenProcessToken(GetCurrentProcess(), TokenDuplicate | TokenQuery, out SafeAccessTokenHandle token))
        {
            return null;
        }

        using (token)
        {
            if (!CreateEnvironmentBlock(out char* block, token, inherit: false))
            {
                return null;
            }

            try
            {
                // NAME=value, each ended by a NUL, and one more NUL at the end.
                int length = 0;
                while (block[length] != '\0' || block[length + 1] != '\0')
                {
                    length++;
                }

                return new string(block, 0, length);
            }
            finally
            {
                DestroyEnvironmentBlock(block);
            }
        }
    }

    private static unsafe bool TryCreate(
        string exe, string commandLine, uint flags, string environment, string workingDirectory,
        out BackgroundPrimaryProcess? started, out int error)
    {
        started = null;
        var startup = new StartupInfo { Cb = sizeof(StartupInfo) };
        // CreateProcessW may write into the command line buffer, so it gets its own NUL-terminated copy.
        char[] buffer = [.. commandLine, '\0'];
        fixed (char* commandLinePointer = buffer)
        fixed (char* environmentPointer = environment)
        {
            if (!CreateProcess(
                exe, commandLinePointer, 0, 0, inheritHandles: false, flags, environmentPointer, workingDirectory,
                ref startup, out ProcessInformation info))
            {
                error = Marshal.GetLastPInvokeError();
                return false;
            }

            CloseHandle(info.Thread);
            started = new BackgroundPrimaryProcess(new SafeProcessHandle(info.Process, ownsHandle: true), info.ProcessId);
            error = 0;
            return true;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public int Cb;
        public nint Reserved;
        public nint Desktop;
        public nint Title;
        public int X;
        public int Y;
        public int XSize;
        public int YSize;
        public int XCountChars;
        public int YCountChars;
        public int FillAttribute;
        public int Flags;
        public short ShowWindow;
        public short Reserved2Count;
        public nint Reserved2;
        public nint StdInput;
        public nint StdOutput;
        public nint StdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public nint Process;
        public nint Thread;
        public int ProcessId;
        public int ThreadId;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateProcessW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool CreateProcess(
        string applicationName,
        char* commandLine,
        nint processAttributes,
        nint threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
        uint creationFlags,
        char* environment,
        string currentDirectory,
        ref StartupInfo startupInfo,
        out ProcessInformation processInformation);

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentProcess();

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(nint process, uint desiredAccess, out SafeAccessTokenHandle token);

    [LibraryImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool CreateEnvironmentBlock(
        out char* environment, SafeAccessTokenHandle token, [MarshalAs(UnmanagedType.Bool)] bool inherit);

    [LibraryImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool DestroyEnvironmentBlock(char* environment);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetExitCodeProcess(SafeProcessHandle handle, out uint exitCode);
}
