using Folio.Core.Integration;
using Folio.ViewModels.Integration;
using Folio.ViewModels.Settings;
using Folio.ViewModels.Shell;
using Folio.ViewModels.Welcome;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>"Make Folio the default" (ADR 0735): when the notice is offered, once per run, Don't ask again, the return check.</summary>
public sealed class DefaultAppViewModelTests
{
    private const string Exe = @"C:\Users\Ada\AppData\Local\FolioApp\current\Folio.exe";
    private const string MarkdownOn = """{ "fileAssociations": { "markdown": true } }""";

    [Fact]
    public void Offered_when_Markdown_is_associated_but_md_opens_with_another_app()
    {
        using var h = new SettingsHarness(MarkdownOn);
        var query = new FakeQuery { Other = "VSCode.md" };
        using DefaultAppViewModel vm = Create(h, query, out _);

        Assert.True(vm.OfferAtStart());

        Assert.Equal(DefaultAppNoticeState.Offer, vm.NoticeState);
        Assert.True(vm.IsNoticeVisible);
        Assert.Equal("Make Folio the default for Markdown files?", vm.NoticeMessage);
        Assert.False(vm.IsMarkdownDefault);
        Assert.Contains("another app", vm.MarkdownStatus, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ }""")] // nothing associated: Windows would not list Folio
    [InlineData("""{ "fileAssociations": { "html": true } }""")] // the offer is about Markdown only
    [InlineData("""{ "fileAssociations": { "text": true } }""")] // text and config files are never offered as a default (ADR 0839)
    [InlineData("""{ "fileAssociations": { "html": true, "latex": true, "text": true } }""")]
    [InlineData("""{ "fileAssociations": { "markdown": true, "askToMakeDefault": false } }""")] // Don't ask again
    public void Not_offered_without_Markdown_associated_or_after_Dont_ask_again(string json)
    {
        using var h = new SettingsHarness(json);
        using DefaultAppViewModel vm = Create(h, new FakeQuery { Other = "VSCode.md" }, out _);

        Assert.False(vm.OfferAtStart());
        Assert.Equal(DefaultAppNoticeState.Hidden, vm.NoticeState);
    }

    [Fact]
    public void Not_offered_when_Folio_already_opens_md()
    {
        using var h = new SettingsHarness(MarkdownOn);
        using DefaultAppViewModel vm = Create(h, new FakeQuery { FolioExtensions = { ".md" } }, out _);

        Assert.False(vm.OfferAtStart());
        Assert.True(vm.IsMarkdownDefault);
        Assert.Equal("Windows opens .md files with Folio, and .markdown files with another app.", vm.MarkdownStatus);
    }

    [Fact]
    public void Offered_at_most_once_per_run_even_after_Not_now()
    {
        using var h = new SettingsHarness(MarkdownOn);
        using DefaultAppViewModel vm = Create(h, new FakeQuery(), out _);
        Assert.True(vm.OfferAtStart());

        vm.NotNowCommand.Execute(null);

        Assert.Equal(DefaultAppNoticeState.Hidden, vm.NoticeState);
        Assert.False(vm.OfferAtStart());
        Assert.False(vm.IsNoticeVisible);
        Assert.True(h.Store.Current.FileAssociations.AskToMakeDefault); // Not now changes no setting
    }

    [Fact]
    public void Dont_ask_again_hides_the_notice_and_turns_the_setting_off()
    {
        using var h = new SettingsHarness(MarkdownOn);
        using DefaultAppViewModel vm = Create(h, new FakeQuery(), out _);
        vm.OfferAtStart();

        vm.DontAskAgainCommand.Execute(null);

        Assert.False(vm.IsNoticeVisible);
        Assert.False(h.Store.Current.FileAssociations.AskToMakeDefault);
        Assert.Contains("\"askToMakeDefault\": false", h.ReadFile()!, StringComparison.Ordinal);
        Assert.True(h.Store.Current.FileAssociations.Markdown); // the association itself stays
    }

    [Fact]
    public void Open_Default_apps_opens_Windows_Settings_for_Folio_and_rechecks_when_the_user_comes_back()
    {
        using var h = new SettingsHarness(MarkdownOn);
        var query = new FakeQuery();
        using DefaultAppViewModel vm = Create(h, query, out RecordingLauncher launcher);
        vm.OfferAtStart();

        vm.MakeDefaultCommand.Execute(null);

        Assert.Equal([DefaultApps.SettingsPageUri], launcher.Opened);
        Assert.Equal(DefaultAppNoticeState.Waiting, vm.NoticeState);

        // Coming back without choosing Folio: the notice keeps waiting (no new prompt).
        vm.OnAppActivated();
        Assert.Equal(DefaultAppNoticeState.Waiting, vm.NoticeState);

        query.FolioExtensions.Add(".md"); // the user chose Folio in Windows Settings
        query.FolioExtensions.Add(".markdown");
        vm.OnAppActivated();

        Assert.Equal(DefaultAppNoticeState.Done, vm.NoticeState);
        Assert.Equal("Folio now opens Markdown files.", vm.NoticeMessage);
        Assert.Equal("Windows opens .md and .markdown files with Folio.", vm.MarkdownStatus);
        Assert.True(vm.IsMarkdownDefault);
        Assert.Single(launcher.Opened); // nothing was opened again
    }

    [Fact]
    public void Activation_reads_nothing_unless_Windows_Settings_was_opened()
    {
        using var h = new SettingsHarness(MarkdownOn);
        var query = new FakeQuery();
        using DefaultAppViewModel vm = Create(h, query, out _);
        int reads = query.Reads;

        vm.OnAppActivated();

        Assert.Equal(reads, query.Reads);
    }

    [Fact]
    public void Check_again_updates_the_status_from_Settings_without_a_notice()
    {
        using var h = new SettingsHarness("""{ "fileAssociations": { "html": true } }""");
        var query = new FakeQuery();
        using DefaultAppViewModel vm = Create(h, query, out RecordingLauncher launcher);
        Assert.False(vm.IsHtmlDefault);

        vm.OpenDefaultAppsCommand.Execute(null); // the Settings / Welcome button
        Assert.Single(launcher.Opened);
        Assert.False(vm.IsNoticeVisible); // the button does not raise the notice

        query.FolioExtensions.Add(".html");
        vm.CheckAgainCommand.Execute(null);

        Assert.True(vm.IsHtmlDefault);
        Assert.False(vm.IsNoticeVisible);
    }

    [Fact]
    public void A_launch_failure_is_shown_with_the_manual_route()
    {
        using var h = new SettingsHarness(MarkdownOn);
        using DefaultAppViewModel vm = Create(h, new FakeQuery(), out RecordingLauncher launcher);
        launcher.Failure = "the system cannot find the file";
        vm.OfferAtStart();

        vm.MakeDefaultCommand.Execute(null);

        Assert.Equal(DefaultAppNoticeState.Offer, vm.NoticeState);
        Assert.Contains("could not be opened", vm.NoticeDetail, StringComparison.Ordinal);
        Assert.Contains("Default apps", vm.NoticeDetail, StringComparison.Ordinal);
    }

    [Fact]
    public void The_button_needs_an_association_and_follows_the_setting()
    {
        using var h = new SettingsHarness();
        using DefaultAppViewModel vm = Create(h, new FakeQuery(), out _);
        Assert.False(vm.OpenDefaultAppsCommand.CanExecute(null));
        Assert.Contains("Turn on", vm.ButtonHint, StringComparison.Ordinal);

        h.Store.Update(s => s with { FileAssociations = s.FileAssociations with { Html = true } });

        Assert.True(vm.HasAssociations);
        Assert.True(vm.OpenDefaultAppsCommand.CanExecute(null));
    }

    [Fact]
    public void Turning_Markdown_off_hides_an_offer()
    {
        using var h = new SettingsHarness(MarkdownOn);
        using DefaultAppViewModel vm = Create(h, new FakeQuery(), out _);
        vm.OfferAtStart();

        h.Store.Update(s => s with { FileAssociations = s.FileAssociations with { Markdown = false } });

        Assert.False(vm.IsNoticeVisible);
    }

    [Fact]
    public void Settings_and_Welcome_expose_the_model_and_the_setting()
    {
        using var h = new SettingsHarness(MarkdownOn);
        using DefaultAppViewModel vm = Create(h, new FakeQuery(), out _);
        using var settings = new SettingsViewModel(h.Store, new FakeDispatcher(), new FakeDialogs(), defaultApp: vm);
        var welcome = new WelcomeViewModel(h.Store, new WelcomeInstallInfo(@"C:\A", @"C:\A\current\bin", "Folio", new Uri("https://example.org/releases"), false), vm);

        Assert.Same(vm, settings.DefaultApp);
        Assert.True(settings.AskToMakeDefault);
        settings.AskToMakeDefault = false;
        Assert.False(h.Store.Current.FileAssociations.AskToMakeDefault);
        Assert.True(welcome.ShowsMakeDefault);
        Assert.False(new WelcomeViewModel(h.Store, welcome.Install).ShowsMakeDefault);
    }

    private static DefaultAppViewModel Create(SettingsHarness h, FakeQuery query, out RecordingLauncher launcher)
    {
        launcher = new RecordingLauncher();
        return new DefaultAppViewModel(h.Store, query, Exe, launcher, new FakeDispatcher());
    }

    private sealed class FakeQuery : IAssociationQuery
    {
        public HashSet<string> FolioExtensions { get; } = new(StringComparer.OrdinalIgnoreCase);

        public string Other { get; init; } = "Other.App";

        public int Reads { get; private set; }

        public string? DefaultProgId(string extension)
        {
            Reads++;
            return FolioExtensions.Contains(extension)
                ? FileAssociations.All.First(t => t.Extensions.Contains(extension)).ProgId
                : Other;
        }

        public string? DefaultExecutable(string extension) => FolioExtensions.Contains(extension) ? Exe : @"C:\Other\Other.exe";
    }

    private sealed class RecordingLauncher : IDefaultAppsLauncher
    {
        public List<Uri> Opened { get; } = [];

        public string? Failure { get; set; }

        public string? Open(Uri settingsPage)
        {
            if (Failure is not null)
            {
                return Failure;
            }

            Opened.Add(settingsPage);
            return null;
        }
    }
}
