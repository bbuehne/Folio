using System.Collections.Concurrent;
using System.Windows.Interop;
using System.Windows.Threading;
using Folio.App.Wpf.Interop;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// Host-to-page half of the bridge transport over <c>PostWebMessageAsJson</c> (ARCHITECTURE 6.1,
/// 7). Serialization and chunking happen on the caller's (thread-pool) thread inside
/// <see cref="BridgeEndpoint"/>; only the post itself runs on the thread that owns the WebView2 (since
/// ADR 0135 the dedicated WebView2 thread, not the UI thread), one message per message-loop turn.
/// </summary>
/// <remarks>
/// <para>
/// Below, "UI thread" means the thread of the dispatcher given to the constructor, which owns the WebView2.
/// </para>
/// <para>
/// Waking the UI thread (folio-72m.29, ADR 0134): the caller queues the message in a lock-free queue
/// and wakes the UI thread with a Win32 <c>PostMessage</c> to a message-only window this transport
/// owns; the UI thread posts one queued message per wake. It deliberately does not use
/// <c>Dispatcher.InvokeAsync</c> from the caller's thread: that takes the dispatcher's internal lock
/// and calls <c>PostMessage</c> while holding it, which readies the UI thread. On a busy machine with
/// few cores the caller is then often preempted inside the lock, and the UI thread blocks on that lock
/// in its next dispatcher pass until the caller runs again (measured: 260 ms to 1.1 s on 2 cores).
/// A 50 MB transfer made ~420 such calls.
/// </para>
/// <para>
/// Suspension (ADR 0018, 0091): a page suspended with <c>TrySuspendAsync</c> does not run script,
/// so a message posted to it is not handled until it resumes, while the endpoint's request timers
/// keep running. To keep every host-to-page message deliverable, the transport resumes a suspended
/// page before posting and reports it through <c>onResumedForSend</c>, so the owner can suspend it
/// again after a quiet period.
/// </para>
/// </remarks>
internal sealed class WebViewBridgeTransport : IBridgeTransport, IDisposable
{
    private const int WakeMessage = NativeMethods.WmApp + 0x29;

    private readonly Dispatcher _dispatcher;
    private readonly Func<CoreWebView2?>? _currentCore;
    private readonly Action? _onResumedForSend;
    private readonly Action<string> _post;
    private readonly ConcurrentQueue<PendingPost> _queue = new();
    private HwndSource? _wakeWindow;
    private nint _wakeHandle;
    private volatile bool _disposed;

    /// <summary>
    /// Creates the transport for the thread of <paramref name="dispatcher"/> (the WebView2 thread, ADR 0135). Any
    /// thread; the wake window is created by <see cref="Start"/> on the dispatcher's thread (at once when constructed
    /// there). Until then a send falls back to the dispatcher queue.
    /// </summary>
    public WebViewBridgeTransport(Dispatcher dispatcher, Func<CoreWebView2?> currentCore, Action? onResumedForSend = null)
        : this(dispatcher, (Action<string>?)null)
    {
        ArgumentNullException.ThrowIfNull(currentCore);
        _currentCore = currentCore;
        _onResumedForSend = onResumedForSend;
    }

