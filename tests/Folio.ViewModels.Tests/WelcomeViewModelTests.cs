using System.Text.Json.Nodes;
using Folio.Core.Integration;
using Folio.Core.Settings;
using Folio.ViewModels.Welcome;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>The first-run Welcome's model (ADR 0731): defaults, nothing written before Done, Done writes the choices.</summary>
public sealed class WelcomeViewModelTests
{
    private static readonly WelcomeInstallInfo Install = new(
        @"C:\Users\Ada\AppData\Local\FolioApp",
        @"C:\Users\Ada\AppData\Local\FolioApp\current\bin",
        "Folio",
        new Uri("https://github.com/bbuehne/Folio/releases"),
        Simulated: false);

    [Fact]
    public void A_fresh_install_shows_every_change_off_and_the_update_check_on()
    {
        using var h = new SettingsHarness();
        var vm = new WelcomeViewModel(h.Store, Install);

        Assert.False(vm.AddToPath); // opt-in (owner decision q15)
        Assert.False(vm.AssociateMarkdown);
        Assert.False(vm.AssociateHtml);
        Assert.True(vm.CheckForUpdatesOnStartup); // the setting's default (owner decision q14)
        Assert.Equal(Install.InstallRoot, vm.InstallFolder);
        Assert.Equal(Install.CommandFolder, vm.CommandFolder);
        Assert.Equal("Folio", vm.StartMenuShortcut);
        Assert.Equal("https://github.com/bbuehne/Folio/releases", vm.UpdateSource);
        Assert.False(vm.IsSimulated);
        Assert.False(vm.Applied);
    }

    [Fact]
    public void The_choices_start_from_settings_kept_from_an_earlier_install()
    {
        using var h = new SettingsHarness("""{ "shell": { "folioOnPath": true }, "fileAssociations": { "html": true }, "updates": { "checkOnStartup": false } }""");
        var vm = new WelcomeViewModel(h.Store, Install);

        Assert.True(vm.AddToPath);
        Assert.False(vm.AssociateMarkdown);
        Assert.True(vm.AssociateHtml);
        Assert.False(vm.CheckForUpdatesOnStartup);
    }

    [Fact]
    public void Ticking_boxes_writes_nothing_until_Done()
    {
        using var h = new SettingsHarness();
        var vm = new WelcomeViewModel(h.Store, Install);
        int closes = 0;
        vm.CloseRequested += (_, _) => closes++;

        vm.AddToPath = true;
        vm.AssociateMarkdown = true;
        vm.AssociateHtml = true;
        vm.CheckForUpdatesOnStartup = false;

        Assert.Null(h.ReadFile());
        Assert.Equal(FolioSettings.Defaults, h.Store.Current);
        Assert.Equal(0, closes);

        // Closing without Done (Not now, Escape, the title bar) is simply not calling Done: still nothing written.
        Assert.False(vm.Applied);
    }

    [Fact]
    public void Done_writes_exactly_the_choices_and_asks_to_close()
    {
        using var h = new SettingsHarness("""{ "theme": "dark", "futureKey": 1 }""");
        var vm = new WelcomeViewModel(h.Store, Install);
        int closes = 0;
        vm.CloseRequested += (_, _) => closes++;
        vm.AddToPath = true;
        vm.AssociateMarkdown = true;

        vm.DoneCommand.Execute(null);

        FolioSettings s = h.Store.Current;
        Assert.True(s.Shell.FolioOnPath);
        Assert.True(s.FileAssociations.Markdown);
        Assert.False(s.FileAssociations.Html);
        Assert.True(s.Updates.CheckOnStartup);
        Assert.Equal(ThemeMode.Dark, s.Theme);
        JsonNode json = JsonNode.Parse(h.ReadFile()!)!;
        Assert.True((bool?)json["shell"]!["folioOnPath"]);
        Assert.True((bool?)json["fileAssociations"]!["markdown"]);
        Assert.Null(json["fileAssociations"]!["html"]); // unchanged keys are not written
        Assert.Null(json["updates"]);
        Assert.Equal(1, (int?)json["futureKey"]);
        Assert.True(vm.Applied);
        Assert.Equal(1, closes);
        Assert.Null(vm.SaveError);
    }

    [Fact]
    public void Done_with_everything_left_off_writes_no_file()
    {
        using var h = new SettingsHarness();
        var vm = new WelcomeViewModel(h.Store, Install);

        vm.DoneCommand.Execute(null);

        Assert.True(vm.Applied);
        Assert.Null(h.ReadFile());
    }

    [Fact]
    public void A_settings_file_that_cannot_be_used_keeps_the_window_open_with_the_reason()
    {
        using var h = new SettingsHarness("{ broken");
        var vm = new WelcomeViewModel(h.Store, Install);
        int closes = 0;
        vm.CloseRequested += (_, _) => closes++;
        vm.AddToPath = true;

        vm.DoneCommand.Execute(null);

        Assert.False(vm.Applied);
        Assert.True(vm.HasSaveError);
        Assert.Equal(0, closes);
        Assert.Equal("{ broken", h.ReadFile());
    }
}
