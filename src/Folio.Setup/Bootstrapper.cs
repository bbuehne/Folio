using System.ComponentModel;

namespace Folio.Setup;

/// <summary>The user's answer on the confirm screen.</summary>
internal enum Answer
{
    Install,
    Cancel,
}

/// <summary>Shows the confirm screen (a Win32 task dialog in the real program).</summary>
internal interface IConfirmation
{
    /// <summary>Returns the user's answer. Throws <see cref="Win32Exception"/> if the dialog cannot be shown.</summary>
    Answer Ask(ConfirmScreen screen);

    /// <summary>For <c>--dry-run</c>: checks what showing the screen needs, without showing it. Returns problems, empty if none.</summary>
    IReadOnlyList<string> Check();
}

/// <summary>Starts a program, waits for it and returns its exit code. Throws <see cref="Win32Exception"/> if it cannot start.</summary>
internal interface ISetupRunner
{
    int Run(string program, string commandLine);
}

/// <summary>Where messages go: standard output for help and dry runs, an error dialog and/or standard error for problems.</summary>
internal interface IReporter
{
    void Out(string text);

    /// <summary>Reports a problem. <paramref name="showDialog"/> is false for unattended runs, which must never block on a window.</summary>
    void Error(string message, bool showDialog);
}

/// <summary>
/// Folio-Setup.exe's flow (ADR 0732): read the arguments, ask (unless <c>--yes</c>/<c>--silent</c>), write Velopack's Setup
/// to a private temp folder, verify it, run it, pass its exit code through, delete the temp folder. Nothing is written
/// before the user chose Install.
/// </summary>
internal sealed class Bootstrapper(
    IPayloadSource payload,
    IConfirmation confirmation,
    ISetupRunner runner,
    IReporter reporter,
    string version,
    string localAppData,
    string? tempRoot = null)
{
    public int Run(IReadOnlyList<string> args)
    {
        ParseResult parsed = SetupArguments.Parse(args);
        if (parsed.Options is not { } options)
        {
            reporter.Error($"Folio-Setup: {parsed.Error}\n\n{SetupArguments.Usage}", showDialog: !LooksUnattended(args));
            return ExitCodes.InvalidArguments;
        }

        if (options.Help)
        {
            reporter.Out(SetupArguments.Usage);
            return ExitCodes.Success;
        }

        var screen = ConfirmScreen.For(version, ConfirmScreen.InstallFolder(options, localAppData));
        IReadOnlyList<string> setupArguments = SetupCommandLine.ArgumentsFor(options);

        if (options.DryRun)
        {
            return DryRun(options, screen, setupArguments);
        }

        if (!options.Unattended)
        {
            Answer answer;
            try
            {
                answer = confirmation.Ask(screen);
            }
            catch (Win32Exception ex)
            {
                reporter.Error($"Folio-Setup: the confirm screen could not be shown ({ex.Message}). Nothing was installed.", showDialog: false);
                return ExitCodes.Failed;
            }

            if (answer != Answer.Install)
            {
                return ExitCodes.Cancelled;
            }
        }

        ExtractedSetup setup;
        try
        {
            setup = ExtractedSetup.Extract(payload, tempRoot);
        }
        catch (PayloadException ex)
        {
            reporter.Error("Folio-Setup: " + ex.Message, showDialog: !options.Unattended);
            return ExitCodes.Failed;
        }

        int exitCode;
        using (setup)
        {
            try
            {
                exitCode = runner.Run(setup.Path, SetupCommandLine.For(setup.Path, setupArguments));
            }
            catch (Win32Exception ex)
            {
                reporter.Error($"Folio-Setup: the Folio installer could not be started: {ex.Message}", showDialog: !options.Unattended);
                exitCode = ExitCodes.Failed;
            }
        }

        if (!setup.Removed)
        {
            // Not an install failure: say where the leftover is so it can be deleted by hand.
            reporter.Error($"Folio-Setup: the temporary folder {setup.Folder} could not be deleted. You can delete it.", showDialog: false);
        }

        return exitCode;
    }

    private int DryRun(SetupOptions options, ConfirmScreen screen, IReadOnlyList<string> setupArguments)
    {
        reporter.Out("Dry run: nothing is shown or installed.");
        reporter.Out(options.Unattended ? "Confirm screen: skipped (--yes or --silent)." : "Confirm screen:");
        reporter.Out(screen.ToText());
        IReadOnlyList<string> dialogProblems = confirmation.Check();
        reporter.Out(dialogProblems.Count == 0 ? "Dialog: task dialog and Folio icon available." : "Dialog problems: " + string.Join("; ", dialogProblems));
        try
        {
            using ExtractedSetup setup = ExtractedSetup.Extract(payload, tempRoot);
            reporter.Out($"Installer: {setup.Length} bytes, SHA-256 verified, written to {setup.Path}");
            reporter.Out("Would run: " + SetupCommandLine.For(setup.Path, setupArguments));
            setup.Dispose();
            reporter.Out(setup.Removed ? "Temporary folder removed." : $"Temporary folder NOT removed: {setup.Folder}");
            return setup.Removed && dialogProblems.Count == 0 ? ExitCodes.Success : ExitCodes.Failed;
        }
        catch (PayloadException ex)
        {
            reporter.Error("Folio-Setup: " + ex.Message, showDialog: false);
            return ExitCodes.Failed;
        }
    }

    private static bool LooksUnattended(IReadOnlyList<string> args) =>
        args.Any(a => a.ToLowerInvariant() is "-y" or "--yes" or "/yes" or "-s" or "--silent" or "/s" or "/silent" or "--dry-run");
}
