using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.ViewModels.Editor;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.WebHost;

/// <summary>Settings of one <see cref="EditorWebView"/>.</summary>
public sealed record EditorWebViewOptions
{
    /// <summary>Build id sent in the hello result and carried in the page URL (ARCHITECTURE 5.3 item 6, 6.3); defaults to the stamped <see cref="Wpf.BuildInfo.Id"/>.</summary>
    public string BuildId { get; init; } = Wpf.BuildInfo.Id;

    /// <summary>
    /// Builds the <c>bridge.hello</c> result (theme, settings, shortcuts, locale). The endpoint fills
    /// in the protocol version and build id.
    /// </summary>
    public required Func<HelloPayload, CancellationToken, ValueTask<HelloResult>> Hello { get; init; }

    /// <summary>
    /// Returns the document to show, read from Core (which owns the text, ADR 0014). Called on a
    /// thread-pool thread after every successful handshake: first load, reload and crash recovery.
    /// Null for a pre-warmed spare (ADR 0018 amendment): its page loads and handshakes, and gets no
    /// <c>doc.open</c> until <see cref="EditorWebView.AssignDocument"/> supplies the document.
    /// </summary>
    public Func<CancellationToken, ValueTask<DocOpenPayload>>? OpenDocument { get; init; }

    /// <summary>How often a crashed page is loaded again (ADR 0865). One object per view.</summary>
    public PageRecovery Recovery { get; init; } = new();

    /// <summary>Receives bridge diagnostics (dropped messages, handler failures). Called off the UI thread.</summary>
    public Action<BridgeDiagnostic>? BridgeDiagnostics { get; init; }

    /// <summary>Overrides the dev-tools/context-menu/accelerator setting; null uses the build configuration.</summary>
    public bool? DeveloperFeatures { get; init; }

    /// <summary>How long a hidden page that was resumed to deliver a message stays awake before it is suspended again.</summary>
    public TimeSpan ResuspendDelay { get; init; } = TimeSpan.FromSeconds(5);
}

/// <summary>Result of one <c>doc.open</c> through the real bridge.</summary>
/// <param name="Generation">Counts handshakes of this tab: 1 for the first page load, then +1 per reload or recovery.</param>
/// <param name="Elapsed">From reading the document out of Core to the page's response.</param>
public sealed record DocumentOpenedInfo(int Generation, long Version, int ContentLength, TimeSpan Elapsed);

/// <summary>
/// The editor surface of one tab (ARCHITECTURE 5, ADR 0018, 0090, 0135): one WebView2 from the shared
/// <see cref="AppWebEnvironment"/>, locked to <c>https://app.folio.invalid/</c>, with the bridge
/// wired to its own <see cref="BridgeEndpoint"/>. Put it in the tab's <c>EditorHost</c>, register
/// bridge handlers on <see cref="Endpoint"/>, then call <see cref="InitializeAsync"/>.
/// </summary>
/// <remarks>
/// <para>Threads (ADR 0135, folio-6oh): this element and its <see cref="WebViewHostWindow"/> belong to the UI
/// thread; the <c>CoreWebView2Controller</c>, its <c>CoreWebView2</c> and every handler on them live on the
/// environment's WebView2 thread (<see cref="AppWebEnvironment.Dispatcher"/>). The controller is parented to the
/// host window, so WebView2's synchronous window calls (which wait for the browser process) block that thread, never
/// the UI thread. The UI thread only posts to it: size, visibility, focus, suspension. Use
/// <see cref="InvokeAsync{T}(Func{CoreWebView2, T})"/> to reach the page's <c>CoreWebView2</c>.</para>
/// <para>After every <c>bridge.hello</c> the host sends <c>doc.open</c> with the text from
/// <see cref="EditorWebViewOptions.OpenDocument"/>, so a reload or a renderer crash loses nothing
/// that Core holds.</para>
/// <para>Recovery (<c>ProcessFailed</c>, ADR 0865): a render process exit reloads the page; a browser process
/// exit replaces the controller (in the same host window, so the tab's layout is untouched). A hidden view does so when it is
/// shown next. A page that keeps crashing is not loaded again (<see cref="PageStopped"/>) until <see cref="TryAgain"/>. An
/// unresponsive renderer is reported, not killed: a large load can trip it.</para>
/// <para>Public members must be called on the UI thread unless stated otherwise.</para>
/// </remarks>
public sealed class EditorWebView : Decorator, IAsyncDisposable, IContentPolicyTarget, IPreviewPictureSource
{
    /// <summary>How long disposal waits for the browser's window to leave the host window before destroying it.</summary>
    private static readonly TimeSpan ChildWindowGoneTimeout = TimeSpan.FromSeconds(2);

