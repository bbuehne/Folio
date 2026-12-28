using System.Diagnostics;
using Folio.Core.Latex;
using Xunit;

namespace Folio.Core.Tests.Latex;

/// <summary>The real runner with real processes (tests/Folio.Core.IpcTestHost).</summary>
public sealed class ExternalProcessRunnerTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private static string Host => Path.Combine(
        AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "Folio.Core.IpcTestHost.exe" : "Folio.Core.IpcTestHost");

    [Fact]
    public async Task A_program_and_what_it_started_end_when_Folio_is_ended_by_force()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows job objects; the macOS way is tracked in folio-swex.");
        var info = new ProcessStartInfo(Host, ["run-child"]) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        using Process parent = Process.Start(info)!;
        var started = new List<Process>();
        try
        {
            while (started.Count < 2)
            {
                string? line = await parent.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(Limit, TestContext.Current.CancellationToken);
                Assert.NotNull(line);
                started.Add(ProcessOf(line));
            }

            Assert.All(started, process => Assert.False(process.HasExited));

            parent.Kill(entireProcessTree: false);

            foreach (Process process in started)
            {
                await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(Limit, TestContext.Current.CancellationToken);
            }
        }
        finally
        {
            End(parent);
            started.ForEach(End);
        }
    }

    [Fact]
    public async Task Cancelling_ends_the_program_and_what_it_started()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var started = new List<Process>();
        try
        {
            ExternalProcessExit exit = await ExternalProcessRunner.Instance.RunAsync(
                new ExternalProcessStart(Host, ["linger-tree"], AppContext.BaseDirectory, new Dictionary<string, string>()),
                (line, _) =>
                {
                    started.Add(ProcessOf(line));
                    if (started.Count == 2)
                    {
                        cancel.Cancel();
                    }
                },
                cancel.Token).WaitAsync(Limit, TestContext.Current.CancellationToken);

            Assert.True(exit.Killed);
            Assert.Equal(2, started.Count);
            foreach (Process process in started)
            {
                await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(Limit, TestContext.Current.CancellationToken);
            }
        }
        finally
        {
            started.ForEach(End);
        }
    }

    private static Process ProcessOf(string line)
    {
        Assert.StartsWith("PID ", line, StringComparison.Ordinal);
        return Process.GetProcessById(int.Parse(line["PID ".Length..], System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Ends one process this test started, if it is still there.</summary>
    private static void End(Process process)
    {
        try
        {
            process.Kill();
        }
        catch (InvalidOperationException)
        {
            // Already ended.
        }

        process.Dispose();
    }
}
