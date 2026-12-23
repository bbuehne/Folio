using System.IO;
using Folio.App.Wpf.Interop;
using Folio.Core.CommandLine;
using Folio.Core.Comments;
using Folio.Core.Ipc;
using Folio.Core.Logging;
using Folio.Core.Mcp;
using Folio.Core.Paths;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.Mcp;

/// <summary>
/// The process side of <c>folio mcp</c> (folio-8mi, ADR 0710): serves MCP on standard input and output until the client
/// closes standard input. All protocol and tool logic is in <c>Folio.Core.Mcp</c>; this only wires the process's streams,
/// the pipe to the primary and the background start (the <c>--wait</c> mechanism, ADR 0150).
/// <para>Standard output is the MCP channel and nothing else may write to it: <see cref="Console.Out"/> is replaced by a
/// null writer before serving, logs go to the log files, and errors before serving go to standard error.</para>
/// </summary>
internal static class McpLaunch
{
    public static int Run(LaunchOptions options, AppPaths paths, FolioLogging logging, ILogger log, string version)
    {
        if (!IsUsable(NativeMethods.StdInputHandle) || !IsUsable(NativeMethods.StdOutputHandle))
        {
            ConsoleOutput.WriteError(
                "folio: folio mcp talks the Model Context Protocol on standard input and output, so it is started by an MCP client, " +
                "for example: claude mcp add folio -- folio mcp");
            return ExitCodes.UsageError;
        }

        Stream input = Console.OpenStandardInput();
        Stream output = Console.OpenStandardOutput();
        Console.SetOut(TextWriter.Null); // nothing but the MCP server may write to standard output

        log.LogInformation("folio mcp serving on stdio (pid {Pid})", Environment.ProcessId);
        var display = new PipeFolioDisplay(
            InstanceIdentity.ForCurrentProcess(paths),
            () =>
            {
                BackgroundPrimaryProcess started = BackgroundPrimaryProcess.Start(options);
                log.LogInformation("folio mcp: no Folio running; started background primary pid {Pid}", started.ProcessId);
                return started;
            });
        // Comments are read and written here, not through the primary, so they work when Folio is not running (ADR 0869).
        var tools = new FolioMcpTools(display, comments: CommentStore.For(paths, loggerFactory: logging.LoggerFactory));
        try
        {
            FolioMcpServer.RunAsync(input, output, tools, version, logging.LoggerFactory, CancellationToken.None)
                .GetAwaiter().GetResult();
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // The client went away mid-message: nothing left to answer.
            log.LogInformation("folio mcp: the client closed the connection ({Message})", ex.Message);
        }

        log.LogInformation("folio mcp: standard input closed; exiting");
        return ExitCodes.Success;
    }

    private static bool IsUsable(int stdHandle)
    {
        nint handle = NativeMethods.GetStdHandle(stdHandle);
        return handle != 0 && handle != -1 && NativeMethods.GetFileType(handle) != NativeMethods.FileTypeUnknown;
    }
}
