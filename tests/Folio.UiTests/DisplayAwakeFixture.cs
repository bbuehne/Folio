using System.Diagnostics;
using System.Reflection;
using Folio.Core.CommandLine;
using Xunit;

[assembly: AssemblyFixture(typeof(Folio.UiTests.DisplayAwakeFixture))]

namespace Folio.UiTests;

/// <summary>
/// Checks once, before any UI test runs, that the display is on and fresh windows are drawn (folio-8gx.14, ADR 0826). While the
/// displays sleep, WPF menu popups never appear and captures are blank, so dozens of tests would time out with confusing messages.
/// The check is <c>Folio.Snap --check-display</c> (one implementation, <c>tools/Folio.Snap/DisplayCheck.cs</c>): the console
/// display state plus a render probe; the probe decides, so a runner without a monitor (CI) that draws windows passes.
/// <para>When it fails, the fixture throws and xUnit fails every test in the assembly at once with the same message, which starts
/// with "The display is off/asleep". Nothing is skipped and nothing passes. The check never wakes the display or sends input.</para>
/// </summary>
public sealed class DisplayAwakeFixture
{
    private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(60);

    public DisplayAwakeFixture()
    {
        string snap = LocateSnap();
        var info = new ProcessStartInfo(snap)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        info.ArgumentList.Add("--check-display");
        info.Environment[TestMonitor.EnvironmentVariable] = Environment.GetEnvironmentVariable(TestMonitor.EnvironmentVariable) ?? TestMonitor.HarnessDefault;

        using Process process = Process.Start(info) ?? throw new InvalidOperationException($"The display check ({snap} --check-display) did not start.");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(CheckTimeout))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"The display check ({snap} --check-display) did not finish within {CheckTimeout}; no UI test was run.");
        }

        Note = stdout.GetAwaiter().GetResult().Trim();
        string error = stderr.GetAwaiter().GetResult().Trim();
        switch (process.ExitCode)
        {
            case 0:
                Console.WriteLine(Note); // "display check: ..." in the run log
                return;
            case 3:
                // Exit code 3 is DisplayCheck.DisplayOffExitCode; the message starts with "The display is off/asleep".
                throw new InvalidOperationException(error);
            default:
                throw new InvalidOperationException(
                    $"The display check ({snap} --check-display) failed with exit code {process.ExitCode}; no UI test was run. {error} {Note}".Trim());
        }
    }

    /// <summary>The check's line on stdout (a warning when the display reports off but a window was drawn, e.g. on CI).</summary>
    public string Note { get; }

    private static string LocateSnap()
    {
        string configuration = typeof(DisplayAwakeFixture).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "BuildConfiguration").Value!;
        string exe = Path.Combine(FolioApp.RepoRoot, "tools", "Folio.Snap", "bin", configuration, "net10.0-windows", "Folio.Snap.exe");
        return File.Exists(exe)
            ? exe
            : throw new FileNotFoundException($"Folio.Snap.exe (the display check) was not found at '{exe}'. Build the solution first.");
    }
}
