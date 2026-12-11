using System.Diagnostics;
using System.Text;
using Xunit;

namespace Folio.Setup.Tests;

/// <summary>
/// The Win32 side without showing anything: the task dialog structure layout, starting a program and passing its exit code
/// through (a test double stands in for Velopack's Setup), and Folio-Setup.exe as a process in its non-interactive modes.
/// </summary>
public sealed unsafe class NativeTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);
    private readonly string _temp = Directory.CreateTempSubdirectory("folio-setup-native-").FullName;

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    [Fact]
    public void The_task_dialog_structures_match_CommCtrl_h_packed_to_one_byte()
    {
        Assert.Equal(8, IntPtr.Size); // win-x64 only (ADR 0701)
        Assert.Equal(12, sizeof(NativeMethods.TaskDialogButton));
        Assert.Equal(160, sizeof(NativeMethods.TaskDialogConfig));

        NativeMethods.TaskDialogConfig config = default;
        byte* start = (byte*)&config;
        Assert.Equal(4, (byte*)&config.hwndParent - start);
        Assert.Equal(20, (byte*)&config.dwFlags - start);
        Assert.Equal(36, (byte*)&config.hMainIcon - start);
        Assert.Equal(60, (byte*)&config.cButtons - start);
        Assert.Equal(64, (byte*)&config.pButtons - start);
        Assert.Equal(72, (byte*)&config.nDefaultButton - start);
        Assert.Equal(140, (byte*)&config.pfCallback - start);
        Assert.Equal(156, (byte*)&config.cxWidth - start);
    }

    [Fact]
    public void The_runner_passes_the_command_line_and_the_exit_code_through()
    {
        string editor = Path.Combine(AppContext.BaseDirectory, "Folio.Cli.TestEditor.exe");
        string log = Path.Combine(_temp, "command-line.txt");
        string commandLine = SetupCommandLine.For(editor, ["--silent", "--installto", @"C:\x y\"]);
        Environment.SetEnvironmentVariable("FOLIO_TEST_EDITOR_LOG", log);
        Environment.SetEnvironmentVariable("FOLIO_TEST_EDITOR_EXIT", "42");
        try
        {
            Assert.Equal(42, NativeMethods.RunAndWait(editor, commandLine));
        }
        finally
        {
            Environment.SetEnvironmentVariable("FOLIO_TEST_EDITOR_LOG", null);
            Environment.SetEnvironmentVariable("FOLIO_TEST_EDITOR_EXIT", null);
        }

        Assert.Equal(commandLine, File.ReadAllText(log));
    }

    [Fact]
    public void A_program_that_does_not_exist_is_a_Win32Exception()
    {
        string missing = Path.Combine(_temp, "missing.exe");
        Assert.Throws<System.ComponentModel.Win32Exception>(() => NativeMethods.RunAndWait(missing, $"\"{missing}\""));
    }

    [Fact]
    public void An_extracted_and_guarded_exe_still_runs_and_its_exit_code_comes_back()
    {
        // A copy of a small Windows tool stands in for Velopack's Setup: real extraction, the read-only guard handle held
        // while CreateProcess opens the image, real exit code. whoami rejects "--log x" with a non-zero code.
        string tool = Path.Combine(Environment.SystemDirectory, "whoami.exe");
        int expected = RunDirectly(tool, "--log x");
        Assert.NotEqual(0, expected);

        var bootstrapper = new Bootstrapper(
            new BytesPayload(File.ReadAllBytes(tool)), new NeverAsk(), new RealRunner(), new SilentReporter(), "2.0.0", _temp, _temp);
        Assert.Equal(expected, bootstrapper.Run(["--yes", "--log", "x"]));
        Assert.Empty(Directory.EnumerateDirectories(_temp, "Folio-Setup-*"));
    }

    [Fact]
    public void The_exe_prints_its_usage()
    {
        (int exit, string stdout, _) = RunSetupExe("--help");
        Assert.Equal(0, exit);
        Assert.Contains("--silent", stdout, StringComparison.Ordinal);
    }

    [Fact]
    public void The_exe_dry_run_without_a_payload_fails_with_1603_and_says_why()
    {
        // Development builds carry no payload; Pack-Folio.ps1 runs the same dry run against the packed exe and expects 0.
        (int exit, string stdout, string stderr) = RunSetupExe("--dry-run");
        Assert.Equal(ExitCodes.Failed, exit);
        Assert.Contains("Install Folio", stdout, StringComparison.Ordinal);
        Assert.Contains("Dialog: task dialog and Folio icon available.", stdout, StringComparison.Ordinal); // manifest + icon
        Assert.Contains("does not contain the Folio installer", stderr, StringComparison.Ordinal);
    }

    [Fact]
    public void The_exe_rejects_bad_arguments_with_87_without_a_window_when_unattended()
    {
        (int exit, _, string stderr) = RunSetupExe("--dry-run --frobnicate");
        Assert.Equal(ExitCodes.InvalidArguments, exit);
        Assert.Contains("Unknown argument '--frobnicate'", stderr, StringComparison.Ordinal);
    }

    private static int RunDirectly(string program, string arguments)
    {
        var start = new ProcessStartInfo(program, arguments) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        using Process process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        Assert.True(process.WaitForExit(Timeout));
        return process.ExitCode;
    }

    private static (int Exit, string Stdout, string Stderr) RunSetupExe(string arguments)
    {
        // Only modes that never show a window (--help, --dry-run, unattended errors) are run here.
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Folio-Setup.exe"), arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        using Process process = Process.Start(start)!;
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        Assert.True(process.WaitForExit(Timeout), "Folio-Setup.exe did not exit");
        return (process.ExitCode, stdout.Result, stderr.Result);
    }

    private sealed class NeverAsk : IConfirmation
    {
        public Answer Ask(ConfirmScreen screen) => throw new InvalidOperationException("--yes must not ask");

        public IReadOnlyList<string> Check() => [];
    }

    private sealed class RealRunner : ISetupRunner
    {
        public int Run(string program, string commandLine) => NativeMethods.RunAndWait(program, commandLine);
    }

    private sealed class SilentReporter : IReporter
    {
        public void Out(string text)
        {
        }

        public void Error(string message, bool showDialog) => Assert.Fail($"unexpected error: {message} (dialog {showDialog})");
    }
}
