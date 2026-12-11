using System.ComponentModel;

namespace Folio.Cli;

/// <summary>
/// <c>folio</c> on the user's PATH (folio-4x5.3, ADR 0722). Starts <c>..\Folio.exe</c> with the same arguments, waits for it
/// and returns its exit code, so <c>folio --wait file</c> works as git's editor and <c>folio mcp</c> as a stdio server.
/// <list type="bullet">
/// <item>Redirected standard handles (git, pipes, an MCP client) are handed to Folio.exe unchanged.</item>
/// <item>Otherwise the launcher attaches to its caller's console, so Folio.exe (which attaches to its parent's console for
/// <c>--help</c>, <c>--version</c> and errors, ADR 0070) finds one.</item>
/// <item>Ctrl+C and Ctrl+Break are left to Folio.exe (a <c>--wait</c> launch turns them into "stop waiting", exit 6,
/// ADR 0150); the launcher ignores them and returns whatever Folio.exe returns.</item>
/// </list>
/// Exit code 3 (Folio could not be started, ADR 0040) when Folio.exe is missing or cannot be started.
/// </summary>
internal static class Program
{
    private const int CannotStart = 3;

    [STAThread]
    public static int Main()
    {
        bool passHandles = NativeMethods.HasRedirectedStandardHandle();
        NativeMethods.AttachConsole(NativeMethods.AttachParentProcess); // false without a console: harmless
        Console.CancelKeyPress += (_, e) => e.Cancel = true;

        string target = LauncherCommandLine.TargetFor(AppContext.BaseDirectory);
        if (!File.Exists(target))
        {
            return Fail($"folio: Folio.exe was not found at '{target}'. Reinstall Folio.");
        }

        string commandLine = LauncherCommandLine.For(target, LauncherCommandLine.ArgumentsOf(NativeMethods.CommandLine()));
        try
        {
            return NativeMethods.RunAndWait(target, commandLine, passHandles);
        }
        catch (Win32Exception ex)
        {
            return Fail($"folio: Folio.exe could not be started: {ex.Message}");
        }
    }

    private static int Fail(string message)
    {
        try
        {
            Console.Error.WriteLine(message);
            Console.Error.Flush();
        }
        catch (IOException)
        {
            // No usable stderr: the exit code still says what happened.
        }

        return CannotStart;
    }
}
