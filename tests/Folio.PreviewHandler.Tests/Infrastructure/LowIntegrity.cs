using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Folio.PreviewHandler.Tests.Infrastructure;

/// <summary>
/// What Explorer's preview pane does to the handler, reproduced for tests (folio-4x5.18): prevhost.exe runs at Low integrity
/// and COM starts the local server with its token. Here the test process starts the handler with a copy of its own token
/// lowered to Low (S-1-16-4096), following "Designing Applications to Run at a Low Integrity Level" (OpenProcessToken,
/// DuplicateTokenEx, SetTokenInformation(TokenIntegrityLevel), CreateProcessAsUser). Nothing is elevated and no privilege is
/// needed: the token is a lowered copy of the caller's own.
/// </summary>
internal static unsafe class LowIntegrity
{
    public const string LowSid = "S-1-16-4096";

    private const uint TOKEN_DUPLICATE = 0x0002;
    private const uint TOKEN_ASSIGN_PRIMARY = 0x0001;
    private const uint TOKEN_QUERY = 0x0008;
    private const uint TOKEN_ADJUST_DEFAULT = 0x0080;
    private const int SecurityImpersonation = 2;
    private const int TokenPrimary = 1;
    private const int TokenImpersonation = 2;
    private const uint TOKEN_IMPERSONATE = 0x0004;
    private const int TokenIntegrityLevel = 25;
    private const uint SE_GROUP_INTEGRITY = 0x00000020;
    private const uint CREATE_SUSPENDED = 0x00000004;
    private const uint CREATE_NO_WINDOW = 0x08000000;
    private const uint CREATE_UNICODE_ENVIRONMENT = 0x00000400;

