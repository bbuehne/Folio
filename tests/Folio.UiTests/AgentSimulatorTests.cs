using System.Security.Cryptography;
using FlaUI.Core.AutomationElements;
using Folio.Core.Documents;
using Folio.Core.Text;
using Xunit;
using static Folio.UiTests.ExternalChangeBannerTests;

namespace Folio.UiTests;

/// <summary>
/// End to end: the real agent simulator (tools/agent-sim, node) rewrites a file that the real Folio.exe has open, the way AI
/// agents and editors save (SPEC 5.4, folio-e33.8, ADRs 0340-0349 and 0360). Streams of saves must land on the final content
/// without a banner storm, a tab with unsaved text is never touched, a delete + create inside the grace window reads as a
/// modification, and a background tab ends up on the final content. Folio is driven through UI Automation patterns only
/// (ADR 0072) in no-activate mode (ADR 0114); unsaved text is seeded as a hot-exit buffer. Waits poll a condition; the
/// only timed loops watch for a banner that must never appear while the simulator runs.
///
/// What is NOT asserted: the number of reloads. Folio logs nothing per reload and exposes no counter (ADR 0345 covers the
/// rate limit in Core tests); adding a test-only hook to production code needs an ADR, so these tests assert the observable
/// end state (final content, no banner or marker, bytes on disk equal the simulator's last write) instead.
///
/// Collisions: on Windows a rename over a file Folio is reading can fail with EPERM (folio-53e). The simulator retries (5 s
/// budget) and reports every retry as an event; each test prints the count it saw.
/// </summary>
public class AgentSimulatorTests
{
    private const string Fixture = "utf8-nobom-lf.md";
    private const string AutoReloadOff = """{ "watchMode": { "default": "monitored" } }""";
    private static readonly TimeSpan SimTimeout = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task Streaming_edits_into_a_clean_open_file_land_on_the_final_content_with_no_banner_and_the_file_is_never_rewritten_by_Folio()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("encoding", Fixture);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, Fixture);
        int initialWords = WordsOnDisk(file);
        WaitForWords(window, WordCountName(initialWords));

        using var sim = AgentSim.Start(file, AgentSim.Streaming);
        await AssertNoBannerWhileRunning(window, sim);
        sim.WaitForExit(SimTimeout);

        Report("streaming", sim);
        Assert.Equal(100, sim.WriteCount);
        Assert.True(sim.PatternsUsed.Count >= 8, "The run must mix save patterns: " + string.Join(", ", sim.PatternsUsed));
        Assert.Contains("temp-rename", sim.PatternsUsed);
        Assert.Contains("inplace", sim.PatternsUsed);
        int finalWords = WordsOnDisk(file);
        Assert.True(finalWords > initialWords, "Appended lines must add words, so the final count identifies the final content.");
        WaitForWords(window, WordCountName(finalWords));
        AutomationElement tab = Assert.Single(FolioApp.WaitForTabs(window, Fixture));
        Assert.Null(VisibleBanner(tab));
        Assert.False(FolioApp.HasVisibleChild(tab, "ChangedOnDiskMarker"));
        Assert.False(FolioApp.HasVisibleChild(tab, "DirtyMarker"));
        Assert.Equal(sim.FinalSha256, Sha256OfFile(file)); // Folio never rewrote the file: the bytes are the simulator's last write
    }

    [Fact]
    public async Task Streaming_edits_into_a_tab_with_unsaved_text_never_replace_the_buffer_and_show_the_diverged_banner()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("encoding", Fixture);
        int initialWords = WordsOnDisk(file);
        await SeedDirtyFileAsync(workspace, file); // the buffer is "mine " + the file, one more word than the disk
        string bufferWords = WordCountName(initialWords + 1);
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window window = app.WaitForWindow();
        AutomationElement tab = Assert.Single(FolioApp.WaitForTabs(window, Fixture));
        WaitUntil(() => FolioApp.HasVisibleChild(tab, "DirtyMarker"), "the restored tab must show the unsaved marker");
        WaitForWords(window, bufferWords);
        Assert.Null(VisibleBanner(FolioApp.WaitForTabs(window, Fixture)[0]));

        using var sim = AgentSim.Start(file, AgentSim.Streaming);
        AutomationElement banner = WaitForBanner(window, Fixture); // shown while the stream is still running or soon after
        Assert.Contains("you have changes that are not saved", banner.Name, StringComparison.Ordinal);
        sim.WaitForExit(SimTimeout);

        Report("dirty", sim);
        Assert.Equal(100, sim.WriteCount);
        banner = WaitForBanner(window, Fixture);
        Assert.Contains("you have changes that are not saved", banner.Name, StringComparison.Ordinal);
        Assert.Equal(["Reload", "Show diff", "Keep mine"], ButtonNames(banner));
        Assert.True(WordsOnDisk(file) > initialWords + 1, "The disk must have moved past the buffer's word count for the check below to mean anything.");
        WaitForWords(window, bufferWords); // the buffer text was never replaced
        AutomationElement tabAfter = FolioApp.WaitForTabs(window, Fixture)[0];
        Assert.True(FolioApp.HasVisibleChild(tabAfter, "DirtyMarker"));
        Assert.True(FolioApp.HasVisibleChild(tabAfter, "ChangedOnDiskMarker"));
        Assert.Equal(sim.FinalSha256, Sha256OfFile(file)); // the disk keeps the simulator's last bytes
    }

    [Fact]
    public async Task A_delete_and_create_inside_the_grace_window_reads_as_a_modification_with_no_Deleted_banner()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("encoding", Fixture);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, Fixture);
        int initialWords = WordsOnDisk(file);
        WaitForWords(window, WordCountName(initialWords));

        // Three saves by delete + create, each leaving the file absent for 1 s (the grace window is about 3 s).
        using var sim = AgentSim.Start(file, "--pattern", "delete-create", "--mutation", "append", "--count", "3", "--interval-ms", "300", "--delay-ms", "1000", "--seed", "5");
        await AssertNoBannerWhileRunning(window, sim);
        sim.WaitForExit(SimTimeout);

        Report("delete-create inside grace", sim);
        Assert.Equal(3, sim.WriteCount);
        int finalWords = WordsOnDisk(file);
        Assert.True(finalWords > initialWords);
        WaitForWords(window, WordCountName(finalWords));
        AutomationElement tab = Assert.Single(FolioApp.WaitForTabs(window, Fixture));
        Assert.Null(VisibleBanner(tab));
        Assert.False(FolioApp.HasVisibleChild(tab, "ChangedOnDiskMarker"));
        Assert.Equal(sim.FinalSha256, Sha256OfFile(file));
    }

    [Fact]
    public async Task A_delete_that_outlasts_the_grace_window_shows_the_Deleted_banner_and_the_file_coming_back_reloads_it()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("encoding", Fixture);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, Fixture);
        int initialWords = WordsOnDisk(file);
        WaitForWords(window, WordCountName(initialWords));

        // The file stays absent for 12 s: far past the grace window (about 3.3 s with the monitor's confirmation).
        using var sim = AgentSim.Start(file, "--pattern", "delete-create", "--mutation", "append", "--count", "1", "--delay-ms", "12000", "--seed", "5");
        AutomationElement banner = WaitForBanner(window, Fixture);

        Assert.Contains("deleted", banner.Name, StringComparison.Ordinal);
        Assert.Equal(["Keep open as unsaved", "Close"], ButtonNames(banner));
        Assert.False(sim.HasExited, "The banner must appear while the file is still gone.");
        Assert.False(File.Exists(file));

        // Later the file reappears (ADR 0346): the notice is replaced by what the new content calls for, here an auto-reload.
        sim.WaitForExit(SimTimeout);
        Report("delete-create past grace", sim);
        int finalWords = WordsOnDisk(file);
        Assert.True(finalWords > initialWords);
        WaitForWords(window, WordCountName(finalWords));
        WaitUntil(() => VisibleBanner(FolioApp.WaitForTabs(window, Fixture)[0]) is null, "the Deleted banner must go once the file is back");
        Assert.Equal(sim.FinalSha256, Sha256OfFile(file));
    }

    [Fact]
    public void A_background_tab_the_simulator_rewrites_is_on_the_final_content_when_it_is_selected_with_auto_reload_on()
    {
        using var workspace = new TestWorkspace();
        string first = workspace.CopyFixture("encoding", "utf8-bom-lf.md");
        string second = workspace.CopyFixture("encoding", Fixture);
        using FolioApp app = FolioApp.Launch(workspace.Args(first, second));
        Window window = app.WaitForWindow();
        AutomationElement[] tabs = FolioApp.WaitForTabs(window, "utf8-bom-lf.md", Fixture);
        tabs[0].AsTabItem().Select();
        WaitUntil(() => FolioApp.WaitForTabs(window, "utf8-bom-lf.md", Fixture)[0].AsTabItem().IsSelected, "the first tab must be selected");
        int firstWords = WordsOnDisk(first);
        WaitForWords(window, WordCountName(firstWords));
        int initialWords = WordsOnDisk(second);

        using var sim = AgentSim.Start(second, AgentSim.Streaming);
        sim.WaitForExit(SimTimeout);

        Report("background, auto-reload on", sim);
        int finalWords = WordsOnDisk(second);
        Assert.True(finalWords > initialWords);
        tabs = FolioApp.WaitForTabs(window, "utf8-bom-lf.md", Fixture);
        Assert.Null(VisibleBanner(tabs[0]));
        WaitForWords(window, WordCountName(firstWords)); // the shown tab was not disturbed

        tabs[1].AsTabItem().Select();

        WaitForWords(window, WordCountName(finalWords));
        AutomationElement selected = FolioApp.WaitForTabs(window, "utf8-bom-lf.md", Fixture)[1];
        Assert.Null(VisibleBanner(selected));
        Assert.False(FolioApp.HasVisibleChild(selected, "DirtyMarker"));
        Assert.Equal(sim.FinalSha256, Sha256OfFile(second));
    }

    [Fact]
    public void With_auto_reload_off_a_background_tab_gets_the_marker_while_the_simulator_streams_and_Reload_lands_on_the_final_content()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings(AutoReloadOff);
        string first = workspace.CopyFixture("encoding", "utf8-bom-lf.md");
        string second = workspace.CopyFixture("encoding", Fixture);
        using FolioApp app = FolioApp.Launch(workspace.Args(first, second));
        Window window = app.WaitForWindow();
        AutomationElement[] tabs = FolioApp.WaitForTabs(window, "utf8-bom-lf.md", Fixture);
        tabs[0].AsTabItem().Select();
        WaitUntil(() => FolioApp.WaitForTabs(window, "utf8-bom-lf.md", Fixture)[0].AsTabItem().IsSelected, "the first tab must be selected");
        int initialWords = WordsOnDisk(second);

        using var sim = AgentSim.Start(second, AgentSim.Streaming);
        WaitUntil(
            () => FolioApp.HasVisibleChild(FolioApp.WaitForTabs(window, "utf8-bom-lf.md", Fixture)[1], "Tab_WatchModeDot"),
            "the background Monitored tab must show the newer-version dot");
        sim.WaitForExit(SimTimeout);

        Report("background, auto-reload off", sim);
        int finalWords = WordsOnDisk(second);
        Assert.True(finalWords > initialWords);
        tabs = FolioApp.WaitForTabs(window, "utf8-bom-lf.md", Fixture);
        Assert.False(FolioApp.HasVisibleChild(tabs[0], "ChangedOnDiskMarker"));
        Assert.False(FolioApp.HasVisibleChild(tabs[1], "ChangedOnDiskMarker"), "the dot replaces the info glyph on a Monitored tab");
        Assert.Null(VisibleBanner(tabs[0]));

        tabs[1].AsTabItem().Select();
        AutomationElement banner = WaitForBanner(window, Fixture);
        Assert.Contains("changed on disk", banner.Name, StringComparison.Ordinal);
        WaitForWords(window, WordCountName(initialWords)); // nothing was reloaded behind the user's back

        // Reload loads the newest version Folio has read. The simulator's last save may still be settling when the banner is
        // clicked (a delete+create waits out the 3 s grace), in which case Reload lands on the previous version and the banner
        // comes back for the last one. What must hold: the tab is never left behind silently. It ends on the final content,
        // reloading again whenever the banner offers a newer version, like the user would (CI run 48613034583 hit this).
        string finalName = WordCountName(finalWords);
        int reloads = 0;
        bool landed = FlaUI.Core.Tools.Retry.WhileFalse(
            () =>
            {
                if (StatusWords(window) == finalName && VisibleBanner(FolioApp.WaitForTabs(window, "utf8-bom-lf.md", Fixture)[1]) is null)
                {
                    return true;
                }

                if (VisibleBanner(FolioApp.WaitForTabs(window, "utf8-bom-lf.md", Fixture)[1]) is { } offer && reloads < 3)
                {
                    FolioApp.FindChild(offer, "ExternalChange_Reload").AsButton().Invoke();
                    reloads++;
                }

                return false;
            },
            FolioApp.Timeout,
            Poll).Result;
        Assert.True(landed, $"Reload must end on the final content ({finalName}) with no banner; showed '{StatusWords(window)}' after {reloads} reload(s).");
        TestContext.Current.SendDiagnosticMessage($"[agent-sim e2e] background, auto-reload off: {reloads} reload(s) to reach the final content");
        Assert.Equal(sim.FinalSha256, Sha256OfFile(second));
    }

    // ---- helpers ----

    private static string StatusWords(Window window) =>
        FolioApp.TryRegion(window, "StatusBar")?.FindAllChildren(cf => cf.ByAutomationId("StatusWordCount")).FirstOrDefault()?.Name ?? "(no status item)";

    private static string WordCountName(int words) => $"Word count: {words.ToString("N0", System.Globalization.CultureInfo.CurrentCulture)} words"; // the status bar formats with the current culture

    /// <summary>Waits for the status bar's word count to show <paramref name="expected"/>; a timeout says what it showed last.</summary>
    private static void WaitForWords(Window window, string expected)
    {
        string last = "(no status item)";
        bool ok = FlaUI.Core.Tools.Retry.WhileFalse(
            () =>
            {
                AutomationElement? item = FolioApp.TryRegion(window, "StatusBar")?.FindAllChildren(cf => cf.ByAutomationId("StatusWordCount")).FirstOrDefault();
                last = item?.Name ?? "(no status item)";
                return last == expected;
            },
            FolioApp.Timeout,
            Poll).Result;
        Assert.True(ok, $"Expected '{expected}' but the status bar showed '{last}'.");
    }

    /// <summary>The word count the status bar must show for this file's current content (the same counter the status bar uses).</summary>
    private static int WordsOnDisk(string file)
    {
        TextDocument document = DocumentFile.LoadAsync(file).GetAwaiter().GetResult().Document
            ?? throw new InvalidOperationException("The file did not load: " + file);
        return WordCounter.Count(document.Text);
    }

    private static string Sha256OfFile(string file) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));

    /// <summary>
    /// While the simulator runs, no change banner may ever be visible on the (only) tab: a clean tab with auto-reload on
    /// absorbs every save, including the delete + create ones, without notice. This is the "no flicker storm" check as far
    /// as UI Automation can see it; it polls about every 100 ms, so it cannot prove a banner never flashed for less time.
    /// </summary>
    private static async Task AssertNoBannerWhileRunning(Window window, AgentSim sim)
    {
        int polls = 0;
        while (!sim.HasExited)
        {
            foreach (AutomationElement tab in FolioApp.Tabs(window))
            {
                AutomationElement? banner = VisibleBanner(tab);
                Assert.True(banner is null, $"A banner appeared while the simulator was running (poll {polls}): {banner?.Name}");
            }

            polls++;
            await Task.Delay(100, Ct);
        }
    }

    private static void Report(string scenario, AgentSim sim) =>
        Console.WriteLine($"[agent-sim e2e] {scenario}: {sim.WriteCount} writes, patterns [{string.Join(", ", sim.PatternsUsed)}], {sim.RetrySummary()}");
}
