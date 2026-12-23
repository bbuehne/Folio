using System.Diagnostics;
using System.Threading.Channels;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Xunit;
using static Folio.Core.Tests.Ipc.IpcTestSupport;

namespace Folio.Core.Tests.Ipc;

/// <summary>
/// Single-instance behaviour across real processes, using tests/Folio.Core.IpcTestHost (copied next to
/// the test assembly). Each test uses a fresh data directory, so it never meets a real Folio.
/// </summary>
public sealed class ProcessSingleInstanceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SimultaneousProcessLaunches_YieldExactlyOnePrimary_AndEveryOtherForwards()
    {
        const int launches = 6;
        string dataDir = NewDataDir();

        var hosts = Enumerable.Range(0, launches).Select(i => HostProcess.Start(dataDir, Native($@"C:\race\{i}.md"))).ToList();
        try
        {
            string[] roles = await Task.WhenAll(hosts.Select(h => h.ReadLineAsync()));
            Assert.Single(roles, r => r == "ROLE primary");
            Assert.Equal(launches - 1, roles.Count(r => r == "ROLE secondary"));

            HostProcess primary = hosts[Array.IndexOf(roles, "ROLE primary")];
            foreach (HostProcess secondary in hosts.Where(h => h != primary))
            {
                Assert.Equal($"FORWARD {ExitCodes.Success}", await secondary.ReadLineAsync());
                Assert.Equal(ExitCodes.Success, await secondary.WaitForExitAsync());
            }

            var opened = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < launches - 1; i++)
            {
                string line = await primary.ReadLineAsync();
                Assert.StartsWith("OPEN ", line, StringComparison.Ordinal);
                opened.Add(line.Split(' ')[3]);
            }

            Assert.Equal(launches - 1, opened.Count);
            await primary.StopAsync();
        }
        finally
        {
            foreach (HostProcess host in hosts)
            {
                host.Dispose();
            }
        }
    }

    [Fact]
    public async Task Wait_PrimaryProcessKilled_ClientReturnsWaitAbortedInsteadOfHanging()
    {
        string dataDir = NewDataDir();
        using HostProcess primary = HostProcess.Start(dataDir, Native(@"C:\unused.md"));
        Assert.Equal("ROLE primary", await primary.ReadLineAsync());

        await using InstanceLaunch launch = await SingleInstance.StartAsync(
            InstanceIdentity.ForCurrentProcess(PathsFor(dataDir)), new FakeShell().HandleAsync, null, Ct);
        Assert.False(launch.IsPrimary);

        // Kill the primary only after the client holds the 'opened' acknowledgement. The host prints
        // OPEN when its handler runs, which is before the acknowledgement is sent, so killing on OPEN
        // alone races: the client then (correctly, ADR 0040) reports InstanceUnavailable (3), because
        // nothing was acknowledged. That race failed CI run 48421772791. ForwardAsync is the two
        // phases below; the wait phase is what this test is about.
        InstanceClient client = launch.Client!;
        await client.SendOpenAsync(Launch(wait: true, paths: Native(@"C:\work\edit.md")), Guard, Ct);
        Assert.StartsWith("OPEN ", await primary.ReadLineAsync(), StringComparison.Ordinal);

        Task<int> waiting = client.WaitForCompletionExitCodeAsync(Ct);
        Assert.False(waiting.IsCompleted);

        primary.Kill();

        Assert.Equal(ExitCodes.WaitAborted, await waiting.WaitAsync(Guard, Ct));
    }

    [Fact]
    public async Task Wait_EndToEndAcrossProcesses_CompletesWhenThePrimaryShellSignals()
    {
        string dataDir = NewDataDir();
        using HostProcess primary = HostProcess.Start(dataDir, Native(@"C:\unused.md"));
        Assert.Equal("ROLE primary", await primary.ReadLineAsync());

        using HostProcess waiter = HostProcess.Start(dataDir, Native(@"C:\work\commit-msg.txt"), wait: true);
        Assert.Equal("ROLE secondary", await waiter.ReadLineAsync());

        string open = await primary.ReadLineAsync();
        string[] parts = open.Split(' ');
        Assert.Equal(["OPEN", parts[1], "wait=true", Native(@"C:\work\commit-msg.txt")], parts);
        Assert.False(waiter.HasExited);

        await primary.WriteLineAsync("complete " + parts[1]);

        Assert.Equal($"FORWARD {ExitCodes.Success}", await waiter.ReadLineAsync());
        Assert.Equal(ExitCodes.Success, await waiter.WaitForExitAsync());
        await primary.StopAsync();
    }

    [Fact]
    public async Task AfterThePrimaryProcessIsKilled_TheNextLaunchBecomesPrimary()
    {
        string dataDir = NewDataDir();
        using (HostProcess crashed = HostProcess.Start(dataDir, Native(@"C:\unused.md")))
        {
            Assert.Equal("ROLE primary", await crashed.ReadLineAsync());
            crashed.Kill();
        }

        await using InstanceLaunch launch = await SingleInstance.StartAsync(
            InstanceIdentity.ForCurrentProcess(PathsFor(dataDir)), new FakeShell().HandleAsync, null, Ct);
        Assert.True(launch.IsPrimary);
    }

    /// <summary>A running Folio.Core.IpcTestHost with line-based stdout.</summary>
    private sealed class HostProcess : IDisposable
    {
        private readonly Process _process;
        private readonly Channel<string> _lines = Channel.CreateUnbounded<string>();

        private HostProcess(Process process)
        {
            _process = process;
            _process.OutputDataReceived += (_, e) =>
            {
                if (e.Data is null)
                {
                    _lines.Writer.TryComplete();
                }
                else
                {
                    _lines.Writer.TryWrite(e.Data);
                }
            };
            _process.BeginOutputReadLine();
        }

        public bool HasExited => _process.HasExited;

        public static HostProcess Start(string dataDir, string target, bool wait = false)
        {
            string exe = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "Folio.Core.IpcTestHost.exe" : "Folio.Core.IpcTestHost");
            var info = new ProcessStartInfo(exe)
            {
                RedirectStandardOutput = true,
                RedirectStandardInput = true,
                RedirectStandardError = false,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            info.ArgumentList.Add(dataDir);
            info.ArgumentList.Add(target);
            if (wait)
            {
                info.ArgumentList.Add("--wait");
            }

            // The host must not inherit an override from the test environment.
            info.Environment.Remove("FOLIO_DATA_DIR");
            return new HostProcess(Process.Start(info) ?? throw new InvalidOperationException("Could not start the IPC test host."));
        }

        public async Task<string> ReadLineAsync()
        {
            try
            {
                return await _lines.Reader.ReadAsync(Ct).AsTask().WaitAsync(Guard, Ct);
            }
            catch (ChannelClosedException)
            {
                throw new Xunit.Sdk.XunitException("The IPC test host ended its output early.");
            }
        }

        public async Task WriteLineAsync(string line)
        {
            await _process.StandardInput.WriteLineAsync(line.AsMemory(), Ct);
            await _process.StandardInput.FlushAsync(Ct);
        }

        public async Task<int> WaitForExitAsync()
        {
            await _process.WaitForExitAsync(Ct).WaitAsync(Guard, Ct);
            return _process.ExitCode;
        }

        public async Task StopAsync()
        {
            await WriteLineAsync("exit");
            Assert.Equal(ExitCodes.Success, await WaitForExitAsync());
        }

        public void Kill()
        {
            _process.Kill(entireProcessTree: true);
            _process.WaitForExit();
        }

        public void Dispose()
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                _process.WaitForExit();
            }

            _process.Dispose();
        }
    }
}
