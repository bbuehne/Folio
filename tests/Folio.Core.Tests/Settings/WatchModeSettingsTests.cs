using System.Text.Json.Nodes;
using Folio.Core.Changes;
using Folio.Core.Settings;
using Xunit;

namespace Folio.Core.Tests.Settings;

/// <summary>
/// <c>watchMode.default</c>: the watch mode new tabs start in (ADR 0838). It replaced the boolean <c>autoReloadWhenClean</c>, which
/// is still read for one release when the new key is absent (true: live, false: monitored).
/// </summary>
public sealed class WatchModeSettingsTests
{
    [Fact]
    public void The_default_is_live_and_a_file_without_either_key_gets_it_without_a_diagnostic()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "schemaVersion": 1, "editor": { "fontSize": 16 } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(WatchMode.Live, store.Current.WatchModeDefault);
        Assert.Equal(WatchMode.Live, FolioSettings.Defaults.WatchModeDefault);
        Assert.Empty(store.Diagnostics);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    public void The_old_boolean_is_no_longer_read_so_the_default_applies_until_the_start_up_migration_converts_it(string legacy)
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings($$"""{ "autoReloadWhenClean": {{legacy}} }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(WatchMode.Live, store.Current.WatchModeDefault);
        Assert.Empty(store.Diagnostics);

        Assert.True(store.MigrateLegacyWatchMode().Written);
        Assert.Equal(legacy == "true" ? WatchMode.Live : WatchMode.Monitored, store.Current.WatchModeDefault);
    }

    [Fact]
    public void Without_either_key_and_without_a_file_the_default_applies()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(WatchMode.Live, store.Current.WatchModeDefault);
        Assert.False(File.Exists(dir.SettingsFile));
    }

    [Fact]
    public void The_new_key_wins_over_the_old_one()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "autoReloadWhenClean": false, "watchMode": { "default": "static" } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(WatchMode.Static, store.Current.WatchModeDefault);
        Assert.Empty(store.Diagnostics);
    }

    [Fact]
    public void An_invalid_new_key_falls_back_to_the_default_and_the_old_key_is_not_consulted()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "autoReloadWhenClean": false, "watchMode": { "default": "paused" } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(WatchMode.Live, store.Current.WatchModeDefault);
        Assert.Contains(store.Diagnostics, d => d.Key == "watchMode.default");
    }

    [Fact]
    public void An_invalid_old_key_is_ignored_without_a_diagnostic()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "autoReloadWhenClean": "no" }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(WatchMode.Live, store.Current.WatchModeDefault);
        Assert.Empty(store.Diagnostics);
    }

    [Theory]
    [InlineData("live", WatchMode.Live)]
    [InlineData("monitored", WatchMode.Monitored)]
    [InlineData("static", WatchMode.Static)]
    [InlineData("Static", WatchMode.Static)]
    public void The_mode_is_read(string value, WatchMode expected)
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings($$"""{ "watchMode": { "default": "{{value}}" } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(expected, store.Current.WatchModeDefault);
        Assert.Empty(store.Diagnostics);
    }

    [Theory]
    [InlineData(WatchMode.Monitored)]
    [InlineData(WatchMode.Static)]
    public void The_mode_is_written_lowercase_and_read_back_and_an_old_key_in_the_file_is_kept_but_overridden(WatchMode mode)
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "autoReloadWhenClean": true }""");
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.True(store.Update(s => s with { WatchModeDefault = mode }).Written);
        }

        JsonNode root = JsonNode.Parse(File.ReadAllText(dir.SettingsFile))!;
        Assert.Equal(mode.ToString().ToLowerInvariant(), (string?)root["watchMode"]!["default"]);
        Assert.True((bool)root["autoReloadWhenClean"]!); // an older Folio still reads its own key

        using var again = new SettingsStore(dir.Paths);
        Assert.Equal(mode, again.Current.WatchModeDefault);
    }

    [Fact]
    public void Resetting_the_setting_removes_the_old_key_too_so_the_default_really_applies()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "autoReloadWhenClean": false, "hotExit": false }""");
        using var store = new SettingsStore(dir.Paths);
        Assert.True(store.MigrateLegacyWatchMode().Written);
        Assert.Equal(WatchMode.Monitored, store.Current.WatchModeDefault);
        Assert.False(SettingsStore.IsDefault(store.Current, "watchMode.default"));

        Assert.True(store.ResetToDefault("watchMode.default").Written);

        Assert.Equal(WatchMode.Live, store.Current.WatchModeDefault);
        JsonNode root = JsonNode.Parse(File.ReadAllText(dir.SettingsFile))!;
        Assert.Null(root["autoReloadWhenClean"]);
        Assert.False((bool)root["hotExit"]!); // other keys stay
        using var again = new SettingsStore(dir.Paths);
        Assert.Equal(WatchMode.Live, again.Current.WatchModeDefault);
    }

    [Fact]
    public void A_value_outside_the_enum_is_refused_by_update()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);

        SettingsUpdateResult result = store.Update(s => s with { WatchModeDefault = (WatchMode)42 });

        Assert.False(result.Success);
        Assert.Contains("watchMode.default", result.Error, StringComparison.Ordinal);
        Assert.Equal(WatchMode.Live, store.Current.WatchModeDefault);
    }

    [Fact]
    public void The_key_is_a_settings_key_and_the_old_one_is_not()
    {
        Assert.Contains("watchMode.default", SettingsStore.Keys);
        Assert.DoesNotContain("autoReloadWhenClean", SettingsStore.Keys);
    }
}