    private readonly AppWebEnvironment _environment;
    private readonly Dispatcher _webDispatcher;
    private readonly WebViewThread _webThread;
    private readonly EditorWebViewOptions _options;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly WebViewBridgeTransport _transport;
    private readonly WebViewHostWindow _host = new();
    private readonly UiThreadMailbox _ui;
    private readonly EditorKeyRouter _keyRouter = new(); // WebView2 thread only
    private volatile ShellKeyMap _shellKeys = ShellKeyMap.Empty;

    // WebView2 thread only.
    private CoreWebView2Controller? _controller;
    private CoreWebView2? _core;
    private CoreWebView2Environment? _coreEnvironment;
    private RequestBlocker? _requests;
    private NavigationGuard? _navigation;
    private WebMessagePump? _messages;
    private DispatcherTimer? _resuspendTimer;
    private nint _parent;
    private PreviewContentPolicy _contentPolicy = PreviewContentPolicy.None;
    private readonly PageRecovery _recovery;
    private bool _recreating;

    // Written on the UI thread, read on the WebView2 thread.
    private volatile bool _wantVisible;
    private volatile int _pixelWidth;
    private volatile int _pixelHeight;
    private volatile bool _wantSuspended;
    private volatile bool _disposed;
    private volatile bool _hasWebView;
    private int _boundsPosted;
    private int _movePosted;

    private readonly Lock _documentGate = new();
    private Func<CancellationToken, ValueTask<DocOpenPayload>>? _openDocument;
    private int _generation;
    private bool _initializing;

    public EditorWebView(AppWebEnvironment environment, EditorWebViewOptions options)
    {
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _webDispatcher = environment.Dispatcher;
        _webThread = environment.WebThread;
        _openDocument = options.OpenDocument;
        _recovery = options.Recovery;
        _ui = UiThreadMailbox.ForCurrentThread();
        _transport = new WebViewBridgeTransport(_webDispatcher, () => _core, OnResumedForSend);
        Endpoint = new BridgeEndpoint(
            _transport,
            new BridgeEndpointOptions { HostBuildId = options.BuildId, Diagnostics = options.BridgeDiagnostics });
        Endpoint.SetHelloHandler(options.Hello);
        Endpoint.HandshakeCompleted += OnHandshakeCompleted;
        _host.PixelSizeChanged += OnHostPixelSizeChanged;
        _host.RootMoved += OnRootMoved;
        _host.FocusEntered += OnFocusEntered;
        _host.CharArrived += OnCharArrived;
        IsVisibleChanged += OnIsVisibleChanged;
        Child = _host;
    }

    /// <summary>The bridge of this tab. Register request and event handlers before <see cref="InitializeAsync"/>.</summary>
    public BridgeEndpoint Endpoint { get; }

    /// <summary>True while a controller and its page exist (false before initialization, after disposal and while recreating). Any thread.</summary>
    public bool HasWebView => _hasWebView;

    /// <summary>The window the controller is parented to (0 until WPF built it).</summary>
    internal nint HostWindowHandle => _host.Handle;

    /// <summary>False for a spare (no <see cref="EditorWebViewOptions.OpenDocument"/>) until <see cref="AssignDocument"/>. Any thread.</summary>
    public bool HasDocument
    {
        get
        {
            lock (_documentGate) return _openDocument is not null;
        }
    }

