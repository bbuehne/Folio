using System.Text;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Text;
using Folio.Core.Watching;
using Folio.ViewModels.ExternalChanges;
using Folio.ViewModels.Session;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>
/// Changes that cannot be watched are said, not hidden (folio-yzu.4, ADR 0838 addendum): when the app's change monitor stopped, and
/// when watching one file could not start. The service's reader runs here; the clock is fake.
/// </summary>
public sealed class WatchingFailureTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly FakeChangeSource _source = new();
    private readonly FakeTimeProvider _time = new();
    private readonly ExternalChangeService _service;

    public WatchingFailureTests()
    {
        _service = new ExternalChangeService(
            _source, _t.Dispatcher, _t.Dialogs, _t.App.CloseTabFromNoticeAsync, settings: null, NullLogger.Instance, _time);
        _t.App.AttachChangeMonitor(_service);
    }

    private static CancellationToken Ct => TestToken.Ct;

    public void Dispose()
    {
        _t.Dispose();
        _source.Dispose();
    }

    private async Task<DocumentTabViewModel> OpenAsync(string name, string text)
    {
        string path = _t.Temp.Write(name, text);
        WindowViewModel window = _t.App.MostRecentWindow ?? _t.App.NewWindow();
        return (await window.OpenDocumentAsync(path, Ct)).Tab!;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await Task.Delay(5, timeout.Token);
        }
    }

    [Fact]
    public async Task WhenTheMonitorEndsForGood_TheTabDoesNotClaimToBeLive()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Assert.Equal("Live", tab.WatchModeLabel);

        _source.Fail(new InvalidOperationException("monitor bug (fake)"));
        await _service.Reader.WaitAsync(TimeSpan.FromSeconds(5), Ct); // handled, not left to an unobserved task

        Assert.Equal("Not watching", tab.WatchModeLabel);
        Assert.Contains("cannot watch", tab.WatchModeDescription, StringComparison.Ordinal);
        Assert.Contains("cannot watch", tab.TabAccessibleDescription, StringComparison.Ordinal);
        Assert.Equal("Watch mode: Live, not watching", tab.WatchModeAccessibleName);
    }

    [Fact]
    public async Task WhenTheMonitorStopsAndRecovers_TheTabsAndTheNoticeFollow()
    {
        var notice = new RecoveryNoticeViewModel(_ => true, @"C:\logs");
        _t.App.AttachRecoveryNotice(notice);
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        DocumentTabViewModel frozen = await OpenAsync("b.md", "one\n");
        frozen.WatchMode = WatchMode.Static;

        _source.Send(new WatchingStateChanged(_time.GetUtcNow(), IsWatching: false, "bug (fake)"));
        await WaitUntilAsync(() => notice.IsNoticeVisible);
        Assert.Equal(RecoveryNoticeKind.WatchingStopped, notice.Kind);
        Assert.Contains("cannot see changes", notice.Message, StringComparison.Ordinal);
        Assert.Contains("keeps trying", notice.Detail, StringComparison.Ordinal);
        Assert.Equal("Not watching", tab.WatchModeLabel);
        Assert.Equal("Static", frozen.WatchModeLabel); // not watching on purpose: nothing changed for it
        DocumentTabViewModel late = await OpenAsync("c.md", "one\n");
        Assert.Equal("Not watching", late.WatchModeLabel);

        _source.Send(new WatchingStateChanged(_time.GetUtcNow(), IsWatching: true, null));
        await WaitUntilAsync(() => !notice.IsNoticeVisible);
        Assert.Equal("Live", tab.WatchModeLabel);
        Assert.Equal("Live", late.WatchModeLabel);
    }

    [Fact]
    public async Task WhenTheShareOfAFileDoesNotAnswer_OnlyItsTabSaysSo_UntilItAnswers()
    {
        DocumentTabViewModel away = await OpenAsync("away.md", "one\n");
        DocumentTabViewModel here = await OpenAsync("here.md", "one\n");

        _source.Send(new FilesWatchingChanged(_time.GetUtcNow(), [away.FilePath!, _t.Temp.File("closed.md")], IsWatching: false));
        await WaitUntilAsync(() => away.WatchModeLabel == "Not watching");
        Assert.Contains("does not answer", away.WatchModeDescription, StringComparison.Ordinal);
        Assert.Equal("Live", here.WatchModeLabel);

        away.WatchMode = WatchMode.Static;
        away.WatchMode = WatchMode.Live;
        Assert.Equal("Live", away.WatchModeLabel); // a new watch: the monitor says it again while the share is silent
        _source.Send(new FilesWatchingChanged(_time.GetUtcNow(), [away.FilePath!], IsWatching: false));
        await WaitUntilAsync(() => away.WatchModeLabel == "Not watching");

        _source.Send(new FilesWatchingChanged(_time.GetUtcNow(), [away.FilePath!], IsWatching: true));
        await WaitUntilAsync(() => away.WatchModeLabel == "Live");
    }

    [Fact]
    public async Task WhileAFileIsReadFromAShareThatDoesNotAnswer_OtherTabsGetTheirChanges_AndItsOwnStayInOrder()
    {
        DocumentTabViewModel away = await OpenAsync("away.md", "one\n");
        DocumentTabViewModel here = await OpenAsync("here.md", "one\n");
        away.ApplyEdits([new TextEdit(1, 1, 1, 1, "x")]);
        Assert.True(await away.SaveAsync(Ct)); // an event may now predate the save, so the file is read again first
        var answer = new TaskCompletionSource<DiskVersion>();
        int reads = 0;
        _service.ReadDisk = (_, _) => Interlocked.Increment(ref reads) == 1 ? answer.Task : Task.FromResult(Disk("three\n"));
        var seen = new List<string>();
        _service.WatchedFileChanged += (_, change) => seen.Add(Path.GetFileName(change.Path) + " " + Encoding.UTF8.GetString(change.Content!.Bytes!.Value.Span).TrimEnd());

        _source.Send(Changed(away, "two\n"));
        _source.Send(Changed(away, "three\n"));
        _source.Send(Changed(here, "new\n"));
        await WaitUntilAsync(() => seen.Contains("here.md new"));
        Assert.Equal(["here.md new"], seen);
        Assert.Equal(1, Volatile.Read(ref reads));

        answer.SetResult(Disk("two\n"));
        await WaitUntilAsync(() => seen.Count == 3);
        Assert.Equal(["here.md new", "away.md two", "away.md three"], seen);
    }

    private static DiskVersion Disk(string text) => new(DiskVersionStatus.Present, ContentHash.Compute(Encoding.UTF8.GetBytes(text)));

    private FileChange Changed(DocumentTabViewModel tab, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        return new FileChange(_time.GetUtcNow(), tab.FilePath!, FileChangeKind.Changed, null, new FileContentSnapshot(ContentHash.Compute(bytes), bytes.Length, DateTime.UtcNow, bytes));
    }

    [Fact]
    public void TheWatchingNotice_WaitsBehindACrashNotice_AndStaysAwayOnceDismissed()
    {
        var notice = new RecoveryNoticeViewModel(_ => true, @"C:\logs");
        notice.ShowEditorRestarted(null);

        notice.SetWatchingStopped(MonitorState.Restarting);
        Assert.Equal(RecoveryNoticeKind.EditorRestarted, notice.Kind);
        notice.DismissCommand.Execute(null);
        Assert.Equal(RecoveryNoticeKind.WatchingStopped, notice.Kind);
        notice.DismissCommand.Execute(null);
        Assert.False(notice.IsNoticeVisible);

        notice.ShowEditorRestarted(null);
        notice.DismissCommand.Execute(null);
        Assert.False(notice.IsNoticeVisible);
    }

    [Fact]
    public async Task WhenAFileCannotBeWatched_TheTabSaysSo_AndItIsTriedAgainUntilItWorks()
    {
        _source.WatchFailure = new IOException("no watch (fake)");
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");

        Assert.False(tab.ExternalChange.IsWatching);
        Assert.Equal("Not watching", tab.WatchModeLabel);
        Assert.Contains("cannot watch this file", tab.WatchModeDescription, StringComparison.Ordinal);

        var changed = new List<string?>();
        tab.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _time.Advance(TimeSpan.FromMinutes(10));
        Assert.InRange(_source.WatchAttempts, 5, 25); // backs off: not one try a second for ten minutes
        Assert.Equal("Not watching", tab.WatchModeLabel);

        _source.WatchFailure = null;
        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.True(tab.ExternalChange.IsWatching);
        Assert.Equal(ContentHash.Compute(Encoding.UTF8.GetBytes("one\n")), Assert.Single(_source.Active).KnownSha256); // a change made meanwhile is reported
        Assert.Equal("Live", tab.WatchModeLabel);
        Assert.Contains(nameof(DocumentTabViewModel.WatchModeLabel), changed);
        Assert.Contains(nameof(DocumentTabViewModel.TabAccessibleDescription), changed);
    }

    [Fact]
    public async Task ATabThatIsStaticOrGone_IsNotRetried()
    {
        _source.WatchFailure = new IOException("no watch (fake)");
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        tab.WatchMode = WatchMode.Static;
        Assert.Equal("Static", tab.WatchModeLabel); // not watching on purpose
        int attempts = _source.WatchAttempts;
        _time.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(attempts, _source.WatchAttempts);

        tab.WatchMode = WatchMode.Live;
        Assert.Equal("Not watching", tab.WatchModeLabel);
        Assert.True(await _t.App.MostRecentWindow!.CloseTabAsync(tab, Ct));
        attempts = _source.WatchAttempts;
        _time.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(attempts, _source.WatchAttempts);
    }

    /// <summary>Unsaved text at risk matters more: the watching notice never replaces it, in either order, and follows when it is gone.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_notice_waits_behind_unsaved_text_that_is_not_protected(bool watchingFirst)
    {
        var notice = new RecoveryNoticeViewModel(_ => true, "logs");
        if (watchingFirst)
        {
            notice.SetWatchingStopped(MonitorState.Restarting);
        }

        notice.ShowUnsavedTextNotProtected(["notes.md"], null);
        notice.SetWatchingStopped(MonitorState.Restarting);
        Assert.Equal(RecoveryNoticeKind.UnsavedTextNotProtected, notice.Kind);

        notice.ClearUnsavedTextNotProtected();
        Assert.Equal(RecoveryNoticeKind.WatchingStopped, notice.Kind);

        notice.SetWatchingStopped(MonitorState.Watching);
        Assert.Equal(RecoveryNoticeKind.Hidden, notice.Kind);
    }
}
