using System.Text.Json.Nodes;
using Folio.Core.Documents;
using Folio.Core.Session;
using Xunit;
using static Folio.Core.Tests.Session.SessionAssert;

namespace Folio.Core.Tests.Session;

/// <summary>A tab's own color travels with the session (folio-7s4, ADR 0823): an optional "color" on each tab, schema unchanged.</summary>
public sealed class SessionTabColorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_tab_color_round_trips_for_clean_dirty_and_untitled_tabs_and_no_color_writes_nothing()
    {
        using var dir = new TempSessionDir();
        TextDocument clean = await dir.CreateDocumentAsync("a.md", "# A\n");
        TextDocument original = await dir.CreateDocumentAsync("b.md", "# B\n");
        TextDocument dirty = Edit(original, "more\n");
        TextDocument untitled = TextDocument.Create("draft", DocumentEncoding.Utf8, LineEnding.Lf);

        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(
                Tab("t1", clean, false) with { Color = "blue" },
                Tab("t2", dirty, true) with { Color = "pink" },
                Tab("t3", untitled, true) with { UntitledNumber = 1, Color = "teal" },
                Tab("t4", await dir.CreateDocumentAsync("c.md", "c"), false)));
            Assert.True((await store.FlushAsync(Ct)).Succeeded);
        }

        JsonArray tabs = JsonNode.Parse(File.ReadAllText(dir.SessionFile))!["windows"]![0]!["tabs"]!.AsArray();
        Assert.Equal(["blue", "pink", "teal", null], tabs.Select(t => (string?)t!["color"]));
        Assert.Equal(SessionModel.CurrentSchemaVersion, (int)JsonNode.Parse(File.ReadAllText(dir.SessionFile))!["schemaVersion"]!);

        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        Assert.Equal(["blue", "pink", "teal", null], Assert.Single(result.Windows).Tabs.Select(t => t.Tab.Color));
    }

    [Fact]
    public async Task An_overlong_color_is_not_written_and_one_in_the_file_is_not_read()
    {
        using var dir = new TempSessionDir();
        TextDocument clean = await dir.CreateDocumentAsync("a.md", "# A\n");
        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(Tab("t1", clean, false) with { Color = new string('x', 33) }));
            await store.FlushAsync(Ct);
        }

        JsonNode root = JsonNode.Parse(File.ReadAllText(dir.SessionFile))!;
        Assert.Null((string?)root["windows"]![0]!["tabs"]![0]!["color"]);

        root["windows"]![0]!["tabs"]![0]!["color"] = new string('y', 40);
        File.WriteAllText(dir.SessionFile, root.ToJsonString());
        using SessionStore next = dir.CreateStore();
        Assert.Null(SingleTab(await next.RestoreAsync(Ct)).Tab.Color);
    }
}
