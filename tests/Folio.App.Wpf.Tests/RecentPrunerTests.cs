using System.IO;
using Folio.App.Wpf.Services;
using Folio.Core.Paths;
using Folio.Core.Recent;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

using Folio.App.Wpf.Tests.Infrastructure;

namespace Folio.App.Wpf.Tests;

/// <summary>Startup pruning of the recent list (folio-72m.21, ADR 0182). Touches only a temp data directory.</summary>
public sealed class RecentPrunerTests(WpfUiThread ui) : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "folio-wpf-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best effort: a leftover temp folder must not fail a test.
        }
    }

    private RecentStore CreateStore(RecentExistenceCheck check) =>
        new(AppPaths.Resolve(_dir, _ => null, _ => _dir), new RecentStoreOptions { ExistenceCheck = check });

    [Fact]
    public Task Pruning_removes_missing_entries_and_does_not_run_its_checks_on_the_calling_thread() => ui.RunAsync(async () =>
    {
        // The caller is the (dedicated) test UI thread, as in the shell. A pool-thread caller made this test racy: the
        // prune's Task.Run can pick up that same pool thread once it is free (seen on CI: checks on threads [4, 4]).
        int callerThread = Environment.CurrentManagedThreadId;
        var checkThreads = new System.Collections.Concurrent.ConcurrentBag<int>();
        Task<bool> Check(string path, RecentKind kind, CancellationToken ct)
        {
            checkThreads.Add(Environment.CurrentManagedThreadId);
            return Task.FromResult(!path.EndsWith("gone.md", StringComparison.OrdinalIgnoreCase));
        }

        using RecentStore store = CreateStore(Check);
        store.AddFile(@"C:\Docs\keep.md");
        store.AddFile(@"C:\Docs\gone.md");

        int removed = await RecentPruner.StartAsync(store, NullLogger.Instance, TestContext.Current.CancellationToken);

        Assert.Equal(1, removed);
        Assert.Equal([@"C:\Docs\keep.md"], store.Files.Select(f => f.Path));
        Assert.NotEmpty(checkThreads);
        Assert.DoesNotContain(callerThread, checkThreads);
    });

    [Fact]
    public async Task Starting_the_prune_returns_before_a_slow_check_finishes()
    {
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<bool> Check(string path, RecentKind kind, CancellationToken ct)
        {
            started.TrySetResult();
            return release.Task;
        }

        using RecentStore store = CreateStore(Check);
        store.AddFile(@"C:\Docs\slow.md");

        Task<int> prune = RecentPruner.StartAsync(store, NullLogger.Instance, TestContext.Current.CancellationToken);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.False(prune.IsCompleted); // the caller got control back while the check is still out
        release.SetResult(false);
        Assert.Equal(1, await prune.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Cancelling_or_disposing_the_store_ends_the_prune_without_a_fault()
    {
        var never = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<bool> Check(string path, RecentKind kind, CancellationToken ct)
        {
            started.TrySetResult();
            return never.Task;
        }

        using var cancel = new CancellationTokenSource();
        using RecentStore store = CreateStore(Check);
        store.AddFile(@"C:\Docs\slow.md");
        Task<int> prune = RecentPruner.StartAsync(store, NullLogger.Instance, cancel.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        await cancel.CancelAsync();

        Assert.Equal(0, await prune.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        never.SetResult(true);
        Assert.Equal([@"C:\Docs\slow.md"], store.Files.Select(f => f.Path));
    }
}
