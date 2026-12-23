using System.Text;
using Folio.Core.Changes;
using Folio.Core.Diagnostics;
using Folio.Core.History;
using Folio.Core.Paths;
using Folio.Core.Recent;
using Folio.Core.Session;
using Folio.Core.SessionBridge;
using Folio.Core.Settings;
using Folio.Core.TabColors;
using Folio.Core.Tests.Documents;
using Folio.Core.Tests.Settings;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.IO;

/// <summary>
/// Files a person can edit by hand, or that something else damaged, holding JSON that a parser may accept and only fail on later
/// (folio-yzu.2, ADR 0052 addendum): a key written twice, text that is not Unicode, nesting without end. Every store loads, says what is
/// wrong and does not lose the file.
/// </summary>
public sealed class MalformedJsonFilesTests
{
    private const string LoneSurrogate = "\\ud800";

    private static string Deep => string.Concat(Enumerable.Repeat("{\"a\":", 5_000)) + "1" + new string('}', 5_000);

    private static AppPaths PathsIn(TempDirectory temp) =>
        AppPaths.Resolve(temp.Path, _ => null, _ => throw new InvalidOperationException("No real known folders."));

    private static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    public static TheoryData<string> Settings =>
    [
        """{ "theme": "dark", "theme": "light" }""",
        """{ "schemaVersion": 1, "schemaVersion": 1 }""",
        """{ "editor": { "fontSize": 20, "fontSize": 21 } }""",
        """{ "somethingElse": [ { "x": 1, "x": 2 } ] }""",
        $$"""{ "theme": "{{LoneSurrogate}}" }""",
        $$"""{ "{{LoneSurrogate}}": 1 }""",
        """{ "theme": """ + Deep + " }",
    ];

    [Theory]
    [MemberData(nameof(Settings))]
    public void Settings_start_with_the_defaults_and_never_write_the_file(string content)
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings(content);

        using var store = new SettingsStore(dir.Paths);
        Assert.Equal(FolioSettings.Defaults, store.Current);
        SettingsDiagnostic problem = Assert.Single(store.Diagnostics);
        Assert.Equal((SettingsDiagnosticSeverity.Error, SettingsDiagnosticCode.InvalidJson), (problem.Severity, problem.Code));

