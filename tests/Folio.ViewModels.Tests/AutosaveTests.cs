using System.Text;
using Folio.Core.Documents;
using Folio.Core.Settings;
using Folio.ViewModels.Autosave;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Settings;
using Xunit;
using static Folio.ViewModels.Tests.SettingsHarness;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

public sealed class AutosaveTests : IDisposable
{
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(1000);

    private readonly TestApp _t = new();
    private readonly SettingsHarness _settings = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeSettingsPresenter _presenter = new();

    public AutosaveTests()
    {
        _t.App.AttachSettings(_settings.Store, _presenter, _time);
    }

    public void Dispose()
    {
        _t.Dispose();
        _settings.Dispose();
    }

    private void EnableAutosave(int delayMs = 1000) =>
        _settings.Store.Update(s => s with { Autosave = new AutosaveSettings { Enabled = true, DelayMs = delayMs } });

    private async Task<(WindowViewModel Window, DocumentTabViewModel Tab, string Path)> OpenAsync(string name = "note.md", string text = "start")
    {
        string path = _t.Temp.Write(name, text);
        WindowViewModel window = _t.App.MostRecentWindow ?? _t.App.NewWindow();
        OpenDocumentResult result = await window.OpenDocumentAsync(path, Ct);
        return (window, result.Tab!, path);
    }

    private static void Type(DocumentTabViewModel tab, string text) => tab.ApplyEdits([TextEdit.Insert(1, 1, text)]);

    // ---- default and timing ----

    [Fact]
    public async Task Autosave_is_off_by_default_and_never_writes()
    {
        (_, DocumentTabViewModel tab, string path) = await OpenAsync();
        Assert.False(_settings.Store.Current.Autosave.Enabled);

        Type(tab, "typed ");
        _time.Advance(TimeSpan.FromHours(1));

        Assert.True(tab.IsDirty);
        Assert.Equal("start", await File.ReadAllTextAsync(path, Ct));
        Assert.Equal(0, _time.ActiveTimers);
    }

    [Fact]
    public async Task A_dirty_file_is_saved_after_the_quiet_delay_and_not_before()
    {
        EnableAutosave();
        (_, DocumentTabViewModel tab, string path) = await OpenAsync();

        Type(tab, "typed ");
        _time.Advance(Delay - TimeSpan.FromMilliseconds(1));
        Assert.True(tab.IsDirty);
        Assert.Equal("start", await File.ReadAllTextAsync(path, Ct));

        _time.Advance(TimeSpan.FromMilliseconds(1));
        await WaitUntilAsync(() => !tab.IsDirty, "the autosave to finish");

        Assert.Equal("typed start", await File.ReadAllTextAsync(path, Ct));
        Assert.Equal(AutosaveBlock.None, tab.AutosaveBlock);
        Assert.Empty(_t.Dialogs.Errors);
        Assert.Empty(_t.Dialogs.Confirms);
    }

    [Fact]
    public async Task Every_edit_restarts_the_quiet_period()
    {
        EnableAutosave();
        (_, DocumentTabViewModel tab, string path) = await OpenAsync();

        Type(tab, "a");
        _time.Advance(TimeSpan.FromMilliseconds(800));
        Type(tab, "b");
        _time.Advance(TimeSpan.FromMilliseconds(800)); // 1600 ms after the first edit, 800 after the second
        Assert.Equal("start", await File.ReadAllTextAsync(path, Ct));

        _time.Advance(TimeSpan.FromMilliseconds(200));
        await WaitUntilAsync(() => !tab.IsDirty, "the autosave to finish");
        Assert.Equal("bastart", await File.ReadAllTextAsync(path, Ct));
    }

    [Fact]
    public async Task Edits_made_while_the_save_runs_are_saved_by_the_next_round()
    {
        EnableAutosave();
        (_, DocumentTabViewModel tab, string path) = await OpenAsync();
        var gate = new TaskCompletionSource();
        var entered = new TaskCompletionSource();
        tab.SaveWriter = async (doc, ct) =>
        {
            entered.TrySetResult();
            await gate.Task;
            return await DocumentFile.SaveAsync(doc, ct);
        };

        Type(tab, "one ");
        _time.Advance(Delay);
        await entered.Task;
        Type(tab, "two "); // the save in flight has the snapshot with "one "
        gate.SetResult();
        await WaitUntilAsync(() => !tab.IsBusy, "the first save to finish");
        Assert.True(tab.IsDirty); // "two " is not on disk yet
        Assert.Equal(1, _time.ActiveTimers);

        _time.Advance(Delay);
        await WaitUntilAsync(() => !tab.IsDirty, "the second autosave");
        Assert.Equal("two one start", await File.ReadAllTextAsync(path, Ct));
    }

