using System.Diagnostics;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Folio.Core.Documents;
using Folio.Core.Paths;
using Folio.Core.Session;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The M1 shell features that had no FlaUI smoke test (folio-72m.13): save with exact bytes, the unsaved-changes
/// prompt's Save, revert, recent files, new and close window, <c>--new-window</c>, read-only files and the view
/// modes. Folio is driven only through UI Automation patterns (ADR 0072) in no-activate mode (ADR 0114). The editor
/// cannot be typed into without real input, so unsaved text is seeded as a hot-exit buffer with Core's public
/// <see cref="SessionStore"/> API in the test's private data directory, like <c>SessionRestoreTests</c>. The feature
/// to test table is in README.md.
/// </summary>
public class ShellFeatureTests
{
    private const string Prefix = "Edited before the restart. ";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task File_Save_writes_the_unsaved_buffer_with_the_original_bom_and_crlf_and_clears_the_marker()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("encoding", "utf8-bom-crlf.md");
        byte[] original = await File.ReadAllBytesAsync(file, Ct);
        byte[] expected = await SeedDirtyFileAsync(workspace, file);
        Assert.NotEqual(original, expected);

        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window window = app.WaitForWindow();
        AutomationElement tab = Assert.Single(FolioApp.WaitForTabs(window, "utf8-bom-crlf.md"));
        WaitForDirtyMarker(tab, shown: true);
        Assert.Equal(original, await File.ReadAllBytesAsync(file, Ct)); // restoring never writes

        FolioApp.InvokeMenu(window, "Menu_File", "file.save");

