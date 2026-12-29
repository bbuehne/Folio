using Folio.Core;
using Folio.Core.Paths;
using Folio.Core.Updates;
using Folio.ViewModels.Session;
using Folio.ViewModels.Settings;
using Folio.ViewModels.Shell;
using Folio.ViewModels.Updates;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

/// <summary>ADR 0822: release notes before an update (from the feed) and after it (bundled), the one-time notice, and Settings.</summary>
public sealed class ReleaseNotesFlowTests : IDisposable
{
    private static readonly Uri Repository = new("https://github.com/bbuehne/Folio");

    private readonly string _root = Directory.CreateTempSubdirectory("folio-relnotes-").FullName;
    private readonly List<string> _opened = [];
    private readonly RecordingLauncher _launcher = new();

    public void Dispose()
    {
        foreach (string file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_root, recursive: true);
    }

    private sealed class RecordingLauncher : IExternalLauncher
    {
        public List<Uri> Opened { get; } = [];

        public bool Accept { get; set; } = true;

        public bool TryOpen(Uri uri)
        {
            Opened.Add(uri);
            return Accept;
        }
    }

    private ReleaseNotesViewer CreateViewer(string running = "0.9.1", string? bundled = null)
    {
        string app = Path.Combine(_root, "app");
        Directory.CreateDirectory(app);
        if (bundled is not null)
        {
            File.WriteAllText(Path.Combine(app, ReleaseNotesFiles.BundledFileName), bundled);
        }

        AppPaths paths = AppPaths.Resolve(Path.Combine(_root, "data"), _ => null, _ => throw new InvalidOperationException());
        return new ReleaseNotesViewer(new ReleaseNotesFiles(paths, app), path => { _opened.Add(path); return Task.CompletedTask; }, Repository, running);
    }

    private static UpdateOffer OfferWith(string version, params VersionNotes[] notes) =>
        new(version, 1024, new object()) { Notes = notes };

    // ---- the viewer ----

