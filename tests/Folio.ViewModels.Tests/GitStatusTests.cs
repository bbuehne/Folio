using System.Collections.Concurrent;
using Folio.Core.Git;
using Folio.Core.Watching;
using Folio.ViewModels.Git;
using Folio.ViewModels.Settings;
using Folio.ViewModels.Workspace;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>When Git status is read and how it is shown (folio-d64.7, ADR 0873), with a source the test controls.</summary>
public sealed class GitStatusTests : IDisposable
{
    private readonly TestApp _t = new();

    // The service belongs to one thread. Its reads end on the pool, so their answers wait here until the test applies them.
    private readonly FakeDispatcher _ui = new() { Deferred = true };
    private readonly FakeTimeProvider _time = new();
    private readonly SettingsHarness _settings = new();
    private readonly FakeFolderChangeSource _changes = new();
    private readonly FakeSource _git;
    private readonly string _gitDirectory;

    public GitStatusTests()
    {
        _gitDirectory = _t.Temp.File("the.git");
        _git = new FakeSource(_time) { GitDirectory = _gitDirectory };
        _t.App.AttachSettings(_settings.Store, new FakeSettingsPresenter(), _time);
        _t.App.AttachChangeMonitor(_changes);
        _t.App.AttachGit(_git, time: _time, dispatcher: _ui);
    }

    private static CancellationToken Ct => TestToken.Ct;

    private GitStatusService Service => _t.App.Git!;

    public void Dispose()
    {
        _t.Dispose();
        _settings.Dispose();
        _changes.Dispose();
    }

    private async Task<DocumentTabViewModel> OpenAsync(string name)
    {
        string path = _t.Temp.Write(name, "text\n");
        DocumentTabViewModel tab = (await (_t.App.MostRecentWindow ?? _t.App.NewWindow()).OpenDocumentAsync(path, Ct)).Tab!;
        await SettleAsync();
        return tab;
    }

    // Lets everything that is due run, and what that makes due.
    private async Task SettleAsync()
    {
        for (int i = 0; i < 20 && !Service.WhenIdleAsync(Ct).IsCompleted; i++)
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            await ApplyAsync();
        }