    /// <summary>
    /// Gives a spare (created without <see cref="EditorWebViewOptions.OpenDocument"/>) its document (ADR 0018
    /// amendment): <paramref name="hello"/> answers every later handshake (reload, crash recovery), and
    /// <paramref name="openDocument"/> is sent as <c>doc.open</c> now if the page has already handshaken, else right
    /// after its handshake. Register the session's bridge handlers on <see cref="Endpoint"/> and subscribe to
    /// <see cref="DocumentOpened"/> first. Once per view.
    /// </summary>
    public void AssignDocument(
        Func<HelloPayload, CancellationToken, ValueTask<HelloResult>> hello,
        Func<CancellationToken, ValueTask<DocOpenPayload>> openDocument)
    {
        ArgumentNullException.ThrowIfNull(hello);
        ArgumentNullException.ThrowIfNull(openDocument);
        ObjectDisposedException.ThrowIf(_disposed, this);
        Endpoint.SetHelloHandler(hello);
        int generation;
        lock (_documentGate)
        {
            if (_openDocument is not null) throw new InvalidOperationException("The view already has a document.");
            _openDocument = openDocument;
            generation = _generation;
        }

        // A handshake that came before the document sent nothing; this is its doc.open. A later handshake sends its own
        // (OnHandshakeCompleted reads the delegate under the same lock, so exactly one of the two sends per generation).
        if (generation > 0) _ = OpenDocumentAsync(generation, openDocument);
    }

    /// <summary>
    /// The shell keys of the window this view is in (ADR 0136): which Alt+letter keys open a menu and whether a lone
    /// Alt or F10 activates the menu bar. Empty (every key to the page) until the window sets it. Any thread.
    /// </summary>
    internal ShellKeyMap ShellKeys
    {
        get => _shellKeys;
        set => _shellKeys = value ?? ShellKeyMap.Empty;
    }

    /// <summary>
    /// The page gave a key to the shell (<see cref="KeyRoute.ShellAccessKey"/> or <see cref="KeyRoute.ShellActivateMenu"/>,
    /// ADR 0136). Raised on the UI thread; the WebView2 thread already marked the key handled.
    /// </summary>
    internal event Action<EditorWebView, KeyDecision>? ShellKeyRequested;

    /// <summary>The page (browser) got keyboard focus, from a click or programmatically. Raised on the UI thread.</summary>
    internal event Action<EditorWebView>? PageGotFocus;

    /// <summary>A character (UTF-16 code unit) typed while the focus was on its way to the page (<see cref="WebViewHostWindow.CharArrived"/>). UI thread.</summary>
    internal event Action<EditorWebView, char>? CharBeforePage;

    /// <summary>
    /// Gives keyboard focus to the page: WPF keyboard focus to the host element and Win32 focus to the browser
    /// (<c>MoveFocus(Programmatic)</c>, posted to the WebView2 thread). Restores focus after a shell overlay, a menu
    /// or another window took it (ADR 0136).
    /// </summary>
    public void FocusPage()
    {
        if (_disposed) return;
        if (!_host.IsKeyboardFocused)
        {
            _host.Focus(); // raises FocusEntered, which posts MoveFocus
        }

        // WPF focus may already be on the host while Win32 focus is elsewhere: post it in any case (a repeat is harmless).
        OnFocusEntered(CoreWebView2MoveFocusReason.Programmatic);
    }

    /// <summary>Lockdown and recovery reports. Raised on the WebView2 thread.</summary>
    public event EventHandler<WebHostActivity>? Activity;

    /// <summary>Raised (on a thread-pool thread) after the page acknowledged <c>doc.open</c>.</summary>
    public event EventHandler<DocumentOpenedInfo>? DocumentOpened;

    /// <summary>Raised (on a thread-pool thread) when sending <c>doc.open</c> failed for a live page.</summary>
    public event EventHandler<Exception>? DocumentOpenFailed;

    /// <summary>
    /// Raised on the WebView2 thread when the page is gone and is not loaded again by itself (ADR 0865), with the reason in plain
    /// words. The bridge has handled everything the page sent before and is not ready any more. <see cref="TryAgain"/> loads it.
    /// </summary>
    public event EventHandler<string>? PageStopped;

    /// <summary>Loads the page again after <see cref="PageStopped"/>, with all its tries; at once when shown, else when shown next.</summary>
    public void TryAgain()
    {
        if (_disposed) return;
        _webThread.Post(() =>
        {
            if (!_disposed && _recovery.TryAgain(_wantVisible)) _ = LoadAgainAsync("the user asked for it");
        });
    }