    // ---- what is never autosaved ----

    [Fact]
    public void Untitled_tabs_are_never_autosaved_and_never_open_Save_As()
    {
        EnableAutosave();
        WindowViewModel window = _t.App.NewWindow();
        DocumentTabViewModel tab = window.NewDocument();

        Type(tab, "draft");
        _time.Advance(TimeSpan.FromHours(1));

        Assert.True(tab.IsDirty);
        Assert.Empty(_t.Dialogs.SaveRequests);
        Assert.Equal(0, _time.ActiveTimers);
    }

    [Fact]
    public async Task A_file_that_changed_on_disk_is_skipped_and_marked_then_saved_once_resolved()
    {
        EnableAutosave();
        (_, DocumentTabViewModel tab, string path) = await OpenAsync();
        Type(tab, "mine ");
        tab.IsExternallyChanged = true; // the change monitor flagged the file after the edit

        _time.Advance(TimeSpan.FromHours(1));

        Assert.True(tab.IsDirty);
        Assert.Equal(AutosaveBlock.ExternalChange, tab.AutosaveBlock);
        Assert.Equal("start", await File.ReadAllTextAsync(path, Ct));
        Assert.Empty(_t.Dialogs.Confirms); // autosave never asks "overwrite?"

        tab.IsExternallyChanged = false; // for example after the user reloaded and retyped, or the flag was cleared
        _time.Advance(Delay);
        await WaitUntilAsync(() => !tab.IsDirty, "the autosave after the flag cleared");
        Assert.Equal("mine start", await File.ReadAllTextAsync(path, Ct));
    }

    [Fact]
    public async Task The_flag_arriving_while_the_editor_check_is_running_still_blocks_the_write()
    {
        EnableAutosave();
        (_, DocumentTabViewModel tab, string path) = await OpenAsync();
        var release = new TaskCompletionSource<bool>();
        var entered = new TaskCompletionSource();
        tab.SaveVerifier = async _ =>
        {
            entered.TrySetResult();
            return await release.Task;
        };

        Type(tab, "mine ");
        _time.Advance(Delay);
        await entered.Task;
        tab.IsExternallyChanged = true; // arrives during the doc.flush round trip
        release.SetResult(true);
        await WaitUntilAsync(() => !tab.IsBusy && tab.AutosaveBlock == AutosaveBlock.ExternalChange, "the autosave to give up");

        Assert.Equal("start", await File.ReadAllTextAsync(path, Ct));
        Assert.Empty(_t.Dialogs.Confirms);
        Assert.True(tab.IsDirty);
    }

    [Fact]
    public async Task A_restored_buffer_with_no_known_disk_baseline_is_not_autosaved()
    {
        EnableAutosave();
        string path = _t.Temp.Write("restored.md", "on disk");
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: Ct);
        WindowViewModel window = _t.App.NewWindow();
        var tab = DocumentTabViewModel.CreateRestored(load.Document!, diskBaseline: null, _t.Dialogs, id: null, untitledNumber: null, ViewMode.Raw);
        window.AddTab(tab, 0);

        Assert.True(tab.IsDirty);
        Assert.Equal(AutosaveBlock.UnknownBaseline, tab.AutosaveBlock);
        _time.Advance(TimeSpan.FromHours(1));