        await Service.WhenIdleAsync(Ct).WaitAsync(TimeSpan.FromSeconds(10), Ct);
    }

    // Starts the read that is due, if any, and applies its answer.
    private async Task ApplyAsync()
    {
        _ui.Pump();
        while (Service.IsReading)
        {
            await Task.Delay(1, Ct);
            _ui.Pump();
        }
    }

    private FolderEntryChange GitWrote(string name) =>
        new(_time.GetUtcNow(), PathPolicy.Normalize(_gitDirectory), Path.Join(_gitDirectory, name), FolderEntryChangeKind.Changed, IsDirectory: false, ChildrenOnly: true);

    [Fact]
    public async Task The_shown_tab_says_how_its_file_stands()
    {
        _git.File = new GitFileStatus(GitFileState.Modified);
        DocumentTabViewModel tab = await OpenAsync("a.md");
        Assert.Equal("Git: modified", tab.GitStatusText);
        Assert.Equal("Git: the file on disk has changed since the last commit, and the changes are not staged.", tab.GitStatusDescription);

        _git.File = null;
        _git.GitDirectory = null;
        DocumentTabViewModel other = await OpenAsync("b.md");
        Assert.Null(other.GitStatus);
        Assert.Empty(other.GitStatusText);
        Assert.Empty(other.GitStatusDescription);
        Assert.Equal([tab.FilePath!, other.FilePath!], _git.FileReads);
    }

    [Fact]
    public void Every_state_has_its_own_words()
    {
        GitFileStatus[] all = [.. Enum.GetValues<GitFileState>().Where(s => s != GitFileState.ContainsChanges).Select(s => new GitFileStatus(s))];
        Assert.Equal(all.Length, all.Select(GitWords.Short).Distinct().Count());
        Assert.Equal(all.Length, all.Select(GitWords.Long).Distinct().Count());
        Assert.All(all, s => Assert.StartsWith("Git: ", GitWords.Long(s), StringComparison.Ordinal));
        GitFileStatus[] marked = [.. Enum.GetValues<GitFileState>().Where(s => s is not (GitFileState.Clean or GitFileState.Ignored)).Select(s => new GitFileStatus(s))];
        Assert.Equal(marked.Length, marked.Select(GitWords.Mark).Distinct().Count());
        Assert.All(marked, s => Assert.NotNull(GitWords.Row(s)));
        Assert.Empty(GitWords.Mark(new GitFileStatus(GitFileState.Clean)));
        Assert.Contains("old.md", GitWords.Long(new GitFileStatus(GitFileState.Staged) { IsStaged = true, RenamedFrom = "old.md" }), StringComparison.Ordinal);
        Assert.Contains("line endings", GitWords.Long(new GitFileStatus(GitFileState.Clean) { OnlyLineEndingsDiffer = true }), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Many_changes_are_one_read_and_a_slow_read_earns_a_long_rest()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md");
        _time.Advance(TimeSpan.FromMinutes(1));
        _git.FileReads.Clear();
        for (int i = 0; i < 100; i++)
        {
            Service.OnFileChange(tab.FilePath!);
        }

        await SettleAsync();
        Assert.Single(_git.FileReads);

        // An agent that writes every 400 ms for a minute, while a read takes two seconds.
        _time.Advance(TimeSpan.FromMinutes(1));
        _git.FileReads.Clear();
        _git.Takes = TimeSpan.FromSeconds(2);
        for (int i = 0; i < 150; i++)
        {
            Service.OnFileChange(tab.FilePath!);
            _time.Advance(TimeSpan.FromMilliseconds(400));
            await ApplyAsync();
        }

        Assert.InRange(_git.FileReads.Count, 3, 16); // at most one per ten seconds of the clock, which the reads move too
    }

    [Fact]
    public async Task A_file_that_is_written_all_the_time_is_still_read()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md");
        _time.Advance(TimeSpan.FromMinutes(1));
        _git.FileReads.Clear();
        for (int i = 0; i < 50; i++)
        {
            Service.OnFileChange(tab.FilePath!); // sooner than requests are joined, so each could put the read off again
            _time.Advance(TimeSpan.FromMilliseconds(100));
            await ApplyAsync();
        }

        Assert.InRange(_git.FileReads.Count, 3, 6);
    }

    [Fact]
    public async Task There_is_one_read_at_a_time_and_the_file_in_front_comes_first()
    {
        string folder = _t.Temp.File("ws");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Join(folder, "a.md"), "x\n");
        WindowViewModel window = _t.App.NewWindow();
        await window.OpenFolderAsync(folder);
        await SettleAsync();
        await OpenAsync("b.md");
        _time.Advance(TimeSpan.FromMinutes(1));
        _git.Order.Clear();
        using (_git.Hold())
        {
            Service.OnFolderChange(GitWrote("index"));
            _time.Advance(TimeSpan.FromSeconds(1));
            Service.OnFolderChange(GitWrote("index"));
            _time.Advance(TimeSpan.FromSeconds(10));
            _ui.Pump();
            await _git.WhenReadingAsync(Ct);
            Assert.Equal(["file"], _git.Order);
        }

        await SettleAsync();
        Assert.Equal(1, _git.MostAtOnce);
        Assert.Contains("folder", _git.Order);
    }

    [Fact]
    public async Task The_index_and_head_are_followed_and_locks_are_not_news()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md");
        Assert.Equal([PathPolicy.Normalize(_gitDirectory)], Service.WatchedFolders);
        _git.FileReads.Clear();
        _git.File = new GitFileStatus(GitFileState.Staged);

        Service.OnFolderChange(GitWrote("index.lock"));
        await SettleAsync();
        Assert.Empty(_git.FileReads);

        Service.OnFolderChange(GitWrote("index"));
        await SettleAsync();
        Assert.Single(_git.FileReads);
        Assert.Equal(GitFileState.Staged, tab.GitStatus!.State);

        await _t.App.MostRecentWindow!.CloseTabAsync(tab, Ct);
        Assert.Empty(Service.WatchedFolders);
        Assert.All(_changes.ChildWatches, w => Assert.True(w.Handle.Disposed));
    }

    [Fact]
    public async Task A_commit_that_moves_its_branch_long_after_its_last_write_in_the_Git_folder_is_followed()
    {
        string heads = _git.BranchFolder = Path.Join(_gitDirectory, "refs", "heads");
        _git.File = new GitFileStatus(GitFileState.Staged);
        DocumentTabViewModel tab = await OpenAsync("a.md");
        Assert.Equal(2, Service.WatchedFolders.Count);

        // git commit writes COMMIT_EDITMSG, runs a hook, and then only replaces the branch's file.
        Service.OnFolderChange(GitWrote("COMMIT_EDITMSG"));
        await SettleAsync();
        Assert.Equal(GitFileState.Staged, tab.GitStatus!.State);

        _git.File = new GitFileStatus(GitFileState.Clean);
        Service.OnFolderChange(new(_time.GetUtcNow(), PathPolicy.Normalize(heads), Path.Join(heads, "main"), FolderEntryChangeKind.Changed, IsDirectory: false, ChildrenOnly: true));
        await SettleAsync();
        Assert.Equal(GitFileState.Clean, tab.GitStatus!.State);

        // Another branch: its folder is watched in place of the old one.
        _git.BranchFolder = Path.Join(heads, "feature");
        Service.OnFolderChange(GitWrote("HEAD"));
        await SettleAsync();
        Assert.Equal(
            new[] { _gitDirectory, _git.BranchFolder }.Select(PathPolicy.Normalize).Order(StringComparer.Ordinal), Service.WatchedFolders.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_save_is_read_again()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md");
        _git.FileReads.Clear();
        tab.ApplyEdits([new Folio.Core.Documents.TextEdit(1, 1, 1, 1, "more ")]);
        await SettleAsync();
        Assert.Empty(_git.FileReads); // the file on disk is the same
        Assert.True(await tab.SaveAsync(Ct));
        await SettleAsync();
        Assert.Single(_git.FileReads);
    }

    [Fact]
    public async Task Off_reads_nothing_and_takes_the_marks_away()
    {
        _git.File = new GitFileStatus(GitFileState.Modified);
        DocumentTabViewModel first = await OpenAsync("a.md");
        DocumentTabViewModel tab = await OpenAsync("b.md");
        _settings.Store.Update(s => s with { Git = s.Git with { Status = false } });
        Assert.False(Service.IsEnabled);
        Assert.Null(tab.GitStatus);
        Assert.Empty(Service.WatchedFolders);
        _git.FileReads.Clear();
        _t.App.MostRecentWindow!.ActiveTab = first; // it kept what it said when it was last shown
        Assert.Null(first.GitStatus);
        Service.OnFileChange(first.FilePath!);
        await SettleAsync();
        Assert.Empty(_git.FileReads);

        await _t.App.Commands.ExecuteAsync(Folio.ViewModels.Commands.CommandIds.ViewShowChangesSinceCommit, null, Ct);
        Assert.StartsWith("Git status is off", first.WhatChangedText, StringComparison.Ordinal);
        Assert.Equal(0, _git.HeadReads);

        _settings.Store.Update(s => s with { Git = s.Git with { Status = true } });
        await SettleAsync();
        Assert.Equal(GitFileState.Modified, first.GitStatus!.State);
    }

    [Fact]
    public async Task An_answer_for_a_file_the_tab_no_longer_shows_is_dropped()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md");
        _time.Advance(TimeSpan.FromMinutes(1));
        _git.File = new GitFileStatus(GitFileState.Conflict);
        var shown = new List<GitFileState?>();
        using (_git.Hold())
        {
            Service.OnFileChange(tab.FilePath!);
            _time.Advance(TimeSpan.FromSeconds(1));
            _ui.Pump();
            await _git.WhenReadingAsync(Ct);
            tab.FollowMove(_t.Temp.File("moved.md"));
            tab.PropertyChanged += (_, _) => shown.Add(tab.GitStatus?.State);
            _git.File = new GitFileStatus(GitFileState.Untracked);
        }

        await SettleAsync();
        Assert.Equal(GitFileState.Untracked, tab.GitStatus!.State);
        Assert.DoesNotContain(GitFileState.Conflict, shown);
        Assert.Equal(_t.Temp.File("moved.md"), _git.FileReads.Last());
    }

    [Fact]
    public async Task A_read_that_fails_shows_nothing_and_the_next_one_works()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md");
        _git.Failure = new InvalidOperationException("a bug");
        Service.OnFileChange(tab.FilePath!);
        await SettleAsync();
        Assert.Null(tab.GitStatus);
        _git.Failure = null;
        _git.File = new GitFileStatus(GitFileState.Clean);
        Service.OnFileChange(tab.FilePath!);
        await SettleAsync();
        Assert.Equal("Git: no changes", tab.GitStatusText);
    }

    private sealed class FakeSource(FakeTimeProvider time) : IGitSource
    {
        private readonly ManualResetEventSlim _open = new(initialState: true);
        private int _reading;

        public string? GitDirectory { get; set; }

        public string? BranchFolder { get; set; }

        public GitFileStatus? File { get; set; } = new(GitFileState.Clean);

        public TimeSpan Takes { get; set; }

        public Exception? Failure { get; set; }

        public List<string> FileReads { get; } = [];

        public ConcurrentQueue<string> Order { get; } = new();

        public int HeadReads { get; private set; }

        public int MostAtOnce { get; private set; }

        public IDisposable Hold()
        {
            _open.Reset();
            return new Opener(_open);
        }

        public async Task WhenReadingAsync(CancellationToken cancellationToken)
        {
            while (Volatile.Read(ref _reading) == 0)
            {
                await Task.Delay(1, cancellationToken);
            }
        }

        public GitAnswer<GitFileStatus> ReadFile(string path, CancellationToken cancellationToken)
        {
            FileReads.Add(path);
            Order.Enqueue("file");
            return Read(File, cancellationToken);
        }

        public GitAnswer<GitTreeSnapshot> ReadFolder(string folder, CancellationToken cancellationToken)
        {
            Order.Enqueue("folder");
            return Read<GitTreeSnapshot>(null, cancellationToken);
        }

        public GitAnswer<GitHeadVersion> ReadHead(string path, int maxBytes, CancellationToken cancellationToken)
        {
            HeadReads++;
            return default;
        }

        private GitAnswer<T> Read<T>(T? value, CancellationToken cancellationToken)
            where T : class
        {
            MostAtOnce = Math.Max(MostAtOnce, Interlocked.Increment(ref _reading));
            try
            {
                _open.Wait(cancellationToken);
                if (Takes > TimeSpan.Zero)
                {
                    time.Advance(Takes);
                }

                return Failure is { } failure ? throw failure : new GitAnswer<T>(GitDirectory is null ? null : BranchFolder is null ? [GitDirectory] : [GitDirectory, BranchFolder], value);
            }
            finally
            {
                Interlocked.Decrement(ref _reading);
            }
        }

        private sealed class Opener(ManualResetEventSlim open) : IDisposable
        {
            public void Dispose() => open.Set();
        }
    }
}
