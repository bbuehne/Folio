using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Folio.Core.Documents;
using Folio.Core.Paths;
using Folio.Core.Session;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// A file another process rewrites, in the real Folio.exe (SPEC 5.4, folio-e33.5, ADR 0360): a clean tab reloads by itself
/// or shows the "changed on disk" banner, a tab with unsaved text shows the diverged banner, a deleted file shows the deleted
/// banner, and a background tab only gets the marker. Folio is driven through UI Automation patterns only (ADR 0072) in
/// no-activate mode (ADR 0114); the other process is this test writing to a file in its private folder. Unsaved text is
/// seeded as a hot-exit buffer (the editor cannot be typed into without real input). Waits poll a condition; there are
/// no fixed sleeps. The reload and the diff view itself are covered in Core, the view-model tests and the web layer.
/// </summary>
public class ExternalChangeBannerTests
{
    private const string AutoReloadOff = """{ "watchMode": { "default": "monitored" } }""";
    private const string Original = "alpha beta gamma\n";
    private const string Changed = "alpha beta gamma delta epsilon\n";
    internal static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    internal static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_clean_file_changed_by_another_process_reloads_by_itself_when_auto_reload_is_on_and_shows_no_banner()
    {
        using var workspace = new TestWorkspace();
        string file = WriteFile(workspace, "notes.md", Original);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "notes.md");
        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 3 words");

