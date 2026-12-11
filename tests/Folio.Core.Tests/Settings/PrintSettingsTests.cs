using Folio.Core.Settings;
using Xunit;

namespace Folio.Core.Tests.Settings;

/// <summary>The <c>print.*</c> settings of Export to PDF and Print (folio-u6y.1, ADR 0610): defaults, reading, validation, writing.</summary>
public sealed class PrintSettingsTests
{
    [Fact]
    public void Defaults_are_auto_size_portrait_20_mm_with_backgrounds_and_no_header_or_footer()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);

        PrintSettings print = store.Current.Print;
        Assert.Equal(PrintPageSize.Auto, print.PageSize);
        Assert.Equal(PrintOrientation.Portrait, print.Orientation);
        Assert.Equal(20, print.MarginMm);
        Assert.True(print.Backgrounds);
        Assert.False(print.HeaderAndFooter);
        Assert.Equal(PrintTheme.Light, print.Theme); // folio-pq3, ADR 0614: paper is light
        Assert.Empty(store.Diagnostics);
    }

    [Theory]
    [InlineData("light", PrintTheme.Light)]
    [InlineData("document", PrintTheme.Document)]
    [InlineData("Document", PrintTheme.Document)]
    public void Print_theme_is_read(string value, PrintTheme expected)
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings($$"""{ "print": { "theme": "{{value}}" } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(expected, store.Current.Print.Theme);
        Assert.Empty(store.Diagnostics);
    }

    [Theory]
    [InlineData("\"dark\"")]
    [InlineData("\"highContrast\"")]
    [InlineData("1")]
    [InlineData("true")]
    public void An_unknown_print_theme_falls_back_to_light_and_is_reported(string json)
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings($$"""{ "print": { "theme": {{json}} } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(PrintTheme.Light, store.Current.Print.Theme);
        Assert.Contains(store.Diagnostics, d => d.Key == "print.theme");
    }

    [Fact]
    public void Print_theme_is_written_in_camel_case_and_read_back()
    {
        using var dir = new TempSettingsDir();
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.True(store.Update(s => s with { Print = s.Print with { Theme = PrintTheme.Document } }).Written);
        }

        using var again = new SettingsStore(dir.Paths);
        Assert.Equal(PrintTheme.Document, again.Current.Print.Theme);
        Assert.Contains("\"theme\": \"document\"", File.ReadAllText(dir.SettingsFile));
    }

    [Fact]
    public void A_file_can_set_every_key()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "print": { "pageSize": "A4", "orientation": "Landscape", "marginMm": 12, "backgrounds": false, "headerAndFooter": true } }""");
        using var store = new SettingsStore(dir.Paths);

        PrintSettings print = store.Current.Print;
        Assert.Equal(PrintPageSize.A4, print.PageSize);
        Assert.Equal(PrintOrientation.Landscape, print.Orientation);
        Assert.Equal(12, print.MarginMm);
        Assert.False(print.Backgrounds);
        Assert.True(print.HeaderAndFooter);
        Assert.Empty(store.Diagnostics);
    }

    [Fact]
    public void Invalid_values_fall_back_per_key_and_are_reported()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "print": { "pageSize": "tabloid", "orientation": 3, "marginMm": 51, "backgrounds": "yes", "headerAndFooter": true } }""");
        using var store = new SettingsStore(dir.Paths);

        PrintSettings print = store.Current.Print;
        Assert.Equal(PrintPageSize.Auto, print.PageSize);
        Assert.Equal(PrintOrientation.Portrait, print.Orientation);
        Assert.Equal(20, print.MarginMm);
        Assert.True(print.Backgrounds);
        Assert.True(print.HeaderAndFooter); // the valid key next to the invalid ones is still read
        Assert.Equal(4, store.Diagnostics.Count(d => d.Key is not null && d.Key.StartsWith("print.", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_negative_margin_is_refused()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "print": { "marginMm": -1 } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(20, store.Current.Print.MarginMm);
        Assert.Contains(store.Diagnostics, d => d.Key == "print.marginMm");
    }

    [Fact]
    public void Written_settings_read_back_the_same()
    {
        using var dir = new TempSettingsDir();
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.True(store.Update(s => s with
            {
                Print = new PrintSettings { PageSize = PrintPageSize.Legal, Orientation = PrintOrientation.Landscape, MarginMm = 0, Backgrounds = false, HeaderAndFooter = true },
            }).Written);
        }

        using var again = new SettingsStore(dir.Paths);
        Assert.Equal(new PrintSettings { PageSize = PrintPageSize.Legal, Orientation = PrintOrientation.Landscape, MarginMm = 0, Backgrounds = false, HeaderAndFooter = true }, again.Current.Print);
        Assert.Contains("\"pageSize\": \"legal\"", File.ReadAllText(dir.SettingsFile));
    }
}
