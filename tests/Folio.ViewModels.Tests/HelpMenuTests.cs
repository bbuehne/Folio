using Folio.Core.Diagnostics;
using Folio.Core.Help;
using Folio.Core.Integration;
using Folio.Core.Paths;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Help;
using Folio.ViewModels.Session;
using Folio.ViewModels.Shell;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

/// <summary>
/// The Help menu's commands (folio-tdo) and the first-run notice that replaced the Welcome window (ADR 0731 amendment,
/// owner 2026-12-20): User Guide and Getting Started open Folio's read-only copy in a tab, Keyboard Shortcuts is the palette
/// limited to commands with a shortcut, About Folio is the shell's dialog, and the first run shows a notice that opens
/// Settings on the Windows integration page.
/// </summary>
public sealed class HelpMenuTests : IDisposable
{
    private static readonly WelcomeInstallInfo Install = new(
        @"C:\Users\Ada\AppData\Local\FolioApp",
        @"C:\Users\Ada\AppData\Local\FolioApp\current\bin",
        "Folio",
        new Uri("https://github.com/bbuehne/Folio/releases"),
        Simulated: false);

    private readonly string _root = Directory.CreateTempSubdirectory("folio-helpmenu-").FullName;

    public void Dispose()
    {
        foreach (string file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_root, recursive: true);
    }

    private sealed class FakePalettePresenter : ICommandPalettePresenter
    {
        public List<CommandPaletteViewModel> Shown { get; } = [];

        public void Show(CommandPaletteViewModel viewModel) => Shown.Add(viewModel);
    }

    private sealed class RecordingLauncher : IExternalLauncher
    {
        public List<Uri> Opened { get; } = [];

        public bool TryOpen(Uri uri)
        {
            Opened.Add(uri);
            return true;
        }
    }

    /// <summary>A help viewer over an application folder that ships <paramref name="shipped"/> (file name to text).</summary>
    private HelpViewer CreateViewer(TestApp t, params (string Name, string Text)[] shipped)
    {
        string app = Path.Combine(_root, "app");
        Directory.CreateDirectory(Path.Combine(app, HelpDocuments.FolderName));
        foreach ((string name, string text) in shipped)
        {
            File.WriteAllText(Path.Combine(app, HelpDocuments.FolderName, name), text);
        }

        AppPaths paths = AppPaths.Resolve(Path.Combine(_root, "data"), _ => null, _ => throw new InvalidOperationException());
        return new HelpViewer(new HelpDocuments(paths, app), async path => await t.App.OpenPathsAsync([path], newWindow: false));
    }

    private static FolioCommand Get(TestApp t, string id)
    {
        Assert.True(t.App.Commands.TryGet(id, out FolioCommand? command), id);
        return command!;
    }

    // ---- the commands ----

    [Fact]
    public void The_Help_commands_are_registered_in_the_Help_category_and_F1_is_the_User_Guide()
    {
        using var t = new TestApp();

        FolioCommand guide = Get(t, CommandIds.HelpUserGuide);
        Assert.Equal("help.userGuide", guide.Id);
        Assert.Equal("User Guide", guide.DisplayName);
        Assert.Equal("F1", guide.DefaultGesture);
        Assert.Equal("Getting Started", Get(t, CommandIds.HelpGettingStarted).DisplayName);
        Assert.Equal("Keyboard Shortcuts", Get(t, CommandIds.HelpKeyboardShortcuts).DisplayName);
        Assert.Equal("About Folio", Get(t, CommandIds.HelpAbout).DisplayName);
        Assert.All(
            new[] { CommandIds.HelpUserGuide, CommandIds.HelpGettingStarted, CommandIds.HelpKeyboardShortcuts, CommandIds.HelpAbout },
            id => Assert.Equal("Help", Get(t, id).Category));

        // F1 belongs to one command only, and the editor page forwards it (ADR 0123): in the editor it is the guide, not Monaco's list.
        Assert.Single(t.App.Commands.Commands, c => c.DefaultGesture == "F1" || c.ScopedGesture == "F1");
        Assert.Contains(EditorShortcuts.FromCommands(t.App.Commands.Commands), s => s.Chord == "F1" && s.CommandId == CommandIds.HelpUserGuide);
        Assert.False(t.App.Commands.TryGet("app.welcome", out _)); // the Welcome window and its command are gone
    }

