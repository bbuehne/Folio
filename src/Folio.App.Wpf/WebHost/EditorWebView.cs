using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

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
/// The editor surface of one tab (ARCHITECTURE 5, ADR 0018, 0090): one WebView2 from the shared
/// <see cref="AppWebEnvironment"/>, locked to <c>https://app.folio.invalid/</c>, with the bridge
/// wired to its own <see cref="BridgeEndpoint"/>. Put it in the tab's <c>EditorHost</c>, register
/// bridge handlers on <see cref="Endpoint"/>, then call <see cref="InitializeAsync"/>.
/// </summary>
/// <remarks>
/// <para>After every <c>bridge.hello</c> the host sends <c>doc.open</c> with the text from
/// <see cref="EditorWebViewOptions.OpenDocument"/>, so a reload or a renderer crash loses nothing
/// that Core holds.</para>
/// <para>Recovery (<c>ProcessFailed</c>): a render process exit reloads the page; a browser process
/// exit replaces the WebView2 control (the child of this decorator, so the tab's layout is
/// untouched). An unresponsive renderer is reported, not killed: a large load can trip it.</para>
/// <para>All members must be called on the UI thread.</para>
/// </remarks>
public sealed class EditorWebView : Decorator, IAsyncDisposable
{
    private readonly AppWebEnvironment _environment;
    private readonly EditorWebViewOptions _options;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly DispatcherTimer _resuspendTimer;
    private readonly WebViewBridgeTransport _transport;

    private WebView2? _control;
    private CoreWebView2? _core;
    private CoreWebView2Environment? _coreEnvironment;
    private RequestBlocker? _requests;
    private NavigationGuard? _navigation;
    private WebMessagePump? _messages;
    private readonly Lock _documentGate = new();
    private Func<CancellationToken, ValueTask<DocOpenPayload>>? _openDocument;
    private int _generation;
    private bool _wantSuspended;
    private bool _disposed;

