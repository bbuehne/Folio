using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Folio.Core.Documents;
using Folio.Core.Ipc;

namespace Folio.Perf;

/// <summary>
/// <c>Folio.Perf --exe &lt;Folio.exe&gt; --out &lt;results.md&gt; [--cores N] [--warm-runs N] [--no-spare-run] [--quick]</c>.
/// See docs/PERFORMANCE.md. Exit codes: 0 finished (individual timeouts are reported in the results), 1 a launch
/// failed, 2 bad command line.
/// </summary>
internal static partial class Program
{
    private const string Usage =
        """
        Usage: Folio.Perf --exe <Folio.exe> --out <results.md> [options]

        Launches Folio (--automation, FOLIO_NO_ACTIVATE=1, temporary data directories) a few times
        and measures startup, open-to-render for generated Markdown/CSV/HTML files, new-tab and
        tab-switch times, UI-thread blocking and memory with 1/8/20 tabs. Generated files go to
        a temporary folder (never fixtures/). Results are written as Markdown to --out.

        Options:
          --cores <n>      Pin Folio (and the WebView2 processes it starts) to the first n logical
                           processors and set DOTNET_PROCESSOR_COUNT=n (simulates a smaller CPU).
          --warm-runs <n>  Warm startups after the cold one (default 3).
          --no-spare-run   Skip the extra launch with the pre-warmed spare editor turned off.
          --quick          Skip the 50 MB files and the 20-tab memory step.
          --keep-temp      Keep the temporary folder.

        Launches: 1 cold + warm-runs startups, 1 open/tab run, 1 memory run, 1 spare-off run.
        """;

    private static readonly Regex EditorRendered = EditorRenderedRegex();

