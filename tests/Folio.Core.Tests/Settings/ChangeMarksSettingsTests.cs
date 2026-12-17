using Folio.Core.Settings;
using Xunit;
using ChangeMarksMode = Folio.Core.Bridge.Protocol.ChangeMarksMode;

namespace Folio.Core.Tests.Settings;

/// <summary><c>editor.changeMarks</c>: how long the marks of a change another program made stay (folio-d64.2.2, ADR 0834).</summary>
public sealed class ChangeMarksSettingsTests
{
    [Fact]
    public void The_default_is_until_the_next_write_and_an_older_file_gets_it_without_a_diagnostic()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "schemaVersion": 1, "editor": { "fontSize": 16 } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(ChangeMarksMode.UntilNextWrite, store.Current.Editor.ChangeMarks);
        Assert.Equal(ChangeMarksMode.UntilNextWrite, FolioSettings.Defaults.Editor.ChangeMarks);
        Assert.Empty(store.Diagnostics);
    }

    [Theory]
    [InlineData("untilNextWrite", ChangeMarksMode.UntilNextWrite)]
    [InlineData("untilCleared", ChangeMarksMode.UntilCleared)]
    [InlineData("fade", ChangeMarksMode.Fade)]
    [InlineData("untilcleared", ChangeMarksMode.UntilCleared)]
    public void The_mode_is_read(string value, ChangeMarksMode expected)
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings($$"""{ "editor": { "changeMarks": "{{value}}" } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(expected, store.Current.Editor.ChangeMarks);
        Assert.Empty(store.Diagnostics);
    }

    [Theory]
    [InlineData("\"off\"")]
    [InlineData("1")]
    [InlineData("true")]
    public void An_unknown_mode_falls_back_to_the_default_and_is_reported(string json)
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings($$"""{ "editor": { "changeMarks": {{json}} } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(ChangeMarksMode.UntilNextWrite, store.Current.Editor.ChangeMarks);
        Assert.Contains(store.Diagnostics, d => d.Key == "editor.changeMarks");
    }

    [Theory]
    [InlineData(ChangeMarksMode.UntilCleared)]
    [InlineData(ChangeMarksMode.Fade)]
    public void The_mode_is_written_and_read_back(ChangeMarksMode mode)
    {
        using var dir = new TempSettingsDir();
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.True(store.Update(s => s with { Editor = s.Editor with { ChangeMarks = mode } }).Written);
        }

        using var again = new SettingsStore(dir.Paths);
        Assert.Equal(mode, again.Current.Editor.ChangeMarks);
        Assert.Contains("\"changeMarks\": \"" + mode.ToString().ToLowerInvariant() + "\"", File.ReadAllText(dir.SettingsFile));
    }

    [Fact]
    public void A_value_outside_the_enum_is_refused_by_update()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);

        SettingsUpdateResult result = store.Update(s => s with { Editor = s.Editor with { ChangeMarks = (ChangeMarksMode)42 } });

        Assert.False(result.Success);
        Assert.Contains("editor.changeMarks", result.Error, StringComparison.Ordinal);
        Assert.Equal(ChangeMarksMode.UntilNextWrite, store.Current.Editor.ChangeMarks);
    }
}
