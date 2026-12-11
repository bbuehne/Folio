using System.Text.Json.Nodes;
using Folio.Core.Settings;
using Folio.ViewModels.Settings;
using Xunit;
using static Folio.ViewModels.Tests.SettingsHarness;

namespace Folio.ViewModels.Tests;

/// <summary>The Print and PDF section of the settings window model (folio-fn1, ADR 0610).</summary>
public sealed class PrintSettingsViewModelTests
{
    private static SettingsViewModel Create(SettingsHarness h) => new(h.Store, new FakeDispatcher(), new FakeDialogs());

    [Fact]
    public void The_print_controls_show_the_schema_defaults_and_creating_the_model_writes_nothing()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        Assert.Equal(PrintPageSize.Auto, vm.PrintPageSize);
        Assert.Equal(PrintOrientation.Portrait, vm.PrintOrientation);
        Assert.Equal("20", vm.PrintMarginMmText);
        Assert.True(vm.PrintBackgrounds);
        Assert.False(vm.PrintHeaderAndFooter);
        Assert.Equal(PrintTheme.Light, vm.PrintTheme);
        Assert.Null(h.ReadFile());
    }

    [Fact]
    public void The_choice_lists_cover_every_enum_value_once_with_a_label()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        Assert.Equal(Enum.GetValues<PrintPageSize>().Order(), vm.PrintPageSizeChoices.Select(c => c.Value).Order());
        Assert.Equal(Enum.GetValues<PrintOrientation>().Order(), vm.PrintOrientationChoices.Select(c => c.Value).Order());
        Assert.All(vm.PrintPageSizeChoices, c => Assert.False(string.IsNullOrWhiteSpace(c.Label)));
        Assert.All(vm.PrintOrientationChoices, c => Assert.False(string.IsNullOrWhiteSpace(c.Label)));
        Assert.Equal(Enum.GetValues<PrintTheme>().Order(), vm.PrintThemeChoices.Select(c => c.Value).Order());
        Assert.All(vm.PrintThemeChoices, c => Assert.False(string.IsNullOrWhiteSpace(c.Label)));
    }

    [Fact]
    public void Each_print_control_writes_its_own_key_and_keeps_unknown_keys()
    {
        using var h = new SettingsHarness("""{ "futureKey": 3 }""");
        using SettingsViewModel vm = Create(h);

        vm.PrintPageSize = PrintPageSize.A4;
        vm.PrintOrientation = PrintOrientation.Landscape;
        vm.PrintMarginMmText = "12";
        vm.PrintBackgrounds = false;
        vm.PrintHeaderAndFooter = true;
        vm.PrintTheme = PrintTheme.Document;

        PrintSettings p = h.Store.Current.Print;
        Assert.Equal(PrintTheme.Document, p.Theme);
        Assert.Equal(PrintPageSize.A4, p.PageSize);
        Assert.Equal(PrintOrientation.Landscape, p.Orientation);
        Assert.Equal(12, p.MarginMm);
        Assert.False(p.Backgrounds);
        Assert.True(p.HeaderAndFooter);

        JsonNode root = JsonNode.Parse(h.ReadFile()!)!;
        JsonNode print = root["print"]!;
        Assert.Equal("a4", (string?)print["pageSize"], ignoreCase: true);
        Assert.Equal("landscape", (string?)print["orientation"], ignoreCase: true);
        Assert.Equal(12, (int?)print["marginMm"]);
        Assert.False((bool?)print["backgrounds"]);
        Assert.True((bool?)print["headerAndFooter"]);
        Assert.Equal("document", (string?)print["theme"]);
        Assert.Equal(3, (int?)root["futureKey"]);
    }

    [Fact]
    public void The_controls_show_values_already_in_the_file()
    {
        using var h = new SettingsHarness("""{ "print": { "pageSize": "legal", "orientation": "landscape", "marginMm": 5, "backgrounds": false, "headerAndFooter": true } }""");
        using SettingsViewModel vm = Create(h);

        Assert.Equal(PrintPageSize.Legal, vm.PrintPageSize);
        Assert.Equal(PrintOrientation.Landscape, vm.PrintOrientation);
        Assert.Equal("5", vm.PrintMarginMmText);
        Assert.False(vm.PrintBackgrounds);
        Assert.True(vm.PrintHeaderAndFooter);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("51")]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("12.5")]
    public void An_invalid_margin_shows_an_error_is_not_written_and_the_typed_text_stays(string typed)
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        vm.PrintMarginMmText = typed;

        Assert.NotNull(vm.PrintMarginMmError);
        Assert.Contains("Print margin", vm.PrintMarginMmError);
        Assert.Equal(typed, vm.PrintMarginMmText);
        Assert.Equal(20, h.Store.Current.Print.MarginMm);
        Assert.Null(h.ReadFile());
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("50", 50)]
    public void The_margin_range_ends_are_accepted(string typed, int expected)
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        vm.PrintMarginMmText = typed;

        Assert.Null(vm.PrintMarginMmError);
        Assert.Equal(expected, h.Store.Current.Print.MarginMm);
    }

    [Fact]
    public void Correcting_an_invalid_margin_clears_the_error_and_writes()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);
        vm.PrintMarginMmText = "99";
        Assert.NotNull(vm.PrintMarginMmError);

        vm.PrintMarginMmText = "10";

        Assert.Null(vm.PrintMarginMmError);
        Assert.Equal(10, h.Store.Current.Print.MarginMm);
    }

    [Fact]
    public void Choosing_the_default_values_again_restores_the_schema_defaults()
    {
        // The window has no per-setting reset button (only "Reset settings file" for a broken file), so "reset" for a
        // section means choosing the defaults again.
        using var h = new SettingsHarness("""{ "print": { "pageSize": "a3", "orientation": "landscape", "marginMm": 3, "backgrounds": false, "headerAndFooter": true } }""");
        using SettingsViewModel vm = Create(h);

        vm.PrintPageSize = PrintPageSize.Auto;
        vm.PrintOrientation = PrintOrientation.Portrait;
        vm.PrintMarginMmText = "20";
        vm.PrintBackgrounds = true;
        vm.PrintHeaderAndFooter = false;

        Assert.Equal(new PrintSettings(), h.Store.Current.Print);
    }

    [Fact]
    public void An_edit_of_the_store_elsewhere_refreshes_the_print_controls()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        h.Store.Update(s => s with { Print = s.Print with { PageSize = PrintPageSize.A5, MarginMm = 7 } });

        Assert.Equal(PrintPageSize.A5, vm.PrintPageSize);
        Assert.Equal("7", vm.PrintMarginMmText);
    }

    [Fact]
    public void An_unusable_settings_file_disables_editing_and_is_not_rewritten()
    {
        using var h = new SettingsHarness("{ \"print\": ");
        using SettingsViewModel vm = Create(h);

        vm.PrintPageSize = PrintPageSize.A4;

        Assert.False(vm.IsEditable);
        Assert.Equal("{ \"print\": ", h.ReadFile());
    }
}
