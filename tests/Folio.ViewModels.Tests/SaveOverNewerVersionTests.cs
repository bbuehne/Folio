using System.Diagnostics;
using System.Text;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Text;
using Folio.Core.Watching;
using Folio.ViewModels.ExternalChanges;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>
/// A save never silently destroys a newer version another program wrote (folio-yzu.1, ADR 0853), in every watch mode and even when
/// no change event has arrived (debounce, polling, a watch that failed). Files live in a temp folder; events are delivered by hand.
/// </summary>
public sealed class SaveOverNewerVersionTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly FakeChangeSource _source = new();
    private readonly FakeTimeProvider _time = new();
    private readonly ExternalChangeService _service;

    public SaveOverNewerVersionTests()
    {
        Directory.CreateDirectory(_t.Temp.File("docs"));
        _service = new ExternalChangeService(
            _source, _t.Dispatcher, _t.Dialogs, _t.App.CloseTabFromNoticeAsync, settings: null, NullLogger.Instance, _time, options: null, startReader: false);
        _t.App.AttachChangeMonitor(_service);
        _t.App.AttachKeptVersions(new KeptVersionStore(_t.Temp.File("appdata/KeptVersions")));
    }

    private static CancellationToken Ct => TestToken.Ct;

    public void Dispose()
    {
        _t.Dispose();
        _source.Dispose();
    }

    private async Task<DocumentTabViewModel> OpenAsync(string name, string text, WatchMode mode = WatchMode.Live)
    {
        string path = _t.Temp.Write("docs/" + name, text);
        WindowViewModel window = _t.App.MostRecentWindow ?? _t.App.NewWindow();
        DocumentTabViewModel tab = (await window.OpenDocumentAsync(path, Ct)).Tab!;
        tab.WatchMode = mode;
        return tab;
    }

    private static void Type(DocumentTabViewModel tab, string text) => tab.ApplyEdits([new TextEdit(1, 1, 1, 1, text)]);

    /// <summary>Another program writes and no event has reached the tab yet.</summary>
    private static void OtherProgramWrites(string path, string text) => File.WriteAllBytes(path, Encoding.UTF8.GetBytes(text));

    private static string OnDisk(DocumentTabViewModel tab) => File.ReadAllText(tab.FilePath!);

    private static FileContentSnapshot Snapshot(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        return new FileContentSnapshot(ContentHash.Compute(bytes), bytes.Length, DateTime.UtcNow, bytes);
    }

    private FileChange Changed(DocumentTabViewModel tab, string previous, string text) =>
        new(_time.GetUtcNow(), tab.FilePath!, FileChangeKind.Changed, Snapshot(previous).Sha256, Snapshot(text));

    /// <summary>Files anywhere under the test's folder (documents and Folio's data) that hold exactly <paramref name="text"/>.</summary>
    private string[] FilesHolding(string text) =>
        [.. Directory.EnumerateFiles(_t.Temp.Path, "*", SearchOption.AllDirectories).Where(f => ReadShared(f) == text)];

    private static string? ReadShared(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return new StreamReader(stream).ReadToEnd();
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static string[] Siblings(DocumentTabViewModel tab) =>
        [.. Directory.GetFiles(Path.GetDirectoryName(tab.FilePath!)!).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal)];

    // ---- before the write: a change no event has reported ----

    [Theory]
    [InlineData(WatchMode.Live)]
    [InlineData(WatchMode.Monitored)]
    public async Task A_change_not_reported_yet_makes_a_manual_save_ask_and_nothing_is_written_until_confirmed(WatchMode mode)
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n", mode);
        Type(tab, "mine ");
        OtherProgramWrites(tab.FilePath!, "theirs\n");
        _t.Dialogs.ConfirmAnswers.Enqueue(false);

        Assert.False(await tab.SaveAsync(Ct));

        Assert.Equal("File changed on disk", Assert.Single(_t.Dialogs.Confirms).Title);
        Assert.Equal("theirs\n", OnDisk(tab));
        Assert.Empty(_source.SelfSaves);
        Assert.True(tab.IsDirty);
        Assert.True(tab.IsExternallyChanged);

        // The event arrives at last: the one notice of the change.
        int notices = 0;
        tab.ExternalChange.NoticeChanged += (_, _) => notices++;
        await _service.DeliverAsync(Changed(tab, "one\n", "theirs\n"));
        Assert.Equal(1, notices);
        Assert.Equal(ExternalChangeKind.Diverged, tab.ExternalChange.Kind);

        _t.Dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(await tab.SaveAsync(Ct));
        Assert.Equal("mine one\n", OnDisk(tab));
        Assert.Empty(_t.Dialogs.Errors); // the user agreed to replace exactly that version
        Assert.Null(tab.ExternalChange.Notice);
        Assert.Equal(["a.md"], Siblings(tab));
    }

    [Theory]
    [InlineData(WatchMode.Live)]
    [InlineData(WatchMode.Monitored)]
    public async Task A_change_not_reported_yet_makes_autosave_skip_and_marks_the_tab(WatchMode mode)
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n", mode);
        Type(tab, "mine ");
        OtherProgramWrites(tab.FilePath!, "theirs\n");

        Assert.Equal(SaveOutcome.Skipped, await tab.AutosaveAsync(Ct));

        Assert.Equal("theirs\n", OnDisk(tab));
        Assert.Empty(_t.Dialogs.Confirms);
        Assert.Empty(_t.Dialogs.Errors);
        Assert.True(tab.IsExternallyChanged);
        Assert.Equal(AutosaveBlock.ExternalChange, tab.AutosaveBlock);
        Assert.True(tab.ExternalChange.ShowsDiffersFromDisk);
    }

    [Fact]
    public async Task When_watching_failed_to_start_a_save_still_sees_the_change()
    {
        _source.WatchFailure = new IOException("no watch");
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Assert.False(tab.ExternalChange.IsWatching);
        Type(tab, "mine ");
        OtherProgramWrites(tab.FilePath!, "theirs\n");

        Assert.Equal(SaveOutcome.Skipped, await tab.AutosaveAsync(Ct));
        _t.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await tab.SaveAsync(Ct));

        Assert.Single(_t.Dialogs.Confirms);
        Assert.Equal("theirs\n", OnDisk(tab));
    }

    [Theory]
    [InlineData(WatchMode.Live)]
    [InlineData(WatchMode.Monitored)]
    public async Task A_file_that_cannot_be_read_makes_a_manual_save_ask_and_autosave_skip(WatchMode mode)
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n", mode);
        tab.DiskHashReader = (_, _) => throw new UnauthorizedAccessException("denied");
        Type(tab, "mine ");

        Assert.Equal(SaveOutcome.Skipped, await tab.AutosaveAsync(Ct));
        Assert.Equal(AutosaveBlock.ExternalChange, tab.AutosaveBlock);
        _t.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await tab.SaveAsync(Ct));

        Assert.Single(_t.Dialogs.Confirms);
        Assert.Equal("one\n", OnDisk(tab));
    }

    [Fact]
    public async Task An_unreadable_notice_makes_a_manual_save_ask_and_autosave_skip()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "mine ");
        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), tab.FilePath!, FileChangeKind.Unreadable, null, null, Error: "locked"));
        Assert.Equal(ExternalChangeKind.Unreadable, tab.ExternalChange.Kind);

        Assert.Equal(SaveOutcome.Skipped, await tab.AutosaveAsync(Ct));
        _t.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await tab.SaveAsync(Ct));

        Assert.Single(_t.Dialogs.Confirms);
        Assert.Equal("one\n", OnDisk(tab));
    }

    [Fact]
    public async Task A_missing_file_is_recreated_by_a_manual_save_without_asking_but_never_by_autosave()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "mine ");
        File.Delete(tab.FilePath!);

        Assert.Equal(SaveOutcome.Skipped, await tab.AutosaveAsync(Ct));
        Assert.False(File.Exists(tab.FilePath!));

        DocumentTabViewModel other = await OpenAsync("b.md", "one\n");
        Type(other, "mine ");
        File.Delete(other.FilePath!);
        Assert.True(await other.SaveAsync(Ct));
        Assert.Empty(_t.Dialogs.Confirms);
        Assert.Equal("mine one\n", OnDisk(other));
    }

    [Fact]
    public async Task An_unchanged_tab_neither_reads_nor_touches_the_file()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        int reads = 0;
        tab.DiskHashReader = (_, _) => { reads++; return Task.FromResult("x"); };
        var stamp = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(tab.FilePath!, stamp);

        Assert.True(await tab.SaveAsync(Ct));
        Assert.Equal(SaveOutcome.NothingToSave, await tab.AutosaveAsync(Ct));

        Assert.Equal(0, reads);
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(tab.FilePath!));
        Assert.Empty(_source.SelfSaves);
    }

    // ---- the other ways to save ----

    [Fact]
    public async Task Save_All_asks_for_the_conflicted_file_and_saves_the_one_before_it()
    {
        DocumentTabViewModel a = await OpenAsync("a.md", "one\n");
        DocumentTabViewModel b = await OpenAsync("b.md", "two\n");
        Type(a, "mine ");
        Type(b, "mine ");
        OtherProgramWrites(b.FilePath!, "theirs\n");
        _t.Dialogs.ConfirmAnswers.Enqueue(false);

        await _t.App.MostRecentWindow!.SaveAllAsync(Ct);

        Assert.Equal("mine one\n", OnDisk(a));
        Assert.Contains("b.md", Assert.Single(_t.Dialogs.Confirms).Message, StringComparison.Ordinal);
        Assert.Equal("theirs\n", OnDisk(b));
        Assert.True(b.IsDirty);
    }

    [Fact]
    public async Task Save_on_close_asks_and_declining_keeps_the_tab_open()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "mine ");
        OtherProgramWrites(tab.FilePath!, "theirs\n");
        _t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Save);
        _t.Dialogs.ConfirmAnswers.Enqueue(false);

        Assert.False(await _t.App.MostRecentWindow!.CloseTabAsync(tab, Ct));

        Assert.Equal("theirs\n", OnDisk(tab));
        Assert.Contains(tab, _t.App.MostRecentWindow!.Tabs);
    }

    [Fact]
    public async Task A_line_ending_change_is_saved_through_the_same_check()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Assert.True(await tab.ChangeLineEndingsAsync(LineEnding.CrLf));
        OtherProgramWrites(tab.FilePath!, "theirs\n");
        _t.Dialogs.ConfirmAnswers.Enqueue(false);

        Assert.False(await tab.SaveAsync(Ct));

        Assert.Equal("theirs\n", OnDisk(tab));
    }

    [Fact]
    public async Task Save_As_onto_the_tabs_own_file_asks_when_it_changed()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "mine ");
        OtherProgramWrites(tab.FilePath!, "theirs\n");
        _t.Dialogs.SaveAsAnswers.Enqueue(tab.FilePath);
        _t.Dialogs.ConfirmAnswers.Enqueue(false);

        Assert.False(await tab.SaveAsAsync(Ct));

        Assert.Single(_t.Dialogs.Confirms);
        Assert.Equal("theirs\n", OnDisk(tab));
    }

    [Fact]
    public async Task Save_As_over_another_file_keeps_what_was_written_after_the_dialog()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        string target = _t.Temp.Write("docs/b.md", "old\n");
        _t.Dialogs.SaveAsAnswers.Enqueue(target);
        _source.OnRegister = () => OtherProgramWrites(target, "theirs\n");

        Assert.True(await tab.SaveAsAsync(Ct));

        Assert.Equal("one\n", File.ReadAllText(target));
        AssertKeptAndReported("theirs\n");
        Assert.Equal(["a.md", "b.md"], Siblings(tab));
    }

    [Fact]
    public async Task Save_As_to_a_name_that_was_free_never_replaces_a_file_that_appeared()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        string target = _t.Temp.File("docs/b.md");
        _t.Dialogs.SaveAsAnswers.Enqueue(target);
        _source.OnRegister = () => OtherProgramWrites(target, "theirs\n");

        Assert.False(await tab.SaveAsAsync(Ct));

        Assert.Equal("theirs\n", File.ReadAllText(target));
        Assert.Single(_t.Dialogs.Errors);
        Assert.Equal(["a.md", "b.md"], Siblings(tab));
    }

    // ---- during the write ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_version_written_between_the_check_and_the_replace_is_kept_and_reported(bool autosave)
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "mine ");
        _source.OnRegister = () => OtherProgramWrites(tab.FilePath!, "theirs\n");

        if (autosave)
        {
            Assert.Equal(SaveOutcome.Saved, await tab.AutosaveAsync(Ct));
        }
        else
        {
            Assert.True(await tab.SaveAsync(Ct));
        }

        Assert.Equal("mine one\n", OnDisk(tab));
        AssertKeptAndReported("theirs\n");
        Assert.Equal(["a.md"], Siblings(tab));
        Assert.False(tab.IsDirty);
    }

    [Fact]
    public async Task A_version_written_before_an_in_place_write_stays_on_disk_and_the_save_asks()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS(), "Folio reads hard links on Windows and macOS only.");
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        HardLink(_t.Temp.File("docs/link.md"), tab.FilePath!);
        Type(tab, "mine ");
        _source.OnRegister = () => OtherProgramWrites(tab.FilePath!, "theirs\n");
        _t.Dialogs.ConfirmAnswers.Enqueue(false);

        Assert.False(await tab.SaveAsync(Ct));

        Assert.Equal("theirs\n", OnDisk(tab));
        Assert.Single(_t.Dialogs.Confirms);
        Assert.True(tab.IsDirty);
        Assert.True(tab.IsExternallyChanged);
        Assert.Equal(["a.md", "link.md"], Siblings(tab));
    }

    [Fact]
    public async Task Autosave_in_place_over_a_version_written_after_the_check_skips()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS(), "Folio reads hard links on Windows and macOS only.");
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        HardLink(_t.Temp.File("docs/link.md"), tab.FilePath!);
        Type(tab, "mine ");
        _source.OnRegister = () => OtherProgramWrites(tab.FilePath!, "theirs\n");

        Assert.Equal(SaveOutcome.Skipped, await tab.AutosaveAsync(Ct));

        Assert.Equal("theirs\n", OnDisk(tab));
        Assert.Empty(_t.Dialogs.Errors);
        Assert.Equal(AutosaveBlock.ExternalChange, tab.AutosaveBlock);
    }

    // ---- a change event that is older than the save ----

    [Fact]
    public async Task A_change_event_read_before_a_save_and_delivered_after_it_does_not_reload_old_text()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "mine ");
        FileChange stale = Changed(tab, "one\n", "theirs\n"); // the monitor read it before the save
        Assert.True(await tab.SaveAsync(Ct));

        await _service.DeliverAsync(stale);

        Assert.Equal("mine one\n", tab.Document.Text);
        Assert.False(tab.IsDirty);
        Assert.False(tab.IsExternallyChanged);
        Assert.Null(tab.ExternalChange.Notice);

        // A real change after the save is still followed.
        OtherProgramWrites(tab.FilePath!, "later\n");
        await _service.DeliverAsync(Changed(tab, "mine one\n", "later\n"));
        Assert.Equal("later\n", tab.Document.Text);
    }

    [Fact]
    public async Task A_deletion_event_older_than_the_save_that_recreated_the_file_is_ignored()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "mine ");
        var stale = new FileChange(_time.GetUtcNow(), tab.FilePath!, FileChangeKind.Deleted, null, null);
        Assert.True(await tab.SaveAsync(Ct));

        await _service.DeliverAsync(stale);
        _time.Advance(TimeSpan.FromSeconds(30));

        Assert.False(tab.IsExternallyChanged);
        Assert.Null(tab.ExternalChange.Notice);
    }

    private void AssertKeptAndReported(string text)
    {
        (string title, string message) = Assert.Single(_t.Dialogs.Errors);
        Assert.Contains("another program", title + message, StringComparison.OrdinalIgnoreCase);
        string kept = Assert.Single(FilesHolding(text));
        Assert.Contains(kept, message, StringComparison.OrdinalIgnoreCase);
    }

    private static void HardLink(string link, string target)
    {
        ProcessStartInfo start = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("cmd.exe", $"/c mklink /H \"{link}\" \"{target}\"")
            : new ProcessStartInfo("/bin/ln", [target, link]);
        start.CreateNoWindow = true;
        start.RedirectStandardOutput = true;
        using Process p = Process.Start(start)!;
        p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        Assert.True(File.Exists(link));
    }
}
