using System.Text;
using System.Threading.Channels;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Text;
using Folio.Core.Watching;
using Folio.ViewModels.ExternalChanges;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>An <see cref="IFileChangeSource"/> that records watches and self-save announcements; events are delivered by the test.</summary>
internal sealed class FakeChangeSource : IFileChangeSource, IDisposable
{
    private readonly Channel<ChangeEvent> _events = Channel.CreateUnbounded<ChangeEvent>();
    private readonly FileChangeMonitor _registrations = new(); // real registrations; nothing is watched by it

    public List<FakeWatch> Watches { get; } = [];

    public List<(string Path, string Sha256)> SelfSaves { get; } = [];

    /// <summary>When set, <see cref="WatchFile"/> throws it: watching failed to start.</summary>
    public Exception? WatchFailure { get; set; }

    /// <summary>
    /// Runs when a save announces itself, which is after the save's disk check and before its first byte: what another program
    /// does in that window.
    /// </summary>
    public Action? OnRegister { get; set; }

    public IEnumerable<FakeWatch> Active => Watches.Where(w => !w.Disposed);

    public ChannelReader<ChangeEvent> Events => _events.Reader;

    /// <summary>The monitor delivers an event (for a service with its reader running).</summary>
    public void Send(ChangeEvent change) => Assert.True(_events.Writer.TryWrite(change));

    /// <summary>The monitor ended with an exception it could not recover from.</summary>
    public void Fail(Exception error) => Assert.True(_events.Writer.TryComplete(error));

    /// <summary>Calls of <see cref="WatchFile"/>, failed ones included.</summary>
    public int WatchAttempts { get; private set; }

    public IDisposable WatchFile(string path, string? knownSha256 = null)
    {
        WatchAttempts++;
        if (WatchFailure is { } failure)
        {
            throw failure;
        }

        var watch = new FakeWatch(path, knownSha256);
        Watches.Add(watch);
        return watch;
    }

    public SelfSaveRegistration Register(string path, string sha256)
    {
        SelfSaves.Add((path, sha256));
        OnRegister?.Invoke();
        return _registrations.Register(path, sha256);
    }

    public void Dispose() => _registrations.Dispose();

    internal sealed class FakeWatch(string path, string? knownSha256) : IDisposable
    {
        public string Path { get; } = path;

        public string? KnownSha256 { get; } = knownSha256;

        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }
}

