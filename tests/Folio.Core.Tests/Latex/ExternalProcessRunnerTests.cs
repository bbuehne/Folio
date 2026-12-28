using System.ComponentModel;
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
    public async Task Another_program_Folio_started_neither_keeps_the_first_alive_nor_ends_with_it()
    {
        var info = new ProcessStartInfo(Host, ["run-two"]) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        using Process parent = Process.Start(info)!;
        var started = new List<Process>();
        Process? other = null;
        try
        {
            while (started.Count < 2 || other is null)
            {
                string? line = await parent.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(Limit, TestContext.Current.CancellationToken);
                Assert.NotNull(line);
                if (line.StartsWith("OTHER ", StringComparison.Ordinal))
                {
                    other = ProcessOf(line, "OTHER ");
                }
                else
                {
                    started.Add(ProcessOf(line));
                }
            }

            parent.Kill(entireProcessTree: false);

            foreach (Process process in started)
            {
                await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(Limit, TestContext.Current.CancellationToken);
            }

            Assert.False(other.HasExited);
        }
        finally
        {
            End(parent);
            started.ForEach(End);
            if (other is not null)
            {
                End(other);
            }
        }
    }

    [Fact]
    public async Task Arguments_output_and_exit_code_pass_through_unchanged_and_the_input_is_empty()
    {
        string[] arguments = ["two words", "$(exit 3)", "`exit 3`", "\"; exit 9; \"", "'", "*", "", "-c", "$HOME", "a\\b", "é"];
        var output = new List<string>();
        var errors = new List<string>();

        ExternalProcessExit exit = await ExternalProcessRunner.Instance.RunAsync(
            new ExternalProcessStart(Host, ["tell", .. arguments], AppContext.BaseDirectory, new Dictionary<string, string>()),
            (line, isError) => (isError ? errors : output).Add(line),
            TestContext.Current.CancellationToken).WaitAsync(Limit, TestContext.Current.CancellationToken);

        Assert.Equal(new ExternalProcessExit(7, Killed: false), exit);
        Assert.Equal([.. arguments.Select(argument => $"ARG {argument}"), "INPUT 0"], output);
        Assert.Equal(["ERR"], errors);
    }

    [Fact]
    public async Task What_a_program_leaves_running_ends_with_it()
    {
        // Only the number: the program may be gone before its line arrives here.
        var left = new List<string>();

        ExternalProcessExit exit = await ExternalProcessRunner.Instance.RunAsync(
            new ExternalProcessStart(Host, ["leave"], AppContext.BaseDirectory, new Dictionary<string, string>()),
            (line, _) => left.Add(line),
            TestContext.Current.CancellationToken).WaitAsync(Limit, TestContext.Current.CancellationToken);

        Assert.Equal(new ExternalProcessExit(0, Killed: false), exit);
        string leftLine = Assert.Single(left);
        Process process;
        try
        {
            process = ProcessOf(leftLine);
        }
        catch (ArgumentException)
        {
            return; // It has ended.
        }

        try
        {
            await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(Limit, TestContext.Current.CancellationToken);
        }
        finally
        {
            End(process);
        }
    }

    [Fact]
    public async Task A_program_that_cannot_be_started_is_reported()
    {
        string folder = Directory.CreateTempSubdirectory("folio-runner-").FullName;
        try
        {
            string text = Path.Combine(folder, "not-a-program");
            await File.WriteAllTextAsync(text, "text", TestContext.Current.CancellationToken);

            foreach (string file in new[] { Path.Combine(folder, "missing"), text })
            {
                await Assert.ThrowsAsync<Win32Exception>(() => ExternalProcessRunner.Instance.RunAsync(
                    new ExternalProcessStart(file, [], folder, new Dictionary<string, string>()), (_, _) => { }, TestContext.Current.CancellationToken));
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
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

    private static Process ProcessOf(string line, string prefix = "PID ")
    {
        Assert.StartsWith(prefix, line, StringComparison.Ordinal);
        return Process.GetProcessById(int.Parse(line[prefix.Length..], System.Globalization.CultureInfo.InvariantCulture));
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