    [Fact]
    public async Task User_Guide_and_Getting_Started_open_Folios_read_only_copy_in_a_tab()
    {
        using var t = new TestApp();
        FolioCommand guide = Get(t, CommandIds.HelpUserGuide);
        FolioCommand start = Get(t, CommandIds.HelpGettingStarted);
        Assert.False(guide.IsEnabled); // nothing attached yet
        Assert.False(start.IsEnabled);

        t.App.AttachHelp(CreateViewer(t, (HelpDocuments.UserGuideFileName, "# Folio user guide\n"), (HelpDocuments.GettingStartedFileName, "# Getting started\n")));
        Assert.Throws<InvalidOperationException>(() => t.App.AttachHelp(CreateViewer(t)));
        Assert.True(guide.IsEnabled);
        Assert.True(start.IsEnabled);

        await start.ExecuteAsync(null, Ct);

        DocumentTabViewModel tab = t.App.Windows.SelectMany(w => w.Tabs).Single();
        Assert.Equal(HelpDocuments.GettingStartedFileName, Path.GetFileName(tab.FilePath));
        Assert.StartsWith(Path.Combine(_root, "data"), tab.FilePath, StringComparison.OrdinalIgnoreCase); // the cache copy, not the install's file
        await tab.RefreshFileAttributesAsync();
        Assert.True(tab.IsReadOnly);
        Assert.False(tab.CanSave);
        Assert.Equal(HelpViewer.ReadOnlyNotice, tab.ReadOnlyMessage);

        await guide.ExecuteAsync(null, Ct);
        Assert.Equal(2, t.App.Windows.SelectMany(w => w.Tabs).Count());
        Assert.Empty(t.Dialogs.Errors);
    }

    [Fact]
    public async Task A_build_without_its_help_leaves_the_commands_off_and_explains_a_direct_call()
    {
        using var t = new TestApp();
        t.App.AttachHelp(CreateViewer(t)); // a docs folder with nothing in it

        Assert.False(Get(t, CommandIds.HelpUserGuide).IsEnabled);
        Assert.False(Get(t, CommandIds.HelpGettingStarted).IsEnabled);
        Assert.False(await t.App.ShowHelpAsync(HelpDocument.UserGuide));
        Assert.Equal("Help unavailable", Assert.Single(t.Dialogs.Errors).Title);
        Assert.Empty(t.App.Windows.SelectMany(w => w.Tabs));
    }

    [Fact]
    public async Task Keyboard_Shortcuts_opens_the_palette_with_only_the_commands_that_have_a_shortcut()
    {
        using var t = new TestApp();
        FolioCommand shortcuts = Get(t, CommandIds.HelpKeyboardShortcuts);
        Assert.False(shortcuts.IsEnabled); // no palette window attached

        var presenter = new FakePalettePresenter();
        t.App.AttachCommandPalette(presenter);
        await shortcuts.ExecuteAsync(null, Ct);

        CommandPaletteViewModel palette = Assert.Single(presenter.Shown);
        Assert.True(palette.ShortcutsOnly);
        Assert.NotEmpty(palette.Items);
        Assert.All(palette.Items, i => Assert.NotEqual(string.Empty, i.GestureText));
        Assert.Contains(palette.Items, i => i.Id == CommandIds.FileSave);
        Assert.Contains(palette.Items, i => i.Id == CommandIds.ViewNextChange); // a shortcut that works in the document (F8)
        Assert.DoesNotContain(palette.Items, i => i.Id == CommandIds.FileRevert);
        Assert.EndsWith("commands with keyboard shortcuts", palette.StatusText, StringComparison.Ordinal);

        palette.Query = "save";
        Assert.All(palette.Items, i => Assert.NotEqual(string.Empty, i.GestureText)); // typing still filters within the shortcuts

        t.App.ShowCommandPalette();
        Assert.False(presenter.Shown[1].ShortcutsOnly); // the ordinary palette lists every command
        Assert.Contains(presenter.Shown[1].Items, i => i.Id == CommandIds.FileRevert);
    }

