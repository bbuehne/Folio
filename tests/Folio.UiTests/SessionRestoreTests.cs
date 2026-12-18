using System.Diagnostics;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Folio.Core.Documents;
using Folio.Core.Paths;
using Folio.Core.Session;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// Session restore and hot exit end to end (folio-72m.20, ADR 0100 to 0102). The editor does not exist yet, so
/// unsaved text cannot be typed: tests seed the previous session with Core's public <see cref="SessionStore"/> API in
/// the test's private data directory, launch Folio, and read the result back with the same API after Folio exits or
/// is killed. Folio is driven only through UI Automation (ADR 0072).
/// </summary>
public class SessionRestoreTests
{
    /// <summary>
    /// Folio launched by these tests must not take keyboard focus from the person at the desktop: FOLIO_NO_ACTIVATE=1
    /// (no-activate mode, added by the Folio.Snap work; honoured only with an overridden data dir, which every test
    /// uses). Set on this test process so every Folio.exe it starts inherits it; until that mode is merged it is ignored.
    /// </summary>
    public SessionRestoreTests()
    {
        Environment.SetEnvironmentVariable("FOLIO_NO_ACTIVATE", "1");
        Environment.SetEnvironmentVariable(Folio.Core.CommandLine.TestMonitor.EnvironmentVariable, FolioApp.TestMonitorValue);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Dirty_buffers_from_the_last_session_come_back_as_dirty_tabs_and_the_file_is_untouched()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("encoding", "utf8-bom-crlf.md");
        byte[] fileBytes = await File.ReadAllBytesAsync(file, Ct);
        Seed seed = await SeedAsync(workspace, file);

        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window window = app.WaitForWindow();

        AutomationElement[] tabs = FolioApp.WaitForTabs(window, "utf8-bom-crlf.md", "Untitled-3");
        Assert.StartsWith(file + ". ", tabs[0].HelpText, StringComparison.Ordinal); // path, then the watch mode (ADR 0838)
        Assert.True(Retry.WhileFalse(() => window.Title == "utf8-bom-crlf.md* - Folio", FolioApp.Timeout).Result, window.Title);
        Assert.True(HasDirtyMarker(tabs[0]), "the restored file tab must show the unsaved marker");
        Assert.True(HasDirtyMarker(tabs[1]), "the restored untitled tab must show the unsaved marker");
        FolioApp.WaitForStatus(window, "StatusEncoding", e => e.Name == "Encoding: UTF-8 with BOM");
        FolioApp.WaitForStatus(window, "StatusLineEnding", e => e.Name == "Line endings: CRLF");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Split");

        Assert.Equal(fileBytes, await File.ReadAllBytesAsync(file, Ct)); // restoring never writes the user's file
        Assert.NotNull(seed.Edited);
    }

    [Fact]
    public async Task Closing_the_window_with_hot_exit_on_does_not_prompt_and_the_buffers_are_kept_byte_exact()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("encoding", "utf8-bom-crlf.md");
        Seed seed = await SeedAsync(workspace, file);

        using (FolioApp app = FolioApp.Launch(workspace.Args()))
        {
            Window window = app.WaitForWindow();
            FolioApp.WaitForTabs(window, "utf8-bom-crlf.md", "Untitled-3");

            window.Close(); // the title-bar X: last window, hot exit on, so no unsaved-changes prompt

            Assert.True(
                Retry.WhileFalse(() => app.Application.HasExited, FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result,
                "Folio did not exit: a prompt may be open although hot exit protects every dirty tab");
        }

        await AssertBuffersAsync(workspace, seed);

        // And the next launch shows them again.
        using FolioApp again = FolioApp.Launch(workspace.Args());
        Window second = again.WaitForWindow();
        AutomationElement[] tabs = FolioApp.WaitForTabs(second, "utf8-bom-crlf.md", "Untitled-3");
        Assert.True(HasDirtyMarker(tabs[0]) && HasDirtyMarker(tabs[1]));
    }

    [Fact]
    public async Task Killing_Folio_after_a_session_write_restores_the_latest_state_on_relaunch()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("encoding", "utf8-bom-crlf.md");
        string added = workspace.CopyFixture("markdown", "alerts.md");
        Seed seed = await SeedAsync(workspace, file);