        Assert.False(store.Update(s => s with { WatchModeDefault = WatchMode.Live }).Success);
        Assert.False(store.ResetToDefault("editor.fontSize").Success);
        Assert.False(store.MigrateLegacyWatchMode().Success);
        Assert.Null(store.IsSetInFile("editor.fontSize"));
        Assert.Equal(content, dir.ReadSettings());
    }

    [Theory]
    [MemberData(nameof(Settings))]
    public async Task Settings_keep_the_last_good_ones_when_the_file_is_broken_while_running(string content)
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "editor": { "fontSize": 20 } }""");
        using var store = new SettingsStore(dir.Paths, new SettingsStoreOptions { Debounce = TimeSpan.FromMilliseconds(20) });
        using var events = new StoreRecorder(store);
        store.StartWatching();
        FolioSettings good = store.Current;
        Assert.NotEqual(FolioSettings.Defaults, good);

        dir.WriteSettings(content);
        await events.WaitForDiagnostics(d => d.Any(x => x.Code == SettingsDiagnosticCode.InvalidJson));
        Assert.Equal(good, store.Current);
        Assert.Equal(content, dir.ReadSettings());

        dir.WriteSettings("""{ "editor": { "fontSize": 21 } }"""); // the store still listens
        await events.WaitForChange(_ => true);
        await StoreRecorder.WaitUntil(() => store.Diagnostics.Count == 0);
    }

    public static TheoryData<string> Lists =>
    [
        """{ "schemaVersion": 1, "files": [], "files": [], "rules": [], "rules": [], "windows": [], "windows": [] }""",
        """{ "files": [ { "path": "C:\\a.md", "path": "C:\\b.md" } ], "rules": [ { "path": "C:\\a", "path": "C:\\b", "color": "blue" } ], "windows": [ { "tabs": [], "tabs": [] } ] }""",
        $$"""{ "files": [ { "path": "C:\\{{LoneSurrogate}}" } ], "rules": [ { "path": "C:\\{{LoneSurrogate}}", "color": "blue" } ], "windows": [ { "workspaceRoot": "{{LoneSurrogate}}" } ] }""",
        """{ "files": """ + Deep + """, "rules": 1, "windows": 1 }""",
    ];

    [Theory]
    [MemberData(nameof(Lists))]
    public void The_recent_list_loads_empty_and_keeps_a_copy_of_the_file(string content)
    {
        using var temp = new TempDirectory();
        AppPaths paths = PathsIn(temp);
        Write(paths.RecentFile, content);
        using var store = new RecentStore(paths);
        Assert.Empty(store.Files);
        Assert.Equal(RecentDiagnosticCode.CorruptFile, Assert.Single(store.Diagnostics).Code);

        store.AddFile(Here(@"C:\Docs\new.md"));
        Assert.True(store.Flush());
        Assert.Equal(content, File.ReadAllText(paths.RecentFile + ".corrupt"));
    }

    [Theory]
    [MemberData(nameof(Lists))]
    public void The_tab_colors_load_empty_and_keep_a_copy_of_the_file(string content)
    {
        using var temp = new TempDirectory();
        AppPaths paths = PathsIn(temp);
        Write(paths.TabColorsFile, content);
        using var store = new TabColorStore(paths);
        Assert.Empty(store.Rules);
        Assert.Equal(TabColorDiagnosticCode.CorruptFile, Assert.Single(store.Diagnostics).Code);

        store.SetRule(Here(@"C:\repo"), TabColor.Blue);
        Assert.True(store.Flush());
        Assert.Equal(content, File.ReadAllText(paths.TabColorsFile + ".corrupt"));
    }

    [Theory]
    [MemberData(nameof(Lists))]
    public void A_session_file_is_reported_as_corrupt(string content)
    {
        var diagnostics = new List<SessionDiagnostic>();
        Assert.Null(SessionJson.Read(Encoding.UTF8.GetBytes(content), diagnostics));
        Assert.Equal(SessionDiagnosticCode.CorruptSessionFile, Assert.Single(diagnostics).Code);
    }

    [Theory]
    [InlineData("""{ "windows": { "main": {}, "main": {} } }""")]
    [InlineData("""{ "windows": {}, "windows": {} }""")]
    [InlineData("""{ "windows": { "main": { "left": 1, "left": 2 } } }""")]
    [InlineData("""{ "windows": { "main": { "state": "\ud800" } } }""")]
    public void Window_placements_are_forgotten_not_fatal(string content)
    {
        using var temp = new TempDirectory();
        AppPaths paths = PathsIn(temp);
        Write(paths.WindowPlacementsFile, content);
        var store = new WindowPlacementStore(paths);
        Assert.Null(store.Get("main"));
    }

    [Theory]
    [InlineData("""{ "pid": 7, "version": "\ud800" }""")]
    [InlineData("""{ "pid": 7, "startedAt": "\ud800" }""")]
    [InlineData("""{ "pid": 7, "\ud800": 1 }""")]
    public void A_run_marker_with_text_that_is_not_unicode_still_means_an_unclean_end(string content)
    {
        using var temp = new TempDirectory();
        AppPaths paths = PathsIn(temp);
        Write(Path.Combine(paths.StateDirectory, RunMarker.FileName), content);

        UncleanExit? previous = new RunMarker(paths).Begin(9, "1.0.0", DateTimeOffset.Now);

        Assert.NotNull(previous);
        Assert.Null(previous.Version);
    }

    [Theory]
    [InlineData("""{"time":"\ud800"}""")]
    [InlineData("""{"time":"2026-12-01T09:00:00.0000000+00:00","kind":"\ud800","hash":null,"length":0,"path":"C:\\a.md"}""")]
    [InlineData("""{"time":"2026-12-01T09:00:00.0000000+00:00","kind":"deleted","hash":null,"length":0,"path":"\ud800"}""")]
    [InlineData("""{"\ud800":1,"time":"2026-12-01T09:00:00.0000000+00:00","kind":"deleted","hash":null,"length":0}""")]
    public void A_history_line_with_text_that_is_not_unicode_is_skipped_and_the_others_are_kept(string bad)
    {
        const string Good = """{"time":"2026-12-01T09:00:00.0000000+00:00","kind":"deleted","hash":null,"length":0,"path":"C:\\a.md"}""";

        List<HistoryEntry> entries = HistoryIndex.Parse(Encoding.UTF8.GetBytes($"{Good}\n{bad}\n{Good}\n"), out _);

        Assert.Equal(2, entries.Count);
    }

    [Fact]
    public void An_inbox_answer_with_text_that_is_not_unicode_is_skipped_and_the_others_are_kept()
    {
        const string Good = """{"answeredAt":"2026-12-18T12:00:00.000Z","session":"s","sessionName":"n","cwd":"c","item":"a","kind":"task","title":"t","choices":[]}""";
        string bad = Good.Replace("\"t\"", "\"\\ud800\"", StringComparison.Ordinal);

        IReadOnlyList<InboxHistoryEntry>? kept = InboxHistoryStore.Parse(
            Encoding.UTF8.GetBytes($$"""{"format":"folio.inboxHistory","version":1,"entries":[{{Good}},{{bad}},{{Good}}]}"""));
        Assert.Equal(2, kept?.Count);

        Assert.Null(InboxHistoryStore.Parse(Encoding.UTF8.GetBytes("""{"format":"\ud800","version":1,"entries":[]}""")));
    }
}
