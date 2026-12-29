using System.Reflection;
using Folio.App.Wpf.Automation;
using Folio.App.Wpf.Interop;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Folio.Core.Logging;
using Folio.Core.Paths;
using Folio.Core.Updates;
using Folio.App.Wpf.Updates;
using Folio.ViewModels.Updates;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf;

/// <summary>
/// Process entry point (ADR 0070): parse the command line, resolve the data directory, start logging, run the
/// single-instance election (ADR 0041), then either forward to the running primary and exit with its code, or
/// become the primary and run the WPF shell. Velopack's startup code runs before all of that (ADR 0700).
/// </summary>
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // First, before anything else (ADR 0700): an install, update or uninstall hook runs here and exits the process.
        // Run() is called here, in the entry point, as Velopack requires; dev and test starts skip it (VelopackStartup).
        if (VelopackStartup.ShouldRun(args))
        {
            VelopackStartup.Configure(Velopack.VelopackApp.Build(), args).Run();
        }

        CommandLineParseResult parsed = CommandLineParser.Parse(args, Environment.CurrentDirectory);
        switch (parsed.Action)
        {
            case CommandLineAction.ShowHelp:
                ConsoleOutput.WriteOut(CommandLineParser.HelpText);
                return ExitCodes.Success;
            case CommandLineAction.ShowVersion:
                ConsoleOutput.WriteOut("Folio " + Version);
                return ExitCodes.Success;
            case CommandLineAction.Error:
                ConsoleOutput.WriteError($"folio: {parsed.Error}{Environment.NewLine}Use --help to see the options.");
                return parsed.ExitCode;
        }

        LaunchOptions options = parsed.Options!;
        AppPaths paths;
        try
        {
            paths = AppPaths.FromEnvironment(options.DataDir);
        }
        catch (ArgumentException ex)
        {
            // Only FOLIO_DATA_DIR can get here (the parser already made --data-dir absolute).
            ConsoleOutput.WriteError($"folio: {ex.Message}");
            return ExitCodes.UsageError;
        }
        catch (InvalidOperationException ex)
        {
            ConsoleOutput.WriteError($"folio: {ex.Message}");
            return ExitCodes.InternalError;
        }

        if (AutomationLaunchPolicy.Validate(options, paths) is { } automationError)
        {
            ConsoleOutput.WriteError($"folio: {automationError}");
            return ExitCodes.UsageError;
        }

        // Automation and UI test runs never take the foreground (ADR 0114).
        Services.ShellActivation.Configure(
            AutomationLaunchPolicy.NoActivate(options, paths, Environment.GetEnvironmentVariable),
            Environment.GetEnvironmentVariable(TestMonitor.EnvironmentVariable));

        using FolioLogging logging = FolioLogging.Create(paths);
        ILogger log = logging.LoggerFactory.CreateLogger("Folio.App");
        if (Services.ShellActivation.NoActivate)
        {
            // A no-activate window that is activated anyway is logged with its stack (folio-8gx.7): the UI tests' foreground
            // guard then has a cause to point at in the test Folio's log.
            ILogger activationLog = logging.LoggerFactory.CreateLogger("Folio.Activation");
            Services.ShellActivation.ReportActivationsTo(report => activationLog.LogWarning("{Report}", report));
        }

        // The crash handler (ADR 0800): from here on, an unhandled exception on any thread is logged and reported, and once
        // the primary's session exists its unsaved buffers are written first.
        var crash = new CrashHandler(paths, logging, log, Version, DateTimeOffset.Now);
        crash.InstallProcessHandlers();
        try
        {
            return Run(options, paths, logging, log, crash);
        }
        catch (Exception ex)
        {
            crash.HandleFatal("Program.Main (startup or shutdown)", ex);
            ConsoleOutput.WriteError($"folio: unexpected error: {ex.Message}");
            return ExitCodes.InternalError;
        }
        finally
        {
            crash.UninstallProcessHandlers(); // before logging is disposed
        }
    }

    /// <summary>The informational version of this build.</summary>
    internal static string Version =>
        typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(Program).Assembly.GetName().Version?.ToString()
        ?? "unknown";

    private static int Run(LaunchOptions options, AppPaths paths, FolioLogging logging, ILogger log, CrashHandler crash)
    {
        log.LogInformation(
            "Folio {Version} starting (pid {Pid}, targets {Count}, newWindow {NewWindow}, wait {Wait}, background {Background}, dataDirOverride {Overridden})",
            Version, Environment.ProcessId, options.Targets.Count, options.NewWindow, options.Wait, options.BackgroundPrimary, paths.IsOverridden);

        if (options.Mcp)
        {
            // folio mcp (ADR 0710): a stdio MCP server that forwards to the primary; never the primary itself.
            return Mcp.McpLaunch.Run(options, paths, logging, log, Version);
        }

        if (options.SessionBridge)
        {
            // folio bridge (ADR 0840): relays one Claude session to the primary's inbox; never the primary itself.
            return SessionBridge.SessionBridgeLaunch.Run(options, paths, logging, log);
        }

        if (options.AskOpen)
        {
            // folio --ask-open (ADR 0881): passes one connector request to a running Folio; never the primary itself.
            return OpenRequests.AskOpenLaunch.Run(paths, log);
        }

        if (options.Wait)
        {
            // A --wait launch is never the primary (ADR 0150): it starts one in the background when none runs, then
            // forwards like any second launch, so the user's Folio keeps running after the waited-for tab closes.
            return RunWaitingLaunch(options, paths, log);
        }

        // The handler exists before the election so the server can be started by StartAsync; it waits until
        // the shell is ready before touching any UI. It is only ever called when this process is the primary.
        var shell = new PrimaryShell(paths, logging, log, crash);
        // Folio.Snap's channel (ADR 0110); null unless --automation with an overridden data directory (checked in Main).
        AutomationHost? automation = options.Automation ? new AutomationHost(paths, logging.LoggerFactory.CreateLogger("Folio.Automation")) : null;
        // The display commands of folio mcp (ADR 0711); always offered by a primary.
        var display = new Display.DisplayHost(logging.LoggerFactory.CreateLogger("Folio.Display"));
        // The inbox of Claude sessions (ADR 0840 decision 7, ADR 0844): always offered by a primary; while connections.claudeSessions
        // is off a hello waits while Folio asks the person (ADR 0844 amendment); the gate follows the setting live.
        var inbox = new Folio.Core.SessionBridge.InboxHostBridge();
        // Connectors that ask to open a project file (ADR 0881): always offered; refused as "off" while connections.openRequests is off.
        var openRequests = new OpenRequests.OpenRequestHostBridge();

        InstanceLaunch launch;
        try
        {
            launch = SingleInstance.StartAsync(
                InstanceIdentity.ForCurrentProcess(paths),
                shell.HandleOpenRequestAsync,
                new SingleInstanceOptions
                {
                    Server = new InstanceServerOptions
                    {
                        ConnectionError = ex => log.LogWarning(ex, "IPC connection failed"),
                        Automation = automation?.Endpoint,
                        Display = display.Endpoint,
                        Inbox = inbox.Endpoint,
                        OpenRequests = openRequests.Endpoint,
                    },
                },
                CancellationToken.None).GetAwaiter().GetResult();
        }
        catch (InstanceUnavailableException ex)
        {
            log.LogError(ex, "No Folio instance could be reached or started");
            ReportLaunchFailure(ExitCodes.InstanceUnavailable, ex.Message, $"folio: {ex.Message}", paths);
            return ExitCodes.InstanceUnavailable;
        }
        catch (IpcRemoteErrorException ex)
        {
            log.LogError(ex, "The running Folio refused the connection");
            ReportLaunchFailure(ExitCodes.RequestRejected, ex.Message, $"folio: the running Folio refused the request: {ex.Message}", paths);
            return ExitCodes.RequestRejected;
        }

        if (!launch.IsPrimary && options.BackgroundPrimary)
        {
            // Another launch became the primary first (ADR 0150); the waiting launch that started this one connects
            // to that primary. Forwarding an empty request would only bring a window forward, so just leave.
            log.LogInformation("Background primary not needed: pid {Pid} is the primary", launch.Client!.ServerProcessId);
            launch.DisposeAsync().AsTask().GetAwaiter().GetResult();
            return ExitCodes.Success;
        }

        if (!launch.IsPrimary)
        {
            if (VelopackStartup.IsFirstRun)
            {
                // Setup started this copy while another Folio was already the primary: no first-run notice (ADR 0731 amendment).
                log.LogWarning("First run after install, but another Folio is the primary; the first-run notice is not shown");
            }

            return Forward(launch, options, paths, log, CancellationToken.None);
        }

        log.LogInformation("Primary instance (previous primary crashed: {Crashed})", launch.PreviousPrimaryCrashed);
        // Only the primary checks for updates, and never in test, automation or dev runs (ADR 0702).
        UpdateAvailability availability = UpdatePolicy.Evaluate(new UpdateEnvironment(
            IsInstalled: VelopackStartup.InstallRoot is not null,
            DataDirectoryOverridden: paths.IsOverridden,
            AutomationMode: options.Automation,
            DisableVariable: Environment.GetEnvironmentVariable(UpdatePolicy.DisableEnvironmentVariable)));
        // The simulated updater of the UI tests and screenshots (ADR 0826) replaces Velopack only with an overridden data folder.
        TestUpdateService? simulatedUpdates = TestUpdateService.FromEnvironment(
            paths.IsOverridden, Environment.GetEnvironmentVariable, Version, logging.LoggerFactory.CreateLogger("Folio.Updates"));
        VelopackUpdateService? velopack = simulatedUpdates is null
            ? new VelopackUpdateService(availability, UpdateFeed.Default, Version, logging.LoggerFactory.CreateLogger("Folio.Updates"))
            : null;
        IUpdateService updates = (IUpdateService?)simulatedUpdates ?? velopack!;
        // The first run after Setup (ADR 0731 amendment): what an installed copy describes (or the test hook's simulated install),
        // and whether this start shows the first-run notice and Getting Started.
        Folio.Core.Integration.WelcomeInstallInfo? install = Folio.Core.Integration.FirstRunWelcome.Describe(
            VelopackStartup.InstallRoot,
            paths.IsOverridden,
            options.Automation,
            Environment.GetEnvironmentVariable(Folio.Core.Integration.FirstRunWelcome.TestInstallRootVariable),
            UpdateFeed.Default);
        bool firstRun = Folio.Core.Integration.FirstRunWelcome.ShowAtStart(
            install,
            VelopackStartup.IsFirstRun,
            Environment.GetEnvironmentVariable(Folio.Core.Integration.FirstRunWelcome.TestFirstRunVariable),
            options.BackgroundPrimary);
        log.LogInformation("Velopack first run {FirstRun}; install described {Described}, first-run notice at start {Shown}", VelopackStartup.IsFirstRun, install is not null, firstRun);
        int exitCode = shell.Run(launch, options, updates, automation, display, install, firstRun, inbox, openRequests);
        shell.CompleteCleanExit(); // every store is written: this run ended cleanly (ADR 0800)
        // Last: every window is closed and every store flushed. The updater waits for this process to exit (ADR 0703).
        velopack?.ApplyScheduledUpdate();
        return exitCode;
    }

    /// <summary>
    /// A <c>--wait</c> launch (ADR 0150): connect to the running primary, or start a background primary and connect to
    /// it, then forward with <c>--wait</c>. Ctrl+C or Ctrl+Break in the caller's console stops waiting (exit 6); the
    /// documents stay open.
    /// </summary>
    private static int RunWaitingLaunch(LaunchOptions options, AppPaths paths, ILogger log)
    {
        using var cancel = new CancellationTokenSource();
        ConsoleCancel.Listen(cancel);

        InstanceLaunch launch;
        try
        {
            launch = SingleInstance.ConnectOrStartPrimaryAsync(
                InstanceIdentity.ForCurrentProcess(paths),
                () =>
                {
                    BackgroundPrimaryProcess started = BackgroundPrimaryProcess.Start(options);
                    log.LogInformation("No Folio running; started background primary pid {Pid}", started.ProcessId);
                    return started;
                },
                new SingleInstanceOptions(),
                cancel.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            log.LogInformation("--wait launch cancelled before it reached Folio");
            ConsoleOutput.WriteError("folio: cancelled.");
            return ExitCodes.WaitCancelled;
        }
        catch (Exception ex) when (ex is InstanceUnavailableException or System.ComponentModel.Win32Exception)
        {
            log.LogError(ex, "No Folio instance could be reached or started for --wait");
            ReportLaunchFailure(ExitCodes.InstanceUnavailable, ex.Message, $"folio: {ex.Message}", paths);
            return ExitCodes.InstanceUnavailable;
        }
        catch (IpcRemoteErrorException ex)
        {
            log.LogError(ex, "The running Folio refused the connection");
            ReportLaunchFailure(ExitCodes.RequestRejected, ex.Message, $"folio: the running Folio refused the request: {ex.Message}", paths);
            return ExitCodes.RequestRejected;
        }

        return Forward(launch, options, paths, log, cancel.Token);
    }

    /// <summary>Tells the user a launch failed: stderr always, plus one error message when stderr reaches nobody (<see cref="LaunchFailure"/>).</summary>
    private static void ReportLaunchFailure(int exitCode, string detail, string stderrText, AppPaths paths) =>
        LaunchFailure.Report(
            exitCode,
            detail,
            stderrText,
            paths.LogsDirectory,
            ConsoleOutput.WriteError,
            () => ConsoleOutput.ReachesUser,
            static (title, message) => Services.ShellActivation.ShowError(null, title, message));

    private static int Forward(InstanceLaunch launch, LaunchOptions options, AppPaths paths, ILogger log, CancellationToken cancellationToken)
    {
        try
        {
            // Lets the primary bring its window to the front (Windows only allows the foreground process to do so).
            // Not in no-activate mode (ADR 0114): the primary will not take the foreground anyway.
            InstanceClient client = launch.Client!;
            if (Services.ShellActivation.AllowForegroundFor(client.ServerProcessId) == Services.ShellActivation.ForegroundGrant.Failed)
            {
                log.LogDebug("AllowSetForegroundWindow failed for pid {Pid}", client.ServerProcessId);
            }

            // With --wait this blocks until the primary reports the documents closed (or goes away: exit 5).
            int code;
            try
            {
                code = launch.ForwardAsync(options, cancellationToken).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Closing the pipe tells the primary to stop tracking this request; its tabs stay open (ADR 0150).
                log.LogInformation("--wait cancelled; the documents stay open in pid {Pid}", client.ServerProcessId);
                ConsoleOutput.WriteError("folio: stopped waiting; the documents stay open in Folio.");
                return ExitCodes.WaitCancelled;
            }

            log.LogInformation("Forwarded to primary pid {Pid}; exit code {Code}", client.ServerProcessId, code);
            string? problem = code switch
            {
                ExitCodes.InstanceUnavailable => "the running Folio went away before it accepted the request; nothing was opened.",
                ExitCodes.RequestRejected => "the running Folio rejected the request.",
                ExitCodes.WaitAborted => "the running Folio exited before the documents were closed.",
                _ => null,
            };
            if (problem is not null)
            {
                ReportLaunchFailure(code, problem, "folio: " + problem, paths);
            }

            return code;
        }
        finally
        {
            launch.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