    public static async Task<int> Main(string[] args)
    {
        string? exe = null, outFile = null;
        int cores = 0, warmRuns = 3;
        bool spareRun = true, quick = false, keepTemp = false;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--exe": exe = Path.GetFullPath(args[++i]); break;
                case "--out": outFile = Path.GetFullPath(args[++i]); break;
                case "--cores": cores = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--warm-runs": warmRuns = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--no-spare-run": spareRun = false; break;
                case "--quick": quick = true; break;
                case "--keep-temp": keepTemp = true; break;
                default:
                    Console.Error.WriteLine(Usage);
                    return 2;
            }
        }

        if (exe is null || outFile is null || !File.Exists(exe))
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }

        var env = new Dictionary<string, string>();
        if (cores > 0)
        {
            if (cores >= Environment.ProcessorCount)
            {
                Console.Error.WriteLine($"--cores must be below {Environment.ProcessorCount}.");
                return 2;
            }

            // Child processes inherit the creator's affinity: Folio inherits this process's, and the WebView2 browser and
            // renderer processes inherit Folio's. The run records the affinity it found on the WebView2 processes.
            Process.GetCurrentProcess().ProcessorAffinity = (nint)((1L << cores) - 1);
            env["DOTNET_PROCESSOR_COUNT"] = cores.ToString(CultureInfo.InvariantCulture);
        }

        string root = Path.Combine(Path.GetTempPath(), "folio-perf", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var report = new Report(exe, cores);
        try
        {
            Inputs inputs = await Inputs.CreateAsync(Path.Combine(root, "inputs"), quick).ConfigureAwait(false);
            await StartupAsync(report, exe, root, inputs, env, warmRuns).ConfigureAwait(false);
            await OpenAndTabsAsync(report, exe, root, inputs, env, "default").ConfigureAwait(false);
            await MemoryAsync(report, exe, root, inputs, env, quick).ConfigureAwait(false);
            if (spareRun)
            {
                var noSpare = new Dictionary<string, string>(env) { ["FOLIO_SPARE_EDITOR"] = "0" };
                await TabsOnlyAsync(report, exe, root, inputs, noSpare, "spare off").ConfigureAwait(false);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(outFile)!);
            await File.WriteAllTextAsync(outFile, report.ToMarkdown()).ConfigureAwait(false);
            Console.WriteLine(report.ToMarkdown());
            Console.WriteLine($"Folio.Perf: {report.Launches} Folio launches; results in {outFile}");
            return 0;
        }
        catch (Exception ex) when (ex is IpcException or TimeoutException or InvalidOperationException or IOException)
        {
            Console.Error.WriteLine($"Folio.Perf: {ex}");
            await File.WriteAllTextAsync(outFile, report.ToMarkdown() + $"\n\nFAILED: {ex.Message}\n").ConfigureAwait(false);
            keepTemp = true;
            return 1;
        }
        finally
        {
            if (!keepTemp)
            {
                TryDelete(root);
            }
            else
            {
                Console.WriteLine($"Folio.Perf: temp folder kept: {root}");
            }
        }
    }

    /// <summary>Cold start (new data directory: WebView2 creates its user data folder) and warm starts (same data
    /// directory, session and hot-exit state removed so nothing is restored), each opening one small Markdown file from
    /// the command line, as a double-click does.</summary>
    private static async Task StartupAsync(Report report, string exe, string root, Inputs inputs, Dictionary<string, string> env, int warmRuns)
    {
        string dataDir = Path.Combine(root, "data-startup");
        string target = inputs.Small;
        string title = Path.GetFileName(target);
        for (int run = 0; run <= warmRuns; run++)
        {
            string label = run == 0 ? "cold (new data folder)" : $"warm #{run}";
            if (run > 0)
            {
                var paths = Folio.Core.Paths.AppPaths.FromEnvironment(dataDir);
                TryDelete(paths.StateDirectory);
                TryDelete(paths.HotExitDirectory);
            }

            report.Launches++;
            await using FolioProcess folio = FolioProcess.Start(exe, dataDir, [target], env);
            using var pinger = new UiPinger(folio.Pid);
            double windowMs = await folio.WaitFirstWindowAsync(TimeSpan.FromSeconds(60)).ConfigureAwait(false);
            LogMatch? rendered = await folio.WaitForLogAsync(EditorRendered, TimeSpan.FromSeconds(120)).ConfigureAwait(false);
            double renderMs = rendered is null ? double.NaN : (rendered.At - folio.StartTimeUtc).TotalMilliseconds;
            report.Add("Startup", label, "process start -> first window", Ms(windowMs));
            report.Add("Startup", label, "process start -> first render (log)", Ms(renderMs));
            report.Add("Startup", label, "editor creation -> render (log)", rendered is null ? "n/a" : rendered.Match.Groups["ms"].Value + " ms (" + rendered.Match.Groups["kind"].Value + ")");
            report.Add("Startup", label, "UI thread during startup", pinger.Read().ToString());
            _ = title;
        }
    }

    /// <summary>Each file in a new window (default view), then a window with several files whose tabs are shown one
    /// by one (new tab, possibly from the spare) and then again (switch to a live tab).</summary>
    private static async Task OpenAndTabsAsync(Report report, string exe, string root, Inputs inputs, Dictionary<string, string> env, string label)
    {
        report.Launches++;
        await using FolioProcess folio = FolioProcess.Start(exe, Path.Combine(root, "data-open-" + label.Replace(' ', '-')), [], env);
        AutomationClient client = folio.Client;
        await client.SetThemeAsync(AutomationTheme.Light, CancellationToken.None).ConfigureAwait(false);
        using var pinger = new UiPinger(folio.Pid);

        // Keep a window open so closing the measured windows never exits Folio, and warm the browser process.
        AutomationWindowOpened warm = await client.OpenWindowAsync(new([inputs.Warmup], null, 1280, 800), CancellationToken.None).ConfigureAwait(false);
        await client.WaitRenderedAsync(warm.WindowId, TimeSpan.FromSeconds(120), CancellationToken.None).ConfigureAwait(false);

        foreach ((string name, string path) in inputs.OpenSet)
        {
            long bytes = new FileInfo(path).Length;
            long p0 = Stopwatch.GetTimestamp();
            DocumentLoadResult probe = await DocumentFile.LoadAsync(path).ConfigureAwait(false);
            double probeMs = Stopwatch.GetElapsedTime(p0).TotalMilliseconds;
            _ = probe;

            int before = folio.ReadLog(EditorRendered).Count;
            pinger.Reset();
            long t0 = Stopwatch.GetTimestamp();
            string result;
            AutomationWindowOpened? window = null;
            try
            {
                window = await client.OpenWindowAsync(new([path], null, 1280, 800), CancellationToken.None).ConfigureAwait(false);
                double openMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
                await client.WaitRenderedAsync(window.WindowId, TimeSpan.FromSeconds(300), CancellationToken.None).ConfigureAwait(false);
                double totalMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
                result = $"{totalMs:0} ms (open request {openMs:0} ms, includes the automation probe read of about {probeMs:0} ms)";
                report.Add("Open in a new window", $"{name} ({Size(bytes)})", "view", window.ActiveViewMode?.ToString() ?? "?");
            }
            catch (Exception ex) when (ex is IpcException or TimeoutException)
            {
                result = $"FAILED after {Stopwatch.GetElapsedTime(t0).TotalMilliseconds:0} ms: {ex.Message}";
            }

            UiBlocking ui = pinger.Read();
            LogMatch? line = await folio.WaitForLogAsync(EditorRendered, TimeSpan.FromSeconds(3), before).ConfigureAwait(false);
            report.Add("Open in a new window", $"{name} ({Size(bytes)})", "open -> rendered", result);
            report.Add("Open in a new window", $"{name} ({Size(bytes)})", "editor creation -> render (log)", line is null ? "n/a" : line.Match.Groups["ms"].Value + " ms");
            report.Add("Open in a new window", $"{name} ({Size(bytes)})", "UI thread", ui.ToString());
            report.Add("Open in a new window", $"{name} ({Size(bytes)})", "memory after", Mem(folio.SampleMemory()));
            if (window is not null)
            {
                await client.CloseWindowAsync(window.WindowId, CancellationToken.None).ConfigureAwait(false);
            }
        }

        await TabsAsync(report, folio, pinger, inputs, label, exe, env).ConfigureAwait(false);
    }

    private static async Task TabsOnlyAsync(Report report, string exe, string root, Inputs inputs, Dictionary<string, string> env, string label)
    {
        report.Launches++;
        await using FolioProcess folio = FolioProcess.Start(exe, Path.Combine(root, "data-tabs-" + label.Replace(' ', '-')), [], env);
        await folio.Client.SetThemeAsync(AutomationTheme.Light, CancellationToken.None).ConfigureAwait(false);
        using var pinger = new UiPinger(folio.Pid);
        AutomationWindowOpened warm = await folio.Client.OpenWindowAsync(new([inputs.Warmup], null, 1280, 800), CancellationToken.None).ConfigureAwait(false);
        await folio.Client.WaitRenderedAsync(warm.WindowId, TimeSpan.FromSeconds(120), CancellationToken.None).ConfigureAwait(false);
        await TabsAsync(report, folio, pinger, inputs, label, exe, env).ConfigureAwait(false);
    }

    /// <summary>New tabs in one window, then switches between them. Between new tabs the harness pauses 1.5 s ("think time", not a wait for a
    /// condition): the spare is created when the UI is idle after a render, and a person does not switch tabs faster.</summary>
    private static async Task TabsAsync(Report report, FolioProcess folio, UiPinger pinger, Inputs inputs, string label, string exe, IReadOnlyDictionary<string, string> env)
    {
        AutomationClient client = folio.Client;
        string section = $"New tabs and tab switches in one window ({label})";
        AutomationWindowOpened window = await client.OpenWindowAsync(new([inputs.Small], null, 1280, 800), CancellationToken.None).ConfigureAwait(false);
        await client.WaitRenderedAsync(window.WindowId, TimeSpan.FromSeconds(300), CancellationToken.None).ConfigureAwait(false);

        // New tabs as a double-click while Folio runs: a second Folio.exe forwards the file to this one, which opens it in
        // its most recent window. Timed from starting that launch to Folio's "Editor of <name> rendered" log line.
        var times = new List<double>();
        var creation = new List<double>();
        var kinds = new List<string>();
        foreach (string path in inputs.NewTabSet)
        {
            await Task.Delay(1500).ConfigureAwait(false);
            string name = Path.GetFileName(path);
            var titled = new Regex(@"Editor of " + Regex.Escape(name) + @" rendered (?<ms>\d+) ms after creation \((?<live>\d+) live, (?<kind>[^)]+)\)");
            pinger.Reset();
            DateTimeOffset t0 = DateTimeOffset.UtcNow;
            report.Launches++;
            await FolioProcess.ForwardAsync(exe, folio.DataDir, path, env).ConfigureAwait(false);
            LogMatch? line = await folio.WaitForLogAsync(titled, TimeSpan.FromSeconds(120)).ConfigureAwait(false);
            UiBlocking ui = pinger.Read();
            if (line is null)
            {
                report.Add(section, "new tab (forwarded open)", name, "FAILED: no render logged within 120 s");
                continue;
            }

            double ms = (line.At - t0).TotalMilliseconds;
            times.Add(ms);
            creation.Add(double.Parse(line.Match.Groups["ms"].Value, CultureInfo.InvariantCulture));
            kinds.Add(line.Match.Groups["kind"].Value);
            report.Add(section, "new tab (forwarded open)", name, $"{ms:0} ms launch -> rendered; editor creation -> render {line.Match.Groups["ms"].Value} ms ({line.Match.Groups["kind"].Value}); UI {ui}");
        }

        if (times.Count > 0)
        {
            report.Add(section, "new tab (forwarded open)", "median / max", $"{Median(times):0} / {times.Max():0} ms launch -> rendered; editor creation -> render median {Median(creation):0} ms; {kinds.Count(k => k.Contains("spare", StringComparison.Ordinal))} of {kinds.Count} from the spare");
        }

        var switches = new List<double>();
        for (int i = 0; i < inputs.NewTabSet.Count + 1; i++)
        {
            await Task.Delay(500).ConfigureAwait(false);
            pinger.Reset();
            long s0 = Stopwatch.GetTimestamp();
            await client.RunCommandAsync(window.WindowId, "tab.next", CancellationToken.None).ConfigureAwait(false);
            await client.WaitRenderedAsync(window.WindowId, TimeSpan.FromSeconds(300), CancellationToken.None).ConfigureAwait(false);
            switches.Add(Stopwatch.GetElapsedTime(s0).TotalMilliseconds);
            report.Add(section, "switch to a live tab", $"switch {i + 1}", $"{switches[^1]:0} ms; UI {pinger.Read()}");
        }

        report.Add(section, "switch to a live tab", "median / max", $"{Median(switches):0} / {switches.Max():0} ms");
        report.Add(section, "after both passes", "memory", Mem(folio.SampleMemory()));
    }

    /// <summary>A fresh Folio: memory idle, with 1 tab, 8 tabs (all shown) and 20 tabs (all shown; the live-editor cap
    /// of 8 applies), and with one 50 MB raw document.</summary>
    private static async Task MemoryAsync(Report report, string exe, string root, Inputs inputs, Dictionary<string, string> env, bool quick)
    {
        report.Launches++;
        await using FolioProcess folio = FolioProcess.Start(exe, Path.Combine(root, "data-memory"), [], env);
        AutomationClient client = folio.Client;
        await client.SetThemeAsync(AutomationTheme.Light, CancellationToken.None).ConfigureAwait(false);
        await folio.WaitFirstWindowAsync(TimeSpan.FromSeconds(60)).ConfigureAwait(false);
        report.Add("Memory", "idle, one empty window", "after 3 s", Mem(await SettledAsync(folio).ConfigureAwait(false)));

        async Task<List<string>> OpenAllShownAsync(IReadOnlyList<string> files)
        {
            var ids = new List<string>();
            foreach (string[] chunk in files.Chunk(AutomationProtocol.MaxPaths))
            {
                AutomationWindowOpened w = await client.OpenWindowAsync(new(chunk, null, 1280, 800), CancellationToken.None).ConfigureAwait(false);
                await client.WaitRenderedAsync(w.WindowId, TimeSpan.FromSeconds(300), CancellationToken.None).ConfigureAwait(false);
                for (int i = 1; i < chunk.Length; i++)
                {
                    await client.RunCommandAsync(w.WindowId, "tab.next", CancellationToken.None).ConfigureAwait(false);
                    await client.WaitRenderedAsync(w.WindowId, TimeSpan.FromSeconds(300), CancellationToken.None).ConfigureAwait(false);
                }

                ids.Add(w.WindowId);
            }

            return ids;
        }

        async Task CloseAllAsync(List<string> ids)
        {
            foreach (string id in ids)
            {
                await client.CloseWindowAsync(id, CancellationToken.None).ConfigureAwait(false);
            }
        }

        int[] counts = quick ? [1, 8] : [1, 8, 20];
        foreach (int count in counts)
        {
            List<string> ids = await OpenAllShownAsync([.. inputs.MemorySet.Take(count)]).ConfigureAwait(false);
            report.Add("Memory", $"{count} tabs (100 KB Markdown, all shown, rendered)", "after 3 s", Mem(await SettledAsync(folio).ConfigureAwait(false)));
            await CloseAllAsync(ids).ConfigureAwait(false);
        }

        if (inputs.Large is { } large)
        {
            List<string> ids = await OpenAllShownAsync([large]).ConfigureAwait(false);
            report.Add("Memory", "1 tab, 50 MB Markdown (opens raw)", "after 3 s", Mem(await SettledAsync(folio).ConfigureAwait(false)));
            await CloseAllAsync(ids).ConfigureAwait(false);
        }
    }

    /// <summary>Six samples 500 ms apart (the spare is created when the UI is idle); returns the last.</summary>
    private static async Task<MemorySample> SettledAsync(FolioProcess folio)
    {
        MemorySample sample = folio.SampleMemory();
        for (int i = 0; i < 6; i++)
        {
            await Task.Delay(500).ConfigureAwait(false);
            sample = folio.SampleMemory();
        }

        return sample;
    }

    private static string Mem(MemorySample m) =>
        $"total private {m.TotalPrivate / 1048576.0:0} MiB (Folio {m.FolioPrivate / 1048576.0:0} MiB, {m.WebProcesses} WebView2 processes {m.WebPrivate / 1048576.0:0} MiB private, {m.WebWorkingSet / 1048576.0:0} MiB working set; affinity {m.WebAffinity})";

    private static string Ms(double ms) => double.IsNaN(ms) ? "n/a" : $"{ms:0} ms";

    private static string Size(long bytes) => bytes >= 1048576 ? $"{bytes / 1048576.0:0.#} MiB" : $"{bytes / 1024.0:0} KiB";

    private static double Median(List<double> values)
    {
        double[] sorted = [.. values.Order()];
        return sorted.Length == 0 ? double.NaN : sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[(sorted.Length / 2) - 1] + sorted[sorted.Length / 2]) / 2;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Folio.Perf: could not delete {path}: {ex.Message}");
        }
    }

    [GeneratedRegex(@"Editor of (?<title>.+?) rendered (?<ms>\d+) ms after creation \((?<live>\d+) live, (?<kind>[^)]+)\)")]
    private static partial Regex EditorRenderedRegex();
}

