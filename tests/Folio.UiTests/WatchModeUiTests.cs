using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The per-tab watch mode in the real Folio.exe (folio-q81.2, ADR 0838): a tab is set to Live, Monitored and Static through the
/// View menu (UI Automation invoke, no mouse, no focus change) and another process (this test) writes the file in each mode.
/// Live reloads; Monitored shows the banner and the tab's dot and does not reload; Static shows nothing and does not reload;
/// switching Static to Live picks the change up. Also: the status bar item's name carries the value and the tab shows its mode
/// icon only when the mode differs from the default (Live). Waits poll a condition; "nothing happened" is checked by holding a
/// condition for a short window after the write (there is no event to wait for). The tab's right-click submenu and the status
/// bar item's popup are covered by App.Wpf.Tests (they need the mouse or keyboard focus).
/// </summary>
public class WatchModeUiTests
{
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(3);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_mode_reacts_to_an_outside_write_as_set_and_Static_to_Live_picks_the_change_up()
    {
        using var workspace = new TestWorkspace();
        string file = Path.Combine(workspace.Root, "notes.md");
        await File.WriteAllTextAsync(file, "one two three\n", new UTF8Encoding(false), Ct);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "notes.md");
        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 3 words");

        // Live (the default): the status bar says so, the tab shows no mode icon, and an outside write reloads.
        FolioApp.WaitForStatus(window, "StatusBar_WatchMode", e => e.Name == "Watch mode: Live");
        Assert.False(FolioApp.HasVisibleChild(Tab(window), "Tab_WatchModeIcon"));
        await File.WriteAllTextAsync(file, "one two three four\n", new UTF8Encoding(false), Ct);
        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 4 words");
        Assert.Null(ExternalChangeBannerTests.VisibleBanner(Tab(window)));
        Assert.False(FolioApp.HasVisibleChild(Tab(window), "Tab_WatchModeDot"));

        // Monitored: the banner and the dot appear, the text is not reloaded, and the tab carries its mode icon.
        SetMode(window, "view.watchMonitored");
        FolioApp.WaitForStatus(window, "StatusBar_WatchMode", e => e.Name == "Watch mode: Monitored");
        ExternalChangeBannerTests.WaitUntil(() => FolioApp.HasVisibleChild(Tab(window), "Tab_WatchModeIcon"), "a Monitored tab must show the mode icon (the default is Live)");
        await File.WriteAllTextAsync(file, "one two three four five\n", new UTF8Encoding(false), Ct);
        ExternalChangeBannerTests.WaitForBanner(window, "notes.md");
        ExternalChangeBannerTests.WaitUntil(() => FolioApp.HasVisibleChild(Tab(window), "Tab_WatchModeDot"), "the Monitored tab must show the newer-version dot");
        Assert.Equal("Word count: 4 words", FolioApp.WaitForStatus(window, "StatusWordCount").Name); // not reloaded
        AutomationElement dot = FolioApp.FindChild(Tab(window), "Tab_WatchModeDot");
        Assert.Equal("Newer version on disk", dot.Name);

        // Reload on the user's command loads it and the dot goes.
        FolioApp.FindChild(ExternalChangeBannerTests.WaitForBanner(window, "notes.md"), "ExternalChange_Reload").AsButton().Invoke();
        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 5 words");
        ExternalChangeBannerTests.WaitUntil(() => !FolioApp.HasVisibleChild(Tab(window), "Tab_WatchModeDot"), "the dot must go after Reload");

