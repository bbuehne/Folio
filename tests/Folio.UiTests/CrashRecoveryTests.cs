using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Folio.Core.Paths;
using Folio.Core.Session;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// Crash handling end to end (folio-8gx.3, ADR 0800) in the real Folio.exe. Each test makes a buffer unsaved through the real
/// page path (Format Markdown Table from the command palette: an ordinary user edit in Monaco that reaches Core through the
/// bridge), then crashes Folio a different way, then checks that the next start brings the text back unsaved, says so in the
/// recovery notice, and that the user's file is byte-identical. The crash triggers are the test-only commands of
/// <c>FOLIO_TEST_CRASH_COMMANDS</c> (honoured only with an overridden data directory). Everything runs in no-activate mode
/// with a private data directory; only processes these tests started are killed (by id).
/// </summary>
public class CrashRecoveryTests
{
    private const string Before = "# Prices\r\n\r\n| Name | Qty |\r\n|-|-:|\r\n| apple | 3 |\r\n| fig | 12 |\r\n\r\nAfter the table.\r\n";
    private const string After = "# Prices\r\n\r\n| Name  | Qty |\r\n| ----- | --: |\r\n| apple |   3 |\r\n| fig   |  12 |\r\n\r\nAfter the table.\r\n";

    private static readonly Dictionary<string, string> CrashCommands = new() { ["FOLIO_TEST_CRASH_COMMANDS"] = "1" };