        WaitForDirtyMarker(FolioApp.WaitForTabs(window, "utf8-bom-crlf.md")[0], shown: false);
        Assert.Equal(expected, await File.ReadAllBytesAsync(file, Ct));
        Assert.Equal([0xEF, 0xBB, 0xBF], expected.Take(3).ToArray()); // BOM kept
        FolioApp.WaitForStatus(window, "StatusEncoding", e => e.Name == "Encoding: UTF-8 with BOM");
        FolioApp.WaitForStatus(window, "StatusLineEnding", e => e.Name == "Line endings: CRLF");
    }

    [Fact]
    public async Task With_hot_exit_off_choosing_Save_in_the_close_prompt_saves_the_file_exactly_and_exits()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "hotExit": false }""");
        string file = workspace.CopyFixture("encoding", "utf8-bom-crlf.md");
        byte[] expected = await SeedDirtyFileAsync(workspace, file);

        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "utf8-bom-crlf.md");

        Window prompt = CloseAndWaitForDialog(app, window);
        FolioApp.Find(prompt, "SaveButton").AsButton().Invoke();

        Assert.True(Retry.WhileFalse(() => app.Application.HasExited, FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result,
            "Folio did not exit after Save");
        Assert.Equal(expected, await File.ReadAllBytesAsync(file, Ct));
    }

    [Fact]
    public async Task File_Revert_discards_the_unsaved_buffer_after_confirmation_and_leaves_the_file_untouched()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("encoding", "utf8-bom-crlf.md");
        byte[] original = await File.ReadAllBytesAsync(file, Ct);
        await SeedDirtyFileAsync(workspace, file);

        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window window = app.WaitForWindow();
        WaitForDirtyMarker(Assert.Single(FolioApp.WaitForTabs(window, "utf8-bom-crlf.md")), shown: true);

        FolioApp.InvokeMenu(window, "Menu_File", "file.revert");

        // "Discard your changes ... and reload it from disk?" is a shell dialog; its confirm button is the default.
        Window dialog = Retry.WhileNull(
            () => window.ModalWindows.FirstOrDefault(w => w.AutomationId == "ShellDialog")
                  ?? app.Application.GetAllTopLevelWindows(app.Automation).FirstOrDefault(w => w.AutomationId == "ShellDialog"),
            FolioApp.Timeout,
            TimeSpan.FromMilliseconds(100)).Result
            ?? throw new TimeoutException("The revert confirmation did not appear.");
        AutomationElement[] buttons = dialog.FindAllDescendants(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Button));
        Assert.Contains(buttons, b => b.Name.Contains("Revert", StringComparison.OrdinalIgnoreCase));
        buttons.First(b => b.Name.Contains("Revert", StringComparison.OrdinalIgnoreCase)).AsButton().Invoke();

        WaitForDirtyMarker(FolioApp.WaitForTabs(window, "utf8-bom-crlf.md")[0], shown: false);
        Assert.Equal(original, await File.ReadAllBytesAsync(file, Ct));
    }

    [Fact]
    public void A_file_opened_from_the_command_line_is_listed_in_Open_Recent_and_choosing_it_reopens_it()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("markdown", "alerts.md");
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        AutomationElement[] tabs = FolioApp.WaitForTabs(window, "alerts.md");
        FolioApp.FindChild(tabs[0], "CloseTabButton").AsButton().Invoke();
        FolioApp.WaitForTabs(window);

        MenuItem fileMenu = FolioApp.TopMenu(window, "Menu_File");
        fileMenu.Expand();
        MenuItem recent = FolioApp.WaitForElement(fileMenu, "Menu_File_OpenRecent").AsMenuItem();
        recent.Expand();
        AutomationElement entry = FolioApp.WaitForElement(recent, "RecentFile_0", e => string.Equals(e.Name, file, StringComparison.OrdinalIgnoreCase));
        entry.AsMenuItem().Invoke();

        FolioApp.WaitForTabs(window, "alerts.md");
        Assert.True(Retry.WhileFalse(() => window.Title == "alerts.md - Folio", FolioApp.Timeout).Result, window.Title);
    }

    [Fact]
    public void Open_Recent_says_so_when_nothing_was_opened_yet()
    {
        using var workspace = new TestWorkspace();
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window window = app.WaitForWindow();

        MenuItem fileMenu = FolioApp.TopMenu(window, "Menu_File");
        fileMenu.Expand();
        MenuItem recent = FolioApp.WaitForElement(fileMenu, "Menu_File_OpenRecent").AsMenuItem();
        recent.Expand();
        AutomationElement none = FolioApp.WaitForElement(recent, "RecentFile_None");
        Assert.Equal("No recent files", none.Name);
        Assert.False(none.IsEnabled);
    }

    [Fact]
    public void New_Window_and_Close_Window_from_the_File_menu_open_and_close_a_second_window()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("markdown", "alerts.md");
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window first = app.WaitForWindow();
        FolioApp.WaitForTabs(first, "alerts.md");

        FolioApp.InvokeMenu(first, "Menu_File", "file.newWindow");
        Window[] both = app.WaitForMainWindows(2);
        Window second = both.Single(w => w.Title == "Folio"); // the new window is empty
        FolioApp.WaitForRegion(second, "EmptyState");

        FolioApp.InvokeMenu(second, "Menu_File", "file.closeWindow");

        Window[] left = app.WaitForMainWindows(1);
        Assert.Equal("alerts.md - Folio", left[0].Title);
        Assert.False(app.Application.HasExited);
    }

    [Fact]
    public void A_launch_with_new_window_opens_its_file_in_a_second_window_and_exits_0()
    {
        using var workspace = new TestWorkspace();
        string first = workspace.CopyFixture("markdown", "alerts.md");
        string second = workspace.CopyFixture("data", "sample.json");
        using FolioApp app = FolioApp.Launch(workspace.Args(first));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "alerts.md");

        ProcessResult result = FolioApp.Run(workspace.Args("--new-window", second), FolioApp.Timeout);

        Assert.True(result.ExitCode == 0, $"exit {result.ExitCode}: {result.StdErr}");
        Window[] windows = app.WaitForMainWindows(2);
        Assert.Contains(windows, w => FolioApp.Tabs(w).Select(t => t.Name).SequenceEqual(["alerts.md"]));
        Assert.Contains(windows, w => FolioApp.Tabs(w).Select(t => t.Name).SequenceEqual(["sample.json"]));
    }

    [Fact]
    public void A_read_only_file_shows_the_read_only_marker_banner_and_status_and_is_never_written()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("markdown", "alerts.md");
        byte[] before = File.ReadAllBytes(file);
        File.SetAttributes(file, FileAttributes.ReadOnly);
        try
        {
            using FolioApp app = FolioApp.Launch(workspace.Args(file));
            Window window = app.WaitForWindow();
            AutomationElement tab = Assert.Single(FolioApp.WaitForTabs(window, "alerts.md"));

            Assert.True(
                Retry.WhileFalse(() => FolioApp.HasVisibleChild(tab, "ReadOnlyMarker"), FolioApp.Timeout).Result,
                "the tab must show the read-only marker");
            FolioApp.WaitForStatus(window, "StatusReadOnly");
            Assert.NotNull(tab.FindFirstChild(cf => cf.ByAutomationId("ReadOnlyBanner")));
            Assert.Equal(before, File.ReadAllBytes(file));
        }
        finally
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }
    }

    [Fact]
    public void The_View_menu_switches_the_tab_between_raw_rendered_and_split_and_cycle_advances_it()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "view": { "defaultMode": "raw" } }"""); // the test switches from Raw (the default is rendered, ADR 0733)
        string file = workspace.CopyFixture("markdown", "alerts.md");
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "alerts.md");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Raw");

        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        FolioApp.InvokeMenu(window, "Menu_View", "view.split");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Split");

        FolioApp.InvokeMenu(window, "Menu_View", "view.raw");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Raw");

        FolioApp.InvokeMenu(window, "Menu_View", "view.cycle");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name != "View mode: Raw");
    }

    [Fact]
    public void View_toggle_outline_on_a_rendered_html_tab_brings_back_the_editor_page_beside_the_view()
    {
        // folio-y2u.7, ADR 0534: the outline lives in the editor page, which Rendered hides for HTML (ADR 0406), so the
        // command switches the tab to Split (and asks the page to open the panel).
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("html", "static.html");
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "static.html");
        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        FolioApp.InvokeMenu(window, "Menu_View", "view.toggleOutline");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Split");
    }

    [Fact]
    public void The_view_toolbar_switches_the_mode_through_UI_Automation_and_disables_modes_the_format_lacks()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "view": { "defaultMode": "raw" } }"""); // the test switches from Raw (the default is rendered, ADR 0733)
        string markdown = workspace.CopyFixture("markdown", "alerts.md");
        string text = Path.Combine(workspace.Root, "notes.txt");
        File.WriteAllText(text, "plain text\n");
        using FolioApp app = FolioApp.Launch(workspace.Args(markdown, text));
        Window window = app.WaitForWindow();
        AutomationElement[] tabs = FolioApp.WaitForTabs(window, "alerts.md", "notes.txt");
        AutomationElement toolbar = FolioApp.WaitForRegion(window, "ViewToolbar");

        // The text file is the active tab or becomes it: only Raw is offered.
        tabs[1].AsTabItem().Select();
        FolioApp.WaitForStatus(window, "StatusLanguage", e => e.Name == "Language: Plain Text");
        Assert.True(FolioApp.FindChild(toolbar, "Toolbar_view.raw").IsEnabled);
        Assert.False(FolioApp.FindChild(toolbar, "Toolbar_view.rendered").IsEnabled);
        Assert.False(FolioApp.FindChild(toolbar, "Toolbar_view.split").IsEnabled);

        tabs[0].AsTabItem().Select();
        FolioApp.WaitForStatus(window, "StatusLanguage", e => e.Name == "Language: Markdown");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Raw");
        Assert.True(FolioApp.FindChild(toolbar, "Toolbar_view.raw").AsToggleButton().IsToggled == true);

        FolioApp.FindChild(toolbar, "Toolbar_view.split").AsToggleButton().Toggle();
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Split");
        Assert.True(Retry.WhileFalse(() => FolioApp.FindChild(toolbar, "Toolbar_view.split").AsToggleButton().IsToggled == true, FolioApp.Timeout).Result);
        Assert.False(FolioApp.FindChild(toolbar, "Toolbar_view.raw").AsToggleButton().IsToggled == true);

        FolioApp.FindChild(toolbar, "Toolbar_view.rendered").AsToggleButton().Toggle();
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        FolioApp.FindChild(toolbar, "Toolbar_view.raw").AsToggleButton().Toggle();
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Raw");
    }

    // ---- helpers ----

    private static AppPaths PathsOf(TestWorkspace workspace) => AppPaths.Resolve(workspace.DataDir, _ => null, _ => workspace.DataDir);

    /// <summary>
    /// Seeds a previous session with one window holding <paramref name="file"/> as a dirty tab (<see cref="Prefix"/>
    /// inserted at the start) and returns the exact bytes Save must write.
    /// </summary>
    private static async Task<byte[]> SeedDirtyFileAsync(TestWorkspace workspace, string file)
    {
        TextDocument loaded = (await DocumentFile.LoadAsync(file, cancellationToken: Ct)).Document
            ?? throw new InvalidOperationException("The fixture copy did not load.");
        TextDocument edited = loaded.ApplyEdits([new TextEdit(1, 1, 1, 1, Prefix)]);

        using var store = new SessionStore(PathsOf(workspace));
        SessionFlushResult result = await store.ExitAsync(new SessionSnapshot(
        [
            new WindowSnapshot(null,
            [
                new TabSnapshot(Guid.NewGuid().ToString("N"), edited, IsDirty: true) { Path = file, ViewMode = "raw" },
            ], ActiveTabIndex: 0),
        ]), Ct);
        Assert.True(result.Succeeded);
        Assert.Empty(result.UnprotectedTabIds);
        return DocumentCodec.Encode(edited).Bytes.ToArray();
    }

    private static void WaitForDirtyMarker(AutomationElement tab, bool shown) =>
        Assert.True(
            Retry.WhileFalse(
                () => FolioApp.HasVisibleChild(tab, "DirtyMarker") == shown,
                FolioApp.Timeout,
                TimeSpan.FromMilliseconds(100)).Result,
            shown ? "the tab must show the unsaved marker" : "the tab must not show the unsaved marker");

    private static Window? FindDialog(FolioApp app, Window owner) =>
        owner.ModalWindows.FirstOrDefault(w => w.AutomationId == "ShellDialog")
        ?? app.Application.GetAllTopLevelWindows(app.Automation).FirstOrDefault(w => w.AutomationId == "ShellDialog");

    /// <summary>Closes <paramref name="owner"/> (UIA WindowPattern.Close), repeating while no dialog shows, and waits for the prompt.</summary>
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
}
