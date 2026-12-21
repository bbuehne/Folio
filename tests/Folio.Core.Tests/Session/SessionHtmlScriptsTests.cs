using System.Text.Json.Nodes;
using Folio.Core.Documents;
using Folio.Core.Session;
using Xunit;
using static Folio.Core.Tests.Session.SessionAssert;

namespace Folio.Core.Tests.Session;

/// <summary>
/// The per-document "Disable scripts" choice of an HTML tab travels with the session (ADR 0405 addendum, folio-7kw.8): an optional
/// boolean "htmlScripts" on each tab, schema unchanged (as "watchMode" and "color" were added). Absent, null or not a boolean
/// restores null: the tab follows html.scriptsEnabledByDefault.
/// </summary>
public sealed class SessionHtmlScriptsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_choice_round_trips_for_clean_and_dirty_tabs_and_no_choice_writes_null()
    {
        using var dir = new TempSessionDir();
        TextDocument off = await dir.CreateDocumentAsync("off.html", "<p>off</p>");
        TextDocument on = Edit(await dir.CreateDocumentAsync("on.html", "<p>on</p>"), "<!-- more -->\n");
        TextDocument none = await dir.CreateDocumentAsync("none.html", "<p>none</p>");

        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(
                Tab("t1", off, false) with { HtmlScriptsOverride = false },
                Tab("t2", on, true) with { HtmlScriptsOverride = true },
                Tab("t3", none, false)));
            Assert.True((await store.FlushAsync(Ct)).Succeeded);
        }

        JsonNode root = JsonNode.Parse(File.ReadAllText(dir.SessionFile))!;
        JsonArray tabs = root["windows"]![0]!["tabs"]!.AsArray();
        Assert.Equal([false, true, null], tabs.Select(t => (bool?)t!["htmlScripts"]));
        Assert.Equal(1, SessionModel.CurrentSchemaVersion); // no schema bump: an optional field, as watchMode (ADR 0838)
        Assert.Equal(SessionModel.CurrentSchemaVersion, (int)root["schemaVersion"]!);

        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        Assert.Equal([false, true, null], Assert.Single(result.Windows).Tabs.Select(t => t.Tab.HtmlScriptsOverride));
        Assert.IsType<TabRestoreOutcome.DirtyRestored>(result.Windows[0].Tabs[1].Outcome); // the buffer is untouched by the field
    }

    [Fact]
    public async Task A_session_file_written_before_the_field_existed_restores_every_tab_with_no_choice()
    {
        // A schema-1 file as Folio wrote it before folio-7kw.8: tabs carry color and watchMode but no "htmlScripts". Written here
        // as the test's own data (never under fixtures/).
        using var dir = new TempSessionDir();
        string html = Path.Combine(dir.Docs, "page.html");
        string md = Path.Combine(dir.Docs, "notes.md");
        await File.WriteAllTextAsync(html, "<p>page</p>", Ct);
        await File.WriteAllTextAsync(md, "# notes\n", Ct);
        var old = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["savedAtUtc"] = "2026-12-01T10:00:00.0000000Z",
            ["hotExit"] = true,
            ["bufferCommit"] = "afterSession",
            ["activeWindow"] = 0,
            ["windows"] = new JsonArray
            {
                new JsonObject
                {
                    ["placement"] = null,
                    ["activeTab"] = 1,
                    ["workspaceRoot"] = null,
                    ["tabs"] = new JsonArray
                    {
                        new JsonObject { ["id"] = "a", ["path"] = html, ["untitledNumber"] = null, ["viewMode"] = "rendered", ["color"] = null, ["watchMode"] = "live", ["disk"] = null, ["buffer"] = null },
                        new JsonObject { ["id"] = "b", ["path"] = md, ["untitledNumber"] = null, ["viewMode"] = "raw", ["color"] = null, ["watchMode"] = "static", ["disk"] = null, ["buffer"] = null },
                    },
                },
            },
        };
        Directory.CreateDirectory(Path.GetDirectoryName(dir.SessionFile)!);
        await File.WriteAllTextAsync(dir.SessionFile, old.ToJsonString(), Ct);

        using SessionStore store = dir.CreateStore();
        SessionRestoreResult result = await store.RestoreAsync(Ct);
        WindowRestore window = Assert.Single(result.Windows);
        Assert.Equal(["a", "b"], window.Tabs.Select(t => t.Tab.TabId));
        Assert.All(window.Tabs, t => Assert.Null(t.Tab.HtmlScriptsOverride));
        Assert.Equal(1, window.ActiveTabIndex);
        Assert.Equal("rendered", window.Tabs[0].Tab.ViewMode); // the rest of the tab is read as before
        Assert.Equal(Folio.Core.Changes.WatchMode.Static, window.Tabs[1].Tab.WatchMode);
        Assert.DoesNotContain(result.Diagnostics, d => d.Code is SessionDiagnosticCode.InvalidEntry or SessionDiagnosticCode.CorruptSessionFile);
    }

    [Fact]
    public async Task The_older_text_after_an_undo_past_an_outside_change_is_remembered_and_absent_means_no()
    {
        // "undidOutsideChange" (ADR 0853) is another optional boolean of the same kind.
        using var dir = new TempSessionDir();
        TextDocument a = Edit(await dir.CreateDocumentAsync("a.md", "a\n"), "x");
        TextDocument b = await dir.CreateDocumentAsync("b.md", "b\n");
        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(Tab("t1", a, true) with { UndidOutsideChange = true }, Tab("t2", b, false)));
            Assert.True((await store.FlushAsync(Ct)).Succeeded);
        }

        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        Assert.Equal([true, false], Assert.Single(result.Windows).Tabs.Select(t => t.Tab.UndidOutsideChange));
    }

    [Fact]
    public async Task A_value_that_is_not_a_boolean_restores_no_choice_and_keeps_the_tab()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.html", "<p>a</p>");
        TextDocument b = await dir.CreateDocumentAsync("b.html", "<p>b</p>");
        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(Tab("t1", a, false) with { HtmlScriptsOverride = false }, Tab("t2", b, false) with { HtmlScriptsOverride = true }));
            await store.FlushAsync(Ct);
        }

        JsonNode root = JsonNode.Parse(File.ReadAllText(dir.SessionFile))!;
        JsonArray tabs = root["windows"]![0]!["tabs"]!.AsArray();
        tabs[0]!["htmlScripts"] = "false";
        tabs[1]!["htmlScripts"] = 0;
        File.WriteAllText(dir.SessionFile, root.ToJsonString());

        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        Assert.Equal(2, Assert.Single(result.Windows).Tabs.Count);
        Assert.All(result.Windows[0].Tabs, t => Assert.Null(t.Tab.HtmlScriptsOverride));
    }
}
