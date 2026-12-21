using System.Globalization;

namespace Folio.Snap;

/// <summary>
/// <c>Folio.Snap --exe &lt;Folio.exe&gt; --out &lt;dir&gt; --manifest &lt;snap.json&gt; [options]</c>, or <c>Folio.Snap --check-display</c>.
/// Exit codes: 0 every shot written (or the display check passed); 1 a step failed (message on stderr); 2 bad command line or
/// manifest; 3 the display is off or windows are not drawn (<see cref="DisplayCheck"/>, nothing was run).
/// </summary>
internal static class Program
{
    public const string Usage =
        """
        Usage: Folio.Snap --exe <Folio.exe> --out <dir> --manifest <snap.json> [options]
               Folio.Snap --check-display

        Launches Folio with --automation and a temporary data directory, opens copies of the
        manifest's files one window per shot, waits for render-complete, and writes
        <shot>-light.png and <shot>-dark.png into <dir>. Fixture originals are never modified.
        Before anything starts it checks that the display is on and windows are drawn (as
        --check-display does alone; the UI tests use that) and stops with exit code 3 if not.

        Options:
          --startup-timeout <s>  Seconds Folio may take to start (default 60).
          --step-timeout <s>     Seconds for each open/theme/capture/close/quit step (default 60).
          --render-timeout <s>   Seconds to wait for render-complete per capture (default 60).
          --exit-timeout <s>     Seconds Folio may take to exit after quit (default 30).
          --allow-unstable       Accept captures whose consecutive frames never matched.
          --keep-temp            Keep the temporary data and input folder after a successful run.
          --help                 Show this help.

        Exit codes: 0 success, 1 a step failed, 2 invalid command line or manifest,
                    3 the display is off/asleep or windows are not drawn (nothing was run),
                    4 the newest WebView2 runtime has no integrated-GPU preference (nothing was run; FOLIO_SKIP_GPU_PIN_CHECK=1 skips the check).
        """;

    /// <summary>Exit code when the newest WebView2 runtime lacks the integrated-GPU pin (nothing was run).</summary>
    internal const int GpuPinExitCode = 4;

    public static async Task<int> Main(string[] args)
    {
        SnapOptions options;
        try
        {
            if (args.Any(a => a is "--help" or "-h" or "/?"))
            {
                Console.WriteLine(Usage);
                return 0;
            }

            if (args is ["--check-display"])
            {
                return await CheckDisplayAsync().ConfigureAwait(false);
            }

            options = ParseArgs(args);
        }
        catch (SnapException ex)
        {
            await Console.Error.WriteLineAsync($"Folio.Snap: {ex.Message}{Environment.NewLine}Use --help to see the options.").ConfigureAwait(false);
            return 2;
        }

        // Before Folio starts: while the displays sleep, fresh windows are not drawn and every capture would be blank (folio-8gx.14).
        int display = await CheckDisplayAsync().ConfigureAwait(false);
        if (display != 0)
        {
            return display;
        }

        // Before Folio starts: the owner pins msedgewebview2.exe to the integrated GPU per runtime version folder, and a runtime
        // update lapses the pin (folio-wax, ADR 0852). Read-only; FOLIO_SKIP_GPU_PIN_CHECK=1 skips it.
        Folio.GpuPin.GpuPinDecision gpuPin = Folio.GpuPin.GpuPinGuard.CheckThisMachine();
        if (!gpuPin.Allowed)
        {
            await Console.Error.WriteLineAsync($"Folio.Snap: {gpuPin.Message}").ConfigureAwait(false);
            return GpuPinExitCode;
        }

        using var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancel.Cancel();
        };

        try
        {
            IReadOnlyList<string> written = await new SnapRunner(options, Console.Out).RunAsync(cancel.Token).ConfigureAwait(false);
            Console.WriteLine($"Folio.Snap: wrote {written.Count} screenshots to {options.OutputDirectory}");
            return 0;
        }
        catch (SnapException ex)
        {
            await Console.Error.WriteLineAsync($"Folio.Snap: FAILED: {ex.Message}").ConfigureAwait(false);
            return 1;
        }
        catch (OperationCanceledException)
        {
            await Console.Error.WriteLineAsync("Folio.Snap: cancelled.").ConfigureAwait(false);
            return 1;
        }
    }

    /// <summary>Runs <see cref="DisplayCheck.CheckNow"/>: 0 with an optional note on stdout, or
    /// <see cref="DisplayCheck.DisplayOffExitCode"/> with the reason on stderr.</summary>
    private static async Task<int> CheckDisplayAsync()
    {
        DisplayVerdict verdict = DisplayCheck.CheckNow();
        if (!verdict.CanRun)
        {
            await Console.Error.WriteLineAsync($"Folio.Snap: {verdict.Message}").ConfigureAwait(false);
            return DisplayCheck.DisplayOffExitCode;
        }

        Console.WriteLine($"Folio.Snap: display check: {verdict.Message ?? "the display is on and a test window was drawn"}");
        return 0;
    }

    internal static SnapOptions ParseArgs(IReadOnlyList<string> args)
    {
        string? exe = null;
        string? output = null;
        string? manifest = null;
        SnapTimeouts timeouts = SnapTimeouts.Default;
        bool allowUnstable = false;
        bool keepTemp = false;

        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "--exe":
                    exe = Value(args, ref i, arg);
                    break;
                case "--out":
                    output = Value(args, ref i, arg);
                    break;
                case "--manifest":
                    manifest = Value(args, ref i, arg);
                    break;
                case "--startup-timeout":
                    timeouts = timeouts with { Startup = Seconds(args, ref i, arg) };
                    break;
                case "--step-timeout":
                    timeouts = timeouts with { Step = Seconds(args, ref i, arg) };
                    break;
                case "--render-timeout":
                    timeouts = timeouts with { Render = Seconds(args, ref i, arg) };
                    break;
                case "--exit-timeout":
                    timeouts = timeouts with { Exit = Seconds(args, ref i, arg) };
                    break;
                case "--allow-unstable":
                    allowUnstable = true;
                    break;
                case "--keep-temp":
                    keepTemp = true;
                    break;
                default:
                    throw new SnapException($"Unknown argument '{arg}'.");
            }
        }

        if (exe is null || output is null || manifest is null)
        {
            throw new SnapException("--exe, --out and --manifest are required.");
        }

        return new SnapOptions(Path.GetFullPath(exe), Path.GetFullPath(output), SnapManifest.Load(manifest), timeouts, allowUnstable, keepTemp);
    }

    private static string Value(IReadOnlyList<string> args, ref int index, string name)
    {
        if (index + 1 >= args.Count || string.IsNullOrWhiteSpace(args[index + 1]) || args[index + 1].StartsWith("--", StringComparison.Ordinal))
        {
            throw new SnapException($"{name} needs a value.");
        }

        return args[++index];
    }

    private static TimeSpan Seconds(IReadOnlyList<string> args, ref int index, string name)
    {
        string raw = Value(args, ref index, name);
        if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) || seconds is < 1 or > 3600)
        {
            throw new SnapException($"{name} needs a whole number of seconds from 1 to 3600, not '{raw}'.");
        }

        return TimeSpan.FromSeconds(seconds);
    }
}