/// <summary>Generated input files (tools/largefile for Markdown and CSV; HTML built from the Markdown text).</summary>
internal sealed class Inputs
{
    public required string Warmup { get; init; }

    public required string Small { get; init; }

    public string? Large { get; init; }

    public required List<(string Name, string Path)> OpenSet { get; init; }

    public required List<string> NewTabSet { get; init; }

    public required List<string> MemorySet { get; init; }

    public static async Task<Inputs> CreateAsync(string dir, bool quick)
    {
        Directory.CreateDirectory(dir);
        string repo = FindRepoRoot();
        string generator = Path.Combine(repo, "tools", "largefile", "generate-large.mjs");

        async Task<string> GenerateAsync(string name, string kind, long bytes, int seed = 1)
        {
            string path = Path.Combine(dir, name);
            var info = new ProcessStartInfo("node") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string a in new[] { generator, "--size", bytes.ToString(CultureInfo.InvariantCulture), "--kind", kind, "--out", path, "--seed", seed.ToString(CultureInfo.InvariantCulture) })
            {
                info.ArgumentList.Add(a);
            }

            using Process p = Process.Start(info) ?? throw new InvalidOperationException("node did not start");
            string err = await p.StandardError.ReadToEndAsync().ConfigureAwait(false);
            await p.WaitForExitAsync().ConfigureAwait(false);
            if (p.ExitCode != 0)
            {
                throw new InvalidOperationException($"generate-large failed for {name}: {err}");
            }

            return path;
        }

