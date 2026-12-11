using System.Reflection;

namespace Folio.Setup;

/// <summary>
/// Folio-Setup.exe (folio-4x5.13, owner decision q15, ADR 0732): the installer users download. It says what will happen and
/// asks Install or Cancel before anything is written; only after Install does it run Velopack's one-click Setup, embedded
/// in this exe. See <see cref="SetupArguments.Usage"/> for the unattended switches and exit codes.
/// </summary>
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var bootstrapper = new Bootstrapper(
            new EmbeddedPayload(),
            new TaskDialogConfirmation(),
            new ProcessRunner(),
            new ConsoleAndDialogReporter(),
            Version(),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        return bootstrapper.Run(args);
    }

    /// <summary>The release version Pack-Folio.ps1 built this exe with (<c>-p:Version</c>).</summary>
    internal static string Version() =>
        typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(Program).Assembly.GetName().Version?.ToString(3)
        ?? "(unknown version)";

    private sealed class TaskDialogConfirmation : IConfirmation
    {
        public Answer Ask(ConfirmScreen screen) =>
            NativeMethods.ShowConfirm(screen) == ConfirmScreen.InstallButtonId ? Answer.Install : Answer.Cancel;

        public IReadOnlyList<string> Check() => NativeMethods.CheckDialog();
    }

    private sealed class ProcessRunner : ISetupRunner
    {
        public int Run(string program, string commandLine) => NativeMethods.RunAndWait(program, commandLine);
    }

    /// <summary>
    /// A GUI-subsystem exe has no console of its own: text goes to redirected standard handles if a script gave some,
    /// otherwise to the console of the shell that started it (if any). Problems in an interactive run also get a dialog,
    /// because a double-clicked exe has nowhere else to say anything.
    /// </summary>
    private sealed class ConsoleAndDialogReporter : IReporter
    {
        private bool _consoleReady;

        public void Out(string text) => Write(Console.Out, text);

        public void Error(string message, bool showDialog)
        {
            Write(Console.Error, message);
            if (showDialog)
            {
                try
                {
                    NativeMethods.ShowError("Folio Setup", message.Replace("Folio-Setup: ", string.Empty, StringComparison.Ordinal));
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    // The message went to standard error and the exit code says what happened.
                }
            }
        }

        private void Write(TextWriter writer, string text)
        {
            if (!_consoleReady)
            {
                NativeMethods.AttachConsole(NativeMethods.AttachParentProcess); // false when redirected or no console: harmless
                _consoleReady = true;
            }

            try
            {
                writer.WriteLine(text.ReplaceLineEndings());
                writer.Flush();
            }
            catch (IOException)
            {
                // No usable output: the exit code still says what happened.
            }
        }
    }
}