    /// <summary>Creates the WebView2 on the WebView2 thread, locks it down and navigates to the editor page.</summary>
    /// <remarks>Completes when navigation has started; the page then connects and <see cref="DocumentOpened"/> follows.
    /// WebView2 initializes only once this element is in a window (the host window must exist).</remarks>
    public async Task InitializeAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_initializing) throw new InvalidOperationException("InitializeAsync was already called.");
        _initializing = true;
        _wantVisible = IsVisible;
        nint parent = await _host.Built.ConfigureAwait(true);
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _webThread.InvokeAsync(() => CreateControlAsync(parent)).ConfigureAwait(true);
    }

    /// <summary>Runs <paramref name="action"/> with the page's <c>CoreWebView2</c> on the WebView2 thread. Any thread.</summary>
    /// <exception cref="InvalidOperationException">There is no page (not initialized, closed, or being recreated).</exception>
    public Task<T> InvokeAsync<T>(Func<CoreWebView2, T> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return _webThread.InvokeAsync(() => action(_core ?? throw new InvalidOperationException("The WebView has no page.")));
    }

    /// <summary>Runs an asynchronous <paramref name="action"/> with the page's <c>CoreWebView2</c> on the WebView2 thread. Any thread.</summary>
    /// <exception cref="InvalidOperationException">There is no page (not initialized, closed, or being recreated).</exception>
    public Task<T> InvokeAsync<T>(Func<CoreWebView2, Task<T>> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return _webThread.InvokeAsync(() => action(_core ?? throw new InvalidOperationException("The WebView has no page.")));
    }

    /// <summary>The page's pixels as PNG (<c>CapturePreviewAsync</c>), or null when there is no page. Any thread.</summary>
    public Task<byte[]?> CapturePngAsync() => _webThread.InvokeAsync(async () =>
    {
        if (_core is not { } core || !_recovery.MayLoad) return null; // a crashed page has nothing to capture
        using var stream = new MemoryStream();
        await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream).ConfigureAwait(true);
        return (byte[]?)stream.ToArray();
    });

    /// <summary>
    /// Copy as Rich Text pictures (folio-u6y.6): one <c>CapturePreviewAsync</c> of the page as shown, cut into the boxes of
    /// <paramref name="request"/> off the UI thread (<see cref="PreviewBlockPictures"/>). Nothing is scrolled, resized or
    /// activated. Any thread.
    /// </summary>
    /// <exception cref="InvalidOperationException">There is no page to capture.</exception>
    public async Task<IReadOnlyList<byte[]?>> CapturePicturesAsync(Folio.Core.Export.BlockPictureRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        byte[] png = await CapturePngAsync().WaitAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The WebView has no page to capture.");
        return await Task.Run(() => PreviewBlockPictures.Cut(png, request), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Suspends the page if it is hidden (ADR 0018). Returns false if WebView2 declined, the page is
    /// visible, or there is no page. A host-to-page message wakes it (see <see cref="WebViewBridgeTransport"/>).
    /// </summary>
    public Task<bool> TrySuspendAsync()
    {
        if (_disposed || IsVisible) return Task.FromResult(false);
        return _webThread.InvokeAsync(async () =>
        {
            if (_core is null || _controller is null || _controller.IsVisible || _wantVisible || !_recovery.MayLoad) return false;
            _wantSuspended = true;
            _resuspendTimer?.Stop();
            return await _core.TrySuspendAsync().ConfigureAwait(true);
        });
    }

    /// <summary>True while the page is suspended (<see cref="TrySuspendAsync"/>). Any thread.</summary>
    public Task<bool> IsSuspendedAsync() => _webThread.InvokeAsync(() => _core?.IsSuspended ?? false);

    /// <summary>Resumes a suspended page and stops automatic re-suspension.</summary>
    public void Resume()
    {
        _wantSuspended = false;
        if (_disposed) return;
        _webThread.Post(() =>
        {
            _resuspendTimer?.Stop();
            if (_core is { IsSuspended: true } core) core.Resume();
        });
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await _lifetime.CancelAsync();
        Endpoint.HandshakeCompleted -= OnHandshakeCompleted;
        IsVisibleChanged -= OnIsVisibleChanged;
        _host.PixelSizeChanged -= OnHostPixelSizeChanged;
        _host.RootMoved -= OnRootMoved;
        _host.FocusEntered -= OnFocusEntered;
        _host.CharArrived -= OnCharArrived;
        if (!_webDispatcher.HasShutdownStarted)
        {
            await _webThread.InvokeAsync(() =>
            {
                _resuspendTimer?.Stop();
                TearDownControl();
                _transport.Dispose();
                return true;
            }).ConfigureAwait(true);
        }

        await Endpoint.DisposeAsync();
        await DestroyHostWindowAsync().ConfigureAwait(true);
        _lifetime.Dispose();
    }

    /// <summary>
    /// Destroys the host window once the browser's window has left it. Destroying a window that still has a child of
    /// another process would make the UI thread wait for that process, the wait ADR 0135 removes.
    /// </summary>
    private async Task DestroyHostWindowAsync()
    {
        long t0 = Stopwatch.GetTimestamp();
        while (_host.HasChildWindow && Stopwatch.GetElapsedTime(t0) < ChildWindowGoneTimeout)
        {
            await Task.Delay(20).ConfigureAwait(true);
        }

        Child = null;
        _host.Dispose();
    }

    // ---- UI-thread notifications, posted to the WebView2 thread ---------------------------------------

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        bool visible = (bool)e.NewValue;
        _wantVisible = visible;
        if (_disposed) return;
        _webThread.Post(() =>
        {
            if (_controller is { } controller && controller.IsVisible != _wantVisible) Try(() => controller.IsVisible = _wantVisible);
            if (_wantVisible && !_disposed && _recovery.Shown()) _ = LoadAgainAsync("the page's process ended while it was hidden");
        });
    }

    private void OnHostPixelSizeChanged(int width, int height)
    {
        _pixelWidth = width;
        _pixelHeight = height;
        if (_disposed || Interlocked.Exchange(ref _boundsPosted, 1) == 1) return;
        _webThread.Post(() =>
        {
            Volatile.Write(ref _boundsPosted, 0);
            ApplyBounds();
        });
    }

    private void OnRootMoved()
    {
        if (_disposed || Interlocked.Exchange(ref _movePosted, 1) == 1) return;
        _webThread.Post(() =>
        {
            Volatile.Write(ref _movePosted, 0);
            Try(() => _controller?.NotifyParentWindowPositionChanged());
        });
    }

    private void OnFocusEntered(CoreWebView2MoveFocusReason reason)
    {
        if (_disposed) return;
        _webThread.Post(() =>
        {
            if (_wantVisible) Try(() => _controller?.MoveFocus(reason)); // hidden by now: it would take the keyboard from the shown tab
        });
    }

    private void OnCharArrived(char character)
    {
        if (!_disposed) CharBeforePage?.Invoke(this, character);
    }

    // ---- Creation and lockdown (WebView2 thread) ------------------------------------------------------

    private async Task CreateControlAsync(nint parent)
    {
        _parent = parent;
        CoreWebView2Environment environment = await _environment.GetAsync().ConfigureAwait(true);
        CoreWebView2Controller controller;
        try
        {
            controller = await environment.CreateCoreWebView2ControllerAsync(parent).ConfigureAwait(true);
        }
        catch (Exception) when (!_disposed)
        {
            // The browser process may have died with the old environment: start a fresh one once.
            _environment.Invalidate(environment);
            environment = await _environment.GetAsync().ConfigureAwait(true);
            controller = await environment.CreateCoreWebView2ControllerAsync(parent).ConfigureAwait(true);
        }

        if (_disposed)
        {
            Try(controller.Close);
            return;
        }

        _controller = controller;
        _coreEnvironment = environment;
        ApplyBounds();
        controller.IsVisible = _wantVisible;
        controller.MoveFocusRequested += OnMoveFocusRequested;
        controller.AcceleratorKeyPressed += OnAcceleratorKeyPressed;
        controller.GotFocus += OnControllerGotFocus;
        CoreWebView2 core = controller.CoreWebView2;

        // Everything is in place before the first navigation (ARCHITECTURE 5.3).
        AppPageLockdown.ApplySettings(core.Settings, _options.DeveloperFeatures ?? AppPageLockdown.DeveloperFeatures);
        AppPageLockdown.MapAppHost(core, _environment.WebRoot);
        // The tab's content policy is read per request, so a recreated WebView keeps it (ADR 0233, 0234).
        _requests = new RequestBlocker(core, environment, Report, () => _contentPolicy);
        _navigation = new NavigationGuard(core, Report);
        _messages = new WebMessagePump(core, Endpoint.ReceiveAsync, Report);
        core.ProcessFailed += OnProcessFailed;
        core.NavigationCompleted += OnNavigationCompleted;
        _resuspendTimer ??= CreateResuspendTimer();
        _transport.Start();
        _core = core;
        _hasWebView = true;

        core.Navigate(AppPagePolicy.EditorPageUri(_options.BuildId).AbsoluteUri);
    }

    private DispatcherTimer CreateResuspendTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background, _webDispatcher) { Interval = _options.ResuspendDelay };
        timer.Tick += OnResuspendTimer;
        return timer;
    }

    private void ApplyBounds()
    {
        if (_controller is { } controller)
        {
            Try(() => controller.Bounds = new System.Drawing.Rectangle(0, 0, _pixelWidth, _pixelHeight));
        }
    }

    private void OnMoveFocusRequested(object? sender, CoreWebView2MoveFocusRequestedEventArgs e)
    {
        // Tab past the page's last (or before its first) element: WPF moves focus on, as the WPF WebView2 control did.
        if (e.Reason is not (CoreWebView2MoveFocusReason.Next or CoreWebView2MoveFocusReason.Previous)) return;
        e.Handled = true;
        FocusNavigationDirection direction = e.Reason == CoreWebView2MoveFocusReason.Next ? FocusNavigationDirection.Next : FocusNavigationDirection.Previous;
        // Posted without taking the UI dispatcher's lock (ADR 0134).
        _ui.Post(() => _host.MoveFocus(new TraversalRequest(direction)));
    }

    private void OnControllerGotFocus(object? sender, object e)
    {
        _ui.Post(() =>
        {
            if (!_disposed) PageGotFocus?.Invoke(this);
        });
    }

    /// <summary>
    /// Keys the page would otherwise keep from the shell (ADR 0136). In windowed mode this event is synchronous and
    /// blocks the browser process until it returns, so the decision is a function of the event and a snapshot
    /// (<see cref="ShellKeys"/>) only, and the shell's action is posted to the UI thread, never awaited.
    /// </summary>
    private void OnAcceleratorKeyPressed(object? sender, CoreWebView2AcceleratorKeyPressedEventArgs e)
    {
        KeyDecision decision;
        try
        {
            CoreWebView2KeyEventKind kind = e.KeyEventKind;
            CoreWebView2PhysicalKeyStatus status = e.PhysicalKeyStatus;
            var key = new AcceleratorKey(
                kind,
                (int)e.VirtualKey,
                IsRepeat: status.WasKeyDown != 0,
                Alt: status.IsMenuKeyDown != 0,
                Ctrl: KeyState.IsDown(KeyState.VkControl),
                Shift: KeyState.IsDown(KeyState.VkShift),
                Win: KeyState.IsDown(KeyState.VkLeftWin) || KeyState.IsDown(KeyState.VkRightWin),
                PointerDowns: _host.PointerDowns);
            decision = _keyRouter.Route(key, _shellKeys);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return; // the controller is closing: leave the key to the browser
        }

        if (!decision.Handled) return;
        e.Handled = true;
        if (decision.Route is KeyRoute.ShellAccessKey or KeyRoute.ShellActivateMenu or KeyRoute.ShellCommand)
        {
            _ui.Post(() =>
            {
                if (!_disposed) ShellKeyRequested?.Invoke(this, decision);
            });
        }
    }

    private void TearDownControl()
    {
        // After a browser process exit the CoreWebView2 is closed and removing handlers throws;
        // the handlers die with it, so a failed detach is safe to ignore.
        if (_core is { } core)
        {
            Try(() =>
            {
                core.ProcessFailed -= OnProcessFailed;
                core.NavigationCompleted -= OnNavigationCompleted;
            });
        }

        Try(() => _messages?.Dispose());
        Try(() => _navigation?.Dispose());
        Try(() => _requests?.Dispose());
        _messages = null;
        _navigation = null;
        _requests = null;
        _core = null;
        _hasWebView = false;
        _coreEnvironment = null;
        if (_controller is { } controller)
        {
            Try(() => controller.MoveFocusRequested -= OnMoveFocusRequested);
            Try(() => controller.AcceleratorKeyPressed -= OnAcceleratorKeyPressed);
            Try(() => controller.GotFocus -= OnControllerGotFocus);
            Try(controller.Close);
            _controller = null;
        }
    }

    // ---- Bridge -----------------------------------------------------------------------------------

    private void OnHandshakeCompleted(object? sender, HelloPayload hello)
    {
        int generation;
        Func<CancellationToken, ValueTask<DocOpenPayload>>? openDocument;
        lock (_documentGate)
        {
            generation = ++_generation;
            openDocument = _openDocument;
        }

        // A spare without a document stays handshaken and empty until AssignDocument.
        if (openDocument is not null) _ = OpenDocumentAsync(generation, openDocument);
    }

    private async Task OpenDocumentAsync(int generation, Func<CancellationToken, ValueTask<DocOpenPayload>> openDocument)
    {
        CancellationToken token = _lifetime.Token;
        try
        {
            long t0 = Stopwatch.GetTimestamp();
            DocOpenPayload payload = await openDocument(token).ConfigureAwait(false);
            DocOpenResult result = await Endpoint.RequestAsync(BridgeMessages.DocOpen, payload, token).ConfigureAwait(false);
            DocumentOpened?.Invoke(this, new DocumentOpenedInfo(generation, result.Version, payload.Content.Length, Stopwatch.GetElapsedTime(t0)));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Disposed.
        }
        catch (BridgeException e) when (e.Code == ErrorCode.Cancelled)
        {
            // A newer handshake (reload, recovery) superseded this page; it sends its own doc.open.
        }
        catch (Exception e)
        {
            DocumentOpenFailed?.Invoke(this, e);
        }
    }

    // ---- Suspension (WebView2 thread) -------------------------------------------------------------------

    private void OnResumedForSend()
    {
        if (!_wantSuspended || _resuspendTimer is not { } timer) return;
        timer.Stop();
        timer.Start();
    }

    private async void OnResuspendTimer(object? sender, EventArgs e)
    {
        _resuspendTimer?.Stop();
        if (!_wantSuspended || _core is null || _controller is null || _controller.IsVisible || !_recovery.MayLoad) return;
        try
        {
            await _core.TrySuspendAsync().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // Became visible or closed in between: nothing to suspend.
        }
    }

    // ---- Failures and recovery (WebView2 thread) --------------------------------------------------------

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        // OperationCanceled is a navigation the guard cancelled (or one superseded by a newer one);
        // the current page stays loaded, so it is not a load failure.
        if (!e.IsSuccess && e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled && _core is { } core && ReferenceEquals(sender, core))
        {
            Report(new WebHostActivity(WebHostActivityKind.PageLoadFailed, core.Source, e.WebErrorStatus.ToString()));
        }
    }

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        CoreWebView2ProcessFailedKind kind = e.ProcessFailedKind;
        string detail = $"{kind}, reason {e.Reason}, exit code {e.ExitCode}";
        switch (kind)
        {
            case CoreWebView2ProcessFailedKind.RenderProcessExited:
                // Never recover inside the event handler (reentrancy); post it.
                _webDispatcher.BeginInvoke(DispatcherPriority.Normal, () => _ = RecoverAsync(detail, browserGone: false));
                break;
            case CoreWebView2ProcessFailedKind.BrowserProcessExited:
                _webDispatcher.BeginInvoke(DispatcherPriority.Normal, () => _ = RecoverAsync(detail, browserGone: true));
                break;
            default:
                // Unresponsive renderer (repeats every few seconds while it lasts), GPU, utility and
                // frame-only processes: WebView2 recovers these itself or they need a user decision.
                Report(new WebHostActivity(WebHostActivityKind.ProcessFailed, _core?.Source, detail));
                break;
        }
    }

    /// <summary>
    /// The page is gone: first the bridge learns it (after everything the page sent, so no edit is dropped and Save does not wait
    /// for it), then <see cref="PageRecovery"/> says whether it is loaded again now, when shown next, or not until the user asks.
    /// </summary>
    private async Task RecoverAsync(string detail, bool browserGone)
    {
        if (_disposed) return;
        if (browserGone)
        {
            CoreWebView2Environment? old = _coreEnvironment;
            TearDownControl();
            if (old is not null) _environment.Invalidate(old);
        }
        else if (_core is null)
        {
            return; // the browser process ended too: its own event recreates the WebView
        }

        PageLossAction action = _recovery.PageLost(_wantVisible);
        await Endpoint.NotePageGoneAsync().ConfigureAwait(true);
        if (_disposed) return;
        Report(new WebHostActivity(WebHostActivityKind.ProcessFailed, null, detail + action switch
        {
            PageLossAction.Reload => browserGone ? "; recreating the WebView" : "; reloading the page",
            PageLossAction.WaitUntilShown => "; the view is hidden, the page loads when it is shown",
            _ => "; it happened too often, the page is not loaded again until the user asks",
        }));
        switch (action)
        {
            case PageLossAction.Reload:
                await LoadAgainAsync(browserGone ? "browser process exit" : "render process exit").ConfigureAwait(true);
                break;
            case PageLossAction.Stop:
                PageStopped?.Invoke(this, "Its page stopped working several times in a short time.");
                break;
        }
    }

    /// <summary>Navigates to the editor page, in a new WebView when the old one is gone. A failure stops the view.</summary>
    private async Task LoadAgainAsync(string why)
    {
        try
        {
            if (_core is { } core)
            {
                core.Navigate(AppPagePolicy.EditorPageUri(_options.BuildId).AbsoluteUri);
                Report(new WebHostActivity(WebHostActivityKind.Recovered, null, "page reloaded: " + why));
                return;
            }

            // A renderer and a browser exit can both be on their way here: one new WebView is enough.
            if (_recreating) return;
            _recreating = true;
            try
            {
                await CreateControlAsync(_parent).ConfigureAwait(true);
            }
            finally
            {
                _recreating = false;
            }

            if (!_disposed) Report(new WebHostActivity(WebHostActivityKind.Recovered, null, "WebView recreated: " + why));
        }
        catch (Exception ex) when (!_disposed)
        {
            _recovery.Fail();
            Report(new WebHostActivity(WebHostActivityKind.ProcessFailed, null, "loading the page again failed: " + ex.Message));
            PageStopped?.Invoke(this, "Its page could not be started again: " + ex.Message);
        }
    }

    // ---- Content policy (folio-7aq.5, ADR 0233, 0234) ------------------------------------------------

    /// <summary>
    /// Applies a document's content policy to the request filter: which folder's images it serves at the document's
    /// <c>doc-&lt;hash&gt;.folio.invalid</c> host, and whether remote images pass. Takes effect for the very next request
    /// of the loaded page (a virtual host mapping would not: WebView2 applies a changed mapping only after a reload) and
    /// survives a recreated WebView. Any thread; completes once the WebView2 thread has it, so a request the page makes
    /// after learning the policy sees it.
    /// </summary>
    public Task ApplyContentPolicyAsync(PreviewContentPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (_disposed) return Task.CompletedTask;
        return _webThread.InvokeAsync(() =>
        {
            _contentPolicy = policy;
            return true;
        });
    }

    /// <summary>The policy the request filter applies now (for tests).</summary>
    internal Task<PreviewContentPolicy> ContentPolicyAsync() => _webThread.InvokeAsync(() => _contentPolicy);

    private void Report(WebHostActivity activity) => Activity?.Invoke(this, activity);

    private static void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // The CoreWebView2 is already closed (browser process gone or controller closed).
        }
    }
}