        using (FolioApp app = FolioApp.Launch(workspace.Args()))
        {
            Window window = app.WaitForWindow();
            FolioApp.WaitForTabs(window, "utf8-bom-crlf.md", "Untitled-3");

            // Change the session while running: a second launch adds a file to the restored window.
            ProcessResult second = FolioApp.Run(workspace.Args(added), FolioApp.Timeout);
            Assert.True(second.ExitCode == 0, $"second launch exited {second.ExitCode}: {second.StdErr}");
            FolioApp.WaitForTabs(window, "utf8-bom-crlf.md", "Untitled-3", "alerts.md");

            // Wait (polling the store's own reader) until the running app has written that state, then crash it.
            Assert.True(
                Retry.WhileFalse(() => SessionPaths(workspace).Contains(added, StringComparer.OrdinalIgnoreCase), FolioApp.Timeout, TimeSpan.FromMilliseconds(200)).Result,
                "the running app never wrote a session that includes the added file");
            using Process process = Process.GetProcessById(app.Application.ProcessId);
            process.Kill();
            Assert.True(process.WaitForExit(FolioApp.Timeout));
        }

        await AssertBuffersAsync(workspace, seed);

        using FolioApp relaunched = FolioApp.Launch(workspace.Args());
        Window restored = relaunched.WaitForWindow();
        AutomationElement[] tabs = FolioApp.WaitForTabs(restored, "utf8-bom-crlf.md", "Untitled-3", "alerts.md");
        Assert.True(HasDirtyMarker(tabs[0]) && HasDirtyMarker(tabs[1]));
        Assert.False(HasDirtyMarker(tabs[2]));
    }

    [Fact]
    public async Task With_hot_exit_off_closing_the_window_asks_about_unsaved_changes()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "hotExit": false }""");
        string file = workspace.CopyFixture("encoding", "utf8-bom-crlf.md");
        await SeedAsync(workspace, file);

        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window window = app.WaitForWindow();
        // ADR 0082: buffers written while hot exit was on are still restored after it is turned off.
        FolioApp.WaitForTabs(window, "utf8-bom-crlf.md", "Untitled-3");

        Window prompt = CloseAndWaitForDialog(app, window);
        AutomationElement items = FolioApp.Find(prompt, "DialogItems");
        Assert.Equal(2, items.FindAllChildren().Length);
        FolioApp.Find(prompt, "CancelButton").AsButton().Invoke();

        Assert.True(Retry.WhileTrue(() => FindDialog(app, window) is not null, FolioApp.Timeout).Result);
        Assert.False(app.Application.HasExited, "Cancel must keep Folio running");
        FolioApp.WaitForTabs(window, "utf8-bom-crlf.md", "Untitled-3");

        // Don't save: Folio exits and the next session has the file tab (from disk) and no buffers (ADR 0082).
        FolioApp.Find(CloseAndWaitForDialog(app, window), "DontSaveButton").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => app.Application.HasExited, FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result);

        using var store = new SessionStore(PathsOf(workspace));
        SessionRestoreResult result = await store.RestoreAsync(Ct);
        TabRestore only = Assert.Single(Assert.Single(result.Windows).Tabs);
        Assert.IsType<TabRestoreOutcome.Clean>(only.Outcome);
        Assert.Empty(Directory.EnumerateFiles(PathsOf(workspace).HotExitDirectory, "*.fhx"));
    }

    [Fact]
    public async Task Windows_come_back_with_their_placement_and_maximized_state()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("markdown", "alerts.md");
        TextDocument loaded = (await DocumentFile.LoadAsync(file, cancellationToken: Ct)).Document!;
        TextDocument draft = TextDocument.Create("draft", DocumentEncoding.Utf8, LineEnding.Lf);
        var normal = new PlacementRect(120, 90, 900, 600);
        using (var store = new SessionStore(PathsOf(workspace)))
        {
            await store.ExitAsync(new SessionSnapshot(
            [
                new WindowSnapshot(new WindowPlacement(new PlacementRect(60, 40, 700, 500), IsMaximized: true),
                    [new TabSnapshot(Guid.NewGuid().ToString("N"), loaded, false) { Path = file }], 0),
                new WindowSnapshot(new WindowPlacement(normal, IsMaximized: false),
                    [new TabSnapshot(Guid.NewGuid().ToString("N"), draft, true) { UntitledNumber = 1 }], 0),
            ], ActiveWindowIndex: 1), Ct);
        }

        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window[] windows = [];
        Assert.True(Retry.WhileFalse(
            () => (windows = [.. app.Application.GetAllTopLevelWindows(app.Automation).Where(w => w.AutomationId == "MainWindow")]).Length == 2,
            FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result, $"expected 2 windows, saw {windows.Length}");
        Window maximized = windows.Single(w => w.Title.StartsWith("alerts.md", StringComparison.Ordinal));
        Window restored = windows.Single(w => w.Title.StartsWith("Untitled-1", StringComparison.Ordinal));

        Assert.Equal(FlaUI.Core.Definitions.WindowVisualState.Maximized, maximized.Patterns.Window.Pattern.WindowVisualState.Value);
        Assert.Equal(FlaUI.Core.Definitions.WindowVisualState.Normal, restored.Patterns.Window.Pattern.WindowVisualState.Value);
        // UIA reports physical pixels; the DIP size 900 x 600 keeps its 3:2 shape at any scale.
        System.Drawing.Rectangle bounds = restored.BoundingRectangle;
        Assert.InRange(bounds.Width / (double)bounds.Height, 1.45, 1.55);

        // Close the clean maximized window (one of two: closes), then the last one (exit: the dirty tab is kept).
        maximized.Close();
        Assert.True(Retry.WhileFalse(
            () => app.Application.GetAllTopLevelWindows(app.Automation).Count(w => w.AutomationId == "MainWindow") == 1,
            FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result);
        restored.Close();
        Assert.True(Retry.WhileFalse(() => app.Application.HasExited, FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result);

        using var reader = new SessionStore(PathsOf(workspace));
        SessionRestoreResult result = await reader.RestoreAsync(Ct);
        WindowRestore only = Assert.Single(result.Windows);
        Assert.NotNull(only.Placement);
        Assert.False(only.Placement!.IsMaximized);
        Assert.NotNull(only.Placement.WorkArea);
        Assert.InRange(only.Placement.Bounds.Width, normal.Width - 2, normal.Width + 2);
        Assert.InRange(only.Placement.Bounds.Height, normal.Height - 2, normal.Height + 2);
        Assert.InRange(only.Placement.Bounds.Left, normal.Left - 2, normal.Left + 2);
        Assert.InRange(only.Placement.Bounds.Top, normal.Top - 2, normal.Top + 2);
        Assert.IsType<TabRestoreOutcome.DirtyRestored>(Assert.Single(only.Tabs).Outcome);
    }

    [Fact]
    public async Task A_file_on_the_command_line_of_a_restoring_launch_opens_in_the_restored_window()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("encoding", "utf8-bom-crlf.md");
        string fromCli = workspace.CopyFixture("markdown", "alerts.md");
        await SeedAsync(workspace, file);

        using FolioApp app = FolioApp.Launch(workspace.Args(fromCli));
        Window window = app.WaitForWindow();

        FolioApp.WaitForTabs(window, "utf8-bom-crlf.md", "Untitled-3", "alerts.md");
        Assert.True(Retry.WhileFalse(() => window.Title == "alerts.md - Folio", FolioApp.Timeout).Result, window.Title);
        app.WaitForMainWindows(1);
    }

    // ---- helpers ----

    /// <summary>The modal unsaved-changes dialog: UIA may list it as a top-level window or as a child of its owner.</summary>
    private static Window? FindDialog(FolioApp app, Window owner) =>
        FolioApp.TryDialog(owner, "ShellDialog")
        ?? app.Application.GetAllTopLevelWindows(app.Automation).FirstOrDefault(w => w.AutomationId == "ShellDialog");

    /// <summary>
    /// Closes <paramref name="owner"/> (UIA WindowPattern.Close) and waits for the unsaved-changes dialog. The close
    /// is repeated while no dialog is shown and the window is enabled: right after a previous modal dialog the owner
    /// can still be disabled for a moment and ignore the close. A repeated close while the prompt is opening is
    /// harmless (a second exit request returns at once, ADR 0101).
    /// </summary>
    private static Window CloseAndWaitForDialog(FolioApp app, Window owner) =>
        Retry.WhileNull(
            () =>
            {
                Window? dialog = FindDialog(app, owner);
                if (dialog is null && owner.IsEnabled)
                {
                    owner.Close();
                }

                return dialog;
            },
            FolioApp.Timeout,
            TimeSpan.FromMilliseconds(500)).Result
        ?? throw new TimeoutException("The unsaved-changes dialog did not appear.");

    /// <summary>What the seeded session holds: an edited copy of a CRLF + BOM file and an untitled buffer.</summary>
    private sealed record Seed(string FilePath, TextDocument Edited, TextDocument Untitled);

    private static AppPaths PathsOf(TestWorkspace workspace) => AppPaths.Resolve(workspace.DataDir, _ => null, _ => workspace.DataDir);

    /// <summary>Writes a previous session: one window, the file (dirty, view mode split, active) and Untitled-3 (dirty).</summary>
    private static async Task<Seed> SeedAsync(TestWorkspace workspace, string file)
    {
        TextDocument loaded = (await DocumentFile.LoadAsync(file, cancellationToken: Ct)).Document
            ?? throw new InvalidOperationException("The fixture copy did not load.");
        TextDocument edited = loaded.ApplyEdits([new TextEdit(1, 1, 1, 1, "Edited before the restart. ")]);
        TextDocument untitled = TextDocument.Create("draft\r\nline two\n", DocumentEncoding.Utf16LeBom, LineEnding.CrLf);

        using var store = new SessionStore(PathsOf(workspace));
        SessionFlushResult result = await store.ExitAsync(new SessionSnapshot(
        [
            new WindowSnapshot(null,
            [
                new TabSnapshot(Guid.NewGuid().ToString("N"), edited, IsDirty: true) { Path = file, ViewMode = "split" },
                new TabSnapshot(Guid.NewGuid().ToString("N"), untitled, IsDirty: true) { UntitledNumber = 3 },
            ], ActiveTabIndex: 0),
        ]), Ct);
        Assert.True(result.Succeeded);
        Assert.Empty(result.UnprotectedTabIds);
        return new Seed(file, edited, untitled);
    }

    /// <summary>Reads the session Folio left behind and checks both buffers are exactly the seeded documents.</summary>
    private static async Task AssertBuffersAsync(TestWorkspace workspace, Seed seed)
    {
        using var store = new SessionStore(PathsOf(workspace));
        SessionRestoreResult result = await store.RestoreAsync(Ct);
        TabRestore[] tabs = [.. result.Windows.SelectMany(w => w.Tabs)];

        var file = Assert.IsType<TabRestoreOutcome.DirtyRestored>(tabs.Single(t => string.Equals(t.Tab.Path, seed.FilePath, StringComparison.OrdinalIgnoreCase)).Outcome);
        AssertSameDocument(seed.Edited, file.Buffer);
        Assert.Equal(DiskChange.Unchanged, file.DiskChange);

        var untitled = Assert.IsType<TabRestoreOutcome.DirtyRestored>(tabs.Single(t => t.Tab.UntitledNumber == 3).Outcome);
        AssertSameDocument(seed.Untitled, untitled.Buffer);
    }

    private static void AssertSameDocument(TextDocument expected, TextDocument actual)
    {
        Assert.Equal(expected.Text, actual.Text);
        Assert.Equal(expected.Encoding, actual.Encoding);
        Assert.Equal(expected.LineCount, actual.LineCount);
        Assert.Equal(DocumentCodec.Encode(expected).Sha256, DocumentCodec.Encode(actual).Sha256);
    }

    /// <summary>File paths of the tabs in the session file as Folio last wrote it (read-only; deletes nothing).</summary>
    private static string[] SessionPaths(TestWorkspace workspace)
    {
        using var store = new SessionStore(PathsOf(workspace));
        SessionRestoreResult result = store.RestoreAsync(Ct).GetAwaiter().GetResult();
        return [.. result.Windows.SelectMany(w => w.Tabs).Select(t => t.Tab.Path).OfType<string>()];
    }

    /// <summary>True when the tab's unsaved-changes marker is shown (a collapsed marker is not exposed or is off screen).</summary>
    private static bool HasDirtyMarker(AutomationElement tab) =>
        FolioApp.HasVisibleChild(tab, "DirtyMarker");
}
