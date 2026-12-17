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
}
