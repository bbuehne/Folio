using Folio.Core.Documents;
using Xunit;

namespace Folio.Core.Tests.Documents;

/// <summary>Runs alone (no parallel tests): it caps the process's thread pool and blocks every pool thread while it runs.</summary>
[CollectionDefinition(nameof(DocumentLoadThreadPoolTests), DisableParallelization = true)]
public sealed class DocumentLoadThreadPoolCollection;

/// <summary>
/// folio-jj3 (ADR 0832 amendment): <see cref="DocumentFile.LoadAsync"/> read on an asynchronous handle, so the file stayed open
/// until a free thread-pool thread ran each read completion and the close after it; under load that was over a second, and an
/// agent's save by rename-over was refused all that time (ADR 0375). The load now opens, reads and closes in one stretch on a
/// thread of its own, so a busy pool can neither keep the file open nor hold up the load.
/// </summary>
[Collection(nameof(DocumentLoadThreadPoolTests))]
public sealed class DocumentLoadThreadPoolTests
{
    private const int Size = 4 * 1024 * 1024;

    /// <summary>Upper bound for every wait in the test, so a broken pool cannot hang the run.</summary>
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task With_every_pool_thread_busy_a_load_still_reads_and_lets_go_of_the_file_and_the_agents_rename_over_succeeds()
    {
        using var temp = new TempDirectory();
        string path = temp.File("doc.md");
        string next = temp.File("doc.md.tmp");
        byte[] before = Content('a');
        byte[] after = Content('b');
        await File.WriteAllBytesAsync(path, before, Ct);
        await File.WriteAllBytesAsync(next, after, Ct);

        ThreadPool.GetMinThreads(out int minWorkers, out _);
        ThreadPool.GetMaxThreads(out int maxWorkers, out int maxIo);
        int cap = Math.Max(minWorkers, Environment.ProcessorCount);
        // Not disposed: the blockers queued below may start after this test has ended (they are still queued when the pool is
        // released), and Wait on a disposed event throws on a pool thread, which kills the test host (folio-qrb). Once Set, a late
        // blocker returns at once; one undisposed event per run is the cost.
        var release = new ManualResetEventSlim(false);
        bool poolFull = false;
        bool firstLoadDone = false;
        bool secondLoadDone = false;
        DocumentLoadResult? first = null;
        DocumentLoadResult? second = null;
        Exception? refused = null;
        bool stillFull = false;
        try
        {
            // Every pool thread blocked, with work still queued: the pool's state under heavy load, made certain. The cap keeps
            // the pool from adding threads for the queued work while the test runs.
            Assert.True(ThreadPool.SetMaxThreads(cap, maxIo), "precondition: the pool can be capped");
            int blockers = Math.Max(ThreadPool.ThreadCount, cap) + 4;
            for (int i = 0; i < blockers; i++)
            {
                ThreadPool.UnsafeQueueUserWorkItem(_ => release.Wait(Guard * 4), null); // outlasts every wait below
            }

            // The agent and the loads run on a thread of their own: no pool thread is free to run anything.
            var agent = new Thread(() =>
            {
                poolFull = WaitUntil(() => ThreadPool.PendingWorkItemCount > 0, Guard);
                if (!poolFull)
                {
                    return;
                }

                // Before the fix the first read completion waited for a pool thread with the file open, so this load never
                // finished (and the file stayed open) until the pool was released.
                Task<DocumentLoadResult> load = DocumentFile.LoadAsync(path, cancellationToken: CancellationToken.None);
                firstLoadDone = load.Wait(Guard);
                first = firstLoadDone ? load.Result : null;
                if (!firstLoadDone)
                {
                    return;
                }

                try
                {
                    File.Move(next, path, overwrite: true); // one attempt: the agent's save right after the load
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    refused = e;
                }

                Task<DocumentLoadResult> reload = DocumentFile.LoadAsync(path, cancellationToken: CancellationToken.None);
                secondLoadDone = reload.Wait(Guard);
                second = secondLoadDone ? reload.Result : null;
                stillFull = ThreadPool.PendingWorkItemCount > 0;
            })
            { IsBackground = true, Name = "folio-jj3 agent" };
            agent.Start();
            Assert.True(agent.Join(Guard * 4), "the agent thread finished");
        }
        finally
        {
            release.Set();
            Assert.True(ThreadPool.SetMaxThreads(maxWorkers, maxIo));
        }

        Assert.True(poolFull, "precondition: every pool thread was busy with work still queued");
        Assert.True(firstLoadDone, $"A load did not finish within {Guard.TotalSeconds} s while every pool thread was busy: it waited for the pool, with the file open.");
        Assert.True(refused is null, $"The agent's rename-over right after the load was refused: {refused?.Message}");
        Assert.True(secondLoadDone, "The reload after the agent's save finished while every pool thread was busy.");
        Assert.True(stillFull, "precondition: the pool was still fully busy when both loads had finished");

        Assert.Equal(DocumentLoadStatus.Loaded, first!.Status);
        Assert.Equal(before, first.Bytes!.Value.ToArray());
        Assert.Equal(DocumentLoadStatus.Loaded, second!.Status);
        Assert.Equal(after, second.Bytes!.Value.ToArray());
        Assert.False(File.Exists(next));
    }

    private static byte[] Content(char fill)
    {
        byte[] bytes = new byte[Size];
        Array.Fill(bytes, (byte)fill);
        for (int i = 79; i < bytes.Length; i += 80)
        {
            bytes[i] = (byte)'\n';
        }

        return bytes;
    }

    private static bool WaitUntil(Func<bool> condition, TimeSpan limit)
    {
        DateTime end = DateTime.UtcNow + limit;
        while (!condition())
        {
            if (DateTime.UtcNow > end)
            {
                return false;
            }

            Thread.Sleep(10);
        }

        return true;
    }
}
