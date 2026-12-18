using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Xunit.Sdk;
using Xunit.v3;

[assembly: Folio.UiTests.ForegroundGuard]

namespace Folio.UiTests;

/// <summary>
/// Fails any UI test during which a Folio window becomes the foreground window (folio-72m.32, ADR 0114).
/// </summary>
/// <remarks>
/// Every Folio the tests start runs in no-activate mode, so it must never take the keyboard from the person at the
/// machine. A background thread polls <c>GetForegroundWindow</c> every 25 ms; a foreground window owned by a
/// <c>Folio.exe</c> process that started after the guard did is recorded with its title and time. Applied as an
/// assembly-level before/after-test attribute, so every test class is covered, including tests that only run
/// <c>Folio.exe</c> as a CLI or through Folio.Snap. Limits: a window that is foreground for less than one poll
/// interval can be missed, and a Folio the owner starts by hand while a test runs would be reported.
/// </remarks>
[AttributeUsage(AttributeTargets.Assembly)]
internal sealed class ForegroundGuardAttribute : BeforeAfterTestAttribute
{
    public override void Before(MethodInfo methodUnderTest, IXunitTest test) => ForegroundWatcher.BeginTest();

    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        string[] violations = ForegroundWatcher.EndTest();
        if (violations.Length > 0)
        {
            throw new InvalidOperationException(
                "A Folio window became the foreground window; no-activate mode (ADR 0114) must never take focus:" +
                Environment.NewLine + string.Join(Environment.NewLine, violations));
        }
    }
}

internal static partial class ForegroundWatcher
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(25);
    private static readonly Lock Gate = new();
    private static readonly List<string> Violations = [];
    private static readonly Dictionary<int, bool> IsFolio = [];
    private static DateTime _startedLocal;
    private static nint _lastReported;
    private static Thread? _thread;
    private static int _mark;
    private static bool _allowed;

    /// <summary>
    /// The current test gives Folio the foreground on purpose and is opt-in (RegionFocusTests, folio-1nw, ADR 0821: real
    /// keyboard focus needs an active window). Never call it from a test that runs by default.
    /// </summary>
    public static void AllowForegroundForThisTest()
    {
        lock (Gate) _allowed = true;
    }

    /// <summary>True when the foreground window now belongs to a Folio.exe that started after the guard did (the guard's own test, once).</summary>
    public static bool FolioIsForeground()
    {
        nint hwnd = GetForegroundWindow();
        if (hwnd == 0)
        {
            return false;
        }

        _ = GetWindowThreadProcessId(hwnd, out uint pid);
        lock (Gate)
        {
            return IsFolioProcess((int)pid);
        }
    }

    public static void BeginTest()
    {
        lock (Gate)
        {
            _allowed = false;
            if (_thread is null)
            {
                _startedLocal = DateTime.Now;
                _thread = new Thread(Poll) { IsBackground = true, Name = "Folio foreground guard" };
                _thread.Start();
            }

            _mark = Violations.Count;
        }
    }

    public static string[] EndTest()
    {
        Thread.Sleep(PollInterval * 2); // let the poller see the final state
        lock (Gate)
        {
            return _allowed ? [] : [.. Violations.Skip(_mark)];
        }
    }

    private static void Poll()
    {
        while (true)
        {
            try
            {
                Sample();
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or ArgumentException)
            {
                // The process or window vanished between the calls: not a foreground event.
            }

            Thread.Sleep(PollInterval);
        }
    }

    private static unsafe void Sample()
    {
        nint hwnd = GetForegroundWindow();
        if (hwnd == 0 || hwnd == _lastReported)
        {
            return;
        }

        _ = GetWindowThreadProcessId(hwnd, out uint pid);
        if (!IsFolioProcess((int)pid))
        {
            return;
        }

        char* buffer = stackalloc char[256];
        int length = GetWindowTextW(hwnd, buffer, 256);
        string title = new(buffer, 0, length);
        lock (Gate)
        {
            _lastReported = hwnd;
            Violations.Add($"{DateTime.Now:HH:mm:ss.fff}: window '{title}' (hwnd 0x{hwnd:X}, Folio process {pid}) is the foreground window");
        }
    }

    private static bool IsFolioProcess(int pid)
    {
        if (IsFolio.TryGetValue(pid, out bool known))
        {
            return known;
        }

        bool result;
        try
        {
            using Process process = Process.GetProcessById(pid);
            result = string.Equals(process.ProcessName, "Folio", StringComparison.OrdinalIgnoreCase) && process.StartTime >= _startedLocal;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return false; // gone already: do not cache, the id may be reused
        }

        IsFolio[pid] = result;
        return result;
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint hWnd, out uint processId);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW")]
    private static unsafe partial int GetWindowTextW(nint hWnd, char* text, int maxCount);
}