    [Fact]
    public async Task An_offer_with_notes_opens_a_read_only_document_with_the_notes_and_the_release_link()
    {
        ReleaseNotesViewer viewer = CreateViewer();

        bool shown = await viewer.ShowOfferAsync(OfferWith("0.9.2", new VersionNotes("0.9.2", "# Folio 0.9.2\n\nNew things.\n\n## Install\n\nIgnore.")));

        Assert.True(shown);
        string path = Assert.Single(_opened);
        Assert.True(File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly));
        string text = File.ReadAllText(path);
        Assert.StartsWith("*Folio 0.9.2 is available. You have 0.9.1.", text, StringComparison.Ordinal);
        Assert.Contains("New things.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Ignore.", text, StringComparison.Ordinal);
        Assert.Contains("[Release page](https://github.com/bbuehne/Folio/releases/tag/v0.9.2)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_offer_without_notes_opens_nothing()
    {
        ReleaseNotesViewer viewer = CreateViewer();

        Assert.False(await viewer.ShowOfferAsync(OfferWith("0.9.2")));
        Assert.Empty(_opened);
    }

    [Fact]
    public async Task The_installed_notes_come_from_the_bundled_copy_and_a_dev_build_has_none()
    {
        ReleaseNotesViewer dev = CreateViewer();
        Assert.False(dev.HasInstalledNotes);
        Assert.False(await dev.ShowInstalledAsync());
        Assert.Empty(_opened);

        Directory.Delete(Path.Combine(_root, "app"), recursive: true);
        ReleaseNotesViewer installed = CreateViewer("0.9.2", "# Folio 0.9.2\n\nBundled text.");
        Assert.True(installed.HasInstalledNotes);
        Assert.True(await installed.ShowInstalledAsync());

        string text = File.ReadAllText(Assert.Single(_opened));
        Assert.Contains("Bundled text.", text, StringComparison.Ordinal);
        Assert.Contains("releases/tag/v0.9.2", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_running_version_is_shown_and_named_without_its_build_metadata()
    {
        Assert.Equal("1.0.0", ReleaseNotesViewer.Display("1.0.0+3da9379d7262568c"));
        Assert.Equal("unknown", ReleaseNotesViewer.Display("unknown"));
        ReleaseNotesViewer viewer = CreateViewer("0.9.2+3da9379d", "# Folio 0.9.2\n\ntext");

        await viewer.ShowInstalledAsync();

        Assert.Equal("release-notes-0.9.2.md", Path.GetFileName(Assert.Single(_opened)));
        Assert.Equal("0.9.2", viewer.RunningVersion);
    }

    [Fact]
    public void A_running_version_that_is_not_a_version_number_falls_back_to_the_releases_list()
    {
        ReleaseNotesViewer viewer = CreateViewer("unknown");

        Assert.Equal("https://github.com/bbuehne/Folio/releases", viewer.PageUrl("unknown").AbsoluteUri);
    }

    // ---- the offer dialog ----

    private sealed class Offering : IDisposable
    {
        public Offering(ReleaseNotesFlowTests owner, UpdateOffer offer, bool attach = true)
        {
            Service = new FakeUpdateService(() => (T.App.Windows.Count, 0)) { CurrentVersion = "0.9.1", Check = () => Task.FromResult<UpdateOffer?>(offer) };
            Updates = T.App.AttachUpdates(Service);
            if (attach)
            {
                T.App.AttachReleaseNotes(owner.CreateViewer(), owner._launcher);
            }
        }

        public TestApp T { get; } = new();

        public FakeUpdateService Service { get; }

        public UpdateCoordinator Updates { get; }

        public void Dispose() => T.Dispose();
    }

    [Fact]
    public async Task The_offer_lists_release_notes_and_release_page_and_names_the_page_in_its_text()
    {
        using var o = new Offering(this, OfferWith("0.9.2", new VersionNotes("0.9.2", "notes")));
        o.T.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceLater);

        await o.Updates.CheckAsync(userInitiated: true, Ct);

        ChoiceRequest shown = Assert.Single(o.T.Dialogs.Choices);
        Assert.Equal(
            [UpdateCoordinator.ChoiceRestart, UpdateCoordinator.ChoiceOnClose, UpdateCoordinator.ChoiceNotes, UpdateCoordinator.ChoicePage, UpdateCoordinator.ChoiceLater],
            shown.Options.Select(x => x.Id));
        Assert.Contains("Release page: https://github.com/bbuehne/Folio/releases/tag/v0.9.2", shown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Release_notes_open_the_tab_and_leave_the_update_for_the_next_check()
    {
        using var o = new Offering(this, OfferWith("0.9.2", new VersionNotes("0.9.2", "notes")));
        o.T.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceNotes);

        await o.Updates.CheckAsync(userInitiated: true, Ct);

        Assert.Single(_opened);
        Assert.Single(o.T.Dialogs.Choices); // not asked again: a modal question would hide the tab
        Assert.Empty(o.Service.Downloads);
        Assert.Empty(o.Service.Applies);
        Assert.Null(o.Updates.Pending);
    }

    [Fact]
    public async Task Release_page_opens_the_browser_and_asks_again_without_deciding_anything()
    {
        using var o = new Offering(this, OfferWith("0.9.2", new VersionNotes("0.9.2", "notes")));
        o.T.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoicePage);
        o.T.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceLater);

        await o.Updates.CheckAsync(userInitiated: true, Ct);

        Assert.Equal("https://github.com/bbuehne/Folio/releases/tag/v0.9.2", Assert.Single(_launcher.Opened).AbsoluteUri);
        Assert.Equal(2, o.T.Dialogs.Choices.Count);
        Assert.Empty(o.Service.Downloads);
    }

    [Fact]
    public async Task An_offer_without_notes_still_offers_the_release_page_but_not_the_notes()
    {
        using var o = new Offering(this, OfferWith("0.9.2"));
        o.T.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceLater);

        await o.Updates.CheckAsync(userInitiated: false, Ct);

        Assert.Equal(
            [UpdateCoordinator.ChoiceRestart, UpdateCoordinator.ChoiceOnClose, UpdateCoordinator.ChoicePage, UpdateCoordinator.ChoiceLater],
            Assert.Single(o.T.Dialogs.Choices).Options.Select(x => x.Id));
    }

