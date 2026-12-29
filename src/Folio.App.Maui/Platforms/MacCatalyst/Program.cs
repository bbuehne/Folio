using Folio.App.Maui.Services;
using Folio.Core.CommandLine;
using Folio.Core.Diagnostics;
using Folio.Core.Ipc;
using Folio.Core.Logging;
using Folio.Core.Paths;
using Folio.Core.SessionBridge;
using Foundation;
using Microsoft.Extensions.Logging;
using UIKit;

namespace Folio.App.Maui;

public static class Program
{
    public static int Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        MacCommandLine line = MacCommandLine.Parse(args, Environment.CurrentDirectory);
        if (line.Error is { } wrong)
        {
            Console.Error.WriteLine("folio: " + wrong);
            return ExitCodes.UsageError;
        }

        if (line.Bridge is { } bridge) return MacSessionBridge.Run(bridge);

        string[] files = [.. line.Paths.Where(a => File.Exists(a) || Directory.Exists(a)).Select(Path.GetFullPath)];
        AppPaths paths = AppPaths.FromEnvironment(line.DataDir);
        using FolioLogging logging = FolioLogging.Create(paths);
        ILogger log = logging.LoggerFactory.CreateLogger("Folio");
        log.LogInformation("Folio for Mac starting (pid {Pid}, files {Count}, dataDirOverride {Overridden})", Environment.ProcessId, files.Length, paths.IsOverridden);

        // macOS must not bring windows back by itself: Folio restores its own session (ADR 0100).
        NSUserDefaults.StandardUserDefaults.SetBool(false, "NSQuitAlwaysKeepsWindows");

        var inbox = new InboxHostBridge(); // before the server that needs its endpoint; a session waits until the shell attaches the Inbox
        var shell = new MacShell(paths, logging, files, inbox);
        InstanceLaunch launch;
        try
        {
            // Two copies on one data folder would overwrite each other's unsaved text.
            launch = Task.Run(() => SingleInstance.StartAsync(
                InstanceIdentity.ForCurrentProcess(paths),
                shell.HandleOpenRequestAsync,
                new SingleInstanceOptions
                {
                    Server = new InstanceServerOptions
                    {
                        ConnectionError = ex => log.LogWarning(ex, "A connection to another program failed"),
                        Inbox = inbox.Endpoint,
                    },
                },
                CancellationToken.None)).GetAwaiter().GetResult();
        }
        catch (Exception ex) when (ex is InstanceUnavailableException or IpcRemoteErrorException)
        {
            log.LogError(ex, "No Folio instance could be reached or started");
            Console.Error.WriteLine("folio: " + ex.Message);
            logging.TryFlush(TimeSpan.FromSeconds(2));
            return ExitCodes.InstanceUnavailable;
        }

        if (!launch.IsPrimary && line.IsBackground)
        {
            log.LogInformation("Another Folio is running already; this one was only to be there for a Claude session");
            Task.Run(() => launch.DisposeAsync().AsTask()).GetAwaiter().GetResult();
            logging.TryFlush(TimeSpan.FromSeconds(2));
            return ExitCodes.Success;
        }

        if (!launch.IsPrimary)
        {
            int code = Task.Run(() => launch.ForwardAsync(
                new LaunchOptions(Environment.CurrentDirectory, [.. files.Select(f => new OpenTarget(f, null))], newWindow: false, wait: false, dataDir: null), CancellationToken.None)).GetAwaiter().GetResult();
            log.LogInformation("Another Folio is running; it was given the files (exit code {Code})", code);
            logging.TryFlush(TimeSpan.FromSeconds(2));
            return code;
        }

        shell.Launch = launch;
        MacShell.Current = shell;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => shell.OnFatal(e.ExceptionObject as Exception);
        // Folio restores its own windows with their unsaved text. The Mac would open the ones it remembers beside them, empty.
        using var defaults = new NSDictionary("NSQuitAlwaysKeepsWindows", false, "ApplePersistenceIgnoreState", true);
        NSUserDefaults.StandardUserDefaults.RegisterDefaults(defaults);
        if (line.IsBackground) MacAppKit.StartBehind(() => log.LogWarning("macOS did not give Folio its place in the Dock back after a start in the background"));
        UIApplication.Main(args, null, typeof(AppDelegate));
        return 0;
    }
}
