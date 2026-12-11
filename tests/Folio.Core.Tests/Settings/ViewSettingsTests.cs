using Folio.Core.Settings;
using Xunit;

namespace Folio.Core.Tests.Settings;

/// <summary><c>view.defaultMode</c>: the view a file opened from disk starts in (folio-4x5.15, ADR 0733).</summary>
public sealed class ViewSettingsTests
{
    [Fact]
    public void The_default_is_rendered()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(DefaultViewMode.Rendered, store.Current.View.DefaultMode);
        Assert.Equal(DefaultViewMode.Rendered, FolioSettings.Defaults.View.DefaultMode);
        Assert.Empty(store.Diagnostics);
    }

    [Fact]
    public void An_existing_file_without_the_key_gets_rendered()
    {
        // Intended (owner request 2026-12-11, ADR 0733): an older settings file does not keep the old raw behaviour.
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "schemaVersion": 1, "theme": "dark", "editor": { "fontSize": 16 } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(DefaultViewMode.Rendered, store.Current.View.DefaultMode);
        Assert.Empty(store.Diagnostics);
    }

    [Theory]
    [InlineData("raw", DefaultViewMode.Raw)]
    [InlineData("rendered", DefaultViewMode.Rendered)]
    [InlineData("split", DefaultViewMode.Split)]
    [InlineData("Split", DefaultViewMode.Split)]
    public void The_mode_is_read(string value, DefaultViewMode expected)
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings($$"""{ "view": { "defaultMode": "{{value}}" } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(expected, store.Current.View.DefaultMode);
        Assert.Empty(store.Diagnostics);
    }

    [Theory]
    [InlineData("\"preview\"")]
    [InlineData("\"\"")]
    [InlineData("0")]
    [InlineData("true")]
    public void An_unknown_mode_falls_back_to_rendered_and_is_reported(string json)
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings($$"""{ "view": { "defaultMode": {{json}} } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(DefaultViewMode.Rendered, store.Current.View.DefaultMode);
        Assert.Contains(store.Diagnostics, d => d.Key == "view.defaultMode");
    }

    [Fact]
    public void A_null_value_is_read_as_an_absent_key()
    {
        // The schema treats JSON null like a missing key for every setting: the default, without a diagnostic.
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "view": { "defaultMode": null } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(DefaultViewMode.Rendered, store.Current.View.DefaultMode);
    }

    [Theory]
    [InlineData(DefaultViewMode.Raw, "raw")]
    [InlineData(DefaultViewMode.Split, "split")]
    public void The_mode_is_written_in_lower_case_and_read_back(DefaultViewMode mode, string written)
    {
        using var dir = new TempSettingsDir();
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.True(store.Update(s => s with { View = s.View with { DefaultMode = mode } }).Written);
        }

        using var again = new SettingsStore(dir.Paths);
        Assert.Equal(mode, again.Current.View.DefaultMode);
        Assert.Contains($"\"defaultMode\": \"{written}\"", File.ReadAllText(dir.SettingsFile));
    }

    [Fact]
    public void A_value_outside_the_enum_is_refused_by_update()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);

        SettingsUpdateResult result = store.Update(s => s with { View = s.View with { DefaultMode = (DefaultViewMode)42 } });

        Assert.False(result.Success);
        Assert.Contains("view.defaultMode", result.Error, StringComparison.Ordinal);
        Assert.Equal(DefaultViewMode.Rendered, store.Current.View.DefaultMode);
        Assert.False(File.Exists(dir.SettingsFile));
    }
}
