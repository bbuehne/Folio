using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Folio.App.Wpf.Interop;
using Folio.ViewModels.Session;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.Services;

/// <summary>What <see cref="SessionEndHandler"/> needs from the app.</summary>
/// <param name="DrainAsync">Asks every page for its last edits (<see cref="SessionCoordinator.DrainForSessionEndAsync"/>).</param>
/// <param name="Decide">Writes the session and decides (<see cref="SessionCoordinator.DecideSessionEnd"/>).</param>
/// <param name="IsExiting">True while the exit flow runs: its prompt is the question to answer.</param>
/// <param name="ExitAsync">The normal exit flow with its prompts, for what could not be protected.</param>
/// <param name="ReasonWindow">The main window Windows shows the reason for, or null.</param>
/// <param name="Allowed">Runs when the session may end, before the app shuts down.</param>
internal sealed record SessionEndActions(
    Func<TimeSpan, Task> DrainAsync,
    Func<TimeSpan, SessionEndDecision> Decide,
    Func<bool> IsExiting,
    Func<Task> ExitAsync,
    Func<Window?> ReasonWindow,
    Action Allowed);

/// <summary>
/// Windows sign-out, restart and shutdown (ADR 0856). WPF raises one <see cref="Application.SessionEnding"/> for the whole app, on the
/// UI thread, and shuts the app down when it returns without <c>Cancel</c>; prompts of a window's Closing are ignored then. So
/// everything happens inside the event: the pages' last edits, one blocking session write, and the decision. Windows gives an app
/// about 5 s before it calls it unresponsive; this uses at most <see cref="DrainBound"/> + <see cref="WriteBound"/>.
/// When unsaved text could not be protected the session end is refused with a reason, and the normal exit prompt opens.
/// </summary>
/// <remarks>UI thread only.</remarks>
internal sealed class SessionEndHandler(SessionEndActions actions, ILogger log)
{
    /// <summary>The wait for the pages. Shorter than at a normal close: the WebView2 processes may already be gone.</summary>
    public static readonly TimeSpan DrainBound = TimeSpan.FromMilliseconds(500);

    /// <summary>The wait for the session write.</summary>
    public static readonly TimeSpan WriteBound = TimeSpan.FromMilliseconds(2500);

    private nint _reasonOn;
    private bool _handling;

    /// <summary>The handler of <see cref="Application.SessionEnding"/>.</summary>
    public void OnSessionEnding(object? sender, SessionEndingCancelEventArgs e)
    {
        log.LogInformation("Windows ends the session ({Reason})", e.ReasonSessionEnding);
        e.Cancel = !MayEnd();
    }

    /// <summary>Protects unsaved text and returns whether the session may end; when not, the reason is registered and the exit prompt opens.</summary>
    internal bool MayEnd()
    {
        if (_handling)
        {
            return false; // asked again while the first question is being answered in the nested loop below
        }

        _handling = true;
        try
        {
            ClearReason();
            Pump(actions.DrainAsync(DrainBound), DrainBound);
            SessionEndDecision decision = actions.Decide(WriteBound);
            if (decision.Allow)
            {
                log.LogInformation("The Windows session may end; Folio closes");
                actions.Allowed();
                return true;
            }

            log.LogWarning("Folio holds the end of the Windows session: {Reason}", decision.BlockReason);
            SetReason(decision.BlockReason!);
            _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Normal, () => _ = AskAsync());
            return false;
        }
        finally
        {
            _handling = false;
        }
    }

    private async Task AskAsync()
    {
        if (actions.IsExiting())
        {
            return; // the exit prompt is already open; the reason stays until it is answered or Windows asks again
        }

        try
        {
            await actions.ExitAsync().ConfigureAwait(true); // on yes the windows close, and a waiting shutdown goes on
        }
        catch (Exception ex)
        {
            log.LogError(ex, "The exit prompt after a held Windows session end failed");
        }
        finally
        {
            ClearReason();
        }
    }

    /// <summary>
    /// Runs the UI thread's queue until <paramref name="work"/> is done, at most <paramref name="bound"/>: the pages' answers arrive
    /// through it. A failure or a thread that may not pump now only means that the last characters may be missing.
    /// </summary>
    private void Pump(Task work, TimeSpan bound)
    {
        if (work.IsCompleted)
        {
            return;
        }

        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = bound };
        timer.Tick += (_, _) => frame.Continue = false;
        _ = work.ContinueWith(_ => frame.Continue = false, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        timer.Start();
        try
        {
            Dispatcher.PushFrame(frame);
        }
        catch (InvalidOperationException ex)
        {
            log.LogWarning(ex, "The editors could not be asked for their last edits at the end of the Windows session");
        }
        finally
        {
            timer.Stop();
        }
    }

    private void SetReason(string reason)
    {
        if (actions.ReasonWindow() is { } window && new WindowInteropHelper(window).Handle is var handle and not 0)
        {
            if (NativeMethods.ShutdownBlockReasonCreate(handle, reason))
            {
                _reasonOn = handle;
            }
            else
            {
                log.LogWarning("Windows did not take the reason for holding the session end (error {Error})", System.Runtime.InteropServices.Marshal.GetLastPInvokeError());
            }
        }
    }

    private void ClearReason()
    {
        if (_reasonOn != 0)
        {
            NativeMethods.ShutdownBlockReasonDestroy(_reasonOn); // fails harmlessly when the window is gone
            _reasonOn = 0;
        }
    }
}
