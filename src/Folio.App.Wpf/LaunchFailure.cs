using Folio.Core.CommandLine;

namespace Folio.App.Wpf;

/// <summary>
/// What a launch that cannot reach or become the primary tells the user (folio-lt8, ADR 0810). The text always goes to
/// stderr and the log. A GUI-subsystem launch from Explorer, a shortcut or a file association has nowhere for stderr to go
/// and used to exit with code 3 and nothing visible, so then (and only then) one error message is shown too, through
/// <see cref="Services.ShellActivation.ShowError"/>, which keeps no-activate and quiet-start runs from taking the foreground.
/// A caller with a console, a pipe or a file (scripts, git, tests that capture output) gets stderr and no dialog, so
/// automation that reads the exit code never waits on a message box.
/// </summary>
internal static class LaunchFailure
{
    /// <summary>The decision: a dialog is shown only when the text written to stderr reaches nobody.</summary>
    internal static bool ShouldShowDialog(bool outputReachesUser) => !outputReachesUser;

    /// <summary>The dialog text for <paramref name="exitCode"/>; <paramref name="detail"/> is the reason Core reported.</summary>
    internal static string DialogMessage(int exitCode, string detail, string logsDirectory)
    {
        string what = exitCode switch
        {
            ExitCodes.InstanceUnavailable => "Folio could not reach a running copy of itself, or start one to take over. Nothing was opened.",
            ExitCodes.RequestRejected => "The running copy of Folio did not accept the request. Nothing was opened.",
            ExitCodes.WaitAborted => "The running copy of Folio exited before the documents were closed.",
            _ => "Folio could not complete the launch.",
        };
        string advice = exitCode == ExitCodes.InstanceUnavailable
            ? "A previous Folio may still be shutting down, or another program is using Folio's connection name. Wait a few seconds and start Folio again."
            : "Start Folio again.";
        return $"{what}\n\n{detail}\n\n{advice}\nIf it keeps happening, the log is in {logsDirectory}";
    }

    /// <summary>
    /// Reports a failed launch: <paramref name="writeError"/> always gets <paramref name="stderrText"/>; then, when
    /// <paramref name="outputReachesUser"/> says nothing saw it, <paramref name="showError"/> gets the dialog text. The three
    /// effects are passed in so the decision is tested without a window.
    /// </summary>
    internal static void Report(
        int exitCode,
        string detail,
        string stderrText,
        string logsDirectory,
        Action<string> writeError,
        Func<bool> outputReachesUser,
        Action<string, string> showError)
    {
        ArgumentNullException.ThrowIfNull(writeError);
        ArgumentNullException.ThrowIfNull(outputReachesUser);
        ArgumentNullException.ThrowIfNull(showError);
        writeError(stderrText);
        if (ShouldShowDialog(outputReachesUser()))
        {
            showError("Folio", DialogMessage(exitCode, detail, logsDirectory));
        }
    }
}
