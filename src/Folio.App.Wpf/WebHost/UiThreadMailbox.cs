using System.Collections.Concurrent;
using System.Windows.Interop;
using System.Windows.Threading;
using Folio.App.Wpf.Interop;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// Runs actions on one WPF thread (the UI thread) when posted from another (the WebView2 thread), without taking the
/// target dispatcher's lock: a lock-free queue and a Win32 <c>PostMessage</c> to a message-only window on the target
/// thread (ADR 0134, the same pattern as <see cref="WebViewThread.Post"/> in the other direction, ADR 0135). One per
/// thread, created lazily on it and kept for the thread's lifetime.
/// </summary>
internal sealed class UiThreadMailbox
{
    private const int WakeMessage = NativeMethods.WmApp + 0x36;

    [ThreadStatic]
    private static UiThreadMailbox? _current;

    private readonly ConcurrentQueue<Action> _queue = new();
    private readonly Dispatcher _dispatcher;
    private readonly HwndSource _window;
    private readonly nint _handle;

    private UiThreadMailbox()
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
        _window = new HwndSource(new HwndSourceParameters("Folio UI mailbox")
        {
            ParentWindow = NativeMethods.HwndMessage,
            WindowStyle = 0,
        });
        _window.AddHook(WakeHook);
        _handle = _window.Handle;
    }

    /// <summary>The mailbox of the calling thread, created on first use. Call on the target (UI) thread.</summary>
    public static UiThreadMailbox ForCurrentThread() => _current ??= new UiThreadMailbox();

    /// <summary>Runs <paramref name="action"/> on the mailbox's thread, in order with other posts. Any thread; never blocks.</summary>
    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _queue.Enqueue(action);
        if (_handle == 0 || !NativeMethods.PostMessage(_handle, WakeMessage, 0, 0))
        {
            // The window is gone (thread shutting down) or its queue is full: the dispatcher still runs work if it can.
            _dispatcher.BeginInvoke(DispatcherPriority.Input, Drain);
        }
    }

    private nint WakeHook(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != WakeMessage) return 0;
        handled = true;
        if (_queue.TryDequeue(out Action? action)) action();
        return 0;
    }

    private void Drain()
    {
        while (_queue.TryDequeue(out Action? action)) action();
    }
}