    [Fact]
    public async Task Without_a_release_notes_viewer_the_offer_is_the_plain_three_choices()
    {
        using var o = new Offering(this, OfferWith("0.9.2", new VersionNotes("0.9.2", "notes")), attach: false);
        o.T.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceLater);

        await o.Updates.CheckAsync(userInitiated: true, Ct);

        ChoiceRequest shown = Assert.Single(o.T.Dialogs.Choices);
        Assert.Equal([UpdateCoordinator.ChoiceRestart, UpdateCoordinator.ChoiceOnClose, UpdateCoordinator.ChoiceLater], shown.Options.Select(x => x.Id));
        Assert.DoesNotContain("Release page", shown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_release_page_the_shell_refuses_does_not_stop_the_question()
    {
        _launcher.Accept = false;
        using var o = new Offering(this, OfferWith("0.9.2", new VersionNotes("0.9.2", "notes")));
        o.T.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoicePage);
        o.T.Dialogs.ChoiceAnswers.Enqueue(UpdateCoordinator.ChoiceLater);

        await o.Updates.CheckAsync(userInitiated: true, Ct);

        Assert.Equal(2, o.T.Dialogs.Choices.Count);
    }

    // ---- the one-time notice ----

    [Fact]
    public async Task The_notice_names_the_version_and_its_button_opens_the_notes_once()
    {
        var model = new RecoveryNoticeViewModel(_ => true, @"C:\logs");
        int opened = 0;

        Assert.True(model.ShowWhatsNew("0.9.2", () => { opened++; return Task.CompletedTask; }));

        Assert.True(model.IsNoticeVisible);
        Assert.Equal(RecoveryNoticeKind.WhatsNew, model.Kind);
        Assert.Equal("What's new in Folio 0.9.2", model.Message);
        Assert.True(model.HasDetails);
        Assert.Equal("View _release notes", model.DetailsLabel);

        Assert.True(model.ShowDetailsCommand.CanExecute(null));
        model.ShowDetailsCommand.Execute(null);
        await Task.Yield();

        Assert.Equal(1, opened);
        Assert.False(model.IsNoticeVisible);
    }

    [Fact]
    public void Dismissing_the_notice_opens_nothing()
    {
        var model = new RecoveryNoticeViewModel(_ => true, @"C:\logs");
        int opened = 0;
        model.ShowWhatsNew("0.9.2", () => { opened++; return Task.CompletedTask; });

        model.DismissCommand.Execute(null);

        Assert.False(model.IsNoticeVisible);
        Assert.Equal(0, opened);
    }

    [Fact]
    public void The_notice_never_replaces_a_crash_notice_that_is_still_showing()
    {
        var model = new RecoveryNoticeViewModel(_ => true, @"C:\logs");
        model.ShowEditorRestarted(null);

        Assert.False(model.ShowWhatsNew("0.9.2", () => Task.CompletedTask));
        Assert.Equal(RecoveryNoticeKind.EditorRestarted, model.Kind);
    }

    // ---- the read-only notice of the notes tab (folio-9gq) ----

    [Fact]
    public async Task The_release_notes_tab_says_it_is_Folios_own_read_only_copy_and_stays_locked()
    {
        Directory.CreateDirectory(Path.Combine(_root, "app"));
        using var t = new TestApp();
        ReleaseNotesViewer viewer = CreateViewerOpeningInApp(t, "0.9.2", "# Folio 0.9.2\n\ntext");
        t.App.AttachReleaseNotes(viewer, null);

        Assert.True(await viewer.ShowInstalledAsync());

        DocumentTabViewModel tab = t.App.Windows.SelectMany(w => w.Tabs).Single();
        await tab.RefreshFileAttributesAsync();
        Assert.True(tab.IsReadOnly);
        Assert.False(tab.CanSave);
        Assert.Equal(ReleaseNotesViewer.ReadOnlyNotice, tab.ReadOnlyMessage);
        Assert.DoesNotContain("Clear the attribute", tab.ReadOnlyMessage, StringComparison.Ordinal);

        t.App.NotifyWindowActivated(t.App.Windows.Single()); // the file is looked at again
        await tab.RefreshFileAttributesAsync();
        Assert.True(tab.IsReadOnly);
        Assert.Equal(ReleaseNotesViewer.ReadOnlyNotice, tab.ReadOnlyMessage);
    }