        await File.WriteAllTextAsync(file, Changed, Ct);

        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 5 words");
        AutomationElement tab = Assert.Single(FolioApp.WaitForTabs(window, "notes.md"));
        Assert.Null(VisibleBanner(tab));
        Assert.False(FolioApp.HasVisibleChild(tab, "ChangedOnDiskMarker"));
        Assert.False(FolioApp.HasVisibleChild(tab, "DirtyMarker"));
        Assert.Equal(Changed, await File.ReadAllTextAsync(file, Ct)); // Folio never rewrote it
    }

    [Fact]
    public async Task With_auto_reload_off_a_changed_clean_file_shows_the_banner_with_Reload_and_Show_changes_and_Reload_loads_it()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings(AutoReloadOff);
        string file = WriteFile(workspace, "notes.md", Original);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "notes.md");
        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 3 words");

        await File.WriteAllTextAsync(file, Changed, Ct);

        AutomationElement banner = WaitForBanner(window, "notes.md");
        Assert.Contains("changed on disk", banner.Name, StringComparison.Ordinal);
        Assert.Equal(["Reload", "Show changes", "Keep mine"], ButtonNames(banner));
        // Monitored (auto-reload off): the tab's dot says a newer version is on disk; the info glyph would say it twice (owner, 2026-12-18).
        Assert.True(FolioApp.HasVisibleChild(FolioApp.WaitForTabs(window, "notes.md")[0], "Tab_WatchModeDot"));
        Assert.False(FolioApp.HasVisibleChild(FolioApp.WaitForTabs(window, "notes.md")[0], "ChangedOnDiskMarker"), "one marker per state, not two");
        Assert.False(FolioApp.HasVisibleChild(FolioApp.WaitForTabs(window, "notes.md")[0], "ExternallyChangedMarker"), "one marker per state, not two (folio-ojg)");
        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 3 words"); // not reloaded

        FolioApp.FindChild(banner, "ExternalChange_Reload").AsButton().Invoke();

        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 5 words");
        WaitUntil(() => VisibleBanner(FolioApp.WaitForTabs(window, "notes.md")[0]) is null, "the banner must go after Reload");
        Assert.False(FolioApp.HasVisibleChild(FolioApp.WaitForTabs(window, "notes.md")[0], "ChangedOnDiskMarker"));
        Assert.False(FolioApp.HasVisibleChild(FolioApp.WaitForTabs(window, "notes.md")[0], "Tab_WatchModeDot"));
        Assert.Equal(Changed, await File.ReadAllTextAsync(file, Ct));
    }

    [Fact]
    public async Task Unsaved_text_and_a_change_on_disk_show_the_diverged_banner_Reload_asks_first_and_Keep_mine_keeps_the_text()
    {
        using var workspace = new TestWorkspace();
        string file = WriteFile(workspace, "notes.md", Original);
        await SeedDirtyFileAsync(workspace, file);
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window window = app.WaitForWindow();
        AutomationElement tab = Assert.Single(FolioApp.WaitForTabs(window, "notes.md"));
        WaitUntil(() => FolioApp.HasVisibleChild(tab, "DirtyMarker"), "the restored tab must show the unsaved marker");
        Assert.Null(VisibleBanner(FolioApp.WaitForTabs(window, "notes.md")[0]));

        await File.WriteAllTextAsync(file, Changed, Ct);

        AutomationElement banner = WaitForBanner(window, "notes.md");
        Assert.Contains("you have changes that are not saved", banner.Name, StringComparison.Ordinal);
        Assert.Equal(["Reload", "Show diff", "Keep mine"], ButtonNames(banner));

        // Reload discards the text, so it asks first; the question belongs to this window (modal over it).
        FolioApp.FindChild(banner, "ExternalChange_Reload").AsButton().Invoke();
        Window dialog = Retry.WhileNull(() => FolioApp.TryDialog(window, "ShellDialog"), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("The Reload confirmation did not appear as a modal window of the main window.");
        FolioApp.Find(dialog, "CancelButton").AsButton().Invoke();
        WaitUntil(() => FolioApp.TryDialog(window, "ShellDialog") is null, "the confirmation must close");
        banner = WaitForBanner(window, "notes.md"); // still there, nothing was discarded
        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name != "Word count: 5 words");

        FolioApp.FindChild(banner, "ExternalChange_KeepMine").AsButton().Invoke();

        WaitUntil(() => VisibleBanner(FolioApp.WaitForTabs(window, "notes.md")[0]) is null, "the banner must go after Keep mine");
        AutomationElement kept = FolioApp.WaitForTabs(window, "notes.md")[0];
        Assert.True(FolioApp.HasVisibleChild(kept, "DirtyMarker"));
        WaitUntil(() => FolioApp.HasVisibleChild(kept, "ExternallyChangedMarker"), "a kept version must be marked as differing from disk");
        Assert.Equal(Changed, await File.ReadAllTextAsync(file, Ct)); // nothing was written
    }

    [Fact]
    public void A_deleted_file_shows_the_deleted_banner_and_Keep_open_as_unsaved_keeps_the_tab_as_unsaved()
    {
        using var workspace = new TestWorkspace();
        string file = WriteFile(workspace, "notes.md", Original);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "notes.md");
        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 3 words");

        File.Delete(file);

        // The monitor confirms a deletion after a moment and the state machine waits a grace period (about 3.3 s together).
        AutomationElement banner = WaitForBanner(window, "notes.md");
        Assert.Contains("deleted", banner.Name, StringComparison.Ordinal);
        Assert.Equal(["Keep open as unsaved", "Close"], ButtonNames(banner));
        Assert.False(FolioApp.HasVisibleChild(FolioApp.WaitForTabs(window, "notes.md")[0], "DirtyMarker"));

        FolioApp.FindChild(banner, "ExternalChange_KeepOpen").AsButton().Invoke();

        WaitUntil(() => VisibleBanner(FolioApp.WaitForTabs(window, "notes.md")[0]) is null, "the banner must go after Keep open as unsaved");
        WaitUntil(() => FolioApp.HasVisibleChild(FolioApp.WaitForTabs(window, "notes.md")[0], "DirtyMarker"), "the kept tab must be unsaved");
        Assert.False(File.Exists(file)); // Folio does not bring the file back until the user saves
    }

    [Fact]
    public async Task A_background_tab_gets_the_marker_and_its_banner_shows_when_the_tab_is_selected()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings(AutoReloadOff);
        string first = WriteFile(workspace, "first.md", Original);
        string second = WriteFile(workspace, "second.md", Original);
        using FolioApp app = FolioApp.Launch(workspace.Args(first, second));
        Window window = app.WaitForWindow();
        AutomationElement[] tabs = FolioApp.WaitForTabs(window, "first.md", "second.md");
        tabs[0].AsTabItem().Select();
        WaitUntil(() => FolioApp.WaitForTabs(window, "first.md", "second.md")[0].AsTabItem().IsSelected, "the first tab must be selected");
        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 3 words");

        await File.WriteAllTextAsync(second, Changed, Ct);

        WaitUntil(
            () => FolioApp.HasVisibleChild(FolioApp.WaitForTabs(window, "first.md", "second.md")[1], "Tab_WatchModeDot"),
            "the background Monitored tab must show the newer-version dot");
        tabs = FolioApp.WaitForTabs(window, "first.md", "second.md");
        Assert.False(FolioApp.HasVisibleChild(tabs[1], "ChangedOnDiskMarker"), "the dot replaces the info glyph on a Monitored tab");
        Assert.False(FolioApp.HasVisibleChild(tabs[0], "ChangedOnDiskMarker"));
        Assert.False(FolioApp.HasVisibleChild(tabs[0], "Tab_WatchModeDot"));
        Assert.Null(VisibleBanner(tabs[0]));
        Assert.Null(VisibleBanner(tabs[1])); // only the selected tab's content is shown

        tabs[1].AsTabItem().Select();

        AutomationElement banner = WaitForBanner(window, "second.md");
        Assert.Equal(["Reload", "Show changes", "Keep mine"], ButtonNames(banner));
        Assert.Equal(Original, await File.ReadAllTextAsync(first, Ct));
    }

    // ---- helpers ----

    private static string WriteFile(TestWorkspace workspace, string name, string text)
    {
        string path = Path.Combine(workspace.Root, name);
        File.WriteAllText(path, text, new UTF8Encoding(false));
        return path;
    }

    internal static void WaitUntil(Func<bool> condition, string failure) =>
        Assert.True(Retry.WhileFalse(condition, FolioApp.Timeout, Poll).Result, failure);

    /// <summary>The banner of a tab when it is shown, else null. Children-only (UIA search rule).</summary>
    internal static AutomationElement? VisibleBanner(AutomationElement tab) =>
        tab.FindAllChildren(cf => cf.ByAutomationId("ExternalChangeBanner")).FirstOrDefault(b => !b.IsOffscreen);

    internal static AutomationElement WaitForBanner(Window window, string tabTitle)
    {
        AutomationElement? banner = Retry.WhileNull(
            () => FolioApp.Tabs(window).Where(t => t.Name == tabTitle).Select(VisibleBanner).FirstOrDefault(b => b is not null),
            FolioApp.Timeout,
            Poll).Result;
        return banner ?? throw new TimeoutException($"No change banner appeared for '{tabTitle}'.");
    }

    /// <summary>The accessible names of the banner's shown buttons, in order (the dismiss button is not listed unless shown).</summary>
    internal static string[] ButtonNames(AutomationElement banner) =>
    [
        .. banner.FindAllChildren(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Button)).Where(b => !b.IsOffscreen).Select(b => b.Name),
    ];

    internal static async Task SeedDirtyFileAsync(TestWorkspace workspace, string file)
    {
        TextDocument loaded = (await DocumentFile.LoadAsync(file, cancellationToken: Ct)).Document
            ?? throw new InvalidOperationException("The test file did not load.");
        TextDocument edited = loaded.ApplyEdits([new TextEdit(1, 1, 1, 1, "mine ")]);

        using var store = new SessionStore(AppPaths.Resolve(workspace.DataDir, _ => null, _ => workspace.DataDir));
        SessionFlushResult result = await store.ExitAsync(new SessionSnapshot(
        [
            new WindowSnapshot(null,
            [
                new TabSnapshot(Guid.NewGuid().ToString("N"), edited, IsDirty: true) { Path = file, ViewMode = "raw" },
            ], ActiveTabIndex: 0),
        ]), Ct);
        Assert.True(result.Succeeded);
        Assert.Empty(result.UnprotectedTabIds);
    }
}