    public EditorWebView(AppWebEnvironment environment, EditorWebViewOptions options)
    {
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _openDocument = options.OpenDocument;
        _transport = new WebViewBridgeTransport(Dispatcher, () => _core, OnResumedForSend);
        Endpoint = new BridgeEndpoint(
            _transport,
            new BridgeEndpointOptions { HostBuildId = options.BuildId, Diagnostics = options.BridgeDiagnostics });
        Endpoint.SetHelloHandler(options.Hello);
        Endpoint.HandshakeCompleted += OnHandshakeCompleted;
        _resuspendTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = options.ResuspendDelay };
        _resuspendTimer.Tick += OnResuspendTimer;
    }

    /// <summary>The bridge of this tab. Register request and event handlers before <see cref="InitializeAsync"/>.</summary>
    public BridgeEndpoint Endpoint { get; }

    /// <summary>The current CoreWebView2, or null before initialization and while it is being replaced.</summary>
    public CoreWebView2? CoreWebView2 => _core;

    /// <summary>True while the page is suspended (<see cref="TrySuspendAsync"/>).</summary>
    public bool IsSuspended => _core?.IsSuspended ?? false;

    /// <summary>False for a spare (no <see cref="EditorWebViewOptions.OpenDocument"/>) until <see cref="AssignDocument"/>.</summary>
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

    /// <summary>Lockdown and recovery reports. Raised on the UI thread.</summary>
    public event EventHandler<WebHostActivity>? Activity;

    /// <summary>Raised (on a thread-pool thread) after the page acknowledged <c>doc.open</c>.</summary>
    public event EventHandler<DocumentOpenedInfo>? DocumentOpened;

    /// <summary>Raised (on a thread-pool thread) when sending <c>doc.open</c> failed for a live page.</summary>
    public event EventHandler<Exception>? DocumentOpenFailed;

    /// <summary>Creates the WebView2 from the shared environment, locks it down and navigates to the editor page.</summary>
    /// <remarks>Completes when navigation has started; the page then connects and <see cref="DocumentOpened"/> follows.
    /// WebView2 finishes initialization only once this element is in a shown window.</remarks>
    public async Task InitializeAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_control is not null) throw new InvalidOperationException("InitializeAsync was already called.");
        await CreateControlAsync();
    }

    /// <summary>
    /// Suspends the page if it is hidden (ADR 0018). Returns false if WebView2 declined, the page is
    /// visible, or there is no page. A host-to-page message wakes it (see <see cref="WebViewBridgeTransport"/>).
    /// </summary>
    public async Task<bool> TrySuspendAsync()
    {
        if (_core is null || _control is null || _control.IsVisible) return false;
        _wantSuspended = true;
        _resuspendTimer.Stop();
        return await _core.TrySuspendAsync();
    }

    /// <summary>Resumes a suspended page and stops automatic re-suspension.</summary>
    public void Resume()
    {
        _wantSuspended = false;
        _resuspendTimer.Stop();
        if (_core is { IsSuspended: true } core) core.Resume();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        _resuspendTimer.Stop();
        await _lifetime.CancelAsync();
        Endpoint.HandshakeCompleted -= OnHandshakeCompleted;
        TearDownControl();
        await Endpoint.DisposeAsync();
        _transport.Dispose();
        _lifetime.Dispose();
    }

    // ---- Creation and lockdown -------------------------------------------------------------------

    private async Task CreateControlAsync()
    {
        CoreWebView2Environment environment = await _environment.GetAsync();
        var control = new WebView2();
        _control = control;
        Child = control;
        try
        {
            await control.EnsureCoreWebView2Async(environment);
        }
        catch (Exception) when (!_disposed)
        {
            // The browser process may have died with the old environment: start a fresh one once.
            _environment.Invalidate(environment);
            TearDownControl();
            environment = await _environment.GetAsync();
            control = new WebView2();
            _control = control;
            Child = control;
            await control.EnsureCoreWebView2Async(environment);
        }

        if (_disposed) return;
        CoreWebView2 core = control.CoreWebView2;
        _coreEnvironment = environment;

        // Everything is in place before the first navigation (ARCHITECTURE 5.3).
        AppPageLockdown.ApplySettings(core.Settings, _options.DeveloperFeatures ?? AppPageLockdown.DeveloperFeatures);
        AppPageLockdown.MapAppHost(core, _environment.WebRoot);
        _requests = new RequestBlocker(core, environment, Report);
        _navigation = new NavigationGuard(core, Report);
        _messages = new WebMessagePump(core, Endpoint.ReceiveAsync, Report);
        core.ProcessFailed += OnProcessFailed;
        core.NavigationCompleted += OnNavigationCompleted;
        _core = core;

        core.Navigate(AppPagePolicy.EditorPageUri(_options.BuildId).AbsoluteUri);
    }

    private void TearDownControl()
    {
        // After a browser process exit the CoreWebView2 is closed and removing handlers throws;
        // the handlers die with it, so a failed detach is safe to ignore.
        if (_core is { } core)
        {
            Detach(() =>
            {
                core.ProcessFailed -= OnProcessFailed;
                core.NavigationCompleted -= OnNavigationCompleted;
            });
        }

        Detach(() => _messages?.Dispose());
        Detach(() => _navigation?.Dispose());
        Detach(() => _requests?.Dispose());
        _messages = null;
        _navigation = null;
        _requests = null;
        _core = null;
        _coreEnvironment = null;
        if (_control is { } control)
        {
            Child = null;
            Detach(control.Dispose);
            _control = null;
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

    // ---- Suspension ---------------------------------------------------------------------------------

    private void OnResumedForSend()
    {
        if (!_wantSuspended) return;
        _resuspendTimer.Stop();
        _resuspendTimer.Start();
    }

    private async void OnResuspendTimer(object? sender, EventArgs e)
    {
        _resuspendTimer.Stop();
        if (!_wantSuspended || _core is null || _control is null || _control.IsVisible) return;
        try
        {
            await _core.TrySuspendAsync();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // Became visible or closed in between: nothing to suspend.
        }
    }

    // ---- Failures and recovery ----------------------------------------------------------------------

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
                Report(new WebHostActivity(WebHostActivityKind.ProcessFailed, _core?.Source, detail + "; reloading the page"));
                // Never recover inside the event handler (reentrancy); post it.
                Dispatcher.BeginInvoke(DispatcherPriority.Normal, ReloadAfterFailure);
                break;
            case CoreWebView2ProcessFailedKind.BrowserProcessExited:
                Report(new WebHostActivity(WebHostActivityKind.ProcessFailed, _core?.Source, detail + "; recreating the WebView"));
                Dispatcher.BeginInvoke(DispatcherPriority.Normal, () => _ = RecreateAfterFailureAsync());
                break;
            default:
                // Unresponsive renderer (repeats every few seconds while it lasts), GPU, utility and
                // frame-only processes: WebView2 recovers these itself or they need a user decision.
                Report(new WebHostActivity(WebHostActivityKind.ProcessFailed, _core?.Source, detail));
                break;
        }
    }

    private void ReloadAfterFailure()
    {
        if (_disposed || _core is null) return;
        _core.Navigate(AppPagePolicy.EditorPageUri(_options.BuildId).AbsoluteUri);
        Report(new WebHostActivity(WebHostActivityKind.Recovered, _core.Source, "page reloaded after render process exit"));
    }

    private async Task RecreateAfterFailureAsync()
    {
        if (_disposed) return;
        try
        {
            CoreWebView2Environment? old = _coreEnvironment;
            TearDownControl();
            if (old is not null) _environment.Invalidate(old);
            await CreateControlAsync();
            Report(new WebHostActivity(WebHostActivityKind.Recovered, _core?.Source, "WebView recreated after browser process exit"));
        }
        catch (Exception ex) when (!_disposed)
        {
            Report(new WebHostActivity(WebHostActivityKind.ProcessFailed, null, "recreating the WebView failed: " + ex.Message));
        }
    }

    private void Report(WebHostActivity activity) => Activity?.Invoke(this, activity);

    private static void Detach(Action detach)
    {
        try
        {
            detach();
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // The CoreWebView2 is already closed (browser process gone or control disposed).
        }
    }
}
