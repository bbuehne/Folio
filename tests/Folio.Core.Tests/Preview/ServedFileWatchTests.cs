using Folio.Core.Preview;
using Folio.Core.Tests.Documents;
using Folio.Core.Watching;
using Xunit;

namespace Folio.Core.Tests.Preview;

/// <summary>
/// <see cref="ServedFileWatch"/> and <see cref="FolderEntryWatcher"/> (folio-7kw.9, ADR 0402 addendum): the set of files a page
/// loaded, one children-only watch per folder, the caps, Reset and Enabled; and the real stamp-based watcher on a temp folder.
/// </summary>
public sealed class ServedFileWatchTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "folio-served");

    private static string At(params string[] parts) => Path.Combine([Root, .. parts]);

    [Fact]
    public void Each_folder_of_the_set_is_watched_once_and_only_files_of_the_set_are_reported()
    {
        var watcher = new FakeFolderWatcher();
        var changed = new List<string>();
        using var watch = new ServedFileWatch(watcher, changed.Add);

        Assert.Equal(ServedFileAddResult.Added, watch.Add(At("site", "style.css")));
        Assert.Equal(ServedFileAddResult.Added, watch.Add(At("site", "app.js")));
        Assert.Equal(ServedFileAddResult.Added, watch.Add(At("site", "img", "logo.png")));
        Assert.Equal(ServedFileAddResult.AlreadyPresent, watch.Add(At("site", "STYLE.CSS"))); // PathIdentity: case-insensitive on Windows

        Assert.Equal(3, watch.Count);
        Assert.Equal(2, watch.FolderCount);
        Assert.Equal([At("site"), At("site", "img")], watcher.Active.Select(a => a.Folder).Order());

        watcher.Raise(At("site", "style.css"));
        watcher.Raise(At("site", "index.html")); // the document (never in the set) and other siblings: not reported
        watcher.Raise(At("site", "img", "logo.png"));
        Assert.Equal([At("site", "style.css"), At("site", "img", "logo.png")], changed);
    }

    [Fact]
    public void Reset_forgets_the_files_and_stops_every_watch()
    {
        var watcher = new FakeFolderWatcher();
        var changed = new List<string>();
        using var watch = new ServedFileWatch(watcher, changed.Add);
        watch.Add(At("site", "style.css"));
        watch.Add(At("site", "img", "a.png"));

        watch.Reset();

        Assert.Equal(0, watch.Count);
        Assert.Empty(watcher.Active);
        watcher.RaiseOnAll(At("site", "style.css")); // a late event of a stopped watch
        Assert.Empty(changed);
        Assert.False(watch.Contains(At("site", "style.css")));
    }

    [Fact]
    public void The_file_and_folder_caps_bound_what_is_watched()
    {
        var watcher = new FakeFolderWatcher();
        using var watch = new ServedFileWatch(watcher, _ => { }, maxFiles: 3, maxFolders: 2);

        Assert.Equal(ServedFileAddResult.Added, watch.Add(At("a", "1.css")));
        Assert.Equal(ServedFileAddResult.Added, watch.Add(At("b", "1.css")));
        Assert.Equal(ServedFileAddResult.OverCap, watch.Add(At("c", "1.css"))); // a third folder
        Assert.Equal(ServedFileAddResult.Added, watch.Add(At("a", "2.css")));    // same folder, within the file cap
        Assert.Equal(ServedFileAddResult.OverCap, watch.Add(At("a", "3.css")));  // a fourth file
        Assert.Equal(3, watch.Count);
        Assert.Equal(2, watcher.Active.Count);
        Assert.Equal(ServedFileWatch.DefaultMaxFiles, new ServedFileWatch(watcher, _ => { }).MaxFiles);
    }

    [Fact]
    public void Disabled_watches_nothing_and_enabling_again_watches_the_sets_folders()
    {
        var watcher = new FakeFolderWatcher();
        var changed = new List<string>();
        using var watch = new ServedFileWatch(watcher, changed.Add);
        watch.Add(At("site", "style.css"));

        watch.Enabled = false; // a Static tab
        Assert.Empty(watcher.Active);
        watch.Add(At("site", "img", "a.png")); // still collected, not watched
        Assert.Empty(watcher.Active);
        watcher.RaiseOnAll(At("site", "style.css"));
        Assert.Empty(changed);

        watch.Enabled = true;
        Assert.Equal(2, watcher.Active.Count);
        watcher.Raise(At("site", "img", "a.png"));
        Assert.Equal([At("site", "img", "a.png")], changed);
    }

    [Fact]
    public void Remove_forgets_one_file_and_stops_the_watch_of_its_folder_with_the_last_one()
    {
        var watcher = new FakeFolderWatcher();
        var changed = new List<string>();
        using var watch = new ServedFileWatch(watcher, changed.Add, maxFiles: 3, maxFolders: 1);
        watch.Add(At("site", "a.csv"));
        watch.Add(At("site", "b.csv"));

        Assert.True(watch.Remove(At("site", "a.csv")));
        Assert.False(watch.Remove(At("site", "a.csv")));
        watcher.Raise(At("site", "a.csv"));
        watcher.Raise(At("site", "b.csv"));
        Assert.Equal([At("site", "b.csv")], changed);

        Assert.True(watch.Remove(At("site", "b.csv")));
        Assert.Empty(watcher.Active);
        Assert.Equal(ServedFileAddResult.Added, watch.Add(At("data", "c.csv"))); // the place under the folder cap is free again
    }

    [Fact]
    public async Task The_real_watcher_reports_a_file_in_a_folder_that_did_not_exist_yet()
    {
        using var dir = new TempDirectory();
        string csv = Path.Combine(dir.Path, "later", "data.csv");
        await using var watcher = new FolderEntryWatcher(new FileChangeMonitorOptions
        {
            QuietPeriod = TimeSpan.FromMilliseconds(20),
            MaxDelay = TimeSpan.FromMilliseconds(100),
            WatcherRetryInterval = TimeSpan.FromMilliseconds(200),
            LocalFolderPollInterval = TimeSpan.FromMilliseconds(500),
        });
        var seen = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watch = new ServedFileWatch(watcher, p => seen.TrySetResult(p));
        watch.Add(csv);
        await watch.WhenBaselinedAsync().WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Directory.CreateDirectory(Path.GetDirectoryName(csv)!);
        await File.WriteAllTextAsync(csv, "a,b", TestContext.Current.CancellationToken);
        Assert.Equal(PathPolicy.Normalize(csv), await seen.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_real_watcher_reports_a_replace_by_rename_and_a_delete()
    {
        using var dir = new TempDirectory();
        string csv = dir.File("data.csv");
        await File.WriteAllTextAsync(csv, "a,b", TestContext.Current.CancellationToken);
        await using var watcher = new FolderEntryWatcher(new FileChangeMonitorOptions { QuietPeriod = TimeSpan.FromMilliseconds(20), MaxDelay = TimeSpan.FromMilliseconds(100) });
        var seen = System.Threading.Channels.Channel.CreateUnbounded<string>();
        using var watch = new ServedFileWatch(watcher, p => seen.Writer.TryWrite(p));
        watch.Add(csv);
        await watch.WhenBaselinedAsync().WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        string next = dir.File("data.csv.tmp");
        await File.WriteAllTextAsync(next, "a,b\n1,2", TestContext.Current.CancellationToken);
        File.Move(next, csv, overwrite: true);
        string replaced = await seen.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        Assert.Equal(PathPolicy.Normalize(csv), replaced, StringComparer.OrdinalIgnoreCase);

        File.Delete(csv);
        await seen.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
    }

    [Fact]
    public void Dispose_stops_the_watches()
    {
        var watcher = new FakeFolderWatcher();
        var watch = new ServedFileWatch(watcher, _ => { });
        watch.Add(At("site", "style.css"));
        watch.Dispose();
        Assert.Empty(watcher.Active);
        Assert.Throws<ObjectDisposedException>(() => watch.Add(At("site", "x.css")));
    }

    [Fact]
    public async Task The_real_watcher_reports_a_rewritten_file_by_its_stamps()
    {
        using var dir = new TempDirectory();
        string css = dir.File("style.css");
        await File.WriteAllTextAsync(css, "p { color: red; }", TestContext.Current.CancellationToken);
        await using var watcher = new FolderEntryWatcher(new FileChangeMonitorOptions { QuietPeriod = TimeSpan.FromMilliseconds(20), MaxDelay = TimeSpan.FromMilliseconds(100) });
        var seen = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watch = new ServedFileWatch(watcher, p => seen.TrySetResult(p));
        watch.Add(css);

        // A write before the monitor's baseline listing would be the baseline: wait for the watcher's own signal (folio-r78).
        await watch.WhenBaselinedAsync().WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(css, "p { color: blue; }", TestContext.Current.CancellationToken);
        await seen.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.True(seen.Task.IsCompleted, "no change reported");
        Assert.Equal(PathPolicy.Normalize(css), await seen.Task, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task WhenBaselinedAsync_waits_for_the_listing_of_every_watched_folder()
    {
        var watcher = new FakeFolderWatcher();
        using var watch = new ServedFileWatch(watcher, _ => { });
        await watch.WhenBaselinedAsync(); // nothing watched: done

        watch.Add(At("site", "style.css"));
        watch.Add(At("site", "img", "logo.png"));
        Task all = watch.WhenBaselinedAsync();
        Assert.False(all.IsCompleted);
        watcher.Listed(At("site"));
        Assert.False(all.IsCompleted); // the other folder is still being listed
        watcher.Listed(At("site", "img"));
        await all.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        watch.Enabled = false;
        await watch.WhenBaselinedAsync(); // a disabled set watches nothing
    }

    [Fact]
    public async Task The_real_watcher_signals_the_baseline_per_folder_and_a_disposed_watcher_cancels()
    {
        using var dir = new TempDirectory();
        string sub = Path.Combine(dir.Path, "sub");
        Directory.CreateDirectory(sub);
        string css = dir.File("style.css");
        await File.WriteAllTextAsync(css, "p {}", TestContext.Current.CancellationToken);
        var watcher = new FolderEntryWatcher(new FileChangeMonitorOptions { QuietPeriod = TimeSpan.FromMilliseconds(20), MaxDelay = TimeSpan.FromMilliseconds(100) });
        using var watch = new ServedFileWatch(watcher, _ => { });
        watch.Add(css);
        await watch.WhenBaselinedAsync().WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Task unwatched = watcher.WhenListedAsync(sub); // no watch on it: pending until disposal
        Assert.False(unwatched.IsCompleted);
        await watcher.DisposeAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => unwatched.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
    }

    private sealed class FakeFolderWatcher : IFolderEntryWatcher
    {
        public List<(string Folder, Action<string> Callback)> Active { get; } = [];

        private readonly Dictionary<string, TaskCompletionSource> _listed = new(StringComparer.OrdinalIgnoreCase);

        public Task WhenListedAsync(string folder) => Source(folder).Task;

        public void Listed(string folder) => Source(folder).TrySetResult();

        private TaskCompletionSource Source(string folder)
        {
            string key = PathPolicy.Normalize(folder);
            if (!_listed.TryGetValue(key, out TaskCompletionSource? source))
            {
                _listed[key] = source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            return source;
        }

        private readonly List<(string Folder, Action<string> Callback)> _all = [];

        public IDisposable WatchChildren(string folder, Action<string> onChanged)
        {
            var entry = (PathPolicy.Normalize(folder), onChanged);
            Active.Add(entry);
            _all.Add(entry);
            return new Handle(() => Active.Remove(entry));
        }

        public void Raise(string path)
        {
            string folder = Path.GetDirectoryName(path)!;
            foreach (var (_, callback) in Active.Where(a => string.Equals(a.Folder, folder, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                callback(path);
            }
        }

        /// <summary>Calls even stopped watches' callbacks, as an event already on its way would.</summary>
        public void RaiseOnAll(string path)
        {
            foreach (var (_, callback) in _all.ToList())
            {
                callback(path);
            }
        }

        private sealed class Handle(Action dispose) : IDisposable
        {
            public void Dispose() => dispose();
        }
    }
}
