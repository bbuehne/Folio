using Folio.Core.Settings;
using Folio.Core.Workspace;
using Xunit;

namespace Folio.Core.Tests.Settings;

/// <summary>The <c>search.excludedFolders</c> setting: folders Find in Files and Quick Open skip (folio-y2u.12, ADR 0508 addendum).</summary>
public sealed class SearchSettingsTests
{
    [Fact]
    public void The_default_is_the_four_built_in_names_and_a_file_without_the_key_reads_without_diagnostics()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "schemaVersion": 1, "history": { "enabled": true } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(["node_modules", ".git", "bin", "obj"], store.Current.Search.ExcludedFolders);
        Assert.Equal(WorkspaceDefaults.ExcludedDirectoryNames, store.Current.Search.ExcludedFolders);
        Assert.Empty(store.Diagnostics);
        Assert.Contains("search.excludedFolders", SettingsStore.Keys);
        Assert.True(SettingsStore.IsDefault(store.Current, "search.excludedFolders"));
    }

    [Fact]
    public void The_list_is_read_in_order_with_repeats_dropped_without_case()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "search": { "excludedFolders": ["dist", "Node_Modules", "DIST", ".venv"] } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(["dist", "Node_Modules", ".venv"], store.Current.Search.ExcludedFolders);
        Assert.Empty(store.Diagnostics);
        Assert.False(SettingsStore.IsDefault(store.Current, "search.excludedFolders"));
    }

    [Fact]
    public void An_empty_list_is_valid_and_is_not_the_default()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "search": { "excludedFolders": [] } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Empty(store.Current.Search.ExcludedFolders);
        Assert.Empty(store.Diagnostics);
        Assert.False(SettingsStore.IsDefault(store.Current, "search.excludedFolders"));
    }

    [Fact]
    public void The_list_round_trips_through_the_file_and_ResetToDefault_restores_the_four_names()
    {
        using var dir = new TempSettingsDir();
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.True(store.Update(s => s with { Search = s.Search with { ExcludedFolders = StringListSetting.From(["dist", ".venv"]) } }).Written);
            Assert.Contains("excludedFolders", File.ReadAllText(dir.SettingsFile), StringComparison.Ordinal);
        }

        using var again = new SettingsStore(dir.Paths);
        Assert.Equal(["dist", ".venv"], again.Current.Search.ExcludedFolders);

        Assert.True(again.ResetToDefault("search.excludedFolders").Success);
        Assert.Equal(["node_modules", ".git", "bin", "obj"], again.Current.Search.ExcludedFolders);
        Assert.DoesNotContain("excludedFolders", File.ReadAllText(dir.SettingsFile), StringComparison.Ordinal);
    }

    [Fact]
    public void Emptying_the_list_survives_a_restart()
    {
        using var dir = new TempSettingsDir();
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.True(store.Update(s => s with { Search = s.Search with { ExcludedFolders = StringListSetting.Empty } }).Written);
        }

        using var again = new SettingsStore(dir.Paths);
        Assert.Empty(again.Current.Search.ExcludedFolders);
    }

    [Theory]
    [InlineData("\"dist\"")] // not an array
    [InlineData("[\"ok\", 3]")]
    [InlineData("[\"ok\", \"\"]")]
    [InlineData("[\"a/b\"]")]
    [InlineData("[\"a\\\\b\"]")]
    [InlineData("[\"a:b\"]")]
    [InlineData("[\"a*\"]")]
    [InlineData("[\" dist\"]")]
    [InlineData("[\"dist \"]")]
    [InlineData("[\"..\"]")]
    [InlineData("[\"name.\"]")]
    [InlineData("[null]")]
    public void An_invalid_value_is_ignored_with_a_reported_error_and_the_default_stays(string json)
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings($$"""{ "search": { "excludedFolders": {{json}} } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(WorkspaceDefaults.ExcludedDirectoryNames, store.Current.Search.ExcludedFolders);
        SettingsDiagnostic diagnostic = Assert.Single(store.Diagnostics, d => d.Key == "search.excludedFolders");
        Assert.Equal(SettingsDiagnosticCode.InvalidValue, diagnostic.Code);
    }

    [Fact]
    public void Too_many_or_too_long_names_are_refused_and_the_limits_are_accepted()
    {
        using var dir = new TempSettingsDir();
        string many = string.Join(",", Enumerable.Range(0, WorkspaceDefaults.MaxExcludedFolders + 1).Select(i => $"\"n{i}\""));
        dir.WriteSettings($$"""{ "search": { "excludedFolders": [{{many}}] } }""");
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.Contains("at most 100", Assert.Single(store.Diagnostics, d => d.Key == "search.excludedFolders").Message, StringComparison.Ordinal);
        }

        string atLimit = string.Join(",", Enumerable.Range(0, WorkspaceDefaults.MaxExcludedFolders).Select(i => $"\"n{i}\""));
        dir.WriteSettings($$"""{ "search": { "excludedFolders": [{{atLimit}}] } }""");
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.Equal(WorkspaceDefaults.MaxExcludedFolders, store.Current.Search.ExcludedFolders.Count);
            Assert.Empty(store.Diagnostics);
        }

        string longName = new('x', WorkspaceDefaults.MaxExcludedFolderNameLength);
        dir.WriteSettings($$"""{ "search": { "excludedFolders": ["{{longName}}"] } }""");
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.Empty(store.Diagnostics);
        }

        dir.WriteSettings($$"""{ "search": { "excludedFolders": ["{{longName}}y"] } }""");
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.Contains(store.Diagnostics, d => d.Key == "search.excludedFolders");
        }
    }

    [Theory]
    [InlineData("node_modules", true)]
    [InlineData(".venv", true)]
    [InlineData("My Folder", true)]
    [InlineData("a.b", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    [InlineData("src/lib", false)]
    [InlineData("src\\lib", false)]
    [InlineData("a?", false)]
    [InlineData("a\"b", false)]
    [InlineData("a\tb", false)]
    [InlineData(" lead", false)]
    [InlineData("trail ", false)]
    [InlineData(".", false)]
    [InlineData("..", false)]
    public void ValidateFolderName_accepts_one_windows_folder_name_only(string? name, bool valid)
    {
        Assert.Equal(valid, WorkspaceDefaults.ValidateFolderName(name) is null);
    }
}
