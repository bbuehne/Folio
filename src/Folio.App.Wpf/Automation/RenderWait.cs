using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Folio.App.Wpf.Automation;

/// <summary>
/// Event-driven waits for WPF rendering (ADR 0112); no fixed sleeps. UI thread only.
/// </summary>
internal static class RenderWait
{
    /// <summary>Completes at the next <see cref="CompositionTarget.Rendering"/> tick (once per frame while
    /// subscribed; WPF keeps ticking as long as a handler is attached).</summary>
    public static Task NextFrameAsync(CancellationToken cancellationToken)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler? handler = null;
        CancellationTokenRegistration registration = default;
        handler = (_, _) =>
        {
            CompositionTarget.Rendering -= handler;
            registration.Dispose();
            done.TrySetResult();
        };
        CompositionTarget.Rendering += handler;
        registration = cancellationToken.Register(() =>
        {
            // Rendering is a static UI-thread event; the token may fire on another thread.
            Application.Current?.Dispatcher.BeginInvoke(() => CompositionTarget.Rendering -= handler);
            done.TrySetCanceled(cancellationToken);
        });
        return done.Task;
    }

    /// <summary>Waits for <paramref name="count"/> frame ticks.</summary>
    public static async Task FramesAsync(int count, CancellationToken cancellationToken)
    {
        for (int i = 0; i < count; i++)
        {
            await NextFrameAsync(cancellationToken).ConfigureAwait(true);
        }
    }

    /// <summary>
    /// The shell's part of "rendered": the window is loaded, every queued layout and render-priority dispatcher work item
    /// has run (<see cref="DispatcherPriority.ContextIdle"/> is below Render and Loaded), and two further frames were
    /// produced, so the last layout reached the composition tree.
    /// </summary>
    public static async Task ShellRenderedAsync(Window window, CancellationToken cancellationToken)
    {
        if (!window.IsLoaded)
        {
            var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            RoutedEventHandler handler = (_, _) => loaded.TrySetResult();
            window.Loaded += handler;
            try
            {
                if (!window.IsLoaded)
                {
                    await loaded.Task.WaitAsync(cancellationToken).ConfigureAwait(true);
                }
            }
            finally
            {
                window.Loaded -= handler;
            }
        }

        await window.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ContextIdle, cancellationToken).Task.ConfigureAwait(true);
        await FramesAsync(2, cancellationToken).ConfigureAwait(true);
    }
}
