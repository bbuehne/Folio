using System.Runtime.InteropServices;

namespace Folio.Perf;

/// <summary>Win32 calls the harness needs: top-level windows of a process, a UI-thread ping, and the process tree.</summary>
internal static unsafe partial class Native
{
    private const uint WmNull = 0x0000;
    private const uint SmtoNormal = 0x0000;
    private const uint Th32csSnapProcess = 0x00000002;
    private static readonly nint InvalidHandle = -1;

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessEntry32
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public nint th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        public fixed char szExeFile[260];
    }

    [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowEx(nint parent, nint childAfter, string? className, string? windowName);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint hwnd, out uint processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint hwnd);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static partial nint SendMessageTimeout(nint hwnd, uint msg, nint wParam, nint lParam, uint flags, uint timeoutMs, out nint result);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint CreateToolhelp32Snapshot(uint flags, uint processId);

    [LibraryImport("kernel32.dll", EntryPoint = "Process32FirstW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool Process32First(nint snapshot, ref ProcessEntry32 entry);

    [LibraryImport("kernel32.dll", EntryPoint = "Process32NextW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool Process32Next(nint snapshot, ref ProcessEntry32 entry);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    /// <summary>Visible top-level windows owned by <paramref name="processId"/>.</summary>
    public static List<nint> VisibleTopLevelWindows(int processId)
    {
        var found = new List<nint>();
        nint hwnd = 0;
        while ((hwnd = FindWindowEx(0, hwnd, null, null)) != 0)
        {
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == (uint)processId && IsWindowVisible(hwnd))
            {
                found.Add(hwnd);
            }
        }

        return found;
    }

    /// <summary>Sends WM_NULL and waits for the owning thread to process it. Returns false when it did not answer
    /// within <paramref name="timeoutMs"/> or the window is gone.</summary>
    public static bool Ping(nint hwnd, uint timeoutMs) =>
        SendMessageTimeout(hwnd, WmNull, 0, 0, SmtoNormal, timeoutMs, out _) != 0;

    /// <summary>Process id to parent process id, for every process.</summary>
    public static Dictionary<int, int> ParentMap()
    {
        var map = new Dictionary<int, int>();
        nint snapshot = CreateToolhelp32Snapshot(Th32csSnapProcess, 0);
        if (snapshot == InvalidHandle)
        {
            return map;
        }

        try
        {
            var entry = new ProcessEntry32 { dwSize = (uint)sizeof(ProcessEntry32) };
            if (!Process32First(snapshot, ref entry))
            {
                return map;
            }

            do
            {
                map[(int)entry.th32ProcessID] = (int)entry.th32ParentProcessID;
            }
            while (Process32Next(snapshot, ref entry));
        }
        finally
        {
            CloseHandle(snapshot);
        }

        return map;
    }
}