    [Fact]
    public async Task About_Folio_shows_the_version_license_and_project_page_and_opens_the_page_only_when_chosen()
    {
        using var t = new TestApp();
        var launcher = new RecordingLauncher();
        t.App.DescribeSettingsWindow(false, "0.9.12", null);
        FolioCommand about = Get(t, CommandIds.HelpAbout);
        Assert.True(about.IsEnabled);

        // Without a launcher there is nothing to open: the dialog has only Close.
        t.Dialogs.ChoiceAnswers.Enqueue(null);
        await about.ExecuteAsync(null, Ct);
        ChoiceRequest bare = Assert.Single(t.Dialogs.Choices);
        Assert.Equal("About Folio", bare.Title);
        Assert.Empty(bare.Options);
        Assert.Equal("Close", bare.CancelText);
        Assert.Contains("Folio 0.9.12", bare.Message, StringComparison.Ordinal);
        Assert.Contains("MIT License", bare.Message, StringComparison.Ordinal);
        Assert.Contains("https://github.com/bbuehne/Folio", bare.Message, StringComparison.Ordinal);

        Directory.CreateDirectory(Path.Combine(_root, "rel"));
        t.App.AttachReleaseNotes(
            new Updates.ReleaseNotesViewer(
                new Folio.Core.Updates.ReleaseNotesFiles(AppPaths.Resolve(Path.Combine(_root, "data"), _ => null, _ => throw new InvalidOperationException()), Path.Combine(_root, "rel")),
                _ => Task.CompletedTask,
                new Uri("https://github.com/bbuehne/Folio"),
                "0.9.12"),
            launcher);

        t.Dialogs.ChoiceAnswers.Enqueue(null); // Close
        await about.ExecuteAsync(null, Ct);
        Assert.Equal("website", Assert.Single(t.Dialogs.Choices[1].Options).Id);
        Assert.Empty(launcher.Opened);

        t.Dialogs.ChoiceAnswers.Enqueue("website");
        await about.ExecuteAsync(null, Ct);
        Assert.Equal(new Uri("https://github.com/bbuehne/Folio"), Assert.Single(launcher.Opened));
    }

    [Fact]
    public void A_development_build_says_so_in_About()
    {
        Assert.StartsWith("Folio (development build)", AppViewModel.AboutText("(development build)"), StringComparison.Ordinal);
    }

    // ---- the first-run notice ----

    [Fact]
    public void The_first_run_notice_says_what_was_installed_and_that_nothing_in_Windows_changed()
    {
        var model = new RecoveryNoticeViewModel(_ => true, @"C:\logs");
        int opened = 0;

        Assert.True(model.ShowFirstRun(Install, () => { opened++; return Task.CompletedTask; }));

        Assert.Equal(RecoveryNoticeKind.FirstRun, model.Kind);
        Assert.True(model.IsNoticeVisible);
        Assert.Equal("Folio is installed for your Windows account only.", model.Message);
        Assert.Contains(Install.InstallRoot, model.Detail, StringComparison.Ordinal);
        Assert.Contains("Start menu shortcut \"Folio\"", model.Detail, StringComparison.Ordinal);
        Assert.Contains("did not change your file associations or your PATH", model.Detail, StringComparison.Ordinal);
        Assert.Contains("https://github.com/bbuehne/Folio/releases", model.Detail, StringComparison.Ordinal);
        Assert.True(model.HasDetails);
        Assert.Equal("_Windows integration...", model.DetailsLabel);
        Assert.Contains("Windows integration", model.DetailsToolTip, StringComparison.Ordinal);
        Assert.DoesNotContain("File Explorer", model.DetailsToolTip, StringComparison.Ordinal);

        model.ShowDetailsCommand.Execute(null);

        Assert.Equal(1, opened);
        Assert.False(model.IsNoticeVisible); // it did its job
    }

    [Fact]
    public void Dismiss_hides_the_first_run_notice_without_opening_anything()
    {
        var model = new RecoveryNoticeViewModel(_ => true, @"C:\logs");
        int opened = 0;
        model.ShowFirstRun(Install, () => { opened++; return Task.CompletedTask; });

        model.DismissCommand.Execute(null);

        Assert.False(model.IsNoticeVisible);
        Assert.Equal(0, opened);
        Assert.False(model.ShowDetailsCommand.CanExecute(null));
    }