    /// <summary>A background write would only come after an hour: anything on disk was written by the crash path.</summary>
    private static readonly Dictionary<string, string> CrashCommandsNoBackgroundWrites = new()
    {
        ["FOLIO_TEST_CRASH_COMMANDS"] = "1",
        ["FOLIO_TEST_SESSION_DEBOUNCE_SECONDS"] = "3600",
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_unhandled_exception_on_a_background_thread_saves_the_unsaved_text_and_the_next_start_restores_it()
    {
        using var workspace = new TestWorkspace();
        string file = await WriteFileAsync(workspace);
        // folio-8gx.7: this test once saw a Folio window take the foreground. The watcher also catches an activation the
        // foreground lock refused (a window becoming active in Folio's own UI thread), through the crash and the relaunch.
        using var watcher = FolioActivationWatcher.Start();

        using (FolioApp app = FolioApp.Launch(workspace.Args("--line", "5", file), CrashCommandsNoBackgroundWrites))
        {
            Window main = await MakeDirtyAsync(app);
            Assert.Empty(BufferFiles(workspace)); // nothing written yet: background writes are an hour away
            FolioApp.AssertNoActivateStyle(main);

            RunPaletteCommand(main, "Test: Crash on a Background Thread", "test.crashBackgroundThread");

            Assert.True(
                Retry.WhileFalse(() => app.Application.HasExited, FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result,
                "the unhandled exception must end Folio");
        }

        string report = SingleCrashReport(workspace);
        string text = await File.ReadAllTextAsync(report, Ct);
        Assert.Contains("AppDomain.UnhandledException", text, StringComparison.Ordinal);
        Assert.Contains("Test crash on a background thread", text, StringComparison.Ordinal);
        Assert.Contains("Unsaved buffers : Written", text, StringComparison.Ordinal);
        Assert.DoesNotContain("apple", text, StringComparison.Ordinal); // never document text
        await AssertRestoredDirtyAsync(workspace, file);
        await AssertRelaunchShowsRestoredAsync(workspace, "Show crash report");

        string[] violations = watcher.Stop();
        TestContext.Current.SendDiagnosticMessage($"[folio-8gx.7] {watcher.Describe()}");
        Assert.True(violations.Length == 0, "A Folio window was activated:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public async Task A_storm_of_UI_thread_exceptions_saves_the_unsaved_text_ends_Folio_and_the_next_start_restores_it()
    {
        using var workspace = new TestWorkspace();
        string file = await WriteFileAsync(workspace);

        using (FolioApp app = FolioApp.Launch(workspace.Args("--line", "5", file), CrashCommandsNoBackgroundWrites))
        {
            Window main = await MakeDirtyAsync(app);
            RunPaletteCommand(main, "Test: Exception Storm on the UI Thread", "test.uiExceptionStorm");

            Assert.True(
                Retry.WhileFalse(() => app.Application.HasExited, FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result,
                "the exception storm must end Folio");
            Assert.Equal(1, app.Application.ExitCode); // ExitCodes.InternalError
        }

        string text = await File.ReadAllTextAsync(SingleCrashReport(workspace), Ct);
        Assert.Contains("Dispatcher.UnhandledException (repeated)", text, StringComparison.Ordinal);
        // The first exceptions of the storm already wrote the buffers (non-fatal path); the fatal path then finds them current.
        Assert.Matches(@"Unsaved buffers : (Written|NothingToWrite) ", text);        await AssertRestoredDirtyAsync(workspace, file);
        await AssertRelaunchShowsRestoredAsync(workspace, "Show crash report");
    }

    [Fact]
    public async Task One_UI_thread_exception_and_an_unobserved_task_exception_keep_Folio_running_and_the_text_is_saved_at_once()
    {
        using var workspace = new TestWorkspace();
        string file = await WriteFileAsync(workspace);

        using FolioApp app = FolioApp.Launch(workspace.Args("--line", "5", file), CrashCommandsNoBackgroundWrites);
        Window main = await MakeDirtyAsync(app);

        RunPaletteCommand(main, "Test: Throw on the UI Thread", "test.throwOnUiThread");

        // No-activate mode shows Folio's own non-activating message (ADR 0114) instead of a MessageBox.
        // MainWindow is ruled out before the descendant search: its subtree holds the WebView2s (folio-eqx).
        Window message = Retry.WhileNull(
            () => app.Application.GetAllTopLevelWindows(app.Automation).FirstOrDefault(w => w.AutomationId != "MainWindow" && w.FindFirstDescendant(cf => cf.ByAutomationId("OkButton")) is not null),
            FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result
            ?? throw new TimeoutException("The error message did not appear.");
        Assert.Contains("Folio is still running and your unsaved changes are kept", DescendantText(message), StringComparison.Ordinal);
        FolioApp.Find(message, "OkButton").AsButton().Invoke();

        // The buffers were written right after the exception, not by the (hour-long) background debounce.
        Assert.True(
            Retry.WhileFalse(() => BufferFiles(workspace).Length == 1, FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result,
            "a UI-thread exception must write the unsaved buffers at once");

        RunPaletteCommand(main, "Test: Unobserved Task Exception", "test.unobservedTask");
        Assert.True(
            Retry.WhileFalse(() => LogText(workspace).Contains("Unobserved task exception (Folio keeps running)", StringComparison.Ordinal), FolioApp.Timeout, TimeSpan.FromMilliseconds(200)).Result,
            "the unobserved task exception must be logged");

        Assert.False(app.Application.HasExited);
        Assert.True(FolioApp.HasVisibleChild(FolioApp.WaitForTabs(main, "prices.md")[0], "DirtyMarker"));
        Assert.Contains("Unhandled exception on the UI thread (Folio keeps running", LogText(workspace), StringComparison.Ordinal);
        Assert.Empty(CrashReports(workspace)); // not a crash
        Assert.Equal(Before, Encoding.UTF8.GetString(await File.ReadAllBytesAsync(file, Ct)));
    }

    [Fact]
    public async Task A_hard_kill_after_the_background_write_loses_nothing_and_the_next_start_says_Folio_closed_unexpectedly()
    {
        using var workspace = new TestWorkspace();
        string file = await WriteFileAsync(workspace);

        using (FolioApp app = FolioApp.Launch(workspace.Args("--line", "5", file)))
        {
            await MakeDirtyAsync(app);
            var sinceDirty = Stopwatch.StartNew();

            // The normal background write (1 s quiet, at most 5 s) protects the text without any crash handler.
            Assert.True(
                Retry.WhileFalse(() => BufferFiles(workspace).Length == 1, FolioApp.Timeout, TimeSpan.FromMilliseconds(50)).Result,
                "the background session write never wrote the unsaved buffer");
            TestContext.Current.TestOutputHelper?.WriteLine($"unsaved buffer on disk {sinceDirty.ElapsedMilliseconds} ms after the tab showed unsaved");
            Assert.True(sinceDirty.Elapsed < TimeSpan.FromSeconds(6), $"the buffer took {sinceDirty.Elapsed} to reach the disk");

            // Like Task Manager's End task / a power cut as far as Folio can tell: no handler runs.
            using Process process = Process.GetProcessById(app.Application.ProcessId);
            process.Kill();
            Assert.True(process.WaitForExit(FolioApp.Timeout));
        }

        Assert.Empty(CrashReports(workspace)); // a hard kill runs no code
        await AssertRestoredDirtyAsync(workspace, file);
        await AssertRelaunchShowsRestoredAsync(workspace, "Show log");
    }

    /// <summary>
    /// folio-8gx.12: the same hard kill, with every session write step slowed down (<c>FOLIO_TEST_SESSION_STEP_PAUSE_MS</c>), so
    /// the kill lands as soon as an unsaved buffer file is visible, with the rest of the write still to come. Before the fix a
    /// buffer file was visible before the session that references it was written, and this failed every time (restored clean).
    /// </summary>
    [Fact]
    public async Task A_hard_kill_the_moment_a_buffer_file_appears_in_a_slowed_write_still_restores_the_unsaved_text()
    {
        using var workspace = new TestWorkspace();
        string file = await WriteFileAsync(workspace);

        using (FolioApp app = FolioApp.Launch(workspace.Args("--line", "5", file), new Dictionary<string, string> { ["FOLIO_TEST_SESSION_STEP_PAUSE_MS"] = "1500" }))
        {
            await MakeDirtyAsync(app);
            Assert.True(
                Retry.WhileFalse(() => BufferFiles(workspace).Length == 1, TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(20)).Result,
                "the session write never wrote the unsaved buffer");

            using Process process = Process.GetProcessById(app.Application.ProcessId);
            process.Kill();
            Assert.True(process.WaitForExit(FolioApp.Timeout));
        }

        Assert.Empty(CrashReports(workspace));
        await AssertRestoredDirtyAsync(workspace, file);
        await AssertRelaunchShowsRestoredAsync(workspace, "Show log");
    }

    [Fact]
    public async Task Killing_the_WebView2_browser_process_rebuilds_the_editor_from_Folio_s_copy_and_says_so()
    {
        using var workspace = new TestWorkspace();
        string file = await WriteFileAsync(workspace);

        using (FolioApp app = FolioApp.Launch(workspace.Args("--line", "5", file), CrashCommandsNoBackgroundWrites))
        {
            Window main = await MakeDirtyAsync(app);
            int[] browsers = ChildProcesses(app.Application.ProcessId, "msedgewebview2.exe");
            Assert.NotEmpty(browsers);
            foreach (int pid in browsers)
            {
                using Process browser = Process.GetProcessById(pid);
                browser.Kill(entireProcessTree: true);
            }

            AutomationElement banner = WaitForShownBanner(main);
            Assert.Equal("Part of the editor stopped unexpectedly and was restarted.", FolioApp.Find(banner, "Recovery_Message").Name);
            Assert.False(app.Application.HasExited);
            Assert.True(FolioApp.HasVisibleChild(FolioApp.WaitForTabs(main, "prices.md")[0], "DirtyMarker"));
            // A new browser process serves the rebuilt editor.
            Assert.True(
                Retry.WhileFalse(() => ChildProcesses(app.Application.ProcessId, "msedgewebview2.exe").Except(browsers).Any(), FolioApp.Timeout, TimeSpan.FromMilliseconds(200)).Result,
                "no new WebView2 browser process started");
            FolioApp.Find(banner, "Recovery_Dismiss").AsButton().Invoke();
            Assert.True(Retry.WhileFalse(() => FolioApp.TryRegion(main, "RecoveryBanner") is null or { IsOffscreen: true }, FolioApp.Timeout).Result);

            // Then the process dies: the crash path writes the buffer the host kept through the browser crash.
            RunPaletteCommand(main, "Test: Crash on a Background Thread", "test.crashBackgroundThread");
            Assert.True(Retry.WhileFalse(() => app.Application.HasExited, FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result);
        }

        await AssertRestoredDirtyAsync(workspace, file);
    }

    // ---- helpers ----

    private static async Task<string> WriteFileAsync(TestWorkspace workspace)
    {
        string file = Path.Combine(workspace.Root, "prices.md");
        await File.WriteAllBytesAsync(file, Encoding.UTF8.GetBytes(Before), Ct);
        return file;
    }

    /// <summary>Formats the table at the caret through the palette (a real Monaco edit) and waits for the unsaved marker.</summary>
    private static Task<Window> MakeDirtyAsync(FolioApp app)
    {
        Window main = app.WaitForWindow();
        FolioApp.WaitForTabs(main, "prices.md");
        FolioApp.WaitForStatus(main, "StatusPosition", e => e.Name == "Ln 5, Col 1");
        RunPaletteCommand(main, "Format Markdown Table", "markdown.formatTable");
        Assert.True(
            Retry.WhileFalse(() => FolioApp.HasVisibleChild(FolioApp.WaitForTabs(main, "prices.md")[0], "DirtyMarker"), FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result,
            "the page's edit must reach the tab and mark it unsaved");
        return Task.FromResult(main);
    }

    private static void RunPaletteCommand(Window main, string query, string commandId)
    {
        FolioApp.InvokeMenu(main, "Menu_Tools", "app.commandPalette");
        AutomationElement palette = Retry.WhileNull(
            () => FolioApp.TryDialog(main, "CommandPalette")
                ?? main.FindAllChildren(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Window)).FirstOrDefault(w => w.AutomationId == "CommandPalette"),
            FolioApp.Timeout,
            TimeSpan.FromMilliseconds(100)).Result ?? throw new TimeoutException("The command palette did not appear.");
        FolioApp.Find(palette, "PaletteQuery").Patterns.Value.Pattern.SetValue(query);
        AutomationElement row = FolioApp.WaitForElement(palette, "Palette_" + commandId);
        Assert.True(row.IsEnabled, commandId + " must be available");
        FolioApp.Find(palette, "PaletteRun").AsButton().Invoke();
    }

    /// <summary>Reads the session the way the next start does (Core's own reader) and checks the restored unsaved text.</summary>
    private static async Task AssertRestoredDirtyAsync(TestWorkspace workspace, string file)
    {
        Assert.Equal(Before, Encoding.UTF8.GetString(await File.ReadAllBytesAsync(file, Ct))); // the user's file is untouched
        using var store = new SessionStore(AppPaths.FromEnvironment(workspace.DataDir));
        SessionRestoreResult result = await store.RestoreAsync(Ct);
        TabRestore tab = Assert.Single(Assert.Single(result.Windows).Tabs);
        Assert.Equal(file, tab.Tab.Path, ignoreCase: true);
        var dirty = Assert.IsType<TabRestoreOutcome.DirtyRestored>(tab.Outcome);
        Assert.Equal(After, dirty.Buffer.Text);
    }

    /// <summary>Starts Folio again: the tab is back unsaved and the recovery notice says so.</summary>
    private static async Task AssertRelaunchShowsRestoredAsync(TestWorkspace workspace, string detailsButton)
    {
        using FolioApp again = FolioApp.Launch(workspace.Args());
        Window main = again.WaitForWindow();
        AutomationElement tab = FolioApp.WaitForTabs(main, "prices.md")[0];
        Assert.True(FolioApp.HasVisibleChild(tab, "DirtyMarker"), "the restored tab must show the unsaved marker");

        AutomationElement banner = WaitForShownBanner(main);
        Assert.Equal("Folio closed unexpectedly. Your unsaved changes were restored.", FolioApp.Find(banner, "Recovery_Message").Name);
        Assert.Contains("1 tab has its unsaved changes back", FolioApp.Find(banner, "Recovery_Detail").Name, StringComparison.Ordinal);
        Assert.Equal(detailsButton, FolioApp.Find(banner, "Recovery_ShowDetails").Name);
        // Never invoked here: it would open File Explorer on the desktop.

        FolioApp.Find(banner, "Recovery_Dismiss").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => FolioApp.TryRegion(main, "RecoveryBanner") is null or { IsOffscreen: true }, FolioApp.Timeout).Result,
            "Dismiss must hide the notice");
        await Task.CompletedTask;
    }

    /// <summary>The recovery notice, a direct child of the window; a collapsed one stays in the UIA tree, offscreen.</summary>
    private static AutomationElement WaitForShownBanner(Window main) =>
        Retry.WhileNull(
            () => FolioApp.TryRegion(main, "RecoveryBanner") is { IsOffscreen: false } shown ? shown : null,
            FolioApp.Timeout,
            TimeSpan.FromMilliseconds(100)).Result
        ?? throw new TimeoutException("The recovery notice did not appear.");

    private static string[] BufferFiles(TestWorkspace workspace)
    {
        string dir = AppPaths.FromEnvironment(workspace.DataDir).HotExitDirectory;
        return Directory.Exists(dir) ? Directory.GetFiles(dir, "*.fhx") : [];
    }

    private static string[] CrashReports(TestWorkspace workspace)
    {
        string dir = AppPaths.FromEnvironment(workspace.DataDir).CrashDirectory;
        return Directory.Exists(dir) ? Directory.GetFiles(dir, "crash-*.txt") : [];
    }

    private static string SingleCrashReport(TestWorkspace workspace) => Assert.Single(CrashReports(workspace));

    private static string LogText(TestWorkspace workspace)
    {
        string dir = AppPaths.FromEnvironment(workspace.DataDir).LogsDirectory;
        var text = new StringBuilder();
        foreach (string log in Directory.Exists(dir) ? Directory.GetFiles(dir, "*.log") : [])
        {
            using var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            text.Append(reader.ReadToEnd());
        }

        return text.ToString();
    }

    private static string DescendantText(AutomationElement root) =>
        string.Join(" ", root.FindAllDescendants().Select(e => e.Name));

    /// <summary>Direct children of <paramref name="parentId"/> with the given image name (Toolhelp snapshot).</summary>
    private static int[] ChildProcesses(int parentId, string imageName)
    {
        var children = new List<int>();
        nint snapshot = CreateToolhelp32Snapshot(0x2 /* TH32CS_SNAPPROCESS */, 0);
        if (snapshot == -1)
        {
            return [];
        }

        try
        {
            var entry = new ProcessEntry32 { Size = (uint)Marshal.SizeOf<ProcessEntry32>() };
            for (bool more = Process32FirstW(snapshot, ref entry); more; more = Process32NextW(snapshot, ref entry))
            {
                if (entry.ParentProcessId == parentId && string.Equals(entry.ExeFile, imageName, StringComparison.OrdinalIgnoreCase))
                {
                    children.Add((int)entry.ProcessId);
                }
            }
        }
        finally
        {
            CloseHandle(snapshot);
        }

        return [.. children];
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry32
    {
        public uint Size;
        public uint Usage;
        public uint ProcessId;
        public nint DefaultHeapId;
        public uint ModuleId;
        public uint Threads;
        public uint ParentProcessId;
        public int PriorityClassBase;
        public uint Flags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string ExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32FirstW(nint snapshot, ref ProcessEntry32 entry);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32NextW(nint snapshot, ref ProcessEntry32 entry);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(nint handle);
}
