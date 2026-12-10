using System.Collections.Concurrent;
using System.Windows.Interop;
using System.Windows.Threading;
using Folio.App.Wpf.Interop;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// The dedicated STA thread with its own WPF dispatcher on which every app-page WebView2 object lives (ADR 0135,
/// folio-6oh). WebView2's client library makes synchronous Win32 calls (<c>SetWindowPos</c>, <c>ShowWindow</c>) on
/// the thread that owns a controller, against windows owned by the browser process; when the browser process is
/// starved of CPU, that thread waits. Owning the controllers here keeps those waits off the UI thread.
/// </summary>
/// <remarks>
/// <see cref="Post"/> and <see cref="InvokeAsync{T}(Func{T})"/> hand work to the thread without taking its
/// dispatcher's lock: a lock-free queue and a Win32 <c>PostMessage</c> to a message-only window on the thread, the
/// pattern of ADR 0134. A UI thread that called <c>Dispatcher.BeginInvoke</c> here would wait for that lock whenever
/// this thread was preempted while holding it.
/// </remarks>
internal sealed class WebViewThread : IDisposable
{
    private const int WakeMessage = NativeMethods.WmApp + 0x35;

    private readonly Thread _thread;
    private readonly ConcurrentQueue<Action> _queue = new();
    private readonly nint _wakeHandle;
    private HwndSource? _wakeWindow;

    public WebViewThread(string name = "Folio WebView2 thread")
    {
        using var ready = new ManualResetEventSlim();
        Dispatcher? dispatcher = null;
        _thread = new Thread(() =>
        {
            dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            _wakeWindow = new HwndSource(new HwndSourceParameters(name)
            {
                ParentWindow = NativeMethods.HwndMessage,
                WindowStyle = 0,
            });
            _wakeWindow.AddHook(WakeHook);
            ready.Set();
            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = name,
            // The bridge work it took over from the UI thread keeps the UI thread's priority (ADR 0135).
            Priority = UiThreadPriority.Priority,
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait();
        Dispatcher = dispatcher!;
        _wakeHandle = _wakeWindow!.Handle;
    }

    public Dispatcher Dispatcher { get; }

    /// <summary>Runs <paramref name="action"/> on the thread, in order with other posts. Any thread; never blocks.</summary>
    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _queue.Enqueue(action);
        if (!NativeMethods.PostMessage(_wakeHandle, WakeMessage, 0, 0))
        {
            // The thread is shutting down (window gone) or its queue is full: the dispatcher still runs work if it can.
            Dispatcher.BeginInvoke(DispatcherPriority.Normal, Drain);
        }
    }

    /// <summary>Runs <paramref name="function"/> on the thread; the task completes off this thread.</summary>
    public Task<T> InvokeAsync<T>(Func<T> function)
    {
        ArgumentNullException.ThrowIfNull(function);
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() =>
        {
            try
            {
                done.TrySetResult(function());
            }
            catch (Exception ex)
            {
                done.TrySetException(ex);
            }
        });
        return done.Task;
    }

    /// <summary>Runs asynchronous <paramref name="function"/> on the thread (its awaits continue there).</summary>
    public Task<T> InvokeAsync<T>(Func<Task<T>> function) => InvokeAsync<Task<T>>(function).Unwrap();

    /// <summary>Runs asynchronous <paramref name="function"/> on the thread (its awaits continue there).</summary>
    public Task InvokeAsync(Func<Task> function) => InvokeAsync<Task>(function).Unwrap();

    /// <summary>Stops the dispatcher. WebView2 objects on the thread must be closed first.</summary>
    public void Dispose()
    {
        if (Dispatcher.HasShutdownStarted) return;
        Post(() =>
        {
            _wakeWindow?.RemoveHook(WakeHook);
            _wakeWindow?.Dispose();
            _wakeWindow = null;
            Dispatcher.BeginInvokeShutdown(DispatcherPriority.Normal);
        });
    }

    private nint WakeHook(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != WakeMessage) return 0;
        handled = true;
        // One action per wake, so the thread's own messages (WebView2's tasks, input) interleave with the queue.
        if (_queue.TryDequeue(out Action? action)) action();
        return 0;
    }

    private void Drain()
    {
        while (_queue.TryDequeue(out Action? action)) action();
    }
}