    [Fact]
    public void The_first_run_notice_never_replaces_a_crash_notice_and_a_crash_notice_keeps_its_own_tooltip()
    {
        var model = new RecoveryNoticeViewModel(_ => true, @"C:\logs");
        model.ShowUncleanExit(new UncleanExit(null, null, null, null, null), 0);

        Assert.False(model.ShowFirstRun(Install, () => Task.CompletedTask));
        Assert.Equal(RecoveryNoticeKind.UncleanExit, model.Kind);
        Assert.Contains(OperatingSystem.IsMacOS() ? "Finder" : "File Explorer", model.DetailsToolTip, StringComparison.Ordinal);
    }

    [Fact]
    public void The_apps_first_run_notice_opens_Settings_on_the_Windows_integration_page()
    {
        using var t = new TestApp();
        using var h = new SettingsHarness();
        var presenter = new FakeSettingsPresenter();
        t.App.AttachSettings(h.Store, presenter);
        Assert.False(t.App.ShowFirstRunNotice(Install)); // no notice bar attached
        var notice = new RecoveryNoticeViewModel(_ => true, @"C:\logs");
        t.App.AttachRecoveryNotice(notice);

        Assert.True(t.App.ShowFirstRunNotice(Install));
        Assert.Equal(RecoveryNoticeKind.FirstRun, notice.Kind);
        Assert.Empty(presenter.Shown); // nothing opens by itself, nothing takes focus

        notice.ShowDetailsCommand.Execute(null);

        Assert.Equal(AppViewModel.SettingsIntegrationPage, Assert.Single(presenter.Shown).CurrentPage.Id);
        Assert.Null(h.ReadFile()); // showing it never writes settings
    }

    // ---- the first-run step: which window gets Getting Started and the notice ----

    /// <summary>An app with the notice bar and a help viewer that ships Getting Started, as the shell attaches them.</summary>
    private RecoveryNoticeViewModel AttachFirstRun(TestApp t)
    {
        var notice = new RecoveryNoticeViewModel(_ => true, @"C:\logs");
        t.App.AttachRecoveryNotice(notice);
        t.App.AttachHelp(CreateViewer(t, (HelpDocuments.GettingStartedFileName, "# Getting started\n")));
        return notice;
    }

    [Fact]
    public async Task A_first_run_with_a_file_puts_Getting_Started_behind_the_file_in_its_window_with_the_notice()
    {
        using var t = new TestApp();
        using var dir = new TempDir();
        RecoveryNoticeViewModel notice = AttachFirstRun(t);
        string file = dir.Write("notes.md", "# Notes\n");
        await t.App.OpenPathsAsync([file], newWindow: false, Ct); // the command line's file, before the first-run step
        WindowViewModel window = Assert.Single(t.App.Windows);
        int activations = t.WindowManager.Activated.Count;

        FirstRunShown shown = await t.App.ShowFirstRunAsync(Install, Ct);

        Assert.Same(window, Assert.Single(t.App.Windows)); // no second window
        Assert.Same(window, shown.Window);
        Assert.Equal(["notes.md", HelpDocuments.GettingStartedFileName], window.Tabs.Select(tab => Path.GetFileName(tab.FilePath)));
        Assert.Equal(file, window.ActiveTab!.FilePath); // the person's file stays in front
        Assert.Same(window.Tabs[1], shown.GettingStarted);
        Assert.True(shown.NoticeShown);
        Assert.Equal(RecoveryNoticeKind.FirstRun, notice.Kind); // the bar under every main window's menu, this one included
        Assert.Equal(activations, t.WindowManager.Activated.Count); // nothing brought forward (ADR 0114)
        Assert.Empty(t.Dialogs.Errors);
    }

    [Fact]
    public async Task A_first_run_without_files_shows_Getting_Started_selected_in_the_one_window_with_the_notice()
    {
        using var t = new TestApp();
        RecoveryNoticeViewModel notice = AttachFirstRun(t);
        WindowViewModel window = t.App.NewWindow(); // the start-up window of a start without files

        FirstRunShown shown = await t.App.ShowFirstRunAsync(Install, Ct);

        Assert.Same(window, Assert.Single(t.App.Windows));
        Assert.Same(window, shown.Window);
        DocumentTabViewModel tab = Assert.Single(window.Tabs);
        Assert.Equal(HelpDocuments.GettingStartedFileName, Path.GetFileName(tab.FilePath));
        Assert.Same(tab, window.ActiveTab); // nothing else to show: Getting Started is in front
        Assert.Equal(RecoveryNoticeKind.FirstRun, notice.Kind);
        Assert.Empty(t.WindowManager.Activated);
    }