    /// <summary>
    /// Makes the calling thread impersonate a Low-integrity copy of the process token until it ends:
    /// a COM client on that thread then activates and calls like Explorer's Low preview host.
    /// Needed because COM does not hand a Medium client the class object a Low process registered (REGDB_E_CLASSNOTREG,
    /// measured; folio-4x5.18).
    /// </summary>
    public static void ImpersonateLowOnThisThread()
    {
        nint low = LowToken(TokenImpersonation);
        try
        {
            if (!SetThreadToken(0, low))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "SetThreadToken");
            }
        }
        finally
        {
            CloseHandle(low);
        }
    }

    /// <summary>
    /// Starts <paramref name="exe"/> with <paramref name="arguments"/> at Low integrity; returns the running process. Its
    /// environment is this process's plus <paramref name="environment"/> (which wins), passed to CreateProcessAsUser as an
    /// explicit Unicode block, so a test never changes its own process environment to reach the child.
    /// </summary>
    public static Process Start(string exe, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string>? environment = null)
    {
        nint low = LowToken(TokenPrimary);
        try
        {
            var commandLine = new StringBuilder(Quote(exe));
            foreach (string argument in arguments)
            {
                commandLine.Append(' ').Append(Quote(argument));
            }

            var startup = new StartupInfo { cb = (uint)sizeof(StartupInfo) };
            ProcessInformation info;
            char[] buffer = [.. commandLine.ToString(), '\0']; // CreateProcess may write into the command line
            char[] block = EnvironmentBlock(environment);
            fixed (char* line = buffer)
            fixed (char* application = exe)
            fixed (char* variables = block)
            {
                // Suspended until the Process object holds its own handle, so the exit code stays readable whatever happens.
                if (!CreateProcessAsUserW(low, application, line, 0, 0, false, CREATE_SUSPENDED | CREATE_NO_WINDOW | CREATE_UNICODE_ENVIRONMENT, variables, null, &startup, &info))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateProcessAsUser");
                }
            }

            try
            {
                Process process = Process.GetProcessById((int)info.dwProcessId);
                _ = process.Handle;
                ResumeThread(info.hThread);
                return process;
            }
            catch
            {
                TerminateProcess(info.hProcess, 1);
                throw;
            }
            finally
            {
                CloseHandle(info.hThread);
                CloseHandle(info.hProcess);
            }
        }
        finally
        {
            CloseHandle(low);
        }
    }

    /// <summary>A copy of the process token (primary or impersonation) whose integrity level is Low.</summary>
    private static nint LowToken(int type)
    {
        if (!OpenProcessToken(GetCurrentProcess(), TOKEN_DUPLICATE | TOKEN_ADJUST_DEFAULT | TOKEN_QUERY | TOKEN_ASSIGN_PRIMARY | TOKEN_IMPERSONATE, out nint token))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "OpenProcessToken");
        }

        nint low = 0;
        nint sid = 0;
        try
        {
            if (!DuplicateTokenEx(token, 0, 0, SecurityImpersonation, type, out low))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "DuplicateTokenEx");
            }

            if (!ConvertStringSidToSidW(LowSid, out sid))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "ConvertStringSidToSid");
            }

            var label = new TokenMandatoryLabel { Sid = sid, Attributes = SE_GROUP_INTEGRITY };
            if (!SetTokenInformation(low, TokenIntegrityLevel, &label, (uint)(sizeof(TokenMandatoryLabel) + GetLengthSid(sid))))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "SetTokenInformation(TokenIntegrityLevel)");
            }

            nint result = low;
            low = 0;
            return result;
        }
        finally
        {
            if (sid != 0)
            {
                LocalFree(sid);
            }

            if (low != 0)
            {
                CloseHandle(low);
            }

            CloseHandle(token);
        }
    }

    /// <summary>
    /// Gives <paramref name="folder"/> a Low mandatory label inherited by everything below it, as
    /// <c>%USERPROFILE%\AppData\LocalLow</c> has (<c>Mandatory Label\Low Mandatory Level:(OI)(CI)(NW)</c>), so a Low process
    /// may write there. <paramref name="level"/> "medium" puts an explicit Medium label back on a folder below a Low one.
    /// </summary>
    public static void Label(string folder, string level = "low")
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "icacls.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in new[] { folder, "/setintegritylevel", $"(OI)(CI){level}" })
        {
            start.ArgumentList.Add(argument);
        }

        using Process icacls = Process.Start(start) ?? throw new InvalidOperationException("icacls did not start.");
        string output = icacls.StandardOutput.ReadToEnd() + icacls.StandardError.ReadToEnd();
        icacls.WaitForExit();
        if (icacls.ExitCode != 0)
        {
            throw new InvalidOperationException($"icacls {folder} /setintegritylevel {level} failed ({icacls.ExitCode}): {output}");
        }
    }

    /// <summary>The integrity RID of <paramref name="process"/>'s token (0x1000 Low, 0x2000 Medium, 0x3000 High).</summary>
    public static uint RidOf(Process process)
    {
        if (!OpenProcessToken(process.Handle, TOKEN_QUERY, out nint token))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "OpenProcessToken");
        }

        try
        {
            byte* buffer = stackalloc byte[128];
            if (!GetTokenInformation(token, TokenIntegrityLevel, buffer, 128, out _))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "GetTokenInformation(TokenIntegrityLevel)");
            }

            nint sid = *(nint*)buffer;
            byte count = *GetSidSubAuthorityCount(sid);
            return *GetSidSubAuthority(sid, (uint)(count - 1));
        }
        finally
        {
            CloseHandle(token);
        }
    }

    /// <summary>
    /// A Unicode environment block (CreateProcess): <c>name=value\0</c> entries sorted by name, case-insensitively, and a
    /// final <c>\0</c>. This process's variables, then <paramref name="extra"/> over them.
    /// </summary>
    internal static char[] EnvironmentBlock(IReadOnlyDictionary<string, string>? extra)
    {
        var variables = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            variables[(string)entry.Key] = (string?)entry.Value ?? string.Empty;
        }

        foreach ((string name, string value) in extra ?? new Dictionary<string, string>())
        {
            variables[name] = value;
        }

        var block = new StringBuilder();
        foreach ((string name, string value) in variables)
        {
            block.Append(name).Append('=').Append(value).Append('\0');
        }

        return [.. block.Append('\0').ToString()];
    }

    private static string Quote(string argument) =>
        argument.Length > 0 && !argument.Any(c => c is ' ' or '\t' or '"') ? argument : "\"" + argument.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenMandatoryLabel
    {
        public nint Sid;
        public uint Attributes;
    }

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

    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentProcess();

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(nint process, uint access, out nint token);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DuplicateTokenEx(nint token, uint access, nint attributes, int impersonation, int type, out nint newToken);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool ConvertStringSidToSidW(string sid, out nint result);

    [DllImport("advapi32.dll")]
    private static extern int GetLengthSid(nint sid);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool SetTokenInformation(nint token, int infoClass, void* info, uint length);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessAsUserW(nint token, char* application, char* commandLine, nint processAttributes, nint threadAttributes,
        bool inheritHandles, uint flags, char* environment, string? currentDirectory, StartupInfo* startup, ProcessInformation* info);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(nint token, int infoClass, void* info, uint length, out uint returned);

    [DllImport("advapi32.dll")]
    private static extern byte* GetSidSubAuthorityCount(nint sid);

    [DllImport("advapi32.dll")]
    private static extern uint* GetSidSubAuthority(nint sid, uint index);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool SetThreadToken(nint thread, nint token);

    [DllImport("kernel32.dll")]
    private static extern uint ResumeThread(nint thread);

    [DllImport("kernel32.dll")]
    private static extern bool TerminateProcess(nint process, uint exitCode);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);

    [DllImport("kernel32.dll")]
    private static extern nint LocalFree(nint memory);
}