    [Fact]
    public async Task An_ordinary_read_only_file_keeps_the_read_only_attribute_text()
    {
        using var t = new TestApp();
        t.App.AttachReleaseNotes(CreateViewerOpeningInApp(t, "0.9.2", null), null);
        string file = Path.Combine(_root, "mine.md");
        File.WriteAllText(file, "# mine");
        File.SetAttributes(file, FileAttributes.ReadOnly);

        await t.App.OpenPathsAsync([file], newWindow: false, Ct);

        DocumentTabViewModel tab = t.App.Windows.SelectMany(w => w.Tabs).Single();
        await tab.RefreshFileAttributesAsync();
        Assert.True(tab.IsReadOnly);
        Assert.Contains(SystemWords.IsMac ? "permission to write to this file" : "read-only attribute", tab.ReadOnlyMessage, StringComparison.Ordinal);
        Assert.Contains(SystemWords.IsMac ? "Finder" : "Clear the attribute", tab.ReadOnlyMessage, StringComparison.Ordinal);
    }

    private ReleaseNotesViewer CreateViewerOpeningInApp(TestApp t, string running, string? bundled)
    {
        string app = Path.Combine(_root, "app");
        Directory.CreateDirectory(app);
        if (bundled is not null)
        {
            File.WriteAllText(Path.Combine(app, ReleaseNotesFiles.BundledFileName), bundled);
        }

        AppPaths paths = AppPaths.Resolve(Path.Combine(_root, "data"), _ => null, _ => throw new InvalidOperationException());
        return new ReleaseNotesViewer(
            new ReleaseNotesFiles(paths, app),
            async path => await t.App.OpenPathsAsync([path], newWindow: false),
            Repository,
            running);
    }

    // ---- the app and Settings ----

    [Fact]
    public async Task Whats_new_in_a_build_without_notes_says_so_instead_of_failing()
    {
        using var t = new TestApp();
        t.App.AttachReleaseNotes(CreateViewer(), null);

        Assert.False(t.App.CanShowWhatsNew);
        Assert.False(await t.App.ShowWhatsNewAsync());

        Assert.Equal("Release notes unavailable", Assert.Single(t.Dialogs.Errors).Title);
        Assert.Empty(_opened);
    }

    [Fact]
    public async Task Whats_new_in_this_version_opens_the_bundled_notes_from_Settings()
    {
        Directory.CreateDirectory(Path.Combine(_root, "app"));
        using var t = new TestApp();
        t.App.AttachReleaseNotes(CreateViewer("0.9.2", "# Folio 0.9.2\n\ntext"), null);
        var services = new SettingsWindowServices { ShowWhatsNew = () => t.App.ShowWhatsNewAsync(), CanShowWhatsNew = () => t.App.CanShowWhatsNew };
        using var h = new SettingsHarness();
        using var vm = new SettingsViewModel(h.Store, new FakeDispatcher(), new FakeDialogs(), _ => Task.CompletedTask, services: services);

        Assert.True(vm.CanShowWhatsNew);
        await vm.ShowWhatsNewCommand.ExecuteAsync(null);

        Assert.Single(_opened);
    }

    [Fact]
    public void Settings_without_the_service_hides_whats_new()
    {
        using var h = new SettingsHarness();
        using var vm = new SettingsViewModel(h.Store, new FakeDispatcher(), new FakeDialogs(), _ => Task.CompletedTask, services: new SettingsWindowServices());

        Assert.False(vm.CanShowWhatsNew);
        Assert.False(vm.ShowWhatsNewCommand.CanExecute(null));
    }
}
