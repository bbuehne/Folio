using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Folio.Core.CommandLine;
using Folio.Core.Documents;
using Folio.Core.Paths;
using Folio.Core.Session;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// folio-cat: a Folio that <c>folio mcp</c> starts never takes the foreground, the previous session's windows included
/// (ADR 0714 amendment). Unlike every other UI test, the Folio under test does <b>not</b> run in no-activate mode
/// (FOLIO_NO_ACTIVATE is removed from its environment; the data directory is still private), so the code path a real
/// profile takes is the one tested: the quiet start of <c>--background-primary --quiet-start</c>.
/// <para>What is checked while it restores and shows files: no Folio window becomes the foreground window (the assembly's
/// foreground guard and <see cref="FolioActivationWatcher"/>), and no Folio window becomes even the active window of its own
/// UI thread. The second is the stronger check: on this machine Windows' foreground lock may refuse a background process
/// the foreground anyway (it does when the process has no right to it), which would hide a bug from the first check, while
/// any activation attempt (Show with activation, Activate, SW_SHOWMAXIMIZED, a WebView2 editor focusing itself) still makes
/// the window the thread's active window, and a process that is allowed the foreground (folio mcp started by the app the
/// person is using) would take it. Nothing here clicks, types or activates: the person's foreground is never touched.</para>
/// <para>Windows open on the test monitor (ADR 0377): the restored maximized window is placed there by its saved placement,
/// the others by FOLIO_TEST_MONITOR, which a quiet start honours with an overridden data directory.</para>
/// </summary>
public class QuietStartFocusTests
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(90);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Folio_started_by_folio_mcp_restores_the_session_and_shows_files_without_activating_any_window()
    {
        using var workspace = new TestWorkspace();
        string restoredFile = workspace.CopyFixture("markdown", "alerts.md");
        string maximizedFile = workspace.CopyFixture("markdown", "task-lists.md");
        string agentFile = Path.Combine(workspace.Root, "agent note.md");
        await File.WriteAllBytesAsync(agentFile, "# Agent note\n\nWritten by the test.\n"u8.ToArray(), Ct);

        // The previous session: an unplaced window (opens on the test monitor) and a maximized window on the test monitor,
        // which was the active one (restore activates it through the shell, the path folio-cat was about).
        PlacementRect area = TestMonitorWorkAreaInDips();
        TextDocument restored = (await DocumentFile.LoadAsync(restoredFile, cancellationToken: Ct)).Document!;
        TextDocument maximized = (await DocumentFile.LoadAsync(maximizedFile, cancellationToken: Ct)).Document!;
        using (var store = new SessionStore(PathsOf(workspace)))
        {
            SessionFlushResult written = await store.ExitAsync(new SessionSnapshot(
            [
                new WindowSnapshot(null, [new TabSnapshot(Guid.NewGuid().ToString("N"), restored, false) { Path = restoredFile }], 0),
                new WindowSnapshot(
                    new WindowPlacement(new PlacementRect(area.Left + 40, area.Top + 40, 800, 560), IsMaximized: true, area),
                    [new TabSnapshot(Guid.NewGuid().ToString("N"), maximized, false) { Path = maximizedFile, ViewMode = "rendered" }], 0),
            ], ActiveWindowIndex: 1), Ct);
            Assert.True(written.Succeeded);
        }

        using var watcher = FolioActivationWatcher.Start();
        int primaryId = 0;
        try
        {
            await using (McpClient client = await McpClient.CreateAsync(Transport(workspace), cancellationToken: Ct))
            {
                // Starts the background primary (quiet), which restores both windows, then selects the restored tab.
                JsonElement again = await CallAsync(client, "open", new() { ["path"] = restoredFile, ["wait_for_render_ms"] = 60000 });
                Assert.True(again.GetProperty("already_open").GetBoolean());
                Assert.Equal("complete", again.GetProperty("render").GetString());

                // A new file goes into the most recent window (the maximized one): a new tab and a new editor appear in it.
                JsonElement opened = await CallAsync(client, "open", new() { ["path"] = agentFile, ["view"] = "split", ["wait_for_render_ms"] = 60000 });
                Assert.False(opened.GetProperty("already_open").GetBoolean());
                Assert.Equal("complete", opened.GetProperty("render").GetString());

                primaryId = FolioApp.WaitForPrimaryProcessId(workspace.DataDir);
                using var primary = FolioApp.Attach(primaryId);
                Window[] windows = WaitForMainWindows(primary, 2);
                Window big = windows.Single(w => w.Title.StartsWith("agent note.md", StringComparison.Ordinal));
                Assert.Equal(FlaUI.Core.Definitions.WindowVisualState.Maximized, big.Patterns.Window.Pattern.WindowVisualState.Value);
                FolioApp.WaitForTabs(big, "task-lists.md", "agent note.md");
                FolioApp.WaitForTabs(windows.Single(w => w != big), "alerts.md");

                AssertQuietStartIsOn(workspace, windows);
                Kill(primaryId); // no UI is touched to end it (closing could hand activation around)
            }
        }
        finally
        {
            Kill(primaryId);
        }

        string[] violations = watcher.Stop();
        TestContext.Current.SendDiagnosticMessage($"[folio-cat] {watcher.Describe()}");
        Assert.True(watcher.FolioWindowsSeen >= 2, $"the watcher saw {watcher.FolioWindowsSeen} Folio windows; it did not observe the restore");
        Assert.True(violations.Length == 0, "A Folio window was activated:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public async Task Folio_started_by_folio_mcp_without_a_session_shows_the_file_in_a_new_window_without_activating_it()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("markdown", "alerts.md");

        using var watcher = FolioActivationWatcher.Start();
        int primaryId = 0;
        try
        {
            await using (McpClient client = await McpClient.CreateAsync(Transport(workspace), cancellationToken: Ct))
            {
                JsonElement opened = await CallAsync(client, "open", new() { ["path"] = file, ["wait_for_render_ms"] = 60000 });
                Assert.Equal("complete", opened.GetProperty("render").GetString());

                primaryId = FolioApp.WaitForPrimaryProcessId(workspace.DataDir);
                using var primary = FolioApp.Attach(primaryId);
                Window window = WaitForMainWindows(primary, 1).Single();
                FolioApp.WaitForTabs(window, "alerts.md");
                AssertQuietStartIsOn(workspace, [window]);
                Kill(primaryId);
            }
        }
        finally
        {
            Kill(primaryId);
        }

        string[] violations = watcher.Stop();
        TestContext.Current.SendDiagnosticMessage($"[folio-cat] {watcher.Describe()}");
        Assert.True(watcher.FolioWindowsSeen >= 1, "the watcher saw no Folio window");
        Assert.True(violations.Length == 0, "A Folio window was activated:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    // ---- Helpers ------------------------------------------------------------------------------------------------------

    /// <summary>folio mcp with the private data directory, NOT in no-activate mode (a null value removes the variable the
    /// other UI tests set on this process), windows on the test monitor.</summary>
    private static StdioClientTransport Transport(TestWorkspace workspace) => new(new StdioClientTransportOptions
    {
        Name = "folio",
        Command = FolioApp.LocateExe(),
        Arguments = ["mcp", "--data-dir", workspace.DataDir],
        WorkingDirectory = workspace.Root,
        EnvironmentVariables = new Dictionary<string, string?>
        {
            [AutomationLaunchPolicy.NoActivateEnvironmentVariable] = null,
            [TestMonitor.EnvironmentVariable] = FolioApp.TestMonitorValue,
        },
        ShutdownTimeout = TimeSpan.FromSeconds(10),
    });

    private static async Task<JsonElement> CallAsync(McpClient client, string tool, Dictionary<string, object?> arguments)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(CallTimeout);
        CallToolResult result = await client.CallToolAsync(tool, arguments, cancellationToken: limit.Token);
        Assert.NotNull(result.StructuredContent);
        Assert.True(result.IsError != true, $"{tool} failed: {result.StructuredContent.Value.GetRawText()}");
        return result.StructuredContent.Value;
    }

    private static Window[] WaitForMainWindows(FolioApp app, int count)
    {
        Window[] windows = [];
        Assert.True(Retry.WhileFalse(
            () => (windows = [.. app.Application.GetAllTopLevelWindows(app.Automation).Where(w => w.AutomationId == "MainWindow")]).Length == count,
            FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result, $"expected {count} windows, saw {windows.Length}");
        return windows;
    }

    /// <summary>
    /// The primary really runs the quiet start and not no-activate mode: it logged so, and its windows carry WS_EX_NOACTIVATE
    /// with WS_EX_APPWINDOW (only the quiet start adds the latter). The quiet start has not ended (nothing reached for Folio).
    /// </summary>
    private static void AssertQuietStartIsOn(TestWorkspace workspace, Window[] windows)
    {
        foreach (Window window in windows)
        {
            long style = (long)FolioActivationWatcher.ExStyle(window.Properties.NativeWindowHandle.Value);
            Assert.True((style & 0x08000000) != 0, $"'{window.Title}' lacks WS_EX_NOACTIVATE (style 0x{style:X})");
            Assert.True((style & 0x00040000) != 0, $"'{window.Title}' lacks WS_EX_APPWINDOW (style 0x{style:X}): not a quiet start?");
        }

        string logs = PathsOf(workspace).LogsDirectory;
        Assert.True(
            Retry.WhileFalse(() => LogsContain(logs, "Quiet start: started for a display command"), FolioApp.Timeout, TimeSpan.FromMilliseconds(200)).Result,
            $"the primary did not log a quiet start in {logs}");
    }

    private static bool LogsContain(string directory, string text)
    {
        if (!Directory.Exists(directory))
        {
            return false;
        }

        foreach (string file in Directory.EnumerateFiles(directory))
        {
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                if (reader.ReadToEnd().Contains(text, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            catch (IOException)
            {
                // being written; the next attempt reads it
            }
        }

        return false;
    }

    private static void Kill(int processId)
    {
        if (processId == 0)
        {
            return;
        }

        try
        {
            using Process process = Process.GetProcessById(processId);
            process.Kill();
            process.WaitForExit(10_000);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            // already gone
        }
    }

    private static AppPaths PathsOf(TestWorkspace workspace) => AppPaths.Resolve(workspace.DataDir, _ => null, _ => workspace.DataDir);

    /// <summary>
    /// The test monitor's work area (FOLIO_TEST_MONITOR, default the right-most monitor) in Folio's DIPs: each monitor's
    /// device-pixel work area divided by that monitor's own scale, as Folio's MonitorInterop computes them for session
    /// placement (ADR 0081, 0102). Read per-monitor DPI aware, so the device pixels are real.
    /// </summary>
    private static PlacementRect TestMonitorWorkAreaInDips()
    {
        nint previous = SetThreadDpiAwarenessContext(-4); // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2
        try
        {
            var devices = new List<PlacementRect>();
            var dips = new List<PlacementRect>();
            unsafe
            {
                GCHandle handle = GCHandle.Alloc((devices, dips));
                try
                {
                    EnumDisplayMonitors(0, 0, &OnMonitor, GCHandle.ToIntPtr(handle));
                }
                finally
                {
                    handle.Free();
                }
            }

            PlacementRect device = TestMonitor.Choose(FolioApp.TestMonitorValue, devices) ?? throw new InvalidOperationException("No test monitor.");
            return dips[devices.IndexOf(device)];
        }
        finally
        {
            SetThreadDpiAwarenessContext(previous);
        }
    }

    [UnmanagedCallersOnly]
    private static unsafe int OnMonitor(nint monitor, nint hdc, nint clip, nint data)
    {
        var (devices, dips) = ((List<PlacementRect>, List<PlacementRect>))GCHandle.FromIntPtr(data).Target!;
        var info = new MonitorInfo { Size = (uint)sizeof(MonitorInfo) };
        if (GetMonitorInfoW(monitor, &info) != 0)
        {
            double scale = GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 && dpi > 0 ? dpi / 96.0 : 1.0;
            NativeRect w = info.Work;
            devices.Add(new PlacementRect(w.Left, w.Top, w.Right - w.Left, w.Bottom - w.Top));
            dips.Add(new PlacementRect(w.Left / scale, w.Top / scale, (w.Right - w.Left) / scale, (w.Bottom - w.Top) / scale));
        }

        return 1;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public uint Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern unsafe int EnumDisplayMonitors(nint hdc, nint clip, delegate* unmanaged<nint, nint, nint, nint, int> callback, nint data);

    [DllImport("user32.dll")]
    private static extern unsafe int GetMonitorInfoW(nint monitor, MonitorInfo* info);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll")]
    private static extern nint SetThreadDpiAwarenessContext(nint context);
}

/// <summary>
/// Watches every Folio.exe started after it (and so not the person's own Folio) from a background thread, every 20 ms:
/// a Folio window that is the foreground window, or the active window of its own UI thread (GetGUIThreadInfo), is a
/// violation. Observes only; never touches a window.
/// </summary>
internal sealed partial class FolioActivationWatcher : IDisposable
{
    private readonly DateTime _since = DateTime.Now;
    private readonly List<string> _violations = [];
    private readonly HashSet<nint> _windowsSeen = [];
    private readonly HashSet<nint> _reported = [];
    private readonly Dictionary<int, bool> _isFolio = [];
    private readonly Lock _gate = new();
    private readonly Thread _thread;
    private volatile bool _stop;
    private int _samples;

    private FolioActivationWatcher()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "Folio activation watcher" };
        _thread.Start();
    }

    public static FolioActivationWatcher Start() => new();

    public int FolioWindowsSeen
    {
        get
        {
            lock (_gate)
            {
                return _windowsSeen.Count;
            }
        }
    }

    /// <summary>Stops watching (after a last sample) and returns the violations.</summary>
    public string[] Stop()
    {
        Thread.Sleep(60);
        _stop = true;
        _thread.Join(TimeSpan.FromSeconds(5));
        lock (_gate)
        {
            return [.. _violations];
        }
    }

    /// <summary>What was watched, and whether Windows would have let a background process take the foreground on its own.</summary>
    public string Describe()
    {
        var lastInput = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        _ = GetLastInputInfo(ref lastInput);
        uint lockTimeout = 0;
        _ = SystemParametersInfoW(0x2000, 0, ref lockTimeout, 0); // SPI_GETFOREGROUNDLOCKTIMEOUT
        uint idle = unchecked((uint)Environment.TickCount - lastInput.Time);
        return $"{_samples} samples, {FolioWindowsSeen} Folio windows seen; input idle {idle} ms, foreground lock timeout {lockTimeout} ms " +
            $"({(idle >= lockTimeout ? "expired: any process could have taken the foreground" : "in force: only a process with the right to it could take the foreground")})";
    }

    public void Dispose()
    {
        _stop = true;
    }

    internal static nint ExStyle(nint hwnd) => GetWindowLongPtrW(hwnd, -20);

    private void Run()
    {
        while (!_stop)
        {
            try
            {
                Sample();
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or ArgumentException)
            {
                // a process or window vanished between calls
            }

            _samples++;
            Thread.Sleep(20);
        }
    }

    private void Sample()
    {
        nint foreground = GetForegroundWindow();
        if (foreground != 0 && OwnerIsFolio(foreground, out _))
        {
            Report(foreground, "is the foreground window");
        }

        foreach (nint hwnd in FolioTopLevelWindows())
        {
            uint thread = GetWindowThreadProcessId(hwnd, out _);
            if (thread == 0)
            {
                continue; // the window is gone (thread 0 would ask about the foreground thread instead)
            }

            var info = new GuiThreadInfo { Size = (uint)Marshal.SizeOf<GuiThreadInfo>() };
            if (GetGUIThreadInfo(thread, ref info) && info.Active != 0 && OwnerIsFolio(info.Active, out _))
            {
                Report(info.Active, $"is the active window of Folio's UI thread {thread} (activated, though not necessarily foreground)");
            }
        }
    }

    private List<nint> FolioTopLevelWindows()
    {
        var found = new List<nint>();
        GCHandle handle = GCHandle.Alloc(found);
        try
        {
            unsafe
            {
                EnumWindows(&OnWindow, GCHandle.ToIntPtr(handle));
            }
        }
        finally
        {
            handle.Free();
        }

        var folio = new List<nint>();
        foreach (nint hwnd in found)
        {
            if (IsWindowVisible(hwnd) && OwnerIsFolio(hwnd, out _))
            {
                folio.Add(hwnd);
                lock (_gate)
                {
                    _windowsSeen.Add(hwnd);
                }
            }
        }

        return folio;
    }

    [UnmanagedCallersOnly]
    private static int OnWindow(nint hwnd, nint data)
    {
        ((List<nint>)GCHandle.FromIntPtr(data).Target!).Add(hwnd);
        return 1;
    }

    private bool OwnerIsFolio(nint hwnd, out uint pid)
    {
        _ = GetWindowThreadProcessId(hwnd, out pid);
        if (_isFolio.TryGetValue((int)pid, out bool known))
        {
            return known;
        }

        bool result;
        try
        {
            using Process process = Process.GetProcessById((int)pid);
            result = string.Equals(process.ProcessName, "Folio", StringComparison.OrdinalIgnoreCase) && process.StartTime >= _since;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return false;
        }

        _isFolio[(int)pid] = result;
        return result;
    }

    private unsafe void Report(nint hwnd, string what)
    {
        lock (_gate)
        {
            if (!_reported.Add(hwnd))
            {
                return;
            }

            char* buffer = stackalloc char[256];
            int length = GetWindowTextW(hwnd, buffer, 256);
            _violations.Add($"{DateTime.Now:HH:mm:ss.fff}: window '{new string(buffer, 0, length)}' (hwnd 0x{hwnd:X}) {what}");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public uint Size;
        public uint Flags;
        public nint Active;
        public nint Focus;
        public nint Capture;
        public nint MenuOwner;
        public nint MoveSize;
        public nint Caret;
        public int CaretLeft;
        public int CaretTop;
        public int CaretRight;
        public int CaretBottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint hwnd, out uint processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetGUIThreadInfo(uint threadId, ref GuiThreadInfo info);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint hwnd);

    [LibraryImport("user32.dll")]
    private static unsafe partial int EnumWindows(delegate* unmanaged<nint, nint, int> callback, nint data);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW")]
    private static unsafe partial int GetWindowTextW(nint hwnd, char* text, int maxCount);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindowLongPtrW(nint hwnd, int index);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetLastInputInfo(ref LastInputInfo info);

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfoW(uint action, uint param, ref uint value, uint winIni);
}