        Assert.Equal("on disk", await File.ReadAllTextAsync(path, Ct));
        Assert.Equal(0, _time.ActiveTimers);
    }

    // ---- failure ----

    [Fact]
    public async Task A_failed_autosave_is_shown_once_and_does_not_loop_until_a_manual_save_works()
    {
        EnableAutosave();
        (_, DocumentTabViewModel tab, string path) = await OpenAsync();
        int attempts = 0;
        tab.SaveWriter = (_, _) =>
        {
            attempts++;
            throw new IOException("The disk is full.");
        };

        Type(tab, "a");
        _time.Advance(Delay);
        await WaitUntilAsync(() => _t.Dialogs.Errors.Count == 1, "the error dialog");
        await WaitUntilAsync(() => !tab.IsBusy, "the failed save to finish");

        Assert.Equal(AutosaveBlock.SaveFailed, tab.AutosaveBlock);
        Assert.Equal(1, attempts);
        Assert.True(tab.IsDirty);
        Assert.Equal(0, _time.ActiveTimers); // nothing is scheduled to retry

        Type(tab, "b");
        _time.Advance(TimeSpan.FromHours(1));
        Assert.Equal(1, attempts);
        Assert.Single(_t.Dialogs.Errors);

        tab.SaveWriter = null; // the problem is fixed; the user saves by hand
        Assert.True(await tab.SaveAsync(Ct));
        Assert.Equal(AutosaveBlock.None, tab.AutosaveBlock);
        Assert.Equal("bastart", await File.ReadAllTextAsync(path, Ct));

        Type(tab, "c");
        _time.Advance(Delay);
        await WaitUntilAsync(() => !tab.IsDirty, "autosave to resume");
        Assert.Equal("cbastart", await File.ReadAllTextAsync(path, Ct));
    }

    // ---- settings changes ----

    [Fact]
    public async Task Turning_autosave_off_drops_pending_saves()
    {
        EnableAutosave();
        (_, DocumentTabViewModel tab, string path) = await OpenAsync();
        Type(tab, "x");
        Assert.Equal(1, _time.ActiveTimers);

        _settings.Store.Update(s => s with { Autosave = s.Autosave with { Enabled = false } });
        _time.Advance(TimeSpan.FromHours(1));

        Assert.Equal(0, _time.ActiveTimers);
        Assert.True(tab.IsDirty);
        Assert.Equal("start", await File.ReadAllTextAsync(path, Ct));
    }

    [Fact]
    public async Task Turning_autosave_on_covers_tabs_that_were_already_dirty()
    {
        (_, DocumentTabViewModel tab, string path) = await OpenAsync();
        Type(tab, "x");
        Assert.Equal(0, _time.ActiveTimers);

        EnableAutosave();
        Assert.Equal(1, _time.ActiveTimers);
        _time.Advance(Delay);

        await WaitUntilAsync(() => !tab.IsDirty, "the autosave");
        Assert.Equal("xstart", await File.ReadAllTextAsync(path, Ct));
    }

    [Fact]
    public async Task Changing_the_delay_applies_to_the_pending_save()
    {
        EnableAutosave(delayMs: 10_000);
        (_, DocumentTabViewModel tab, string path) = await OpenAsync();
        Type(tab, "x");

        _settings.Store.Update(s => s with { Autosave = s.Autosave with { DelayMs = 500 } });
        _time.Advance(TimeSpan.FromMilliseconds(500));

        await WaitUntilAsync(() => !tab.IsDirty, "the autosave at the new delay");
        Assert.Equal("xstart", await File.ReadAllTextAsync(path, Ct));
    }

    [Fact]
    public async Task The_settings_window_toggles_autosave_for_real()
    {
        (_, DocumentTabViewModel tab, string path) = await OpenAsync();
        using var vm = new SettingsViewModel(_settings.Store, _t.Dispatcher, _t.Dialogs);

        vm.AutosaveEnabled = true;
        vm.AutosaveDelayText = "0.4"; // seconds (folio-5l5)
        Type(tab, "x");
        _time.Advance(TimeSpan.FromMilliseconds(400));

        await WaitUntilAsync(() => !tab.IsDirty, "the autosave");
        Assert.Equal("xstart", await File.ReadAllTextAsync(path, Ct));
    }

    // ---- tab lifetime ----

    [Fact]
    public async Task A_tab_that_was_closed_is_not_saved()
    {
        EnableAutosave();
        (WindowViewModel window, DocumentTabViewModel tab, string path) = await OpenAsync();
        Type(tab, "x");

        window.RemoveTab(tab);
        _time.Advance(TimeSpan.FromHours(1));

        Assert.Equal(0, _time.ActiveTimers);
        Assert.Equal("start", await File.ReadAllTextAsync(path, Ct));
    }

    [Fact]
    public async Task A_closed_window_stops_autosaving_its_tabs()
    {
        EnableAutosave();
        (WindowViewModel window, DocumentTabViewModel tab, string path) = await OpenAsync();
        Type(tab, "x");

        _t.App.RemoveWindow(window);
        _time.Advance(TimeSpan.FromHours(1));

        Assert.Equal(0, _time.ActiveTimers);
        Assert.Equal("start", await File.ReadAllTextAsync(path, Ct));
    }

    [Fact]
    public async Task A_tab_moved_to_another_window_keeps_being_autosaved()
    {
        EnableAutosave();
        (WindowViewModel first, DocumentTabViewModel tab, string path) = await OpenAsync();
        await first.OpenDocumentAsync(_t.Temp.Write("other.md", "other"), Ct);
        WindowViewModel second = _t.App.NewWindow();

        _t.App.MoveTabToWindow(tab, second, 0);
        Type(tab, "x");
        _time.Advance(Delay);

        await WaitUntilAsync(() => !tab.IsDirty, "the autosave after the move");
        Assert.Equal("xstart", await File.ReadAllTextAsync(path, Ct));
    }

    [Fact]
    public async Task Tabs_that_exist_before_settings_are_attached_are_picked_up()
    {
        using var t = new TestApp();
        using var settings = new SettingsHarness();
        settings.Store.Update(s => s with { Autosave = new AutosaveSettings { Enabled = true, DelayMs = 1000 } });
        string path = t.Temp.Write("early.md", "start");
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel tab = (await window.OpenDocumentAsync(path, Ct)).Tab!;
        Type(tab, "x");
        var time = new FakeTimeProvider();

        t.App.AttachSettings(settings.Store, new FakeSettingsPresenter(), time);
        time.Advance(Delay);

        await WaitUntilAsync(() => !tab.IsDirty, "the autosave");
        Assert.Equal("xstart", await File.ReadAllTextAsync(path, Ct));
    }

    // ---- exit and hot exit ----

    [Fact]
    public async Task Autosave_waits_while_the_exit_prompt_is_deciding_and_then_starts_a_fresh_quiet_period()
    {
        EnableAutosave();
        (_, DocumentTabViewModel tab, string path) = await OpenAsync();
        Type(tab, "x");

        IDisposable pause = _t.App.Autosave!.Pause();
        _time.Advance(Delay);
        Assert.True(tab.IsDirty);
        Assert.Equal("start", await File.ReadAllTextAsync(path, Ct));

        pause.Dispose(); // the user cancelled the exit
        Assert.Equal(1, _time.ActiveTimers); // a fresh quiet period began
        _time.Advance(Delay);
        await WaitUntilAsync(() => !tab.IsDirty, "the autosave after the pause");
        Assert.Equal("xstart", await File.ReadAllTextAsync(path, Ct));
    }

    [Fact]
    public async Task Save_keeps_the_bytes_the_manual_save_would_write()
    {
        // The autosave goes through the same writer, so encoding, BOM and line endings are preserved exactly (SPEC 5.3).
        EnableAutosave();
        string path = _t.Temp.Write("crlf.md", Encoding.UTF8.GetPreamble().Concat("a\r\nb\r\n"u8.ToArray()).ToArray());
        WindowViewModel window = _t.App.NewWindow();
        DocumentTabViewModel tab = (await window.OpenDocumentAsync(path, Ct)).Tab!;

        Type(tab, "x");
        _time.Advance(Delay);
        await WaitUntilAsync(() => !tab.IsDirty, "the autosave");

        byte[] bytes = await File.ReadAllBytesAsync(path, Ct);
        Assert.Equal([0xEF, 0xBB, 0xBF, (byte)'x', (byte)'a', (byte)'\r', (byte)'\n', (byte)'b', (byte)'\r', (byte)'\n'], bytes);
    }

    // ---- the Settings command ----

    [Fact]
    public async Task The_Settings_command_opens_one_window_and_reuses_it()
    {
        Assert.True(_t.App.Commands.TryGet(CommandIds.AppSettings, out FolioCommand? command));
        Assert.Equal("Ctrl+Comma", command!.DefaultGesture);
        Assert.True(command.IsEnabled);

        await command.ExecuteAsync(null, Ct);
        await command.ExecuteAsync(null, Ct);

        Assert.Equal(2, _presenter.Shown.Count);
        Assert.Same(_presenter.Shown[0], _presenter.Shown[1]);

        _presenter.Shown[0].Dispose(); // the window was closed
        await command.ExecuteAsync(null, Ct);
        Assert.NotSame(_presenter.Shown[0], _presenter.Shown[2]);
    }

    [Fact]
    public void The_Settings_command_is_disabled_until_settings_are_attached()
    {
        using var t = new TestApp();
        Assert.True(t.App.Commands.TryGet(CommandIds.AppSettings, out FolioCommand? command));
        Assert.False(command!.IsEnabled);
        Assert.Throws<InvalidOperationException>(() => t.App.ShowSettings());

        using var settings = new SettingsHarness();
        t.App.AttachSettings(settings.Store, new FakeSettingsPresenter());
        Assert.True(command.IsEnabled);
        Assert.Throws<InvalidOperationException>(() => t.App.AttachSettings(settings.Store, new FakeSettingsPresenter()));
    }
}
