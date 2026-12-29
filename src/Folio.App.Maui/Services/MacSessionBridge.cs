using System.Diagnostics;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Folio.Core.Logging;
using Folio.Core.Paths;
using Folio.Core.SessionBridge;
using Foundation;
using Microsoft.Extensions.Logging;
using Microsoft.Win32.SafeHandles;

namespace Folio.App.Maui.Services;

/// <summary>
/// <c>Folio.App.Maui bridge</c>: the process between one Claude session and the running Folio (ADR 0840, 0902). It ends before UIKit
/// would start, so it has no window and no place in the Dock. Standard output carries protocol lines only; the log goes to the log files.
/// </summary>
internal static class MacSessionBridge
{
    public static int Run(LaunchOptions options)
    {
        AppPaths paths = AppPaths.FromEnvironment(options.DataDir);
        using FolioLogging logging = FolioLogging.Create(paths);
        ILogger log = logging.LoggerFactory.CreateLogger("Folio");
        int code;
        try
        {
            // Console.OpenStandardInput does not exist in a Mac Catalyst app.
            using FileStream input = Standard(0, FileAccess.Read);
            using FileStream output = Standard(1, FileAccess.Write);
            log.LogInformation("Folio bridge relaying on standard input and output (pid {Pid}, may start Folio: {MayStart})", Environment.ProcessId, !options.NoStart);
            InstanceIdentity identity = InstanceIdentity.ForCurrentProcess(paths);
            PipeInboxConnector connector = options.NoStart
                ? PipeInboxConnector.ToRunningFolioOnly(identity)
                : new PipeInboxConnector(identity, () => BackgroundFolio.Start(paths.OverrideRoot, log));
            code = Task.Run(() => SessionBridgeRelay.RunAsync(input, output, connector, logging.LoggerFactory.CreateLogger("Folio.SessionBridge"), CancellationToken.None))
                .GetAwaiter().GetResult();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.LogError(ex, "Folio bridge has no usable standard input and output");
            Console.Error.WriteLine("folio: the bridge talks on standard input and output, so it is started by the folio-link mod of a Claude session.");
            code = ExitCodes.UsageError;
        }

        log.LogInformation("Folio bridge: exiting with {ExitCode}", code);
        logging.TryFlush(TimeSpan.FromSeconds(2));
        return code;
    }

    private static FileStream Standard(int handle, FileAccess access) => new(new SafeFileHandle(handle, ownsHandle: false), access, bufferSize: 0, isAsync: false);

    /// <summary>
    /// A Folio that macOS starts behind the window in use. Not a child process: macOS would count it as part of the terminal, and ask for
    /// access to folders in the terminal's name. <c>open</c> does not say which process it started, so this knows only whether that worked.
    /// </summary>
    private sealed class BackgroundFolio : IStartedPrimary
    {
        private readonly Process _open;

        private BackgroundFolio(Process open) => _open = open;

        public int ProcessId => _open.Id;

        public bool HasExited => _open.HasExited && _open.ExitCode != 0;

        public int ExitCode => _open.ExitCode;

        public static BackgroundFolio Start(string? dataDir, ILogger log)
        {
            var info = new ProcessStartInfo("/usr/bin/open") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in MacCommandLine.OpenArguments(NSBundle.MainBundle.BundlePath, dataDir)) info.ArgumentList.Add(argument);
            Process open = Process.Start(info) ?? throw new InvalidOperationException("macOS did not start /usr/bin/open.");
            log.LogInformation("Folio bridge: no Folio is running; macOS was asked to start one in the background");
            return new BackgroundFolio(open);
        }

        public void Dispose() => _open.Dispose();
    }
}