/// <summary>
/// The view-model wiring of external change detection (SPEC 5.4, ADR 0348): which files are watched with which hash, self-save
/// announcements, notices on <see cref="DocumentTabViewModel.ExternalChange"/>, their actions, and the save-asks rule.
/// Events are delivered directly (no reader thread); the clock is fake.
/// </summary>
public sealed class ExternalChangeServiceTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly FakeChangeSource _source = new();
    private readonly FakeTimeProvider _time = new();
    private readonly ExternalChangeService _service;

    public ExternalChangeServiceTests()
    {
        _service = new ExternalChangeService(
            _source, _t.Dispatcher, _t.Dialogs, _t.App.CloseTabFromNoticeAsync, settings: null, NullLogger.Instance, _time, options: null, startReader: false);
        _t.App.AttachChangeMonitor(_service);
    }

    private static CancellationToken Ct => TestToken.Ct;

    public void Dispose()
    {
        _t.Dispose();
        _source.Dispose();
    }

    private static string Hash(string text) => ContentHash.Compute(Encoding.UTF8.GetBytes(text));

    private async Task<DocumentTabViewModel> OpenAsync(string name, string text)
    {
        string path = _t.Temp.Write(name, text);
        WindowViewModel window = _t.App.MostRecentWindow ?? _t.App.NewWindow();
        OpenDocumentResult result = await window.OpenDocumentAsync(path, Ct);
        return result.Tab!;
    }

    /// <summary>Another program writes <paramref name="text"/>; the monitor reports it.</summary>
    private Task ExternalWriteAsync(DocumentTabViewModel tab, string text, FileChangeKind kind = FileChangeKind.Changed)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        File.WriteAllBytes(tab.FilePath!, bytes);
        var snapshot = new FileContentSnapshot(ContentHash.Compute(bytes), bytes.Length, File.GetLastWriteTimeUtc(tab.FilePath!), bytes);
        return _service.DeliverAsync(new FileChange(_time.GetUtcNow(), tab.FilePath!, kind, tab.Document.Disk?.Sha256, snapshot));
    }

    private Task DeletedAsync(DocumentTabViewModel tab)
    {
        File.Delete(tab.FilePath!);
        return _service.DeliverAsync(new FileChange(_time.GetUtcNow(), tab.FilePath!, FileChangeKind.Deleted, tab.Document.Disk?.Sha256, null));
    }

    private static void Type(DocumentTabViewModel tab, string text) =>
        tab.ApplyEdits([new TextEdit(1, 1, 1, 1, text)]);

    [Fact]
    public async Task OpeningAFile_WatchesItWithTheHashItWasLoadedFrom_AndClosingDisposesTheWatch()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");

        FakeChangeSource.FakeWatch watch = Assert.Single(_source.Watches);
        Assert.Equal(PathPolicy.Normalize(tab.FilePath!), watch.Path, ignoreCase: true);
        Assert.Equal(Hash("one\n"), watch.KnownSha256);
        Assert.True(tab.ExternalChange.IsWatching);

        WindowViewModel window = _t.App.MostRecentWindow!;
        Assert.True(await window.CloseTabAsync(tab, Ct));
        Assert.True(watch.Disposed);
        Assert.False(tab.ExternalChange.IsWatching);
    }

    [Fact]
    public async Task SaveAs_MovesTheWatchToTheNewFile()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        string target = _t.Temp.File("b.md");
        _t.Dialogs.SaveAsAnswers.Enqueue(target);

        Assert.True(await tab.SaveAsAsync(Ct));

        Assert.True(_source.Watches[0].Disposed);
        FakeChangeSource.FakeWatch moved = Assert.Single(_source.Active);
        Assert.Equal(PathPolicy.Normalize(target), moved.Path, ignoreCase: true);
        Assert.Contains(_source.SelfSaves, s => PathPolicy.Comparer.Equals(PathPolicy.Normalize(s.Path), PathPolicy.Normalize(target)));
    }

    [Fact]
    public async Task Save_AnnouncesItselfToTheMonitor_WithTheHashOfTheBytesWritten()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "x");

        Assert.True(await tab.SaveAsync(Ct));

        (string path, string sha) = Assert.Single(_source.SelfSaves);
        Assert.Equal(tab.FilePath, path, ignoreCase: true);
        Assert.Equal(Hash("xone\n"), sha);
    }

    [Fact]
    public async Task ACleanTab_IsReloaded_AndStaysClean()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        var causes = new List<DocumentChangeCause>();
        tab.DocumentChanged += (_, e) => causes.Add(e.Cause);

        await ExternalWriteAsync(tab, "two\n");

        Assert.Equal("two\n", tab.Document.Text);
        Assert.False(tab.IsDirty);
        Assert.Equal(Hash("two\n"), tab.Document.Disk!.Sha256);
        Assert.Equal([DocumentChangeCause.ExternalReload], causes);
        Assert.Null(tab.ExternalChange.Notice);
        Assert.False(tab.IsExternallyChanged);
    }

    [Fact]
    public async Task ADirtyTab_GetsTheDivergedNotice_AndSaveAsksBeforeOverwriting()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "mine ");

        await ExternalWriteAsync(tab, "theirs\n");

        Assert.Equal("mine one\n", tab.Document.Text);
        ExternalChangeViewModel change = tab.ExternalChange;
        Assert.Equal(ExternalChangeKind.Diverged, change.Kind);
        Assert.True(change.IsMarked);
        Assert.Contains("not saved", change.Message, StringComparison.Ordinal);
        Assert.True(change.ShowChangesCommand.CanExecute(null));
        Assert.True(change.ReloadCommand.CanExecute(null));
        Assert.True(change.KeepMineCommand.CanExecute(null));
        Assert.False(change.CloseCommand.CanExecute(null));
        Assert.True(tab.IsExternallyChanged);
        Assert.Equal(AutosaveBlock.ExternalChange, tab.AutosaveBlock);
        Assert.False(change.ShowsDiffersFromDisk); // The notice's own marker says it; one marker, not two (folio-ojg).

        _t.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await tab.SaveAsync(Ct));
        Assert.Single(_t.Dialogs.Confirms);
        Assert.Equal("theirs\n", await File.ReadAllTextAsync(tab.FilePath!, Ct));
    }

    [Fact]
    public async Task KeepMine_HidesTheNotice_ButTheNextSaveStillAsks_AndThenTheTabIsInSync()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "mine ");
        await ExternalWriteAsync(tab, "theirs\n");

        tab.ExternalChange.KeepMineCommand.Execute(null);
        Assert.Null(tab.ExternalChange.Notice);
        Assert.True(tab.ExternalChange.IsDiverged);
        Assert.True(tab.IsExternallyChanged);
        Assert.True(tab.ExternalChange.ShowsDiffersFromDisk); // Kept over disk, no notice: the tab says it differs.

        _t.Dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(await tab.SaveAsync(Ct));
        Assert.Single(_t.Dialogs.Confirms);
        Assert.Equal("mine one\n", await File.ReadAllTextAsync(tab.FilePath!, Ct));
        Assert.False(tab.ExternalChange.IsDiverged);
        Assert.False(tab.IsExternallyChanged);
        Assert.False(tab.ExternalChange.ShowsDiffersFromDisk);

        // In sync again: the next external write to the clean tab reloads it.
        await ExternalWriteAsync(tab, "later\n");
        Assert.Equal("later\n", tab.Document.Text);
    }

    [Fact]
    public async Task Reload_OverUnsavedEdits_AsksFirst()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "mine ");
        await ExternalWriteAsync(tab, "theirs\n");

        _t.Dialogs.ConfirmAnswers.Enqueue(false);
        await tab.ExternalChange.ReloadCommand.ExecuteAsync(null);
        Assert.Equal("mine one\n", tab.Document.Text);
        Assert.NotNull(tab.ExternalChange.Notice);

        _t.Dialogs.ConfirmAnswers.Enqueue(true);
        await tab.ExternalChange.ReloadCommand.ExecuteAsync(null);
        Assert.Equal("theirs\n", tab.Document.Text);
        Assert.False(tab.IsDirty);
        Assert.Null(tab.ExternalChange.Notice);
        Assert.Equal(2, _t.Dialogs.Confirms.Count);
    }

    [Fact]
    public async Task ShowChanges_WithoutAnEditorPage_SaysSo()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "mine ");
        await ExternalWriteAsync(tab, "theirs\n");

        await tab.ExternalChange.ShowChangesCommand.ExecuteAsync(null);
        Assert.Single(_t.Dialogs.Errors);
    }

    [Fact]
    public async Task Deleted_ShowsItsNoticeAfterTheGracePeriod_AndKeepOpenAsUnsavedMakesTheTabDirty()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        await DeletedAsync(tab);
        Assert.Null(tab.ExternalChange.Notice);
        Assert.True(tab.IsExternallyChanged); // Autosave must not recreate it during the grace period.

        _time.Advance(TimeSpan.FromSeconds(3));
        Assert.Equal(ExternalChangeKind.Deleted, tab.ExternalChange.Kind);
        Assert.Equal("\"a.md\" was deleted.", tab.ExternalChange.Message);
        Assert.True(tab.ExternalChange.CloseCommand.CanExecute(null));

        tab.ExternalChange.KeepOpenAsUnsavedCommand.Execute(null);
        Assert.Null(tab.ExternalChange.Notice);
        Assert.True(tab.IsDirty);
        Assert.Equal("one\n", tab.Document.Text);
    }

    [Fact]
    public async Task Deleted_Close_ClosesTheTab()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        WindowViewModel window = _t.App.MostRecentWindow!;
        await OpenAsync("b.md", "other\n"); // Keep the window open.
        await DeletedAsync(tab);
        _time.Advance(TimeSpan.FromSeconds(5));

        await tab.ExternalChange.CloseCommand.ExecuteAsync(null);
        Assert.DoesNotContain(tab, window.Tabs);
        Assert.True(_source.Watches[0].Disposed);
    }

    [Fact]
    public async Task Deleted_ThenRecreatedWithinTheGracePeriod_IsReloaded()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        await DeletedAsync(tab);
        _time.Advance(TimeSpan.FromSeconds(1));
        await ExternalWriteAsync(tab, "two\n", FileChangeKind.Reappeared);
        _time.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal("two\n", tab.Document.Text);
        Assert.Null(tab.ExternalChange.Notice);
        Assert.False(tab.IsExternallyChanged);
    }

    [Fact]
    public async Task ABurst_IsRateLimited_AndLandsOnTheLastContent()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "v0\n");
        int reloads = 0;
        tab.DocumentChanged += (_, e) => reloads += e.Cause == DocumentChangeCause.ExternalReload ? 1 : 0;
        for (int i = 1; i <= 20; i++)
        {
            await ExternalWriteAsync(tab, $"v{i}\n");
            _time.Advance(TimeSpan.FromMilliseconds(50));
        }

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("v20\n", tab.Document.Text);
        Assert.InRange(reloads, 2, 6);
        Assert.False(tab.IsDirty);
    }

    [Fact]
    public async Task AgentWritingWhatTheUserTyped_LeavesTheTabClean()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "x");
        Assert.True(tab.IsDirty);

        await ExternalWriteAsync(tab, "xone\n");
        Assert.False(tab.IsDirty);
        Assert.Null(tab.ExternalChange.Notice);
        Assert.Equal(Hash("xone\n"), tab.Document.Disk!.Sha256);
    }

    [Fact]
    public async Task ALineEndingOnlyChange_OfADirtyTab_SaysSo()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "a\nb\n");
        Type(tab, "y");

        await ExternalWriteAsync(tab, "ya\r\nb\r\n");
        Assert.Equal(ExternalChangeKind.LineEndingsOnly, tab.ExternalChange.Kind);
        Assert.Contains("line endings", tab.ExternalChange.Message, StringComparison.Ordinal);
        Assert.Contains("CRLF", tab.ExternalChange.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MovingATabToAnotherWindow_KeepsItsNotice_AndRewatchesWithTheLastSeenHash()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        await OpenAsync("b.md", "other\n");
        Type(tab, "mine ");
        await ExternalWriteAsync(tab, "theirs\n");

        WindowViewModel second = _t.App.NewWindow();
        _t.App.MoveTabToWindow(tab, second, 0);

        Assert.Equal(ExternalChangeKind.Diverged, tab.ExternalChange.Kind);
        FakeChangeSource.FakeWatch latest = _source.Active.Single(w => w.Path.EndsWith("a.md", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(Hash("theirs\n"), latest.KnownSha256);
    }

    [Fact]
    public async Task ARestoredTabMarkedExternallyChanged_IsTreatedAsDiverged()
    {
        string path = _t.Temp.Write("r.md", "disk now\n");
        TextDocument disk = (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;
        DocumentTabViewModel tab = DocumentTabViewModel.CreateRestored(
            disk.ApplyEdits([new TextEdit(1, 1, 1, 1, "restored ")]), disk, _t.Dialogs, null, null, Folio.ViewModels.Documents.ViewMode.Raw);
        tab.IsExternallyChanged = true;
        _t.App.NewWindow().AddTab(tab, 0);

        Assert.True(tab.ExternalChange.IsDiverged);
        await ExternalWriteAsync(tab, "disk later\n");
        Assert.Equal("restored disk now\n", tab.Document.Text);
        Assert.Equal(ExternalChangeKind.Diverged, tab.ExternalChange.Kind);
    }

    [Fact]
    public async Task MonitoredDefault_ShowsChangedOnDisk_ForACleanTab()
    {
        // Was "auto reload off" (the global switch); now the default watch mode for new tabs is Monitored (ADR 0838).
        using var settings = new SettingsHarness();
        settings.Store.Update(s => s with { WatchModeDefault = WatchMode.Monitored });
        using var t = new TestApp();
        using var source = new FakeChangeSource();
        var service = new ExternalChangeService(source, t.Dispatcher, t.Dialogs, t.App.CloseTabFromNoticeAsync, settings.Store, null, _time, null, startReader: false);
        t.App.AttachChangeMonitor(service);
        Assert.Equal(WatchMode.Monitored, service.DefaultWatchMode);

        string path = t.Temp.Write("a.md", "one\n");
        DocumentTabViewModel tab = (await t.App.NewWindow().OpenDocumentAsync(path, Ct)).Tab!;
        Assert.Equal(WatchMode.Monitored, tab.WatchMode);
        byte[] bytes = Encoding.UTF8.GetBytes("two\n");
        await File.WriteAllBytesAsync(path, bytes, Ct);
        await service.DeliverAsync(new FileChange(_time.GetUtcNow(), path, FileChangeKind.Changed, null, new FileContentSnapshot(ContentHash.Compute(bytes), bytes.Length, default, bytes)));

        Assert.Equal("one\n", tab.Document.Text);
        Assert.Equal(ExternalChangeKind.ChangedOnDisk, tab.ExternalChange.Kind);

        await tab.ExternalChange.ReloadCommand.ExecuteAsync(null);
        Assert.Equal("two\n", tab.Document.Text);
        Assert.Empty(t.Dialogs.Confirms); // Clean: nothing to lose, no question.
    }

    [Fact]
    public async Task DisposingTheService_DisposesEveryWatch()
    {
        await OpenAsync("a.md", "one\n");
        await OpenAsync("b.md", "two\n");
        _service.Dispose();
        Assert.All(_source.Watches, w => Assert.True(w.Disposed));
    }
}