        async Task<string> HtmlFromAsync(string name, string markdownPath)
        {
            string path = Path.Combine(dir, name);
            await using var output = new StreamWriter(path, false, new UTF8Encoding(false));
            await output.WriteAsync("<!DOCTYPE html>\n<html><head><meta charset=\"utf-8\"><title>Folio perf</title></head><body>\n").ConfigureAwait(false);
            foreach (string line in File.ReadLines(markdownPath))
            {
                await output.WriteAsync(line.StartsWith('#') ? "<h2>" : "<p>").ConfigureAwait(false);
                await output.WriteAsync(System.Net.WebUtility.HtmlEncode(line.TrimStart('#', ' '))).ConfigureAwait(false);
                await output.WriteAsync(line.StartsWith('#') ? "</h2>\n" : "</p>\n").ConfigureAwait(false);
            }

            await output.WriteAsync("</body></html>\n").ConfigureAwait(false);
            return path;
        }

        const long KiB = 1024, MiB = 1024 * 1024;
        string warmup = await GenerateAsync("warmup.md", "markdown", 2 * KiB, 9).ConfigureAwait(false);
        string small = await GenerateAsync("md-small.md", "markdown", 4 * KiB).ConfigureAwait(false);
        string medium = await GenerateAsync("md-100k.md", "markdown", 100 * KiB).ConfigureAwait(false);
        string md1 = await GenerateAsync("md-1m.md", "markdown", MiB).ConfigureAwait(false);
        // 5,000,000 bytes: just under the 5 MiB preview threshold, so it still opens rendered.
        string md5 = await GenerateAsync("md-5m.md", "markdown", 5_000_000).ConfigureAwait(false);
        string csv1 = await GenerateAsync("csv-1m.csv", "csv", MiB).ConfigureAwait(false);
        string csv5 = await GenerateAsync("csv-5m.csv", "csv", 5_000_000).ConfigureAwait(false);
        string htmlSmall = await HtmlFromAsync("html-small.html", small).ConfigureAwait(false);
        string html1 = await HtmlFromAsync("html-1m.html", md1).ConfigureAwait(false);
        string html5 = await HtmlFromAsync("html-5m.html", md5).ConfigureAwait(false);
        var openSet = new List<(string, string)>
        {
            ("Markdown small", small), ("Markdown 100 KB", medium), ("Markdown 1 MB", md1), ("Markdown 5 MB", md5),
            ("CSV 1 MB", csv1), ("CSV 5 MB", csv5), ("HTML small", htmlSmall), ("HTML 1 MB", html1), ("HTML 5 MB", html5),
        };
        string? large = null;
        if (!quick)
        {
            large = await GenerateAsync("md-50m.md", "markdown", 50 * MiB).ConfigureAwait(false);
            string csv50 = await GenerateAsync("csv-50m.csv", "csv", 50 * MiB).ConfigureAwait(false);
            string md50 = await GenerateAsync("md-50m-b.md", "markdown", 50 * MiB, 2).ConfigureAwait(false);
            string html50 = await HtmlFromAsync("html-50m.html", md50).ConfigureAwait(false);
            openSet.Add(("Markdown 50 MB", large));
            openSet.Add(("CSV 50 MB", csv50));
            openSet.Add(("HTML 50 MB", html50));
        }

