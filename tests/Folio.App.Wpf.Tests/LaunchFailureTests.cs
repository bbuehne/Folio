using Folio.Core.CommandLine;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>The decision behind the message of a launch that exits 3 (folio-lt8, ADR 0810). No window is created.</summary>
public sealed class LaunchFailureTests
{
    private static (List<string> Stderr, List<(string Title, string Message)> Shown, Action<int, bool> Run) Harness()
    {
        List<string> stderr = [];
        List<(string, string)> shown = [];
        return (stderr, shown, (code, reaches) => LaunchFailure.Report(
            code, "reason", "folio: reason", @"C:\logs", stderr.Add, () => reaches, (t, m) => shown.Add((t, m))));
    }

    [Fact]
    public void A_launch_with_no_output_target_shows_one_message_and_still_writes_stderr()
    {
        var (stderr, shown, run) = Harness();

        run(ExitCodes.InstanceUnavailable, false);

        Assert.Equal(["folio: reason"], stderr);
        (string title, string message) = Assert.Single(shown);
        Assert.Equal("Folio", title);
        Assert.Contains("could not reach a running copy", message, StringComparison.Ordinal);
        Assert.Contains("reason", message, StringComparison.Ordinal);
        Assert.Contains(@"C:\logs", message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_launch_whose_stderr_reaches_a_console_or_a_pipe_shows_no_message()
    {
        var (stderr, shown, run) = Harness();

        run(ExitCodes.InstanceUnavailable, true);

        Assert.Equal(["folio: reason"], stderr);
        Assert.Empty(shown);
    }

    [Theory]
    [InlineData(ExitCodes.InstanceUnavailable, "could not reach a running copy")]
    [InlineData(ExitCodes.RequestRejected, "did not accept the request")]
    [InlineData(ExitCodes.WaitAborted, "exited before the documents were closed")]
    [InlineData(99, "could not complete the launch")]
    public void The_message_says_what_happened_for_each_exit_code(int exitCode, string expected)
    {
        string message = LaunchFailure.DialogMessage(exitCode, "detail", @"C:\logs");

        Assert.Contains(expected, message, StringComparison.Ordinal);
        Assert.Contains("detail", message, StringComparison.Ordinal);
    }
}