    /// <summary>Test seam: <paramref name="post"/> stands in for posting to the page (runs on the dispatcher's thread).</summary>
    internal WebViewBridgeTransport(Dispatcher dispatcher, Action<string>? post)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        _dispatcher = dispatcher;
        _post = post ?? PostToPage;
        if (dispatcher.CheckAccess()) Start();
    }

    /// <summary>Creates the message-only wake window. Call on the dispatcher's thread; later calls do nothing.</summary>
    public void Start()
    {
        _dispatcher.VerifyAccess();
        if (_wakeWindow is not null || _disposed) return;
        var window = new HwndSource(new HwndSourceParameters("Folio bridge transport")
        {
            ParentWindow = NativeMethods.HwndMessage,
            WindowStyle = 0,
        });
        window.AddHook(WakeHook);
        _wakeWindow = window;
        Volatile.Write(ref _wakeHandle, window.Handle);
    }

    public ValueTask SendAsync(string json, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (cancellationToken.IsCancellationRequested) return ValueTask.FromCanceled(cancellationToken);
        if (_disposed) return ValueTask.FromException(NotAvailable());

        var pending = new PendingPost(json, cancellationToken);
        _queue.Enqueue(pending);
        nint wake = Volatile.Read(ref _wakeHandle);
        if (wake == 0 || !NativeMethods.PostMessage(wake, WakeMessage, 0, 0))
        {
            // No window yet, the window is gone (thread shutting down) or its queue is full: fall back to the
            // dispatcher, and fail everything queued if it no longer runs anything.
            DispatcherOperation fallback = _dispatcher.BeginInvoke(DispatcherPriority.Normal, PostNext);
            if (fallback.Status == DispatcherOperationStatus.Aborted) FailQueued();
        }

        return new ValueTask(pending.Task);
    }

    /// <summary>Stops the transport and fails messages not yet posted. Call on the dispatcher's thread.</summary>
    public void Dispose()
    {
        _dispatcher.VerifyAccess();
        if (_disposed) return;
        _disposed = true;
        if (_wakeWindow is { } window)
        {
            Volatile.Write(ref _wakeHandle, 0);
            window.RemoveHook(WakeHook);
            window.Dispose();
            _wakeWindow = null;
        }

        FailQueued();
    }

    private nint WakeHook(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != WakeMessage) return 0;
        handled = true;
        PostNext();
        return 0;
    }

    /// <summary>On the dispatcher's thread: posts the oldest live queued message (one per wake).</summary>
    private void PostNext()
    {
        if (_disposed)
        {
            FailQueued();
            return;
        }

        while (_queue.TryDequeue(out PendingPost? pending))
        {
            if (!pending.TryStart()) continue; // cancelled while queued; its wake serves the next one
            try
            {
                _post(pending.Json);
                pending.Complete(null);
            }
            catch (Exception ex)
            {
                pending.Complete(ex);
            }

            return;
        }
    }

    private void PostToPage(string json)
    {
        CoreWebView2 core = _currentCore?.Invoke() ?? throw NotAvailable();
        if (core.IsSuspended)
        {
            core.Resume();
            _onResumedForSend?.Invoke();
        }

        core.PostWebMessageAsJson(json);
    }

    private void FailQueued()
    {
        while (_queue.TryDequeue(out PendingPost? pending))
        {
            if (pending.TryStart()) pending.Complete(NotAvailable());
        }
    }

    private static BridgeException NotAvailable() =>
        new(ErrorCode.Cancelled, "The page is not available (WebView closed or being recreated).");

    /// <summary>One queued message; completes on a thread-pool thread, never inline on the UI thread.</summary>
    private sealed class PendingPost
    {
        private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly CancellationTokenRegistration _cancellation;
        private int _state; // 0 queued, 1 started or finished

        public PendingPost(string json, CancellationToken cancellationToken)
        {
            Json = json;
            if (cancellationToken.CanBeCanceled)
            {
                _cancellation = cancellationToken.Register(static s =>
                {
                    var self = (PendingPost)s!;
                    if (Interlocked.CompareExchange(ref self._state, 1, 0) == 0) self._done.TrySetCanceled();
                }, this);
            }
        }

        public string Json { get; }

        public Task Task => _done.Task;

        /// <summary>Claims the message for posting; false if it was cancelled first.</summary>
        public bool TryStart() => Interlocked.CompareExchange(ref _state, 1, 0) == 0;

        public void Complete(Exception? error)
        {
            _cancellation.Dispose();
            if (error is null) _done.TrySetResult();
            else _done.TrySetException(error);
        }
    }
}
