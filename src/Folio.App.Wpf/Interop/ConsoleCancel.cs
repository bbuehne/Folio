namespace Folio.App.Wpf.Interop;

/// <summary>
/// Ctrl+C / Ctrl+Break for a waiting launch (ADR 0150). Folio.exe is a GUI-subsystem program, so it is not attached to
/// the console it was started from and never sees those keys. git ignores Ctrl+C while its editor runs and expects the
/// editor to end; so a <c>--wait</c> launch attaches to its parent's console (if there is one) and turns the keys into
/// a cancellation instead of letting the default handler kill the process mid-conversation.
/// </summary>
internal static class ConsoleCancel
{
    /// <summary>Attaches to the parent's console if it has one and cancels <paramref name="cancel"/> on Ctrl+C or Ctrl+Break.</summary>
    public static void Listen(CancellationTokenSource cancel)
    {
        ArgumentNullException.ThrowIfNull(cancel);

        // Fails harmlessly (returns false) when the parent has no console or this process already has one. Standard
        // handles that were redirected by the caller stay as they are (checked by the --wait UI tests, which redirect).
        NativeMethods.AttachConsole(NativeMethods.AttachParentProcess);
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true; // keep running so the pipe is closed in order and the exit code is ours
            try
            {
                cancel.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The wait already ended; the process is on its way out.
            }
        };
    }
}
