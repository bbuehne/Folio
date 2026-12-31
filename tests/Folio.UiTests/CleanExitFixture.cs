using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Xunit;

[assembly: AssemblyFixture(typeof(Folio.UiTests.CleanExitFixture))]

namespace Folio.UiTests;

/// <summary>
/// Fails the run when a Folio did not exit after all its windows were asked to close (folio-b7t). A test's own
/// <see cref="FolioApp.Dispose"/> does not throw for it: that would hide the error of a test that failed before.
/// </summary>
public sealed class CleanExitFixture : IDisposable
{
    private static readonly ConcurrentQueue<string> Unclean = new();

    /// <summary>Notes a Folio that had to be stopped by force.</summary>
    internal static void Report(string what) => Unclean.Enqueue(what);

    public void Dispose()
    {
        if (!Unclean.IsEmpty)
        {
            throw new InvalidOperationException("Folio did not exit by itself and was stopped by force:" + Environment.NewLine + string.Join(Environment.NewLine, Unclean));
        }
    }
}

/// <summary>Closes a Folio the way a user does: every window, dialogs first (Windows refuses input to a window behind a dialog).</summary>
internal static partial class AppExit
{
    private const uint WmClose = 0x0010;

    /// <summary>
    /// The folder for a memory snapshot of a Folio that closes slowly (folio-pvb0): CI sets it and uploads the files. Unset, as on
    /// a person's machine, none is written: a snapshot holds everything the process has in memory and is hundreds of MB.
    /// </summary>
    private const string DumpFolderVariable = "FOLIO_UITEST_DUMP_DIR";

    /// <summary>A Folio that still runs this long after its windows were asked to close is waiting for something.</summary>
    private static readonly TimeSpan SlowExit = TimeSpan.FromSeconds(5);

    /// <summary>Asks the windows of <paramref name="process"/> to close until it ends. False when it still runs after <paramref name="timeout"/>.</summary>
    public static bool TryClose(Process process, TimeSpan timeout, out string openWindows)
    {
        openWindows = string.Empty;
        long start = Stopwatch.GetTimestamp();
        var asked = new Dictionary<nint, long>();
        string? dumpFolder = Environment.GetEnvironmentVariable(DumpFolderVariable);
        while (!process.HasExited)
        {
            if (Stopwatch.GetElapsedTime(start) > timeout)
            {
                openWindows = string.Join(", ", ShownWindows(process.Id).Select(w => $"'{Title(w)}'{(IsWindowEnabled(w) ? string.Empty : " (behind a dialog)")}"));
                return false;
            }

            foreach (nint window in ShownWindows(process.Id).Where(IsWindowEnabled))
            {
                // Again after a while: a close that a dialog cancelled, or one sent while the window was still opening.
                if (!asked.TryGetValue(window, out long at) || Stopwatch.GetElapsedTime(at) > TimeSpan.FromSeconds(3))
                {
                    asked[window] = Stopwatch.GetTimestamp();
                    PostMessage(window, WmClose, 0, 0);
                }
            }

            if (!string.IsNullOrEmpty(dumpFolder) && Stopwatch.GetElapsedTime(start) > SlowExit)
            {
                long dumpStart = Stopwatch.GetTimestamp();
                Console.WriteLine($"Folio {process.Id} closes slowly; {SaveDump(process, dumpFolder)}");
                timeout += Stopwatch.GetElapsedTime(dumpStart); // Folio stands still meanwhile
                dumpFolder = null; // one is enough
            }

            process.WaitForExit(100);
        }

        return true;
    }

    /// <summary>Writes a snapshot of the memory of <paramref name="process"/> into <paramref name="folder"/>. Says what came of it; never throws.</summary>
    internal static string SaveDump(Process process, string folder)
    {
        try
        {
            string path = Path.Combine(Directory.CreateDirectory(folder).FullName, $"Folio_{process.Id}_slow-exit.dmp");
            using FileStream file = File.Create(path);
            return MiniDumpWriteDump(process.Handle, (uint)process.Id, file.SafeFileHandle, MiniDumpWithFullMemory, 0, 0, 0)
                ? $"snapshot: {path}"
                : $"no snapshot: error 0x{Marshal.GetLastPInvokeError():X8}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return $"no snapshot: {ex.Message}"; // for example, it has ended after all
        }
    }

    private const uint MiniDumpWithFullMemory = 0x2;

    [LibraryImport("dbghelp.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool MiniDumpWriteDump(nint process, uint processId, SafeHandle file, uint type, nint exception, nint userStream, nint callback);

    private static List<nint> ShownWindows(int processId)
    {
        var windows = new List<nint>();
        for (nint window = FindWindowEx(0, 0, null, null); window != 0; window = FindWindowEx(0, window, null, null))
        {
            _ = GetWindowThreadProcessId(window, out int owner);
            if (owner == processId && IsWindowVisible(window))
            {
                windows.Add(window);
            }
        }

        return windows;
    }

    private static string Title(nint window)
    {
        char[] text = new char[256];
        return new string(text, 0, GetWindowText(window, text, text.Length));
    }

    [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowEx(nint parent, nint after, string? className, string? title);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out int processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowEnabled(nint window);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetWindowText(nint window, [Out] char[] text, int length);
}
