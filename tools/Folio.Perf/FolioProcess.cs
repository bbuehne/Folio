using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Folio.Core.Paths;

namespace Folio.Perf;

/// <summary>
/// One Folio.exe started by the harness: <c>--automation</c>, its own data directory, <c>FOLIO_NO_ACTIVATE=1</c>. Only
/// this process (by PID) is ever killed, and only when it does not quit on request.
/// </summary>
internal sealed class FolioProcess : IAsyncDisposable
{
    private static readonly TimeSpan StepTimeout = TimeSpan.FromSeconds(180);

    private readonly Process _process;
    private readonly string _logsDirectory;

    private FolioProcess(Process process, AutomationClient client, string dataDir, long startedAt)
    {
        _process = process;
        Client = client;
        DataDir = dataDir;
        StartedAt = startedAt;
        _logsDirectory = AppPaths.FromEnvironment(dataDir).LogsDirectory;
    }

    public AutomationClient Client { get; }

    public string DataDir { get; }

    public int Pid => _process.Id;

    /// <summary><see cref="Stopwatch"/> timestamp taken just before <see cref="Process.Start()"/>.</summary>
    public long StartedAt { get; }

    /// <summary>The process start time as Windows records it (UTC), for comparing with Folio's log timestamps.</summary>
    public DateTimeOffset StartTimeUtc => new(_process.StartTime.ToUniversalTime(), TimeSpan.Zero);

    public static FolioProcess Start(string exe, string dataDir, IReadOnlyList<string> targets, IReadOnlyDictionary<string, string> environment)
    {
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(exe)!,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        info.ArgumentList.Add("--automation");
        info.ArgumentList.Add("--data-dir");
        info.ArgumentList.Add(dataDir);
        foreach (string target in targets)
        {
            info.ArgumentList.Add(target);
        }

        info.Environment.Remove(AppPaths.DataDirEnvironmentVariable);
        info.Environment[AutomationLaunchPolicy.NoActivateEnvironmentVariable] = "1";
        info.Environment[TestMonitor.EnvironmentVariable] = Environment.GetEnvironmentVariable(TestMonitor.EnvironmentVariable) ?? TestMonitor.HarnessDefault;
        foreach ((string key, string value) in environment)
        {
            info.Environment[key] = value;
        }

        long startedAt = Stopwatch.GetTimestamp();
        Process process = Process.Start(info) ?? throw new InvalidOperationException("Folio.exe did not start.");
        _ = process.StandardOutput.ReadToEndAsync();
        _ = process.StandardError.ReadToEndAsync();
        InstanceIdentity identity = InstanceIdentity.ForCurrentProcess(AppPaths.FromEnvironment(dataDir));
        var client = new AutomationClient(identity.PipeName, TimeSpan.FromSeconds(60), StepTimeout);
        return new FolioProcess(process, client, dataDir, startedAt);
    }

    /// <summary>Runs a second Folio.exe on the same data directory with one file, as a double-click does while Folio
    /// runs: it forwards the file to the running primary and exits. No activation (<c>FOLIO_NO_ACTIVATE=1</c>; the
    /// automation primary never activates either, ADR 0114).</summary>
    public static async Task ForwardAsync(string exe, string dataDir, string file, IReadOnlyDictionary<string, string> environment)
    {
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(exe)!,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        info.ArgumentList.Add("--data-dir");
        info.ArgumentList.Add(dataDir);
        info.ArgumentList.Add(file);
        info.Environment.Remove(AppPaths.DataDirEnvironmentVariable);
        info.Environment[AutomationLaunchPolicy.NoActivateEnvironmentVariable] = "1";
        foreach ((string key, string value) in environment)
        {
            info.Environment[key] = value;
        }

        using Process process = Process.Start(info) ?? throw new InvalidOperationException("Folio.exe did not start.");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            process.Kill();
            throw new TimeoutException("The forwarding Folio.exe did not exit within 60 s.");
        }

