using System.ComponentModel;
using Xunit;

namespace Folio.Setup.Tests;

/// <summary>The whole flow with fakes for the dialog, the runner and the output. No window, no real installer.</summary>
public sealed class BootstrapperTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("folio-setup-flow-").FullName;
    private readonly FakeConfirmation _confirmation = new();
    private readonly FakeRunner _runner = new();
    private readonly FakeReporter _reporter = new();
    private IPayloadSource _payload = new BytesPayload([0x4D, 0x5A, 1, 2, 3]);

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    private int Run(params string[] args) =>
        new Bootstrapper(_payload, _confirmation, _runner, _reporter, "2.0.0", @"C:\Users\pat\AppData\Local", _temp).Run(args);

    [Fact]
    public void Cancel_installs_nothing_and_writes_nothing()
    {
        _confirmation.Answer = Answer.Cancel;

        Assert.Equal(ExitCodes.Cancelled, Run());
        Assert.Equal(1, _confirmation.Asked);
        Assert.Null(_runner.Program);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_temp));
    }

    [Fact]
    public void The_screen_shows_the_version_and_the_install_folder()
    {
        _confirmation.Answer = Answer.Cancel;
        Run("--installto", @"D:\Apps\Folio");

        Assert.Equal("Install Folio 2.0.0?", _confirmation.Screen!.MainInstruction);
        Assert.Contains(@"D:\Apps\Folio", _confirmation.Screen.Content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(-1)]
    public void Install_runs_the_verified_copy_and_passes_its_exit_code_through(int setupExitCode)
    {
        _runner.ExitCode = setupExitCode;

        Assert.Equal(setupExitCode, Run());
        Assert.Equal(1, _confirmation.Asked);
        Assert.Equal([0x4D, 0x5A, 1, 2, 3], _runner.BytesSeen);
        Assert.Equal($"\"{_runner.Program}\"", _runner.CommandLine);
        Assert.StartsWith(_temp, _runner.Program, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_temp)); // the temp copy is gone
        Assert.Empty(_reporter.Errors);
    }

    [Fact]
    public void Yes_skips_the_screen()
    {
        Assert.Equal(0, Run("--yes"));
        Assert.Equal(0, _confirmation.Asked);
        Assert.Equal($"\"{_runner.Program}\"", _runner.CommandLine);
    }

    [Fact]
    public void Silent_skips_the_screen_and_makes_Setup_silent()
    {
        Assert.Equal(0, Run("/S", "--log", @"C:\logs\setup.log"));
        Assert.Equal(0, _confirmation.Asked);
        Assert.Equal($"\"{_runner.Program}\" --silent --log C:\\logs\\setup.log", _runner.CommandLine);
    }

    [Fact]
    public void Bad_arguments_return_87_and_show_a_dialog_only_when_attended()
    {
        Assert.Equal(ExitCodes.InvalidArguments, Run("--frobnicate"));
        Assert.True(Assert.Single(_reporter.Errors).ShowDialog);

        _reporter.Errors.Clear();
        Assert.Equal(ExitCodes.InvalidArguments, Run("--silent", "--frobnicate"));
        Assert.False(Assert.Single(_reporter.Errors).ShowDialog);
        Assert.Null(_runner.Program);
        Assert.Equal(0, _confirmation.Asked);
    }

    [Fact]
    public void Help_prints_the_usage()
    {
        Assert.Equal(0, Run("/?"));
        Assert.Contains("--silent", Assert.Single(_reporter.Output), StringComparison.Ordinal);
        Assert.Equal(0, _confirmation.Asked);
    }

    [Fact]
    public void A_missing_payload_is_reported_after_Install_and_returns_1603()
    {
        _payload = new BytesPayload(null);

        Assert.Equal(ExitCodes.Failed, Run());
        (string message, bool dialog) = Assert.Single(_reporter.Errors);
        Assert.Contains("does not contain the Folio installer", message, StringComparison.Ordinal);
        Assert.True(dialog);
        Assert.Null(_runner.Program);
    }

    [Fact]
    public void A_damaged_payload_returns_1603_without_running_anything()
    {
        _payload = new BytesPayload([1, 2, 3], expectedSha256: new string('0', 64));

        Assert.Equal(ExitCodes.Failed, Run("--silent"));
        Assert.False(Assert.Single(_reporter.Errors).ShowDialog);
        Assert.Null(_runner.Program);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_temp));
    }

    [Fact]
    public void Setup_that_cannot_start_returns_1603_and_is_cleaned_up()
    {
        _runner.Throw = new Win32Exception(193); // ERROR_BAD_EXE_FORMAT

        Assert.Equal(ExitCodes.Failed, Run());
        Assert.Contains("could not be started", Assert.Single(_reporter.Errors).Message, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_temp));
    }

    [Fact]
    public void A_dialog_that_cannot_be_shown_installs_nothing()
    {
        _confirmation.Throw = new Win32Exception(5);

        Assert.Equal(ExitCodes.Failed, Run());
        Assert.Null(_runner.Program);
        Assert.Contains("Nothing was installed", Assert.Single(_reporter.Errors).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Dry_run_shows_and_runs_nothing_but_checks_the_payload_and_cleans_up()
    {
        Assert.Equal(0, Run("--dry-run"));

        Assert.Equal(0, _confirmation.Asked);
        Assert.Equal(1, _confirmation.Checked);
        Assert.Null(_runner.Program);
        string output = string.Join('\n', _reporter.Output);
        Assert.Contains("Install Folio 2.0.0?", output, StringComparison.Ordinal);
        Assert.Contains("SHA-256 verified", output, StringComparison.Ordinal);
        Assert.Contains("Would run: \"" + _temp, output, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Temporary folder removed.", output, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_temp));
    }

    [Fact]
    public void Dry_run_fails_when_the_payload_or_the_dialog_is_not_right()
    {
        _payload = new BytesPayload(null);
        Assert.Equal(ExitCodes.Failed, Run("--dry-run"));
        Assert.False(Assert.Single(_reporter.Errors).ShowDialog);

        _payload = new BytesPayload([1]);
        _confirmation.Problems = ["icon missing"];
        Assert.Equal(ExitCodes.Failed, Run("--dry-run"));
        Assert.Contains(_reporter.Output, line => line.Contains("icon missing", StringComparison.Ordinal));
    }

    private sealed class FakeConfirmation : IConfirmation
    {
        public Answer Answer { get; set; } = Answer.Install;

        public Win32Exception? Throw { get; set; }

        public IReadOnlyList<string> Problems { get; set; } = [];

        public int Asked { get; private set; }

        public int Checked { get; private set; }

        public ConfirmScreen? Screen { get; private set; }

        public Answer Ask(ConfirmScreen screen)
        {
            Asked++;
            Screen = screen;
            return Throw is null ? Answer : throw Throw;
        }

        public IReadOnlyList<string> Check()
        {
            Checked++;
            return Problems;
        }
    }

    private sealed class FakeRunner : ISetupRunner
    {
        public int ExitCode { get; set; }

        public Win32Exception? Throw { get; set; }

        public string? Program { get; private set; }

        public string? CommandLine { get; private set; }

        public byte[]? BytesSeen { get; private set; }

        public int Run(string program, string commandLine)
        {
            Program = program;
            CommandLine = commandLine;
            BytesSeen = File.ReadAllBytes(program); // it exists, verified, while Setup runs
            return Throw is null ? ExitCode : throw Throw;
        }
    }

    private sealed class FakeReporter : IReporter
    {
        public List<string> Output { get; } = [];

        public List<(string Message, bool ShowDialog)> Errors { get; } = [];

        public void Out(string text) => Output.Add(text);

        public void Error(string message, bool showDialog) => Errors.Add((message, showDialog));
    }
}
