using System.IO.Pipes;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Xunit;
using static Folio.Core.Tests.Ipc.IpcTestSupport;

namespace Folio.Core.Tests.Ipc;

public sealed class SingleInstanceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<InstanceLaunch> StartAsync(InstanceIdentity identity, FakeShell shell, SingleInstanceOptions? options = null) =>
        SingleInstance.StartAsync(identity, shell.HandleAsync, options, Ct);

    [Fact]
    public async Task FirstLaunch_IsPrimary_SecondIsClient_AndForwards()
    {
        InstanceIdentity identity = NewIdentity();
        var shell = new FakeShell();

        await using InstanceLaunch primary = await StartAsync(identity, shell);
        await using InstanceLaunch secondary = await StartAsync(identity, new FakeShell());

        Assert.True(primary.IsPrimary);
        Assert.NotNull(primary.Server);
        Assert.Null(primary.Client);
        Assert.False(primary.PreviousPrimaryCrashed);
        Assert.False(secondary.IsPrimary);
        Assert.NotNull(secondary.Client);
        Assert.Equal(ExitCodes.Success, await secondary.ForwardAsync(Launch(paths: @"C:\work\x.md"), Ct));
        Assert.Equal(@"C:\work\x.md", (await shell.NextRequestAsync()).Targets[0].Path);
        await Assert.ThrowsAsync<InvalidOperationException>(() => primary.ForwardAsync(Launch(), Ct));
    }

    [Fact]
    public async Task DifferentDataDirectories_AreIndependentPrimaries()
    {
        await using InstanceLaunch a = await StartAsync(NewIdentity(), new FakeShell());
        await using InstanceLaunch b = await StartAsync(NewIdentity(), new FakeShell());

        Assert.True(a.IsPrimary);
        Assert.True(b.IsPrimary);
    }

    [Fact]
    public async Task SimultaneousLaunches_InProcess_YieldExactlyOnePrimary()
    {
        const int launches = 12;
        InstanceIdentity identity = NewIdentity();
        var shell = new FakeShell();
        using var gate = new ManualResetEventSlim(false);

        Task<InstanceLaunch>[] starts = Enumerable.Range(0, launches)
            .Select(_ => Task.Factory.StartNew(
                () =>
                {
                    gate.Wait(Ct);
                    return StartAsync(identity, shell);
                },
                Ct,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default).Unwrap())
            .ToArray();
        gate.Set();

        InstanceLaunch[] results = await Task.WhenAll(starts).WaitAsync(Guard, Ct);
        try
        {
            Assert.Single(results, r => r.IsPrimary);

            int[] exits = await Task.WhenAll(results.Where(r => !r.IsPrimary).Select(r => r.ForwardAsync(Launch(), Ct)))
                .WaitAsync(Guard, Ct);
            Assert.All(exits, exit => Assert.Equal(ExitCodes.Success, exit));
            for (int i = 0; i < launches - 1; i++)
            {
                await shell.NextRequestAsync();
            }
        }
        finally
        {
            foreach (InstanceLaunch launch in results.OrderBy(r => r.IsPrimary))
            {
                await launch.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task AfterThePrimaryShutsDown_TheNextLaunchBecomesPrimary()
    {
        InstanceIdentity identity = NewIdentity();

        InstanceLaunch first = await StartAsync(identity, new FakeShell());
        Assert.True(first.IsPrimary);
        await first.DisposeAsync();

        await using InstanceLaunch second = await StartAsync(identity, new FakeShell());
        Assert.True(second.IsPrimary);
    }

    [Fact]
    public async Task MutexHeldWithoutAPipe_TimesOutAsInstanceUnavailable()
    {
        // A primary that owns the mutex but never serves the pipe (hung during startup).
        InstanceIdentity identity = NewIdentity();
        using var release = new ManualResetEventSlim(false);
        using var acquired = new ManualResetEventSlim(false);
        var holder = new Thread(() =>
        {
            using var mutex = new Mutex(false, identity.MutexName, new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = true });
            mutex.WaitOne();
            acquired.Set();
            release.Wait();
            mutex.ReleaseMutex();
        });
        holder.Start();
        try
        {
            Assert.True(acquired.Wait(Guard, Ct));
            var options = new SingleInstanceOptions
            {
                StartupTimeout = TimeSpan.FromMilliseconds(500),
                ConnectAttemptTimeout = TimeSpan.FromMilliseconds(100),
            };

            await Assert.ThrowsAsync<InstanceUnavailableException>(() => StartAsync(identity, new FakeShell(), options));
        }
        finally
        {
            release.Set();
            holder.Join();
        }

        // Once the holder lets go, a launch becomes the primary.
        await using InstanceLaunch launch = await StartAsync(identity, new FakeShell());
        Assert.True(launch.IsPrimary);
    }

    [Fact]
    public async Task PipeSquattedByANonFolioServer_TimesOutAsInstanceUnavailable()
    {
        InstanceIdentity identity = NewIdentity();
        // A same-user server that never speaks the protocol. Created like Folio's pipe, so the owner check passes on an
        // elevated runner too (PipeOptions.CurrentUserOnly would make BUILTIN\Administrators the owner there).
        await using NamedPipeServerStream squatter = CurrentUserPipe.CreateServer(identity.PipeName, firstInstance: true, maxNumberOfServerInstances: 1);
        var options = new SingleInstanceOptions
        {
            StartupTimeout = TimeSpan.FromMilliseconds(500),
            ConnectAttemptTimeout = TimeSpan.FromMilliseconds(100),
            ResponseTimeout = TimeSpan.FromMilliseconds(100),
        };

        await Assert.ThrowsAsync<InstanceUnavailableException>(() => StartAsync(identity, new FakeShell(), options));
    }

    [Fact]
    public async Task Cancellation_StopsTheStartupLoop()
    {
        InstanceIdentity identity = NewIdentity();
        await using NamedPipeServerStream squatter = CurrentUserPipe.CreateServer(identity.PipeName, firstInstance: true, maxNumberOfServerInstances: 1);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cts.CancelAfter(TimeSpan.FromMilliseconds(200));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            SingleInstance.StartAsync(identity, new FakeShell().HandleAsync, new SingleInstanceOptions { StartupTimeout = Guard }, cts.Token));
    }
}