        // Static: an outside write shows nothing and does not reload.
        SetMode(window, "view.watchStatic");
        FolioApp.WaitForStatus(window, "StatusBar_WatchMode", e => e.Name == "Watch mode: Static");
        ExternalChangeBannerTests.WaitUntil(() => FolioApp.HasVisibleChild(Tab(window), "Tab_WatchModeIcon"), "a Static tab must show the mode icon");
        Assert.Contains("Static: not watching for changes", Tab(window).HelpText, StringComparison.Ordinal);
        await File.WriteAllTextAsync(file, "one two three four five six\n", new UTF8Encoding(false), Ct);
        HoldFor(Quiet, () =>
            ExternalChangeBannerTests.VisibleBanner(Tab(window)) is null
            && !FolioApp.HasVisibleChild(Tab(window), "Tab_WatchModeDot")
            && !FolioApp.HasVisibleChild(Tab(window), "ChangedOnDiskMarker")
            && FolioApp.WaitForStatus(window, "StatusWordCount").Name == "Word count: 5 words",
            "a Static tab must neither show a notice nor reload");

        // Static to Live: the file is checked at once and the change shows.
        SetMode(window, "view.watchLive");
        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 6 words");
        FolioApp.WaitForStatus(window, "StatusBar_WatchMode", e => e.Name == "Watch mode: Live");
        ExternalChangeBannerTests.WaitUntil(() => !FolioApp.HasVisibleChild(Tab(window), "Tab_WatchModeIcon"), "back on the default the mode icon must go");
        Assert.Equal("one two three four five six\n", await File.ReadAllTextAsync(file, Ct)); // Folio never rewrote it
    }

    /// <summary>
    /// The three modes without the View menu: a new tab starts in the default mode (<c>watchMode.default</c>), so each launch checks one
    /// mode's reaction to an outside write. A tab on the default shows no mode icon (q49).
    /// </summary>
    [Theory]
    [InlineData("live")]
    [InlineData("monitored")]
    [InlineData("static")]
    public async Task A_tab_in_the_default_mode_reacts_to_an_outside_write_as_that_mode_says(string mode)
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("{ \"watchMode\": { \"default\": \"" + mode + "\" } }");
        string file = Path.Combine(workspace.Root, "notes.md");
        await File.WriteAllTextAsync(file, "one two three\n", new UTF8Encoding(false), Ct);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "notes.md");
        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 3 words");
        string label = char.ToUpperInvariant(mode[0]) + mode[1..];
        FolioApp.WaitForStatus(window, "StatusBar_WatchMode", e => e.Name == "Watch mode: " + label);
        Assert.False(FolioApp.HasVisibleChild(Tab(window), "Tab_WatchModeIcon"), "a tab on the default mode shows no mode icon");

        await File.WriteAllTextAsync(file, "one two three four\n", new UTF8Encoding(false), Ct);

        switch (mode)
        {
            case "live":
                FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 4 words");
                Assert.Null(ExternalChangeBannerTests.VisibleBanner(Tab(window)));
                Assert.False(FolioApp.HasVisibleChild(Tab(window), "Tab_WatchModeDot"));
                break;
            case "monitored":
                ExternalChangeBannerTests.WaitForBanner(window, "notes.md");
                ExternalChangeBannerTests.WaitUntil(() => FolioApp.HasVisibleChild(Tab(window), "Tab_WatchModeDot"), "the Monitored tab must show the dot");
                Assert.False(FolioApp.HasVisibleChild(Tab(window), "ChangedOnDiskMarker"), "the dot replaces the info glyph on a Monitored tab");
                Assert.Equal("Word count: 3 words", FolioApp.WaitForStatus(window, "StatusWordCount").Name); // not reloaded
                break;
            default:
                HoldFor(Quiet, () =>
                    ExternalChangeBannerTests.VisibleBanner(Tab(window)) is null
                    && !FolioApp.HasVisibleChild(Tab(window), "Tab_WatchModeDot")
                    && !FolioApp.HasVisibleChild(Tab(window), "ChangedOnDiskMarker")
                    && FolioApp.WaitForStatus(window, "StatusWordCount").Name == "Word count: 3 words",
                    "a Static tab must neither show a notice nor reload");
                break;
        }

        Assert.Equal("one two three four\n", await File.ReadAllTextAsync(file, Ct)); // Folio never rewrote it
    }

    /// <summary>
    /// Hold updates (folio-d64.4, ADR 0872): turned on through the Changes menu, two outside writes leave the text and are counted in
    /// the bar; Resume updates loads the newest text and the bar goes.
    /// </summary>
    [Fact]
    public async Task On_hold_the_text_stays_while_the_file_is_written_and_Resume_updates_shows_the_newest()
    {
        using var workspace = new TestWorkspace();
        string file = Path.Combine(workspace.Root, "notes.md");
        await File.WriteAllTextAsync(file, "one two three\n", new UTF8Encoding(false), Ct);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "notes.md");
        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 3 words");

        MenuItem changes = FolioApp.TopMenu(window, "Menu_Changes");
        changes.Expand();
        Find(changes, "Menu_Changes_HoldUpdates").AsMenuItem().Invoke();
        FolioApp.WaitForStatus(window, "StatusBar_WatchMode", e => e.Name == "Watch mode: Live, on hold");
        ExternalChangeBannerTests.WaitUntil(() => FolioApp.HasVisibleChild(Tab(window), "Tab_WatchModeIcon"), "a tab on hold must show the mode icon");

        await File.WriteAllTextAsync(file, "one two three four\n", new UTF8Encoding(false), Ct);
        WaitForBar(window, "changed on disk at least once");
        await File.WriteAllTextAsync(file, "one two three four five\n", new UTF8Encoding(false), Ct);
        AutomationElement bar = WaitForBar(window, "changed on disk at least 2 times");
        Assert.Equal("Word count: 3 words", FolioApp.WaitForStatus(window, "StatusWordCount").Name);

        FolioApp.FindChild(bar, "ExternalChange_Resume").AsButton().Invoke();
        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 5 words");
        FolioApp.WaitForStatus(window, "StatusBar_WatchMode", e => e.Name == "Watch mode: Live");
        ExternalChangeBannerTests.WaitUntil(() => ExternalChangeBannerTests.VisibleBanner(Tab(window)) is null, "the bar must go when the hold ends");
        Assert.Equal("one two three four five\n", await File.ReadAllTextAsync(file, Ct)); // Folio never rewrote it
    }

    private static AutomationElement WaitForBar(Window window, string words)
    {
        AutomationElement? bar = null;
        ExternalChangeBannerTests.WaitUntil(
            () => (bar = ExternalChangeBannerTests.VisibleBanner(Tab(window)))?.Name.Contains(words, StringComparison.Ordinal) == true,
            $"the bar must say \"{words}\"");
        return bar!;
    }

    private static AutomationElement Tab(Window window) => FolioApp.WaitForTabs(window, "notes.md")[0];

    /// <summary>Changes > Watch This File > the item for <paramref name="commandId"/>, by UI Automation invoke (View > Watch for Changes before folio-tdo).</summary>
    private static void SetMode(Window window, string commandId)
    {
        MenuItem changes = FolioApp.TopMenu(window, "Menu_Changes");
        changes.Expand();
        MenuItem sub = Find(changes, "Menu_Changes_WatchMode").AsMenuItem();
        sub.Expand();
        Find(sub, commandId).AsMenuItem().Invoke();
    }

    private static AutomationElement Find(AutomationElement root, string automationId) =>
        Retry.WhileNull(() => root.FindFirstDescendant(cf => cf.ByAutomationId(automationId)), TimeSpan.FromSeconds(5), ExternalChangeBannerTests.Poll).Result
            ?? throw new TimeoutException($"'{automationId}' did not appear under '{root.AutomationId}'. Descendants: "
                + string.Join(", ", root.FindAllDescendants().Select(d => d.AutomationId + "/" + d.ControlType)));

    /// <summary>Asserts <paramref name="holds"/> stays true for <paramref name="duration"/> (nothing to wait for when nothing should happen).</summary>
    private static void HoldFor(TimeSpan duration, Func<bool> holds, string failure)
    {
        DateTime end = DateTime.UtcNow + duration;
        while (DateTime.UtcNow < end)
        {
            Assert.True(holds(), failure);
            Thread.Sleep(ExternalChangeBannerTests.Poll);
        }
    }
}
