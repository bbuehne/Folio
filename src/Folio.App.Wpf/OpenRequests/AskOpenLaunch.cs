using System.IO;
using Folio.App.Wpf.Interop;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Folio.Core.OpenRequests;
using Folio.Core.Paths;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.OpenRequests;

/// <summary>
/// The process side of <c>folio --ask-open</c> (ADR 0881): wires standard input and output to <see cref="AskOpenCommand"/>, which holds all
/// the logic. Shows no window and starts no Folio. The request's text is not logged: it is somebody else's.
/// </summary>
internal static class AskOpenLaunch
{
    public static int Run(AppPaths paths, ILogger log)
    {
        if (!IsUsable(NativeMethods.StdInputHandle) || !IsUsable(NativeMethods.StdOutputHandle))
        {
            ConsoleOutput.WriteError("folio: --ask-open reads a line of JSON on standard input and writes one on standard output; it is meant for programs.");
            return ExitCodes.UsageError;
        }

        Stream input = Console.OpenStandardInput();
        Stream output = Console.OpenStandardOutput();
        Console.SetOut(TextWriter.Null); // nothing but the answer may go to standard output
        try
        {
            int exitCode = AskOpenCommand.RunAsync(input, output, InstanceIdentity.ForCurrentProcess(paths).PipeName, CancellationToken.None).GetAwaiter().GetResult();
            log.LogInformation("folio --ask-open: exiting with {ExitCode}", exitCode);
            return exitCode;
        }
        catch (IOException ex)
        {
            log.LogWarning(ex, "folio --ask-open: the caller did not take the answer");
            return ExitCodes.InternalError;
        }
    }

    private static bool IsUsable(int stdHandle)
    {
        nint handle = NativeMethods.GetStdHandle(stdHandle);
        return handle != 0 && handle != -1 && NativeMethods.GetFileType(handle) != NativeMethods.FileTypeUnknown;
    }
}
