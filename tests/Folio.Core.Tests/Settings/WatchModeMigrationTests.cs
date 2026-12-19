using System.Text.Json.Nodes;
using Folio.Core.Changes;
using Folio.Core.Settings;
using Xunit;

namespace Folio.Core.Tests.Settings;

/// <summary>
/// ADR 0838 addendum (owner decision q59): <see cref="SettingsStore.MigrateLegacyWatchMode"/> writes <c>watchMode.default</c> once from
/// the old <c>autoReloadWhenClean</c>, keeping every other key, and leaves the old key and any unusable file alone.
/// </summary>
public sealed class WatchModeMigrationTests
{
    private const string Rich = """
        { "schemaVersion": 1, "zzUnknown": { "a": [1, 2, 3] }, "editor": { "fontSize": 17 }, "autoReloadWhenClean": {0}, "aaUnknown": "x" }
        """;

    [Theory]
    [InlineData("true", "live")]
    [InlineData("false", "monitored")]
    public void The_old_boolean_is_written_as_watchMode_default_and_everything_else_is_kept(string legacy, string expected)
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings(Rich.Replace("{0}", legacy));
        JsonObject before = JsonNode.Parse(File.ReadAllText(dir.SettingsFile))!.AsObject();
        using var store = new SettingsStore(dir.Paths);

        SettingsUpdateResult result = store.MigrateLegacyWatchMode();

        Assert.True(result.Success);
        Assert.True(result.Written);
        JsonObject after = JsonNode.Parse(File.ReadAllText(dir.SettingsFile))!.AsObject();
        Assert.Equal(expected, (string?)after["watchMode"]!["default"]);
        Assert.Equal(legacy == "true", (bool)after["autoReloadWhenClean"]!);
        foreach (KeyValuePair<string, JsonNode?> pair in before)
        {
            Assert.True(JsonNode.DeepEquals(pair.Value, after[pair.Key]), $"'{pair.Key}' changed");
        }

        Assert.Equal(before.Count + 1, after.Count);
        Assert.Equal(legacy == "true" ? WatchMode.Live : WatchMode.Monitored, store.Current.WatchModeDefault);
        Assert.Empty(store.Diagnostics);
    }

    [Fact]
    public void Already_migrated_is_a_no_op_and_the_file_is_not_touched()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "autoReloadWhenClean": true, "watchMode": { "default": "static" } }""");
        byte[] bytes = File.ReadAllBytes(dir.SettingsFile);
        DateTime stamp = new(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(dir.SettingsFile, stamp);
        using var store = new SettingsStore(dir.Paths);

        SettingsUpdateResult result = store.MigrateLegacyWatchMode();

        Assert.True(result.Success);
        Assert.False(result.Written);
        Assert.Equal(bytes, File.ReadAllBytes(dir.SettingsFile));
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(dir.SettingsFile));
        Assert.Equal(WatchMode.Static, store.Current.WatchModeDefault);
    }

    [Fact]
    public void Without_the_old_key_nothing_is_written()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "schemaVersion": 1, "editor": { "fontSize": 15 } }""");
        byte[] bytes = File.ReadAllBytes(dir.SettingsFile);
        DateTime stamp = new(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(dir.SettingsFile, stamp);
        using var store = new SettingsStore(dir.Paths);

        SettingsUpdateResult result = store.MigrateLegacyWatchMode();

        Assert.True(result.Success);
        Assert.False(result.Written);
        Assert.Equal(bytes, File.ReadAllBytes(dir.SettingsFile));
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(dir.SettingsFile));
    }

    [Fact]
    public void A_missing_file_stays_missing()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);

        SettingsUpdateResult result = store.MigrateLegacyWatchMode();

        Assert.True(result.Success);
        Assert.False(result.Written);
        Assert.False(File.Exists(dir.SettingsFile));
    }

    [Fact]
    public void An_old_value_that_is_not_a_boolean_is_left_alone()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "autoReloadWhenClean": "yes" }""");
        byte[] bytes = File.ReadAllBytes(dir.SettingsFile);
        using var store = new SettingsStore(dir.Paths);

        SettingsUpdateResult result = store.MigrateLegacyWatchMode();

        Assert.False(result.Written);
        Assert.Equal(bytes, File.ReadAllBytes(dir.SettingsFile));
    }

    [Fact]
    public void A_file_that_is_not_valid_JSON_is_left_untouched_and_reported()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "autoReloadWhenClean": false, """);
        byte[] bytes = File.ReadAllBytes(dir.SettingsFile);
        using var store = new SettingsStore(dir.Paths);

        SettingsUpdateResult result = store.MigrateLegacyWatchMode();

        Assert.False(result.Success);
        Assert.False(result.Written);
        Assert.Equal(bytes, File.ReadAllBytes(dir.SettingsFile));
    }

    [Fact]
    public void A_locked_file_is_left_untouched_without_a_retry_loop()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "autoReloadWhenClean": false }""");
        byte[] bytes = File.ReadAllBytes(dir.SettingsFile);
        using var store = new SettingsStore(dir.Paths);

        SettingsUpdateResult result;
        using (new FileStream(dir.SettingsFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            result = store.MigrateLegacyWatchMode();
        }

        Assert.False(result.Success);
        Assert.False(result.Written);
        Assert.NotNull(result.Error);
        Assert.Equal(bytes, File.ReadAllBytes(dir.SettingsFile));
    }

    [Fact]
    public void Calling_it_twice_writes_once()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "autoReloadWhenClean": false }""");
        using var store = new SettingsStore(dir.Paths);

        SettingsUpdateResult first = store.MigrateLegacyWatchMode();
        byte[] bytes = File.ReadAllBytes(dir.SettingsFile);
        DateTime stamp = File.GetLastWriteTimeUtc(dir.SettingsFile);
        SettingsUpdateResult second = store.MigrateLegacyWatchMode();

        Assert.True(first.Written);
        Assert.True(second.Success);
        Assert.False(second.Written);
        Assert.Equal(bytes, File.ReadAllBytes(dir.SettingsFile));
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(dir.SettingsFile));
    }
}
