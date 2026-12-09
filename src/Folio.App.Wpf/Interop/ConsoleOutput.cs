namespace Folio.App.Wpf.Interop;

/// <summary>
/// Text output for <c>--help</c>, <c>--version</c> and command-line errors from a GUI-subsystem exe (ADR 0070).
/// When the caller redirected stdout/stderr (scripts, tests, <c>folio --help | more</c>) the inherited handles are
/// used as they are. Otherwise the process attaches to the parent's console, if there is one. Started from Explorer
/// there is no console and the text goes nowhere; the exit code still tells the caller what happened.
/// </summary>
/// <remarks>
/// A console shell (cmd, PowerShell) does not wait for a GUI program, so attached output can appear after the next
/// prompt has been printed. That is a known limit of shipping one GUI exe instead of a separate console launcher.
/// </remarks>
internal static class ConsoleOutput
{
    private static bool _prepared;

    public static void WriteOut(string text)
    {
        Prepare();
        Console.Out.WriteLine(text);
        Console.Out.Flush();
    }

    public static void WriteError(string text)
    {
        Prepare();
        Console.Error.WriteLine(text);
        Console.Error.Flush();
    }

    private static void Prepare()
    {
        if (_prepared)
        {
            return;
        }

        _prepared = true;
        if (!IsUsable(NativeMethods.StdOutputHandle) || !IsUsable(NativeMethods.StdErrorHandle))
        {
            // Fails harmlessly (returns false) when the parent has no console.
            NativeMethods.AttachConsole(NativeMethods.AttachParentProcess);
        }
    }

    private static bool IsUsable(int stdHandle)
    {
        nint handle = NativeMethods.GetStdHandle(stdHandle);
        return handle != 0 && handle != -1 && NativeMethods.GetFileType(handle) != NativeMethods.FileTypeUnknown;
    }
}
