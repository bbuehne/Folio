using System.Text.Json.Nodes;
using Folio.Core.Integration;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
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
        Assert.False(vm.AssociateLatex);
        Assert.False(vm.AssociateText);
        Assert.True(vm.CheckForUpdatesOnStartup); // the setting's default (owner decision q14)
        Assert.Equal(Install.InstallRoot, vm.InstallFolder);
        Assert.Equal(Install.CommandFolder, vm.CommandFolder);
        Assert.Equal("Folio", vm.StartMenuShortcut);
        Assert.Equal("https://github.com/bbuehne/Folio/releases", vm.UpdateSource);
        Assert.False(vm.IsSimulated);
        Assert.False(vm.Applied);
    }

    [Fact]
    public void Every_Welcome_choice_uses_the_wording_of_its_SettingsCatalog_row()
    {
        using var h = new SettingsHarness();
        var vm = new WelcomeViewModel(h.Store, Install);

        Assert.Equal(["shell.folioOnPath", "fileAssociations.markdown", "fileAssociations.html", "fileAssociations.latex", "fileAssociations.text", "fileAssociations.folders", "updates.checkOnStartup"],
            vm.Choices.Select(c => c.SettingsKey));
        foreach (WelcomeChoice choice in vm.Choices)
        {
            Folio.ViewModels.Settings.SettingInfo row = Folio.ViewModels.Settings.SettingsCatalog.Rows.Single(r => r.Key == choice.SettingsKey);
            Assert.Equal(row.Label, choice.Label);
            Assert.Equal(row.Description, choice.Description);
            Assert.Equal(row.Tag != Folio.ViewModels.Settings.SettingTag.None, choice.HasTag);
        }

        // Pin the user-visible words the two windows share (the "same thing, different words" fix, design 2.3).
        Assert.Equal("Changes Windows", vm.PathChoice.TagText);
        Assert.Equal("Changes Windows", vm.MarkdownChoice.TagText);
        Assert.Equal("Changes Windows", vm.HtmlChoice.TagText);
        Assert.Equal("Changes Windows", vm.LatexChoice.TagText);
        Assert.Equal("Open with Folio", vm.LatexChoice.GroupHeading);
        Assert.Equal("Changes Windows", vm.TextChoice.TagText);
        Assert.Equal("Open with Folio", vm.TextChoice.GroupHeading);
        Assert.Equal("Changes Windows", vm.FoldersChoice.TagText);
        Assert.Equal("Open with Folio", vm.FoldersChoice.GroupHeading);
        Assert.Equal("Uses the internet", vm.UpdatesChoice.TagText);
        Assert.Equal("Open with Folio", vm.MarkdownChoice.GroupHeading);
    }

    [Fact]
    public void A_choice_for_a_key_without_a_catalogue_row_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => new WelcomeChoice("no.such.key"));
    }

    [Fact]
    public void The_choices_start_from_settings_kept_from_an_earlier_install()
    {
        using var h = new SettingsHarness("""{ "shell": { "folioOnPath": true }, "fileAssociations": { "html": true, "latex": true, "text": true }, "updates": { "checkOnStartup": false } }""");
        var vm = new WelcomeViewModel(h.Store, Install);

        Assert.True(vm.AddToPath);
        Assert.False(vm.AssociateMarkdown);
        Assert.True(vm.AssociateHtml);
        Assert.True(vm.AssociateLatex);
        Assert.True(vm.AssociateText);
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
        vm.AssociateLatex = true;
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
        vm.AssociateLatex = true;
        vm.AssociateText = true;

        vm.DoneCommand.Execute(null);

        FolioSettings s = h.Store.Current;
        Assert.True(s.Shell.FolioOnPath);
        Assert.True(s.FileAssociations.Markdown);
        Assert.False(s.FileAssociations.Html);
        Assert.True(s.FileAssociations.Latex);
        Assert.True(s.FileAssociations.Text);
        Assert.True(s.Updates.CheckOnStartup);
        Assert.Equal(ThemeMode.Dark, s.Theme);
        JsonNode json = JsonNode.Parse(h.ReadFile()!)!;
        Assert.True((bool?)json["shell"]!["folioOnPath"]);
        Assert.True((bool?)json["fileAssociations"]!["markdown"]);
        Assert.Null(json["fileAssociations"]!["html"]); // unchanged keys are not written
        Assert.True((bool?)json["fileAssociations"]!["latex"]);
        Assert.True((bool?)json["fileAssociations"]!["text"]);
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

    // ---- File > Welcome to Folio (app.welcome) ----

    private sealed class FakeWelcomePresenter : IWelcomePresenter
    {
        public List<WelcomeViewModel> Shown { get; } = [];

        public TaskCompletionSource Closed { get; private set; } = new();

        public Task ShowAsync(WelcomeViewModel model)
        {
            if (Shown.Count > 0 && !ReferenceEquals(Shown[^1], model))
            {
                Closed = new TaskCompletionSource();
            }

            Shown.Add(model);
            return Closed.Task;
        }
    }

    [Fact]
    public async Task The_Welcome_command_is_unavailable_without_an_install_and_reuses_an_open_window()
    {
        using var t = new TestApp();
        using var h = new SettingsHarness();
        t.App.AttachSettings(h.Store, new FakeSettingsPresenter());
        Assert.True(t.App.Commands.TryGet(CommandIds.AppWelcome, out FolioCommand? command));
        Assert.False(command!.IsEnabled); // dev and test builds: nothing to describe
        Assert.Throws<InvalidOperationException>(() => { _ = t.App.ShowWelcomeAsync(); }); // thrown at the call, not by the task

        var presenter = new FakeWelcomePresenter();
        t.App.AttachWelcome(Install, presenter);
        Assert.True(command.IsEnabled);
        Assert.Throws<InvalidOperationException>(() => t.App.AttachWelcome(Install, presenter));

        await command.ExecuteAsync(null, TestContext.Current.CancellationToken);
        await command.ExecuteAsync(null, TestContext.Current.CancellationToken);
        Assert.Equal(2, presenter.Shown.Count);
        Assert.Same(presenter.Shown[0], presenter.Shown[1]); // brought forward, not a second window
        Assert.Same(presenter.Shown[0], t.App.WelcomeModel);

        presenter.Closed.SetResult(); // the window was closed
        await command.ExecuteAsync(null, TestContext.Current.CancellationToken);
        Assert.NotSame(presenter.Shown[0], presenter.Shown[2]);
        Assert.Null(h.ReadFile()); // showing it never writes settings
    }
}
