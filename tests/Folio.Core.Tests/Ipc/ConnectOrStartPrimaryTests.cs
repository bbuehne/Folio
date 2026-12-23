using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Xunit;
using static Folio.Core.Tests.Ipc.IpcTestSupport;

namespace Folio.Core.Tests.Ipc;

/// <summary>
/// <see cref="SingleInstance.ConnectOrStartPrimaryAsync"/> (ADR 0150): a <c>--wait</c> launch never becomes the
/// primary; it starts one when none runs and connects to whichever primary wins. The "started process" here is an
/// in-process primary (<see cref="InProcessPrimary"/>); the real background Folio.exe is covered by the UI tests.
/// </summary>
public sealed class ConnectOrStartPrimaryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task WithAPrimaryRunning_ConnectsWithoutStartingOne()
    {
        InstanceIdentity identity = NewIdentity();
        var shell = new FakeShell();
        await using InstanceLaunch primary = await SingleInstance.StartAsync(identity, shell.HandleAsync, null, Ct);
        int starts = 0;

        await using InstanceLaunch launch = await SingleInstance.ConnectOrStartPrimaryAsync(
            identity, () => { starts++; throw new InvalidOperationException("must not start"); }, null, Ct);

        Assert.False(launch.IsPrimary);
        Assert.Equal(0, starts);
        Assert.Equal(Environment.ProcessId, launch.Client!.ServerProcessId);
        Assert.Equal(ExitCodes.Success, await launch.ForwardAsync(Launch(paths: Native(@"C:\work\x.md")), Ct));
        Assert.Equal(Native(@"C:\work\x.md"), (await shell.NextRequestAsync()).Targets[0].Path);
    }

    [Fact]
    public async Task WithNoPrimary_StartsOneOnce_ConnectsToIt_AndAWaitCompletesWhileThePrimaryKeepsRunning()
    {
        InstanceIdentity identity = NewIdentity();
        var shell = new FakeShell();
        InProcessPrimary? started = null;
        int starts = 0;

        await using (InstanceLaunch launch = await SingleInstance.ConnectOrStartPrimaryAsync(
            identity,
            () =>
            {
                starts++;
                started = InProcessPrimary.Start(identity, shell);
                return started;
            },
            null,
            Ct))
        {
            Assert.False(launch.IsPrimary);
            Assert.Equal(1, starts);
            Task<int> forward = launch.ForwardAsync(Launch(wait: true), Ct);
            OpenRequest request = await shell.NextRequestAsync();
            Assert.False(forward.IsCompleted, "--wait blocks until the request's documents are closed");
            request.Completion!.Complete();
            Assert.Equal(ExitCodes.Success, await forward.WaitAsync(Guard, Ct));
        }

        Assert.True(started!.Disposed, "the handle to the started process is released once connected");
        InstanceLaunch primary = await started.Launch;
        Assert.True(primary.IsPrimary);
        Assert.True(PrimaryMutex.Exists(identity.MutexName), "the started primary keeps running after the wait completed");

        // A later launch joins the same primary.
        await using InstanceLaunch later = await SingleInstance.StartAsync(identity, new FakeShell().HandleAsync, null, Ct);
        Assert.False(later.IsPrimary);
        await primary.DisposeAsync();
    }

    [Fact]
    public async Task ConcurrentWaitingLaunches_ShareOnePrimary()
    {
        const int launches = 6;
        InstanceIdentity identity = NewIdentity();
        var shell = new FakeShell();
        var startedPrimaries = new List<InProcessPrimary>();
        using var gate = new ManualResetEventSlim(false);

        Task<InstanceLaunch>[] connects = Enumerable.Range(0, launches)
            .Select(_ => Task.Factory.StartNew(
                () =>
                {
                    gate.Wait(Ct);
                    return SingleInstance.ConnectOrStartPrimaryAsync(
                        identity,
                        () =>
                        {
                            InProcessPrimary p = InProcessPrimary.Start(identity, shell);
                            lock (startedPrimaries)
                            {
                                startedPrimaries.Add(p);
                            }

                            return p;
                        },
                        null,
                        Ct);
                },
                Ct,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default).Unwrap())
            .ToArray();
        gate.Set();

        InstanceLaunch[] clients = await Task.WhenAll(connects).WaitAsync(Guard, Ct);
        InstanceLaunch[] started = await Task.WhenAll(startedPrimaries.Select(p => p.Launch)).WaitAsync(Guard, Ct);
        try
        {
            Assert.All(clients, c => Assert.False(c.IsPrimary));
            Assert.NotEmpty(started);
            // Of all the primaries the launches started, exactly one won the election; the rest became clients.
            Assert.Single(started, s => s.IsPrimary);
            Assert.All(await Task.WhenAll(clients.Select(c => c.ForwardAsync(Launch(), Ct))), code => Assert.Equal(ExitCodes.Success, code));
            for (int i = 0; i < launches; i++)
            {
                await shell.NextRequestAsync();
            }
        }
        finally
        {
            foreach (InstanceLaunch launch in clients.Concat(started.OrderBy(s => s.IsPrimary)))
            {
                await launch.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task AStartedProcessThatEndsWithNoPrimary_FailsFastAsInstanceUnavailable()
    {
        InstanceIdentity identity = NewIdentity();
        var dead = new ExitedProcess(exitCode: 1);
        var options = new SingleInstanceOptions { StartedPrimaryTimeout = Guard };
        DateTime before = DateTime.UtcNow;

        InstanceUnavailableException ex = await Assert.ThrowsAsync<InstanceUnavailableException>(
            () => SingleInstance.ConnectOrStartPrimaryAsync(identity, () => dead, options, Ct));

        Assert.Contains("exited with code 1", ex.Message, StringComparison.Ordinal);
        Assert.True(DateTime.UtcNow - before < TimeSpan.FromSeconds(10), "must not wait for the whole deadline");
        Assert.True(dead.Disposed);
    }

    [Fact]
    public async Task AStartedProcessThatNeverServes_TimesOutAsInstanceUnavailable()
    {
        InstanceIdentity identity = NewIdentity();
        var hung = new HungProcess(identity.MutexName);
        var options = new SingleInstanceOptions
        {
            StartedPrimaryTimeout = TimeSpan.FromSeconds(2),
            ConnectAttemptTimeout = TimeSpan.FromMilliseconds(200),
        };
        try
        {
            await Assert.ThrowsAsync<InstanceUnavailableException>(
                () => SingleInstance.ConnectOrStartPrimaryAsync(identity, () => hung.Start(), options, Ct));
        }
        finally
        {
            hung.Release();
        }
    }

    [Fact]
    public async Task AFailureToStart_Propagates()
    {
        InstanceIdentity identity = NewIdentity();
        await Assert.ThrowsAsync<System.ComponentModel.Win32Exception>(
            () => SingleInstance.ConnectOrStartPrimaryAsync(identity, () => throw new System.ComponentModel.Win32Exception(2), null, Ct));
    }

    [Fact]
    public async Task Cancellation_StopsTheAttempt()
    {
        InstanceIdentity identity = NewIdentity();
        var hung = new HungProcess(identity.MutexName);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cancel.CancelAfter(TimeSpan.FromMilliseconds(300));
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => SingleInstance.ConnectOrStartPrimaryAsync(identity, () => hung.Start(), null, cancel.Token));
        }
        finally
        {
            hung.Release();
        }
    }

    [Fact]
    public async Task CancellingAWaitingForward_Throws_AndThePrimaryStopsTrackingTheRequest()
    {
        // What Ctrl+C does in a waiting launch (exit 6, ADR 0150): the wait ends, the documents stay with the primary.
        // The cancel races the server's ack on purpose: before the ack (the ack write fails) or after it (the
        // disconnect watch sees the pipe close), the primary must learn that the client is gone.
        InstanceIdentity identity = NewIdentity();
        var shell = new FakeShell();
        await using InstanceLaunch primary = await SingleInstance.StartAsync(identity, shell.HandleAsync, null, Ct);
        await using InstanceLaunch launch = await SingleInstance.ConnectOrStartPrimaryAsync(
            identity, () => throw new InvalidOperationException("must not start"), null, Ct);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        Task<int> forward = launch.ForwardAsync(Launch(wait: true), cancel.Token);
        OpenRequest request = await shell.NextRequestAsync();
        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenRegistration registration = request.ClientDisconnected.Register(() => disconnected.TrySetResult());
        cancel.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => forward.WaitAsync(Guard, Ct));
        await launch.DisposeAsync(); // the process exiting closes the pipe
        await disconnected.Task.WaitAsync(Guard, Ct);
        Assert.False(request.Completion!.IsCompleted);
    }

    [Fact]
    public void Mutex_Exists_OnlyWhileSomeoneHoldsIt()
    {
        InstanceIdentity identity = NewIdentity();
        Assert.False(PrimaryMutex.Exists(identity.MutexName));
        using (PrimaryMutex? owner = PrimaryMutex.TryAcquire(identity.MutexName))
        {
            Assert.NotNull(owner);
            Assert.True(PrimaryMutex.Exists(identity.MutexName));
            Assert.False(owner.WasAbandoned);
        }

        Assert.False(PrimaryMutex.Exists(identity.MutexName));
    }

    /// <summary>A primary started on a worker thread as if it were a separate process.</summary>
    private sealed class InProcessPrimary : IStartedPrimary
    {
        private InProcessPrimary(Task<InstanceLaunch> launch)
        {
            Launch = launch;
        }

        public Task<InstanceLaunch> Launch { get; }

        public bool Disposed { get; private set; }

        public int ProcessId => Environment.ProcessId;

        // Like the real background primary: it stays up (as primary) or ends once it has lost the election.
        public bool HasExited => Launch.IsCompleted && !Launch.Result.IsPrimary;

        public int ExitCode => 0;

        public static InProcessPrimary Start(InstanceIdentity identity, FakeShell shell) =>
            new(Task.Run(() => SingleInstance.StartAsync(identity, shell.HandleAsync, null, CancellationToken.None)));

        public void Dispose() => Disposed = true;
    }

    private sealed class ExitedProcess(int exitCode) : IStartedPrimary
    {
        public bool Disposed { get; private set; }

        public int ProcessId => 4242;

        public bool HasExited => true;

        public int ExitCode => exitCode;

        public void Dispose() => Disposed = true;
    }

    /// <summary>A started primary that holds the mutex but never opens its pipe (hung during startup).</summary>
    private sealed class HungProcess(string mutexName) : IStartedPrimary
    {
        private PrimaryMutex? _mutex;

        public int ProcessId => 4343;

        public bool HasExited => false;

        public int ExitCode => 0;

        public HungProcess Start()
        {
            _mutex = PrimaryMutex.TryAcquire(mutexName) ?? throw new InvalidOperationException("The mutex was taken.");
            return this;
        }

        public void Release()
        {
            _mutex?.Dispose();
        }

        public void Dispose()
        {
        }
    }
}