        await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"The forwarding Folio.exe exited with code {process.ExitCode}: {stderr.Result}");
        }
    }

    /// <summary>Milliseconds from start until Folio shows a visible top-level window (polled every 2 ms).</summary>
    public async Task<double> WaitFirstWindowAsync(TimeSpan timeout)
    {
        long deadline = Stopwatch.GetTimestamp() + (long)(timeout.TotalSeconds * Stopwatch.Frequency);
        while (Stopwatch.GetTimestamp() < deadline)
        {
            if (Native.VisibleTopLevelWindows(Pid).Count > 0)
            {
                return Stopwatch.GetElapsedTime(StartedAt).TotalMilliseconds;
            }

            if (_process.HasExited)
            {
                throw new InvalidOperationException($"Folio exited with code {_process.ExitCode} before showing a window.");
            }

            await Task.Delay(2).ConfigureAwait(false);
        }

        throw new TimeoutException("Folio showed no window in time.");
    }

    /// <summary>The first line of Folio's log (any file of this process) matching <paramref name="pattern"/>, waited for
    /// up to <paramref name="timeout"/> (Folio writes its log in the background). Null when none appeared.</summary>
    public async Task<LogMatch?> WaitForLogAsync(Regex pattern, TimeSpan timeout, int skip = 0)
    {
        long deadline = Stopwatch.GetTimestamp() + (long)(timeout.TotalSeconds * Stopwatch.Frequency);
        do
        {
            List<LogMatch> matches = ReadLog(pattern);
            if (matches.Count > skip)
            {
                return matches[skip];
            }

            await Task.Delay(20).ConfigureAwait(false);
        }
        while (Stopwatch.GetTimestamp() < deadline);

        return null;
    }

    /// <summary>Every log line of this process matching <paramref name="pattern"/>, oldest first.</summary>
    public List<LogMatch> ReadLog(Regex pattern)
    {
        var result = new List<LogMatch>();
        if (!Directory.Exists(_logsDirectory))
        {
            return result;
        }

        foreach (string file in Directory.GetFiles(_logsDirectory, $"*-p{Pid}*").Order(StringComparer.Ordinal))
        {
            string[] lines;
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                lines = reader.ReadToEnd().Split('\n');
            }
            catch (IOException)
            {
                continue;
            }

            foreach (string line in lines)
            {
                Match m = pattern.Match(line);
                if (m.Success && line.Length > 29
                    && DateTimeOffset.TryParseExact(line[..29], "yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset at))
                {
                    result.Add(new LogMatch(at, m));
                }
            }
        }

        return result;
    }

    /// <summary>Private bytes (commit) of Folio and of every process descended from it (the WebView2 browser, renderer,
    /// GPU and utility processes), plus how many descendants there are and their processor affinity.</summary>
    public MemorySample SampleMemory()
    {
        Dictionary<int, int> parents = Native.ParentMap();
        var tree = new HashSet<int> { Pid };
        bool grew = true;
        while (grew)
        {
            grew = false;
            foreach ((int child, int parent) in parents)
            {
                if (tree.Contains(parent) && tree.Add(child))
                {
                    grew = true;
                }
            }
        }

        long folioPrivate = 0, webPrivate = 0, webWorkingSet = 0;
        int webProcesses = 0;
        string affinity = "?";
        foreach (int pid in tree)
        {
            try
            {
                using Process p = Process.GetProcessById(pid);
                if (pid == Pid)
                {
                    folioPrivate = p.PrivateMemorySize64;
                    continue;
                }

                webProcesses++;
                webPrivate += p.PrivateMemorySize64;
                webWorkingSet += p.WorkingSet64;
                affinity = "0x" + ((long)p.ProcessorAffinity).ToString("X", CultureInfo.InvariantCulture);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // Exited while sampling.
            }
        }

        return new MemorySample(folioPrivate, webPrivate, webWorkingSet, webProcesses, affinity);
    }

    public async Task QuitAsync()
    {
        if (_process.HasExited)
        {
            return;
        }

        try
        {
            using var quit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await Client.QuitAsync(quit.Token).ConfigureAwait(false);
            using var exit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await _process.WaitForExitAsync(exit.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IpcException or TimeoutException or OperationCanceledException)
        {
            Console.Error.WriteLine($"Folio.Perf: Folio (pid {Pid}) did not quit ({ex.Message}); killing that process.");
            _process.Kill(entireProcessTree: true);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await QuitAsync().ConfigureAwait(false);
        _process.Dispose();
    }
}

internal sealed record LogMatch(DateTimeOffset At, Match Match);

internal sealed record MemorySample(long FolioPrivate, long WebPrivate, long WebWorkingSet, int WebProcesses, string WebAffinity)
{
    public long TotalPrivate => FolioPrivate + WebPrivate;
}
