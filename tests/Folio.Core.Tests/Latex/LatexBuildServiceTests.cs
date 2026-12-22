using Folio.Core.Latex;
using Folio.Core.Tests.Documents;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Folio.Core.Tests.Latex;

/// <summary>Compile on demand and on change: debounce, latest wins, root detection, dependency watching (folio-7kw.2, ADR 0202).</summary>
public class LatexBuildServiceTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Saves_are_debounced_into_one_build()
    {
        using var temp = new TempDirectory();
        string latex = LatexTestData.CopyFixtures(temp);
        var time = new FakeTimeProvider();
        var compiler = new FakeCompiler();
        await using var service = new LatexBuildService(compiler, new FakeWatcher(), new LatexBuildOptions { Debounce = TimeSpan.FromMilliseconds(500) }, time);
        using ILatexBuild build = service.Open(Path.Combine(latex, "simple.tex"));

        build.RequestBuild(LatexBuildTrigger.Saved);
        time.Advance(TimeSpan.FromMilliseconds(200));
        build.RequestBuild(LatexBuildTrigger.Saved);
        time.Advance(TimeSpan.FromMilliseconds(200));
        build.RequestBuild(LatexBuildTrigger.Saved);
        time.Advance(TimeSpan.FromMilliseconds(499));
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Empty(compiler.Calls);

        time.Advance(TimeSpan.FromMilliseconds(1));
        await WaitUntil(() => compiler.Calls.Count == 1);
        compiler.Calls[0].Complete(LatexCompileStatus.Succeeded);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Single(compiler.Calls);
    }

    [Fact]
    public async Task Continuous_changes_still_build_within_the_max_delay()
    {
        using var temp = new TempDirectory();
        string latex = LatexTestData.CopyFixtures(temp);
        var time = new FakeTimeProvider();
        var compiler = new FakeCompiler();
        await using var service = new LatexBuildService(compiler, new FakeWatcher(),
            new LatexBuildOptions { Debounce = TimeSpan.FromMilliseconds(500), MaxDelay = TimeSpan.FromSeconds(2) }, time);
        using ILatexBuild build = service.Open(Path.Combine(latex, "simple.tex"));

        for (int i = 0; i < 5; i++)
        {
            build.RequestBuild(LatexBuildTrigger.DependencyChanged);
            time.Advance(TimeSpan.FromMilliseconds(400));
        }

        await WaitUntil(() => compiler.Calls.Count >= 1);
    }

    [Fact]
    public async Task Manual_build_starts_at_once()
    {
        using var temp = new TempDirectory();
        string latex = LatexTestData.CopyFixtures(temp);
        var compiler = new FakeCompiler();
        await using var service = new LatexBuildService(compiler, new FakeWatcher(), timeProvider: new FakeTimeProvider());
        using ILatexBuild build = service.Open(Path.Combine(latex, "simple.tex"));

        build.RequestBuild(LatexBuildTrigger.Manual);

        await WaitUntil(() => compiler.Calls.Count == 1);
        Assert.Equal(Path.Combine(latex, "simple.tex"), compiler.Calls[0].Root);
    }

    [Fact]
    public async Task A_new_request_cancels_the_stale_compile_and_only_the_latest_result_is_reported()
    {
        using var temp = new TempDirectory();
        string latex = LatexTestData.CopyFixtures(temp);
        var time = new FakeTimeProvider();
        var compiler = new FakeCompiler();
        await using var service = new LatexBuildService(compiler, new FakeWatcher(), new LatexBuildOptions { Debounce = TimeSpan.FromMilliseconds(500) }, time);
        using ILatexBuild build = service.Open(Path.Combine(latex, "simple.tex"));
        var completed = new List<LatexCompileResult>();
        build.Completed += (_, r) => { lock (completed) { completed.Add(r); } };

        build.RequestBuild(LatexBuildTrigger.Manual);
        await WaitUntil(() => compiler.Calls.Count == 1);
        Assert.True(build.IsBuilding);

        build.RequestBuild(LatexBuildTrigger.Saved);
        Assert.True(compiler.Calls[0].Token.IsCancellationRequested); // stale at once, not after the debounce
        time.Advance(TimeSpan.FromMilliseconds(500));
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Single(compiler.Calls); // the next compile waits until the killed one has finished

        compiler.Calls[0].Complete(LatexCompileStatus.Cancelled);
        await WaitUntil(() => compiler.Calls.Count == 2);
        compiler.Calls[1].Complete(LatexCompileStatus.Succeeded);
        await WaitUntil(() => completed.Count == 1);

        Assert.Same(compiler.Calls[1].Result, completed[0]);
        Assert.Same(completed[0], build.LastResult);
        await WaitUntil(() => !build.IsBuilding);
    }

    [Fact]
    public async Task Opening_an_included_file_compiles_and_watches_the_root_project()
    {
        using var temp = new TempDirectory();
        string project = Path.Combine(LatexTestData.CopyFixtures(temp), "project");
        var time = new FakeTimeProvider();
        var compiler = new FakeCompiler();
        var watcher = new FakeWatcher();
        await using var service = new LatexBuildService(compiler, watcher, new LatexBuildOptions { Debounce = TimeSpan.FromMilliseconds(500) }, time);

        using ILatexBuild build = service.Open(Path.Combine(project, "chapters", "intro.tex"));

        Assert.Equal(Path.Combine(project, "main.tex"), build.Root.RootPath);
        Assert.Equal(LatexRootSource.IncludingDocument, build.Root.Source);
        Assert.Equal(
            new[] { "main.tex", Path.Combine("chapters", "intro.tex"), Path.Combine("chapters", "results.tex"), "refs.bib" }.Order(),
            watcher.Watched.Select(p => Path.GetRelativePath(project, p)).Order());

        watcher.Change(Path.Combine(project, "refs.bib"));
        time.Advance(TimeSpan.FromMilliseconds(500));
        await WaitUntil(() => compiler.Calls.Count == 1);
        Assert.Equal(Path.Combine(project, "main.tex"), compiler.Calls[0].Root);
    }

    [Fact]
    public async Task Watched_files_follow_the_dependencies_of_the_latest_compile()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(temp.File("main.tex"), "\\documentclass{article}\n\\input{a}\n");
        File.WriteAllText(temp.File("a.tex"), "a");
        File.WriteAllText(temp.File("b.tex"), "b");
        var compiler = new FakeCompiler();
        var watcher = new FakeWatcher();
        await using var service = new LatexBuildService(compiler, watcher, timeProvider: new FakeTimeProvider());
        using ILatexBuild build = service.Open(temp.File("main.tex"));
        Assert.Contains(temp.File("a.tex"), watcher.Watched);

        build.RequestBuild(LatexBuildTrigger.Manual);
        await WaitUntil(() => compiler.Calls.Count == 1);
        compiler.Calls[0].Complete(LatexCompileStatus.Succeeded, [temp.File("main.tex"), temp.File("b.tex")]);
        await WaitUntil(() => build.LastResult is not null);

        Assert.Equal(new[] { temp.File("b.tex"), temp.File("main.tex") }, watcher.Watched.Order());
    }

    [Fact]
    public async Task Documents_of_one_project_share_its_builds()
    {
        using var temp = new TempDirectory();
        string project = Path.Combine(LatexTestData.CopyFixtures(temp), "project");
        var compiler = new FakeCompiler();
        await using var service = new LatexBuildService(compiler, new FakeWatcher(), timeProvider: new FakeTimeProvider());
        using ILatexBuild intro = service.Open(Path.Combine(project, "chapters", "intro.tex"));
        using ILatexBuild results = service.Open(Path.Combine(project, "chapters", "results.tex"));
        int introCompleted = 0;
        int resultsCompleted = 0;
        intro.Completed += (_, _) => Interlocked.Increment(ref introCompleted);
        results.Completed += (_, _) => Interlocked.Increment(ref resultsCompleted);

        results.RequestBuild(LatexBuildTrigger.Manual);
        await WaitUntil(() => compiler.Calls.Count == 1);
        compiler.Calls[0].Complete(LatexCompileStatus.Succeeded);

        await WaitUntil(() => introCompleted == 1 && resultsCompleted == 1);
        Assert.Single(compiler.Calls);
        Assert.Same(intro.LastResult, results.LastResult);
    }

    [Fact]
    public async Task Closing_the_last_document_cancels_its_compile_and_stops_watching()
    {
        using var temp = new TempDirectory();
        string latex = LatexTestData.CopyFixtures(temp);
        var compiler = new FakeCompiler();
        var watcher = new FakeWatcher();
        await using var service = new LatexBuildService(compiler, watcher, timeProvider: new FakeTimeProvider());
        ILatexBuild build = service.Open(Path.Combine(latex, "simple.tex"));
        build.RequestBuild(LatexBuildTrigger.Manual);
        await WaitUntil(() => compiler.Calls.Count == 1);

        build.Dispose();

        Assert.True(compiler.Calls[0].Token.IsCancellationRequested);
        Assert.Empty(watcher.Watched);
        build.RequestBuild(LatexBuildTrigger.Manual); // ignored after dispose
        compiler.Calls[0].Complete(LatexCompileStatus.Cancelled);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Single(compiler.Calls);
    }

    [Fact]
    public async Task Saving_re_detects_the_root_when_the_magic_comment_changes()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(temp.File("part.tex"), "% !TEX root = one.tex\n\\section{x}\n");
        File.WriteAllText(temp.File("one.tex"), "\\documentclass{article}\n");
        File.WriteAllText(temp.File("two.tex"), "\\documentclass{article}\n");
        var compiler = new FakeCompiler();
        var time = new FakeTimeProvider();
        await using var service = new LatexBuildService(compiler, new FakeWatcher(), new LatexBuildOptions { Debounce = TimeSpan.FromMilliseconds(100) }, time);
        using ILatexBuild build = service.Open(temp.File("part.tex"));
        Assert.Equal(temp.File("one.tex"), build.Root.RootPath);

        File.WriteAllText(temp.File("part.tex"), "% !TEX root = two.tex\n\\section{x}\n");
        build.RequestBuild(LatexBuildTrigger.Saved);
        time.Advance(TimeSpan.FromMilliseconds(100));

        await WaitUntil(() => compiler.Calls.Count == 1);
        Assert.Equal(temp.File("two.tex"), build.Root.RootPath);
        Assert.Equal(temp.File("two.tex"), compiler.Calls[0].Root);
    }

    [Fact]
    public async Task A_save_reads_nothing_on_the_callers_thread_and_a_manual_build_after_it_uses_the_new_root()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(temp.File("part.tex"), "% !TEX root = one.tex\n");
        File.WriteAllText(temp.File("one.tex"), "\\documentclass{article}\n");
        File.WriteAllText(temp.File("two.tex"), "\\documentclass{article}\n");
        var compiler = new FakeCompiler();
        await using var service = new LatexBuildService(compiler, new FakeWatcher(), timeProvider: new FakeTimeProvider());
        using ILatexBuild build = service.Open(temp.File("part.tex"));
        File.WriteAllText(temp.File("part.tex"), "% !TEX root = two.tex\n");

        build.RequestBuild(LatexBuildTrigger.Saved);
        Assert.Equal(temp.File("one.tex"), build.Root.RootPath); // looked for only when the build starts

        build.RequestBuild(LatexBuildTrigger.Manual);
        await WaitUntil(() => compiler.Calls.Count == 1);
        Assert.Equal(temp.File("two.tex"), compiler.Calls[0].Root);
        Assert.Equal(temp.File("two.tex"), build.Root.RootPath);
        Assert.Equal([temp.File("two.tex")], service.OpenRootPaths());
    }

    [Fact]
    public async Task Hashing_a_projects_files_holds_no_lock_a_caller_needs()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(temp.File("one.tex"), "\\documentclass{article}\n");
        File.WriteAllText(temp.File("two.tex"), "\\documentclass{article}\n");
        var compiler = new FakeCompiler();
        var watcher = new FakeWatcher();
        await using var service = new LatexBuildService(compiler, watcher, timeProvider: new FakeTimeProvider());
        using ILatexBuild one = service.Open(temp.File("one.tex"));

        CancellationToken token = TestContext.Current.CancellationToken;
        using var release = new ManualResetEventSlim();
        using var entered = new ManualResetEventSlim();
        watcher.BeforeWatch = path =>
        {
            entered.Set();
            release.Wait(Wait, token);
        };
        Task<ILatexBuild> opening = Task.Run(() => service.Open(temp.File("two.tex")), token);
        try
        {
            Assert.True(entered.Wait(Wait, TestContext.Current.CancellationToken));
            Task caller = Task.Run(() =>
            {
                Assert.Equal(2, service.OpenRootPaths().Count);
                one.RequestBuild(LatexBuildTrigger.Saved);
                one.RequestBuild(LatexBuildTrigger.Manual);
            }, token);
            await caller.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.False(opening.IsCompleted);
        }
        finally
        {
            release.Set();
        }

        using ILatexBuild two = await opening;
        Assert.Contains(temp.File("two.tex"), watcher.Watched);
    }

    [Fact]
    public async Task The_real_dependency_watcher_reports_a_content_change()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(temp.File("refs.bib"), "@book{a,}");
        await using var watcher = new FileChangeMonitorDependencyWatcher();
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using IDisposable handle = watcher.Watch(temp.File("refs.bib"), () => changed.TrySetResult());

        // At once, before the monitor's first look: the watcher hashed the file when asked, so this is still a change.
        File.WriteAllText(temp.File("refs.bib"), "@book{a,}\n@book{b,}");

        await changed.Task.WaitAsync(Wait, TestContext.Current.CancellationToken);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        DateTime deadline = DateTime.UtcNow + Wait;
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "condition not reached in time");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    private sealed class FakeCompiler : ILatexCompiler
    {
        private readonly List<Call> _calls = [];

        public IReadOnlyList<Call> Calls
        {
            get
            {
                lock (_calls)
                {
                    return [.. _calls];
                }
            }
        }

        public string BuildDirectoryFor(string rootPath) => Path.Combine(Path.GetTempPath(), "fake-build");

        public Task<LatexCompileResult> CompileAsync(string rootPath, IProgress<LatexCompileProgress>? progress, CancellationToken cancellationToken)
        {
            var call = new Call(rootPath, cancellationToken);
            lock (_calls)
            {
                _calls.Add(call);
            }

            return call.Task;
        }

        public sealed class Call(string root, CancellationToken token)
        {
            private readonly TaskCompletionSource<LatexCompileResult> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public string Root { get; } = root;

            public CancellationToken Token { get; } = token;

            public Task<LatexCompileResult> Task => _done.Task;

            public LatexCompileResult? Result { get; private set; }

            public void Complete(LatexCompileStatus status, IReadOnlyList<string>? dependencies = null)
            {
                Result = new LatexCompileResult(status, Root, "out", status == LatexCompileStatus.Succeeded ? "x.pdf" : null, null, status.ToString(),
                    [], null, [], dependencies ?? [Root], 0, 0, new LatexCompileTimings(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero));
                _done.SetResult(Result);
            }
        }
    }

    private sealed class FakeWatcher : ILatexDependencyWatcher
    {
        private readonly Dictionary<string, List<Action>> _watches = new(StringComparer.OrdinalIgnoreCase);

        public string[] Watched
        {
            get
            {
                lock (_watches)
                {
                    return [.. _watches.Where(w => w.Value.Count > 0).Select(w => w.Key)];
                }
            }
        }

        public Action<string>? BeforeWatch { get; set; }

        public IDisposable Watch(string path, Action onChanged)
        {
            BeforeWatch?.Invoke(path);
            lock (_watches)
            {
                if (!_watches.TryGetValue(path, out List<Action>? list))
                {
                    _watches[path] = list = [];
                }

                list.Add(onChanged);
            }

            return new Unwatch(() =>
            {
                lock (_watches)
                {
                    _watches[path].Remove(onChanged);
                }
            });
        }

        public void Change(string path)
        {
            Action[] targets;
            lock (_watches)
            {
                targets = _watches.TryGetValue(path, out List<Action>? list) ? [.. list] : [];
            }

            Assert.NotEmpty(targets);
            foreach (Action target in targets)
            {
                target();
            }
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private sealed class Unwatch(Action action) : IDisposable
        {
            public void Dispose() => action();
        }
    }
}