        var newTabs = new List<string>();
        for (int i = 0; i < 6; i++)
        {
            newTabs.Add(await GenerateAsync($"tab-{i + 1}.md", "markdown", i % 2 == 0 ? 4 * KiB : 100 * KiB, 50 + i).ConfigureAwait(false));
        }

        var memorySet = new List<string>();
        for (int i = 0; i < 20; i++)
        {
            memorySet.Add(await GenerateAsync($"mem-{i:00}.md", "markdown", 100 * KiB, 100 + i).ConfigureAwait(false));
        }

        return new Inputs { Warmup = warmup, Small = small, Large = large, OpenSet = openSet, NewTabSet = newTabs, MemorySet = memorySet };
    }

    private static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Folio.slnx")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir ?? throw new InvalidOperationException("Run Folio.Perf from the repository (Folio.slnx not found above the tool).");
    }
}

/// <summary>Rows of results, rendered as one Markdown table per section.</summary>
internal sealed class Report(string exe, int cores)
{
    private readonly List<(string Section, string Item, string Metric, string Value)> _rows = [];

    public int Launches { get; set; }

    public void Add(string section, string item, string metric, string value)
    {
        _rows.Add((section, item, metric, value));
        Console.WriteLine($"[{section}] {item} | {metric}: {value}");
    }

    public string ToMarkdown()
    {
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"# Folio.Perf results {DateTime.Now:yyyy-MM-dd HH:mm}");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"- Folio.exe: `{exe}`");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- Machine: {Environment.MachineName.Length} chars name hidden; {Environment.ProcessorCount} logical processors; {Environment.OSVersion}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- Cores given to Folio: {(cores > 0 ? $"{cores} (affinity + DOTNET_PROCESSOR_COUNT)" : "all")}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- Folio launches: {Launches}");
        foreach (IGrouping<string, (string Section, string Item, string Metric, string Value)> section in _rows.GroupBy(r => r.Section))
        {
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"## {section.Key}");
            sb.AppendLine();
            sb.AppendLine("| Item | Metric | Value |");
            sb.AppendLine("|---|---|---|");
            foreach ((_, string item, string metric, string value) in section)
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"| {item} | {metric} | {value.Replace("|", "/", StringComparison.Ordinal)} |");
            }
        }

        return sb.ToString();
    }
}
