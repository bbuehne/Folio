using System.Text.Json.Nodes;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Session;
using Xunit;
using static Folio.Core.Tests.Session.SessionAssert;

namespace Folio.Core.Tests.Session;

/// <summary>
/// A tab's watch mode travels with the session (ADR 0838, owner decision q50): an optional "watchMode" on each tab, schema
/// unchanged. A session without it (written by an older Folio) or with an unknown name restores null: the tab starts with the default.
/// </summary>
public sealed class SessionWatchModeTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_watch_mode_round_trips_for_clean_dirty_and_untitled_tabs_and_none_writes_nothing()
    {
        using var dir = new TempSessionDir();
        TextDocument clean = await dir.CreateDocumentAsync("a.md", "# A\n");
        TextDocument original = await dir.CreateDocumentAsync("b.md", "# B\n");
        TextDocument dirty = Edit(original, "more\n");
        TextDocument untitled = TextDocument.Create("draft", DocumentEncoding.Utf8, LineEnding.Lf);

        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(
                Tab("t1", clean, false) with { WatchMode = WatchMode.Static },
                Tab("t2", dirty, true) with { WatchMode = WatchMode.Monitored },
                Tab("t3", untitled, true) with { UntitledNumber = 1, WatchMode = WatchMode.Live },
                Tab("t4", await dir.CreateDocumentAsync("c.md", "c"), false)));
            Assert.True((await store.FlushAsync(Ct)).Succeeded);
        }

        JsonNode root = JsonNode.Parse(File.ReadAllText(dir.SessionFile))!;
        JsonArray tabs = root["windows"]![0]!["tabs"]!.AsArray();
        Assert.Equal(["static", "monitored", "live", null], tabs.Select(t => (string?)t!["watchMode"]));
        Assert.Equal(SessionModel.CurrentSchemaVersion, (int)root["schemaVersion"]!);

        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        Assert.Equal(
            [WatchMode.Static, WatchMode.Monitored, WatchMode.Live, null],
            Assert.Single(result.Windows).Tabs.Select(t => t.Tab.WatchMode));
    }

    [Fact]
    public async Task An_older_session_without_the_field_or_with_an_unknown_name_restores_no_mode()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "# A\n");
        TextDocument b = await dir.CreateDocumentAsync("b.md", "# B\n");
        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(
                Tab("t1", a, false) with { WatchMode = WatchMode.Static },
                Tab("t2", b, false) with { WatchMode = WatchMode.Monitored }));
            await store.FlushAsync(Ct);
        }

        // Rewrite the file as an older Folio wrote it (no "watchMode"), and with a name this Folio does not know.
        JsonNode root = JsonNode.Parse(File.ReadAllText(dir.SessionFile))!;
        JsonArray tabs = root["windows"]![0]!["tabs"]!.AsArray();
        tabs[0]!.AsObject().Remove("watchMode");
        tabs[1]!["watchMode"] = "paused";
        File.WriteAllText(dir.SessionFile, root.ToJsonString());

        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        Assert.All(Assert.Single(result.Windows).Tabs, t => Assert.Null(t.Tab.WatchMode));
        Assert.Equal(2, result.Windows[0].Tabs.Count); // the tabs themselves are restored
    }

    [Fact]
    public async Task A_stored_name_is_read_case_insensitively()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "# A\n");
        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(Tab("t1", a, false) with { WatchMode = WatchMode.Live }));
            await store.FlushAsync(Ct);
        }

        JsonNode root = JsonNode.Parse(File.ReadAllText(dir.SessionFile))!;
        root["windows"]![0]!["tabs"]![0]!["watchMode"] = " Static ";
        File.WriteAllText(dir.SessionFile, root.ToJsonString());

        using SessionStore next = dir.CreateStore();
        Assert.Equal(WatchMode.Static, SingleTab(await next.RestoreAsync(Ct)).Tab.WatchMode);
    }
}
