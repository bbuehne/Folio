using System.Diagnostics;
using Folio.Core.Ipc;
using Xunit;
using static Folio.Core.Tests.Ipc.IpcTestSupport;

namespace Folio.Core.Tests.Ipc;

/// <summary>Runs alone (no parallel tests): it caps the process's thread pool while it runs.</summary>
[CollectionDefinition(nameof(PipeConnectThreadPoolTests), DisableParallelization = true)]
public sealed class PipeConnectThreadPoolCollection;

/// <summary>
/// folio-n1f: connect retry loops (the single-instance election) must not take the thread pool away from other work.
/// <c>NamedPipeClientStream.ConnectAsync</c> blocks one pool thread for an attempt's whole timeout and queues each new
/// attempt on that same thread's local queue, so a retry loop kept its thread for good. With as many loops as pool
/// threads, and attempts completing every second so the pool saw no starvation and added no thread, nothing in the global
/// queue ran. In CI run 49157767618 that was the in-process primary's accept loop: a losing primary missed its 10 s
/// deadline. On a 4-core runner the pool does not grow past its loops in time; here the pool is capped at its current
/// size so the test means the same on any machine.
/// </summary>
[Collection(nameof(PipeConnectThreadPoolTests))]
public sealed class PipeConnectThreadPoolTests
{
    private static readonly TimeSpan ProbeLimit = TimeSpan.FromSeconds(3);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Connect_retry_loops_leave_the_thread_pool_free_for_other_work()
    {
        ThreadPool.GetMinThreads(out int minWorkers, out _);
        ThreadPool.GetMaxThreads(out int maxWorkers, out int maxIo);
        int cap = Math.Max(minWorkers, Environment.ProcessorCount);
        Assert.True(ThreadPool.SetMaxThreads(cap, maxIo), "precondition: the pool can be capped");
        string missingPipe = NewIdentity().PipeName; // no server ever creates it
        using var stop = new CancellationTokenSource();
        Task[] retrying = [];
        try
        {
            // More loops than the pool has threads (threads above a fresh cap retire only when idle).
            int loops = Math.Max(ThreadPool.ThreadCount, cap) + 4;
            retrying = [.. Enumerable.Range(0, loops).Select(_ => Task.Run(() => RetryUntilStoppedAsync(missingPipe, stop.Token), CancellationToken.None))];

            // Timing and stopping happen on a thread of its own: if the loops held the pool, no pool callback (a timer, an
            // await) would ever run to end them.
            TimeSpan? latency = null;
            var probe = new Thread(() =>
            {
                Thread.Sleep(TimeSpan.FromSeconds(1.5));
                using var ran = new ManualResetEventSlim(false);
                var queuedAt = Stopwatch.StartNew();
                // A plain work item in the global queue, where the pipe server's I/O continuations go.
                ThreadPool.UnsafeQueueUserWorkItem(_ => ran.Set(), null);
                if (ran.Wait(ProbeLimit))
                {
                    latency = queuedAt.Elapsed;
                }

                stop.Cancel();
            })
            { IsBackground = true, Name = "folio-n1f probe" };
            probe.Start();
            probe.Join();

            // The bug starved the global queue: before the fix the item never ran within the probe limit (3 of 3 runs; 11 s on
            // CI). With the fix each loop holds a thread for one 50 ms slice at a time, so the wait is bounded by about
            // loops x 50 ms / threads (0.4 s here) plus a loaded runner's slack: 1.34 s on CI run 49989038897. A fixed 1 s bound
            // measured the runner, not the starvation; running within the probe limit is what tells the two apart.
            Assert.True(latency is not null,
                $"A queued work item waited {(latency is { } l ? $"{l.TotalMilliseconds:F0} ms" : $"more than {ProbeLimit.TotalSeconds} s")} behind {loops} connect retry loops on {cap} pool threads.");
        }
        finally
        {
            stop.Cancel();
            await Task.WhenAll(retrying).WaitAsync(Guard, Ct);
            Assert.True(ThreadPool.SetMaxThreads(maxWorkers, maxIo));
        }
    }

    private static async Task RetryUntilStoppedAsync(string pipeName, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            await using var pipe = CurrentUserPipe.CreateClient(pipeName);
            try
            {
                await CurrentUserPipe.ConnectAsync(pipe, TimeSpan.FromMilliseconds(500), CancellationToken.None);
            }
            catch (TimeoutException)
            {
                // Expected: no server. Retry, as the election does.
            }
        }
    }
}
