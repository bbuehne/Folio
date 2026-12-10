using System.Diagnostics;
using System.Text.Json;

namespace Folio.UiTests;

/// <summary>
/// Runs the real agent simulator (<c>tools/agent-sim/agent-sim.mjs</c>, node) as a child process against a file the app has
/// open, and collects its JSON events (folio-e33.8). The simulator refuses paths inside <c>fixtures/</c>, so callers pass a
/// copy in their <see cref="TestWorkspace"/>. Disposing kills the whole process tree, so a failing test leaves nothing behind.
/// </summary>
internal sealed class AgentSim : IDisposable
{
    private readonly Process _process;
    private readonly List<JsonElement> _events = [];
    private readonly List<string> _stderr = [];
    private readonly Lock _gate = new();

    private AgentSim(Process process)
    {
        _process = process;
    }

    /// <summary>
    /// Streaming defaults: 100 mixed saves (in-place, temp+rename, delete+create, vim, git-style ...) of appended lines about
    /// 15 ms apart, with short gaps, so the whole run takes a few seconds.
    /// </summary>
    public static readonly string[] Streaming =
    [
        "--pattern", "mixed", "--mutation", "append", "--count", "100", "--interval-ms", "15",
        "--gap-ms", "20", "--delay-ms", "60", "--stream-chunks", "3", "--stream-gap-ms", "5", "--seed", "11",
    ];

    /// <summary>Starts the simulator on <paramref name="file"/> with <paramref name="options"/> (flags and values, see tools/agent-sim/README.md).</summary>
    public static AgentSim Start(string file, params string[] options)
    {
        string script = Path.Combine(FolioApp.RepoRoot, "tools", "agent-sim", "agent-sim.mjs");
        var info = new ProcessStartInfo("node")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        info.ArgumentList.Add(script);
        info.ArgumentList.Add(file);
        foreach (string option in options)
        {
            info.ArgumentList.Add(option);
        }

        // Every transient EPERM/EBUSY is retried (folio-53e) for up to 5 s (200 x 25 ms) and reported as a "retry" event.
        info.ArgumentList.Add("--json");

        var process = new Process { StartInfo = info };
        var sim = new AgentSim(process);
        process.OutputDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
            {
                try
                {
                    JsonElement element = JsonDocument.Parse(e.Data).RootElement.Clone();
                    lock (sim._gate)
                    {
                        sim._events.Add(element);
                    }
                }
                catch (JsonException)
                {
                    lock (sim._gate)
                    {
                        sim._stderr.Add("(unparsed stdout) " + e.Data);
                    }
                }
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (sim._gate)
                {
                    sim._stderr.Add(e.Data);
                }
            }
        };

        try
        {
            process.Start();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            process.Dispose();
            throw new InvalidOperationException("node is required on PATH to run the agent simulator (tools/agent-sim).", ex);
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return sim;
    }

    public bool HasExited => _process.HasExited;

    /// <summary>Waits for the simulator to finish and fails with its stderr if it did not exit with 0.</summary>
    public void WaitForExit(TimeSpan timeout)
    {
        if (!_process.WaitForExit(timeout))
        {
            throw new TimeoutException($"The agent simulator did not finish within {timeout}.{Environment.NewLine}{Diagnostics()}");
        }

        _process.WaitForExit(); // flush the redirected output
        if (_process.ExitCode != 0)
        {
            throw new InvalidOperationException($"The agent simulator exited with {_process.ExitCode}.{Environment.NewLine}{Diagnostics()}");
        }
    }

    /// <summary>The events of one type, in order (start, write, retry, final).</summary>
    public IReadOnlyList<JsonElement> Events(string type)
    {
        lock (_gate)
        {
            return [.. _events.Where(e => e.GetProperty("type").GetString() == type)];
        }
    }

    /// <summary>The SHA-256 (hex) of the last write, as the simulator reports it in its final event.</summary>
    public string FinalSha256 =>
        Events("final").SingleOrDefault().GetProperty("finalSha256").GetString()
        ?? throw new InvalidOperationException("The simulator's target no longer exists.");

    public int WriteCount => Events("write").Count;

    public IReadOnlyList<string> PatternsUsed => [.. Events("write").Select(e => e.GetProperty("pattern").GetString()!).Distinct()];

    /// <summary>How many times the simulator had to retry a transient EPERM/EBUSY/EACCES (a collision with Folio reading the file).</summary>
    public int Retries => Events("retry").Count;

    public string RetrySummary() => Retries == 0
        ? "0 retries"
        : $"{Retries} retries: " + string.Join(", ", Events("retry").GroupBy(e => $"{e.GetProperty("label").GetString()} {e.GetProperty("code").GetString()}").Select(g => $"{g.Key} x{g.Count()}"));

    private string Diagnostics()
    {
        lock (_gate)
        {
            return "stderr: " + string.Join(" | ", _stderr);
        }
    }

    public void Dispose()
    {
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                _process.WaitForExit(5000);
            }
        }
        catch (InvalidOperationException)
        {
            // Already gone.
        }
        finally
        {
            _process.Dispose();
        }
    }
}
