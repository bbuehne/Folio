using Folio.Core.Bridge.Protocol;
using Folio.Core.Session;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Session;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests;

/// <summary>
/// The per-document "Disable scripts" choice of an HTML tab (ADR 0405 addendum, folio-7kw.8) travels with the session: the
/// coordinator stores it for HTML tabs only, a change to it is a session change, and a restored tab gets it back before its view
/// loads, so the isolated HTML view (and Print, which reads the same tab choice, ADR 0849) shows scripts on or off as the user
/// left them. A session from an older Folio has no choice: the tab follows <c>html.scriptsEnabledByDefault</c>.
/// </summary>
public sealed class HtmlScriptsSessionTests : IDisposable
{
    private readonly TestApp _t = new();

    private static CancellationToken Ct => TestToken.Ct;

    public void Dispose() => _t.Dispose();

    [Fact]
    public async Task The_choice_is_saved_for_HTML_tabs_only_and_a_change_to_it_is_a_session_change()
    {
        WindowViewModel window = _t.App.NewWindow();
        DocumentTabViewModel off = (await window.OpenDocumentAsync(_t.Temp.Write("off.html", "<p>off</p>"), Ct)).Tab!;
        DocumentTabViewModel none = (await window.OpenDocumentAsync(_t.Temp.Write("none.html", "<p>none</p>"), Ct)).Tab!;
        DocumentTabViewModel md = (await window.OpenDocumentAsync(_t.Temp.Write("a.md", "# a\n"), Ct)).Tab!;
        off.HtmlScriptsOverride = false;
        md.HtmlScriptsOverride = false; // not an HTML tab: never stored

        var persistence = new FakePersistence();
        using var coordinator = new SessionCoordinator(_t.App, persistence, _t.Dispatcher);
        SessionSnapshot snapshot = coordinator.BuildSnapshot();
        Assert.Equal([false, null, null], snapshot.Windows[0].Tabs.Select(x => x.HtmlScriptsOverride));

        coordinator.Start();
        int before = persistence.Updates.Count;
        none.HtmlScriptsOverride = true;
        Assert.True(persistence.Updates.Count > before);
        Assert.Equal([false, true, null], coordinator.BuildSnapshot().Windows[0].Tabs.Select(x => x.HtmlScriptsOverride));
    }

    [Fact]
    public async Task A_restored_HTML_tab_gets_its_choice_back_and_its_view_loads_with_it()
    {
        WindowViewModel window = _t.App.NewWindow();
        DocumentTabViewModel off = (await window.OpenDocumentAsync(_t.Temp.Write("off.html", "<p>off</p>"), Ct)).Tab!;
        DocumentTabViewModel on = (await window.OpenDocumentAsync(_t.Temp.Write("on.html", "<p>on</p>"), Ct)).Tab!;
        _ = (await window.OpenDocumentAsync(_t.Temp.Write("none.html", "<p>none</p>"), Ct)).Tab!;
        off.HtmlScriptsOverride = false;
        on.HtmlScriptsOverride = true;
        SessionSnapshot snapshot;
        using (var coordinator = new SessionCoordinator(_t.App, new FakePersistence(), _t.Dispatcher))
        {
            snapshot = coordinator.BuildSnapshot();
        }

        using var t2 = new TestApp();
        IReadOnlyList<DocumentTabViewModel> restored = await WriteAndRestoreAsync(t2, snapshot.Windows[0].Tabs, json: null);
        Assert.Equal(["off.html", "on.html", "none.html"], restored.Select(x => x.Title));
        Assert.Equal([false, true, null], restored.Select(x => x.HtmlScriptsOverride));

        // The view of each restored tab: the choice wins over the setting; no choice follows it (here: scripts off by default).
        FolioSettings scriptsOffByDefault = FolioSettings.Defaults with { Html = FolioSettings.Defaults.Html with { ScriptsEnabledByDefault = false } };
        using HtmlPreviewSession first = ViewOf(restored[0], FolioSettings.Defaults);
        Assert.False(first.State.ScriptsEnabled);
        Assert.True(first.ScriptsDisabled);
        using HtmlPreviewSession second = ViewOf(restored[1], scriptsOffByDefault);
        Assert.True(second.State.ScriptsEnabled);
        using HtmlPreviewSession third = ViewOf(restored[2], scriptsOffByDefault);
        Assert.False(third.State.ScriptsEnabled);
        Assert.True(third.ScriptsDisabled);
    }

    [Fact]
    public async Task An_older_session_without_the_field_restores_no_choice_and_the_view_follows_the_setting()
    {
        WindowViewModel window = _t.App.NewWindow();
        DocumentTabViewModel off = (await window.OpenDocumentAsync(_t.Temp.Write("off.html", "<p>off</p>"), Ct)).Tab!;
        off.HtmlScriptsOverride = false;
        SessionSnapshot snapshot;
        using (var coordinator = new SessionCoordinator(_t.App, new FakePersistence(), _t.Dispatcher))
        {
            snapshot = coordinator.BuildSnapshot();
        }

        // Rewrite the file as a Folio from before folio-7kw.8 wrote it: no "htmlScripts" on the tab.
        using var t2 = new TestApp();
        IReadOnlyList<DocumentTabViewModel> restored = await WriteAndRestoreAsync(
            t2, snapshot.Windows[0].Tabs, json => json["windows"]![0]!["tabs"]![0]!.AsObject().Remove("htmlScripts"));
        DocumentTabViewModel tab = Assert.Single(restored);
        Assert.Null(tab.HtmlScriptsOverride);
        using HtmlPreviewSession view = ViewOf(tab, FolioSettings.Defaults);
        Assert.True(view.State.ScriptsEnabled); // html.scriptsEnabledByDefault is on by default (SPEC 5.6)
    }

    /// <summary>Writes the tabs with the real store (optionally editing the file), then restores them into <paramref name="t2"/>.</summary>
    private static async Task<IReadOnlyList<DocumentTabViewModel>> WriteAndRestoreAsync(
        TestApp t2, IReadOnlyList<TabSnapshot> tabs, Action<System.Text.Json.Nodes.JsonNode>? json)
    {
        Folio.Core.Paths.AppPaths paths = SessionCoordinatorTests.PathsOf(t2);
        using (var writer = new SessionStore(paths))
        {
            await writer.ExitAsync(new SessionSnapshot([new WindowSnapshot(null, tabs, 0)]), Ct);
        }

        if (json is not null)
        {
            System.Text.Json.Nodes.JsonNode root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(paths.SessionFile))!;
            json(root);
            File.WriteAllText(paths.SessionFile, root.ToJsonString());
        }

        using var reader = new SessionStore(paths);
        SessionRestoreResult result = await reader.RestoreAsync(Ct);
        using var session = new SessionCoordinator(t2.App, new FakePersistence(), t2.Dispatcher);
        await session.RestoreAsync(result, [new Folio.Core.Session.PlacementRect(0, 0, 1920, 1040)], Ct);
        return [.. Assert.Single(t2.App.Windows).Tabs];
    }

    private HtmlPreviewSession ViewOf(DocumentTabViewModel tab, FolioSettings settings)
    {
        var context = new EditorHostContext(
            new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, settings, new CommandRegistry(), "en-US");
        return new HtmlPreviewSession(tab, context, _t.Dispatcher, NullLogger.Instance, new HtmlPreviewSessionOptions());
    }
}