    [Fact]
    public async Task A_first_run_with_no_window_at_all_opens_exactly_one()
    {
        using var t = new TestApp();
        AttachFirstRun(t);

        FirstRunShown shown = await t.App.ShowFirstRunAsync(Install, Ct);

        Assert.Same(shown.Window, Assert.Single(t.App.Windows));
        Assert.Same(shown.GettingStarted, shown.Window.ActiveTab);
        Assert.True(shown.NoticeShown);
    }

    [Fact]
    public async Task A_first_run_joins_the_most_recent_window_and_leaves_the_others_alone()
    {
        using var t = new TestApp();
        using var dir = new TempDir();
        AttachFirstRun(t);
        WindowViewModel restored = t.App.NewWindow(); // e.g. the empty start-up window
        await t.App.OpenPathsAsync([dir.Write("shot.md", "# Shot\n")], newWindow: true, Ct); // e.g. Folio.Snap's window
        WindowViewModel recent = t.App.MostRecentWindow!;
        Assert.NotSame(restored, recent);

        FirstRunShown shown = await t.App.ShowFirstRunAsync(Install, Ct);

        Assert.Same(recent, shown.Window);
        Assert.Equal(2, t.App.Windows.Count);
        Assert.Empty(restored.Tabs);
        Assert.Equal(["shot.md", HelpDocuments.GettingStartedFileName], recent.Tabs.Select(tab => Path.GetFileName(tab.FilePath)));
        Assert.Equal("shot.md", Path.GetFileName(recent.ActiveTab!.FilePath));
    }

    [Fact]
    public async Task Without_a_first_run_a_start_with_a_file_has_no_notice_and_no_Getting_Started()
    {
        // The shell calls ShowFirstRunAsync only when FirstRunWelcome.ShowAtStart says so (Core tests cover that decision).
        using var t = new TestApp();
        using var dir = new TempDir();
        RecoveryNoticeViewModel notice = AttachFirstRun(t);

        await t.App.OpenPathsAsync([dir.Write("notes.md", "# Notes\n")], newWindow: false, Ct);

        WindowViewModel window = Assert.Single(t.App.Windows);
        Assert.Equal("notes.md", Path.GetFileName(Assert.Single(window.Tabs).FilePath));
        Assert.False(notice.IsNoticeVisible);
    }

    [Fact]
    public async Task A_first_run_leaves_a_Getting_Started_tab_restored_with_the_session_where_it_is()
    {
        using var t = new TestApp();
        using var dir = new TempDir();
        AttachFirstRun(t);
        await t.App.ShowHelpAsync(HelpDocument.GettingStarted); // e.g. restored from an earlier install's session
        string file = dir.Write("notes.md", "# Notes\n");
        await t.App.OpenPathsAsync([file], newWindow: false, Ct);
        WindowViewModel window = Assert.Single(t.App.Windows);

        FirstRunShown shown = await t.App.ShowFirstRunAsync(Install, Ct);

        Assert.Equal(2, window.Tabs.Count); // not opened twice
        Assert.Same(window.Tabs[0], shown.GettingStarted);
        Assert.Equal(file, window.ActiveTab!.FilePath);
    }

    [Fact]
    public void Showing_Settings_on_a_page_clears_a_search_and_selects_that_page()
    {
        using var t = new TestApp();
        using var h = new SettingsHarness();
        var presenter = new FakeSettingsPresenter();
        t.App.AttachSettings(h.Store, presenter);
        t.App.ShowSettings();
        presenter.Shown[0].SearchText = "zoom";

        t.App.ShowSettings(AppViewModel.SettingsIntegrationPage);

        Assert.Same(presenter.Shown[0], presenter.Shown[1]); // the open window, brought forward
        Assert.False(presenter.Shown[1].IsFiltering);
        Assert.Equal("integration", presenter.Shown[1].CurrentPage.Id);
    }
}
