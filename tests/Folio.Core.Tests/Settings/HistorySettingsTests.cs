using Folio.Core.Settings;
using Xunit;

namespace Folio.Core.Tests.Settings;

/// <summary>The <c>history.*</c> settings of local history (folio-d64.1.2, ADR 0833, owner decision q40).</summary>
public sealed class HistorySettingsTests
{
    [Fact]
    public void Defaults_are_on_30_days_200_versions_and_1_GiB()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);

        HistorySettings history = store.Current.History;
        Assert.True(history.Enabled);
        Assert.Equal(30, history.MaxAgeDays);
        Assert.Equal(200, history.MaxVersionsPerFile);
        Assert.Equal(1L << 30, history.MaxTotalBytes);
        Assert.Empty(store.Diagnostics);
        Assert.Contains("history.enabled", SettingsStore.Keys);
        Assert.Contains("history.maxAgeDays", SettingsStore.Keys);
        Assert.Contains("history.maxVersionsPerFile", SettingsStore.Keys);
        Assert.Contains("history.maxTotalBytes", SettingsStore.Keys);
    }

    [Fact]
    public void Values_are_read_from_the_file()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "history": { "enabled": false, "maxAgeDays": 7, "maxVersionsPerFile": 50, "maxTotalBytes": 33554432 } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(new HistorySettings { Enabled = false, MaxAgeDays = 7, MaxVersionsPerFile = 50, MaxTotalBytes = 32L * 1024 * 1024 }, store.Current.History);
        Assert.Empty(store.Diagnostics);
    }

    [Theory]
    [InlineData("maxAgeDays", "0")]
    [InlineData("maxAgeDays", "3651")]
    [InlineData("maxVersionsPerFile", "0")]
    [InlineData("maxVersionsPerFile", "10001")]
    [InlineData("maxTotalBytes", "1024")]
    [InlineData("maxTotalBytes", "\"big\"")]
    [InlineData("enabled", "\"yes\"")]
    public void A_value_out_of_range_falls_back_to_its_default_and_is_reported(string key, string json)
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings($$"""{ "history": { "{{key}}": {{json}} } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(new HistorySettings(), store.Current.History);
        Assert.Contains(store.Diagnostics, d => d.Key == "history." + key);
    }

    [Fact]
    public void Changes_are_written_and_read_back()
    {
        using var dir = new TempSettingsDir();
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.True(store.Update(s => s with { History = s.History with { Enabled = false, MaxVersionsPerFile = 20 } }).Written);
        }

        using var again = new SettingsStore(dir.Paths);
        Assert.False(again.Current.History.Enabled);
        Assert.Equal(20, again.Current.History.MaxVersionsPerFile);
        Assert.Equal(30, again.Current.History.MaxAgeDays);
    }

    // ---- history.exclude: the string-list setting kind (folio-a0n.4) ----

    [Fact]
    public void Exclude_defaults_to_empty_and_a_file_without_the_key_reads_without_diagnostics()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "schemaVersion": 1, "history": { "enabled": true } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Empty(store.Current.History.Exclude);
        Assert.Equal(StringListSetting.Empty, store.Current.History.Exclude);
        Assert.Empty(store.Diagnostics);
        Assert.Contains("history.exclude", SettingsStore.Keys);
        Assert.True(SettingsStore.IsDefault(store.Current, "history.exclude"));
    }

    [Fact]
    public void Exclude_is_read_in_order_with_repeats_dropped_without_case()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "history": { "exclude": ["*.secret", "Notes-Private.md", "*.SECRET"] } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(["*.secret", "Notes-Private.md"], store.Current.History.Exclude);
        Assert.Empty(store.Diagnostics);
        Assert.False(SettingsStore.IsDefault(store.Current, "history.exclude"));
    }

    [Fact]
    public void Exclude_round_trips_through_the_file_and_a_reset()
    {
        using var dir = new TempSettingsDir();
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.True(store.Update(s => s with { History = s.History with { Exclude = StringListSetting.From(["*.secret", "a?.txt"]) } }).Written);
            Assert.Contains("\"exclude\"", File.ReadAllText(dir.SettingsFile), StringComparison.Ordinal);
        }

        using var again = new SettingsStore(dir.Paths);
        Assert.Equal(["*.secret", "a?.txt"], again.Current.History.Exclude);

        Assert.True(again.ResetToDefault("history.exclude").Success);
        Assert.Empty(again.Current.History.Exclude);
        Assert.DoesNotContain("exclude", File.ReadAllText(dir.SettingsFile), StringComparison.Ordinal);
    }

    [Fact]
    public void Exclude_is_not_rewritten_when_an_update_leaves_it_equal()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);
        Assert.True(store.Update(s => s with { History = s.History with { Exclude = StringListSetting.From(["*.secret"]) } }).Written);

        SettingsUpdateResult same = store.Update(s => s with { History = s.History with { Exclude = StringListSetting.From(["*.secret"]) } });

        Assert.False(same.Written); // equal by value, not by reference
    }

    [Theory]
    [InlineData("\"*.secret\"")] // not an array
    [InlineData("[\"ok\", 3]")]
    [InlineData("[\"ok\", \"\"]")]
    [InlineData("[\"a/b\"]")]
    [InlineData("[\"a\\\\b\"]")]
    [InlineData("[\"a:b\"]")]
    [InlineData("[\"name.\"]")]
    [InlineData("[null]")]
    public void An_invalid_exclude_value_is_ignored_with_a_reported_error(string json)
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings($$"""{ "history": { "exclude": {{json}} } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Empty(store.Current.History.Exclude);
        SettingsDiagnostic diagnostic = Assert.Single(store.Diagnostics, d => d.Key == "history.exclude");
        Assert.Equal(SettingsDiagnosticCode.InvalidValue, diagnostic.Code);
    }

    [Fact]
    public void Too_many_or_too_long_patterns_are_ignored_with_a_reported_error()
    {
        using var dir = new TempSettingsDir();
        string many = string.Join(",", Enumerable.Range(0, HistorySettings.MaxExcludePatterns + 1).Select(i => $"\"n{i}\""));
        dir.WriteSettings($$"""{ "history": { "exclude": [{{many}}] } }""");
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.Empty(store.Current.History.Exclude);
            Assert.Contains("at most 100", Assert.Single(store.Diagnostics, d => d.Key == "history.exclude").Message, StringComparison.Ordinal);
        }

        string atLimit = string.Join(",", Enumerable.Range(0, HistorySettings.MaxExcludePatterns).Select(i => $"\"n{i}\""));
        dir.WriteSettings($$"""{ "history": { "exclude": [{{atLimit}}] } }""");
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.Equal(HistorySettings.MaxExcludePatterns, store.Current.History.Exclude.Count);
        }

        dir.WriteSettings($$"""{ "history": { "exclude": ["{{new string('a', HistorySettings.MaxExcludePatternLength + 1)}}"] } }""");
        using var tooLong = new SettingsStore(dir.Paths);
        Assert.Empty(tooLong.Current.History.Exclude);
        Assert.Contains(tooLong.Diagnostics, d => d.Key == "history.exclude");
    }

    [Fact]
    public void Updating_to_an_invalid_exclude_list_is_refused_and_nothing_is_written()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);

        SettingsUpdateResult result = store.Update(s => s with { History = s.History with { Exclude = StringListSetting.From(["a/b"]) } });

        Assert.False(result.Success);
        Assert.Empty(store.Current.History.Exclude);
        Assert.False(File.Exists(dir.SettingsFile));
    }

    [Fact]
    public void StringListSetting_has_value_equality_and_keeps_order()
    {
        var a = StringListSetting.From(["x", "y"]);

        Assert.Equal(a, StringListSetting.From(["x", "y"]));
        Assert.Equal(a.GetHashCode(), StringListSetting.From(["x", "y"]).GetHashCode());
        Assert.NotEqual(a, StringListSetting.From(["y", "x"]));
        Assert.NotEqual(a, StringListSetting.Empty);
        Assert.Same(StringListSetting.Empty, StringListSetting.From([]));
    }
}
