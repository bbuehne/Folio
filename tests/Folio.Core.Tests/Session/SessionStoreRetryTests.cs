using System.Collections.Concurrent;
using Folio.Core.Documents;
using Folio.Core.Session;
using Xunit;
using static Folio.Core.Tests.Session.SessionAssert;

namespace Folio.Core.Tests.Session;

/// <summary>A background write that could not protect unsaved text is tried again until it works, and its result says so (folio-yzu.3, ADR 0855).</summary>
public sealed class SessionStoreRetryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SessionStoreOptions Options() => new()
    {
        Debounce = TimeSpan.FromHours(1),
        MaxDelay = TimeSpan.FromHours(2),
        RetryDelay = TimeSpan.FromMilliseconds(30),
        MaxRetryDelay = TimeSpan.FromMilliseconds(60),
    };

    private static async Task UntilAsync(Func<bool> condition, string what)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for " + what);
            await Task.Delay(10, Ct);
        }
    }

    [Fact]
    public async Task ABufferThatCouldNotBeWritten_IsTriedAgain_WithoutAnotherChange()
    {
        using var dir = new TempSessionDir();
        TextDocument edited = Edit(await dir.CreateDocumentAsync("a.md", "abc"), "typed ");
        Directory.CreateDirectory(Path.GetDirectoryName(dir.BufferDirectory)!);
        await File.WriteAllTextAsync(dir.BufferDirectory, "in the way", Ct); // the folder cannot be created
        var results = new ConcurrentQueue<SessionFlushResult>();
        using SessionStore store = dir.CreateStore(Options());
        store.WriteCompleted += (_, r) => results.Enqueue(r);

        store.Update(OneWindow(Tab("t", edited, true)));
        SessionFlushResult first = await store.FlushAsync(Ct);
        Assert.True(first.Succeeded); // session.json was written
        Assert.Equal(["t"], first.AtRiskTabIds);
        await UntilAsync(() => results.Count >= 3, "more attempts");
        Assert.Equal([1, 2, 3], results.Take(3).Select(r => r.ConsecutiveFailures));

        File.Delete(dir.BufferDirectory);
        await UntilAsync(() => results.Last().AtRiskTabIds.Count == 0, "a write that works");
        Assert.Equal(0, results.Last().ConsecutiveFailures);
        int done = results.Count;
        await Task.Delay(300, Ct);
        Assert.Equal(done, results.Count); // no more attempts once it worked

        using SessionStore next = dir.CreateStore();
        SameDocument(edited, Assert.IsType<TabRestoreOutcome.DirtyRestored>(SingleTab(await next.RestoreAsync(Ct)).Outcome).Buffer);
    }

    [Fact]
    public async Task ASessionThatCouldNotBeWritten_IsTriedAgain_AndEveryUnsavedTabIsAtRisk()
    {
        using var dir = new TempSessionDir();
        TextDocument edited = Edit(await dir.CreateDocumentAsync("a.md", "abc"), "typed ");
        TextDocument clean = await dir.CreateDocumentAsync("b.md", "b");
        Directory.CreateDirectory(dir.SessionFile); // a folder where the file belongs
        var results = new ConcurrentQueue<SessionFlushResult>();
        using SessionStore store = dir.CreateStore(Options());
        store.WriteCompleted += (_, r) => results.Enqueue(r);

        store.Update(OneWindow(Tab("t", edited, true), Tab("c", clean, false)));
        SessionFlushResult first = await store.FlushAsync(Ct);
        Assert.False(first.Succeeded);
        Assert.Equal(["t"], first.AtRiskTabIds);
        await UntilAsync(() => results.Count >= 2, "another attempt");

        Directory.Delete(dir.SessionFile);
        await UntilAsync(() => results.Last().Succeeded, "a write that works");
        Assert.Empty(results.Last().AtRiskTabIds);
        Assert.True(File.Exists(dir.SessionFile));
    }

    [Fact]
    public async Task ATabOverTheSizeLimit_IsUnprotected_ButNotTriedAgain()
    {
        using var dir = new TempSessionDir();
        TextDocument edited = Edit(await dir.CreateDocumentAsync("a.md", "abc"), "typed ");
        int writes = 0;
        using SessionStore store = dir.CreateStore(new SessionStoreOptions
        {
            Debounce = TimeSpan.FromHours(1), MaxDelay = TimeSpan.FromHours(2), RetryDelay = TimeSpan.FromMilliseconds(20), MaxBufferBytes = 4,
        });
        store.WriteCompleted += (_, _) => Interlocked.Increment(ref writes);
        store.Update(OneWindow(Tab("t", edited, true)));
        SessionFlushResult result = await store.FlushAsync(Ct);
        Assert.Equal(["t"], result.UnprotectedTabIds);
        Assert.Empty(result.AtRiskTabIds);
        await Task.Delay(200, Ct);
        Assert.Equal(1, writes);
    }
}
