using System.Text;
using Folio.Core.Changes;
using Folio.Core.Text;
using Folio.Core.Watching;
using Folio.ViewModels.Commands;
using Folio.ViewModels.ExternalChanges;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

/// <summary>
/// Follow end and the append path in the view models (folio-a0n.3, ADR 0846): the per-tab toggle and its default, the View
/// command, and which tabs lend their text as the append base (only an unedited Live tab), so a dirty or Monitored tab keeps
/// today's notices.
/// </summary>
public sealed class FollowEndTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly FakeChangeSource _source = new();
    private readonly FakeTimeProvider _time = new();
    private readonly ExternalChangeService _service;

    public FollowEndTests()
    {
        _service = new ExternalChangeService(
            _source, _t.Dispatcher, _t.Dialogs, _t.App.CloseTabFromNoticeAsync, settings: null, NullLogger.Instance, _time, options: null, startReader: false);
        _t.App.AttachChangeMonitor(_service);
    }

    public void Dispose()
    {
        _t.Dispose();
        _source.Dispose();
    }

    private async Task<DocumentTabViewModel> OpenAsync(string name, string text)
    {
        WindowViewModel window = _t.App.MostRecentWindow ?? _t.App.NewWindow();
        return (await window.OpenDocumentAsync(_t.Temp.Write(name, text), Ct)).Tab!;
    }

    private async Task GrowAsync(DocumentTabViewModel tab, string added)
    {
        byte[] bytes = [.. File.ReadAllBytes(tab.FilePath!), .. Encoding.UTF8.GetBytes(added)];
        File.WriteAllBytes(tab.FilePath!, bytes);
        var snapshot = new FileContentSnapshot(ContentHash.Compute(bytes), bytes.Length, default, bytes);
        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), tab.FilePath!, FileChangeKind.Changed, null, snapshot));
        _time.Advance(TimeSpan.FromSeconds(1));
    }

    [Theory]
    [InlineData("app.log", true)]
    [InlineData("APP.LOG", true)]
    [InlineData("run.jsonl", true)] // a log too (ADR 0874)
    [InlineData("run.ndjson", true)]
    [InlineData("data.json", false)]
    [InlineData("notes.md", false)]
    [InlineData("data.txt", false)]
    public async Task Follow_end_is_on_by_default_only_for_log_files(string name, bool expected)
    {
        DocumentTabViewModel tab = await OpenAsync(name, "a\n");
        Assert.Equal(expected, tab.FollowEnd);
        Assert.False(DocumentTabViewModel.FollowsEndByDefault(null));
    }

    [Fact]
    public async Task The_toggle_and_the_View_command_change_only_the_active_tab_and_notify()
    {
        DocumentTabViewModel log = await OpenAsync("app.log", "a\n");
        DocumentTabViewModel md = await OpenAsync("b.md", "b\n");
        var changed = new List<string?>();
        md.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.Equal(CommandExecutionResult.Executed, await _t.App.Commands.ExecuteAsync(CommandIds.ViewFollowEnd, null, Ct));

        Assert.True(md.FollowEnd);
        Assert.True(log.FollowEnd);
        Assert.Contains(nameof(DocumentTabViewModel.FollowEnd), changed);
        md.ToggleFollowEndCommand.Execute(null);
        Assert.False(md.FollowEnd);
    }

    [Fact]
    public async Task Save_As_to_a_log_file_moves_the_default_but_not_a_choice()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "a\n");
        var changed = new List<string?>();
        tab.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _t.Dialogs.SaveAsAnswers.Enqueue(_t.Temp.File("a.log"));

        Assert.True(await tab.SaveAsAsync(Ct));

        Assert.True(tab.FollowEnd);
        Assert.Contains(nameof(DocumentTabViewModel.FollowEnd), changed);

        tab.SetFollowEnd(false);
        _t.Dialogs.SaveAsAnswers.Enqueue(_t.Temp.File("b.log"));
        Assert.True(await tab.SaveAsAsync(Ct));
        Assert.False(tab.FollowEnd);
    }

    [Fact]
    public void The_command_needs_a_tab_and_has_no_gesture()
    {
        Assert.True(_t.App.Commands.TryGet(CommandIds.ViewFollowEnd, out FolioCommand? command));
        Assert.False(command!.IsEnabled);
        Assert.Null(command.DefaultGesture);
    }

    [Fact]
    public async Task Only_an_unedited_Live_tab_lends_its_text_as_the_append_base()
    {
        DocumentTabViewModel tab = await OpenAsync("app.log", "a\n");
        Assert.Same(tab.Document, tab.ExternalChange.AppendBase);

        tab.ApplyEdits([new Folio.Core.Documents.TextEdit(1, 1, 1, 1, "x")]);
        Assert.Null(tab.ExternalChange.AppendBase); // dirty

        DocumentTabViewModel monitored = await OpenAsync("b.log", "b\n");
        monitored.WatchMode = WatchMode.Monitored;
        Assert.Null(monitored.ExternalChange.AppendBase);

        DocumentTabViewModel unwatched = await OpenAsync("c.log", "c\n");
        unwatched.WatchMode = WatchMode.Static;
        Assert.Null(unwatched.ExternalChange.AppendBase);
    }

    [Fact]
    public async Task A_clean_Live_tab_takes_appends_and_stays_clean()
    {
        DocumentTabViewModel tab = await OpenAsync("app.log", "one\r\n");
        await GrowAsync(tab, "two\r\n");
        await GrowAsync(tab, "three");

        Assert.Equal("one\r\ntwo\r\nthree", tab.Document.Text);
        Assert.False(tab.IsDirty);
        Assert.Null(tab.ExternalChange.Notice);
        Assert.Equal(ContentHash.Compute(File.ReadAllBytes(tab.FilePath!)), tab.Document.Disk!.Sha256);
    }

    [Fact]
    public async Task An_append_to_a_dirty_tab_keeps_the_typing_and_shows_Diverged()
    {
        DocumentTabViewModel tab = await OpenAsync("app.log", "one\n");
        tab.ApplyEdits([new Folio.Core.Documents.TextEdit(1, 1, 1, 1, "mine ")]);

        await GrowAsync(tab, "two\n");

        Assert.Equal("mine one\n", tab.Document.Text);
        Assert.Equal(ExternalChangeKind.Diverged, tab.ExternalChange.Kind);
    }

    [Fact]
    public async Task An_append_to_a_Monitored_tab_shows_the_notice_and_Reload_takes_it()
    {
        DocumentTabViewModel tab = await OpenAsync("app.log", "one\n");
        tab.WatchMode = WatchMode.Monitored;

        await GrowAsync(tab, "two\n");

        Assert.Equal("one\n", tab.Document.Text);
        Assert.Equal(ExternalChangeKind.ChangedOnDisk, tab.ExternalChange.Kind);
        await tab.ExternalChange.ReloadCommand.ExecuteAsync(null);
        Assert.Equal("one\ntwo\n", tab.Document.Text);
    }
}
