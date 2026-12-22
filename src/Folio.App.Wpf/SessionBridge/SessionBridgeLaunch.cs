using System.IO;
using Folio.App.Wpf.Interop;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Folio.Core.Logging;
using Folio.Core.Paths;
using Folio.Core.SessionBridge;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.SessionBridge;

/// <summary>
/// The process side of <c>folio bridge</c> (ADR 0840): wires standard input and output, the pipe to the primary and the quiet
/// background start to <see cref="SessionBridgeRelay"/>, which holds all the logic. Like <c>folio mcp</c> (McpLaunch), standard
/// output carries protocol lines only: <see cref="Console.Out"/> is replaced by a null writer, logs go to the log files. No
/// window is created and nothing is activated; a primary started from here gets <c>--quiet-start</c>, and with <c>--no-start</c>
/// none is started.
/// </summary>
internal static class SessionBridgeLaunch
{
    public static int Run(LaunchOptions options, AppPaths paths, FolioLogging logging, ILogger log)
    {
        if (!IsUsable(NativeMethods.StdInputHandle) || !IsUsable(NativeMethods.StdOutputHandle))
        {
            ConsoleOutput.WriteError(
                "folio: folio bridge talks JSON lines on standard input and output, so it is started by the folio-link plugin of a Claude session.");
            return ExitCodes.UsageError;
        }

        Stream input = Console.OpenStandardInput();
        Stream output = Console.OpenStandardOutput();
        Console.SetOut(TextWriter.Null); // nothing but the relay may write to standard output

        log.LogInformation("folio bridge relaying on stdio (pid {Pid}, may start Folio: {MayStart})", Environment.ProcessId, !options.NoStart);
        InstanceIdentity identity = InstanceIdentity.ForCurrentProcess(paths);
        PipeInboxConnector connector = options.NoStart
            ? PipeInboxConnector.ToRunningFolioOnly(identity)
            : new PipeInboxConnector(identity, () =>
            {
                BackgroundPrimaryProcess started = BackgroundPrimaryProcess.Start(options);
                log.LogInformation("folio bridge: no Folio running; started quiet background primary pid {Pid}", started.ProcessId);
                return started;
            });
        int exitCode = SessionBridgeRelay.RunAsync(input, output, connector, logging.LoggerFactory.CreateLogger("Folio.SessionBridge"), CancellationToken.None)
            .GetAwaiter().GetResult();
        log.LogInformation("folio bridge: exiting with {ExitCode}", exitCode);
        return exitCode;
    }

    private static bool IsUsable(int stdHandle)
    {
        nint handle = NativeMethods.GetStdHandle(stdHandle);
        return handle != 0 && handle != -1 && NativeMethods.GetFileType(handle) != NativeMethods.FileTypeUnknown;
    }
}
