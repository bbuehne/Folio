using System.Reflection;
using Folio.App.Wpf.Automation;
using Folio.App.Wpf.Interop;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Folio.Core.Logging;
using Folio.Core.Paths;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf;

/// <summary>
/// Process entry point (ADR 0070): parse the command line, resolve the data directory, start logging, run the
/// single-instance election (ADR 0041), then either forward to the running primary and exit with its code, or
/// become the primary and run the WPF shell.
/// </summary>
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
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
        Services.ShellActivation.Configure(AutomationLaunchPolicy.NoActivate(options, paths, Environment.GetEnvironmentVariable));

        using FolioLogging logging = FolioLogging.Create(paths);
        ILogger log = logging.LoggerFactory.CreateLogger("Folio.App");
        try
        {
            return Run(options, paths, logging, log);
        }
        catch (Exception ex)
        {
            log.LogCritical(ex, "Unhandled exception during startup or shutdown");
            ConsoleOutput.WriteError($"folio: unexpected error: {ex.Message}");
            return ExitCodes.InternalError;
        }
    }

    /// <summary>The informational version of this build.</summary>
    internal static string Version =>
        typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(Program).Assembly.GetName().Version?.ToString()
        ?? "unknown";

    private static int Run(LaunchOptions options, AppPaths paths, FolioLogging logging, ILogger log)
    {
        log.LogInformation(
            "Folio {Version} starting (pid {Pid}, targets {Count}, newWindow {NewWindow}, wait {Wait}, dataDirOverride {Overridden})",
            Version, Environment.ProcessId, options.Targets.Count, options.NewWindow, options.Wait, paths.IsOverridden);

        // The handler exists before the election so the server can be started by StartAsync; it waits until
        // the shell is ready before touching any UI. It is only ever called when this process is the primary.
        var shell = new PrimaryShell(paths, logging, log);
        // Folio.Snap's channel (ADR 0110); null unless --automation with an overridden data directory (checked in Main).
        AutomationHost? automation = options.Automation ? new AutomationHost(paths, logging.LoggerFactory.CreateLogger("Folio.Automation")) : null;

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
                    },
                },
                CancellationToken.None).GetAwaiter().GetResult();
        }
        catch (InstanceUnavailableException ex)
        {
            log.LogError(ex, "No Folio instance could be reached or started");
            ConsoleOutput.WriteError($"folio: {ex.Message}");
            return ExitCodes.InstanceUnavailable;
        }
        catch (IpcRemoteErrorException ex)
        {
            log.LogError(ex, "The running Folio refused the connection");
            ConsoleOutput.WriteError($"folio: the running Folio refused the request: {ex.Message}");
            return ExitCodes.RequestRejected;
        }

        if (!launch.IsPrimary)
        {
            return Forward(launch, options, log);
        }

        log.LogInformation("Primary instance (previous primary crashed: {Crashed})", launch.PreviousPrimaryCrashed);
        return shell.Run(launch, options, automation);
    }

    private static int Forward(InstanceLaunch launch, LaunchOptions options, ILogger log)
    {
        try
        {
            // Lets the primary bring its window to the front (Windows only allows the foreground process to do so).
            // Not in no-activate mode (ADR 0114): the primary will not take the foreground anyway.
            InstanceClient client = launch.Client!;
            if (!Services.ShellActivation.NoActivate && !NativeMethods.AllowSetForegroundWindow(client.ServerProcessId))
            {
                log.LogDebug("AllowSetForegroundWindow failed for pid {Pid}", client.ServerProcessId);
            }

            // With --wait this blocks until the primary reports the documents closed (or goes away: exit 5).
            int code = launch.ForwardAsync(options, CancellationToken.None).GetAwaiter().GetResult();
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
                ConsoleOutput.WriteError("folio: " + problem);
            }

            return code;
        }
        finally
        {
            launch.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
