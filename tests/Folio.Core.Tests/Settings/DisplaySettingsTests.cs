using Folio.Core.Settings;
using Xunit;

namespace Folio.Core.Tests.Settings;

/// <summary><c>display.*</c>, the content zoom steps and the effective interface scale (folio-4x5.16, ADR 0734).</summary>
public sealed class DisplaySettingsTests
{
    [Fact]
    public void The_defaults_are_100_percent_and_following_windows()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(1.0, store.Current.Display.InterfaceScale);
        Assert.True(store.Current.Display.FollowWindowsTextSize);
        Assert.Equal(1.0, store.Current.Editor.Zoom);
        Assert.Empty(store.Diagnostics);
    }

    [Fact]
    public void The_keys_are_read()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "display": { "interfaceScale": 1.75, "followWindowsTextSize": false }, "editor": { "zoom": 1.5 } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(1.75, store.Current.Display.InterfaceScale);
        Assert.False(store.Current.Display.FollowWindowsTextSize);
        Assert.Equal(1.5, store.Current.Editor.Zoom);
        Assert.Empty(store.Diagnostics);
    }

    [Theory]
    [InlineData("0.9")]
    [InlineData("2.5")]
    [InlineData("\"150%\"")]
    [InlineData("true")]
    public void An_interface_scale_out_of_range_falls_back_to_100_percent_and_is_reported(string json)
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings($$"""{ "display": { "interfaceScale": {{json}} } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(1.0, store.Current.Display.InterfaceScale);
        Assert.Contains(store.Diagnostics, d => d.Key == "display.interfaceScale");
    }

    [Fact]
    public void The_keys_are_written_and_read_back()
    {
        using var dir = new TempSettingsDir();
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.True(store.Update(s => s with { Display = new DisplaySettings { InterfaceScale = 1.5, FollowWindowsTextSize = false } }).Written);
        }

        using var again = new SettingsStore(dir.Paths);
        Assert.Equal(1.5, again.Current.Display.InterfaceScale);
        Assert.False(again.Current.Display.FollowWindowsTextSize);
        string text = File.ReadAllText(dir.SettingsFile);
        Assert.Contains("\"interfaceScale\": 1.5", text, StringComparison.Ordinal);
        Assert.Contains("\"followWindowsTextSize\": false", text, StringComparison.Ordinal);
    }

    [Fact]
    public void An_interface_scale_out_of_range_is_refused_by_update()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);

        SettingsUpdateResult result = store.Update(s => s with { Display = s.Display with { InterfaceScale = 3 } });

        Assert.False(result.Success);
        Assert.Contains("display.interfaceScale", result.Error, StringComparison.Ordinal);
        Assert.Equal(1.0, store.Current.Display.InterfaceScale);
    }

    [Fact]
    public void The_steps_are_chromiums_presets_from_25_to_500_percent()
    {
        // The editor page's ZOOM_STEPS (keyboard.ts) is tested against the same list (keyboard.test.ts).
        Assert.Equal([0.25, 0.33, 0.5, 0.67, 0.75, 0.8, 0.9, 1.0, 1.1, 1.25, 1.5, 1.75, 2.0, 2.5, 3.0, 4.0, 5.0], ZoomLevels.Steps);
        Assert.Equal(EditorSettings.MinZoom, ZoomLevels.Steps[0]);
        Assert.Equal(EditorSettings.MaxZoom, ZoomLevels.Steps[^1]);
    }

    [Theory]
    [InlineData(1.0, 1.1)]
    [InlineData(1.1, 1.25)]
    [InlineData(1.3, 1.5)]
    [InlineData(0.333333, 0.5)]
    [InlineData(2.5, 3.0)]
    [InlineData(5.0, 5.0)]
    [InlineData(9.0, 5.0)]
    [InlineData(0.1, 0.33)]
    public void Zooming_in_goes_to_the_next_step(double from, double expected) => Assert.Equal(expected, ZoomLevels.StepIn(from));

    [Theory]
    [InlineData(1.0, 0.9)]
    [InlineData(1.3, 1.25)]
    [InlineData(0.67, 0.5)]
    [InlineData(0.666667, 0.5)]
    [InlineData(0.25, 0.25)]
    [InlineData(0.1, 0.25)]
    [InlineData(7.0, 4.0)]
    public void Zooming_out_goes_to_the_step_below(double from, double expected) => Assert.Equal(expected, ZoomLevels.StepOut(from));

    [Fact]
    public void From_100_percent_three_hundred_percent_is_seven_steps_away()
    {
        double z = 1.0;
        for (int i = 0; i < 7; i++) z = ZoomLevels.StepIn(z);

        Assert.Equal(3.0, z);
    }

    [Theory]
    [InlineData(double.NaN, 1.0)]
    [InlineData(double.PositiveInfinity, 1.0)]
    [InlineData(0.0, 0.25)]
    [InlineData(1.23456, 1.23)]
    [InlineData(12.0, 5.0)]
    public void Normalize_clamps_and_rounds(double zoom, double expected) => Assert.Equal(expected, ZoomLevels.Normalize(zoom));

    [Theory]
    [InlineData(1.0, true, 1.0, 1.0)]
    [InlineData(1.5, true, 1.0, 1.5)]
    [InlineData(1.5, true, 1.25, 1.875)]
    [InlineData(1.5, false, 1.25, 1.5)]
    [InlineData(2.0, true, 2.25, 3.0)]   // 4.5 capped
    [InlineData(1.0, true, 0.5, 1.0)]    // below Windows' range: 1
    [InlineData(1.0, true, double.NaN, 1.0)]
    [InlineData(1.0, true, 9.0, 2.25)]
    public void The_effective_interface_scale_multiplies_the_windows_text_size(double scale, bool follow, double windows, double expected)
    {
        var display = new DisplaySettings { InterfaceScale = scale, FollowWindowsTextSize = follow };

        Assert.Equal(expected, ZoomLevels.EffectiveInterfaceScale(display, windows), 4);
    }

    [Theory]
    [InlineData(1.0, "100%")]
    [InlineData(1.5, "150%")]
    [InlineData(0.333, "33%")]
    [InlineData(1.875, "188%")]
    public void Percent_is_whole_and_invariant(double factor, string expected) => Assert.Equal(expected, ZoomLevels.Percent(factor));
}
