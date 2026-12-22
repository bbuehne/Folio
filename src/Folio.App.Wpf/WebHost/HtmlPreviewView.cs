using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Folio.App.Wpf.Controls;
using Folio.Core.Net;
using Folio.Core.Preview;
using Folio.ViewModels.Editor;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.WebHost;

/// <summary>What the isolated HTML view did (for the log and the security tests).</summary>
public enum HtmlViewActivityKind
{
    /// <summary>A navigation of the document started (Folio's own load or the page reloading itself).</summary>
    Loading,

    /// <summary>The document finished loading (<see cref="HtmlViewActivity.Detail"/>: success or the error).</summary>
    Loaded,

    /// <summary>A file of the folder (or the document) was served.</summary>
    Served,

    /// <summary>A request to the folder host was refused (<see cref="HtmlViewActivity.Detail"/>: why).</summary>
    FileRefused,

    /// <summary>A remote request was refused because remote content is off.</summary>
    RemoteBlocked,

    /// <summary>A remote request passed the filter (remote content allowed) and was handed to the host's fetcher (ADR 0407).</summary>
    RemoteAllowed,

    /// <summary>The host's fetcher did not load an allowed remote request (<see cref="HtmlViewActivity.Detail"/>: why, such as a
    /// name that resolves to a local address); the page got an error status.</summary>
    RemoteRefused,

    /// <summary>Any other request was refused (file:, other hosts, Folio's hosts, service worker scripts, other methods).</summary>
    RequestBlocked,

    /// <summary>A top-level navigation away from the document was cancelled.</summary>
    NavigationBlocked,

    /// <summary>A frame navigation was cancelled.</summary>
    FrameNavigationBlocked,

    /// <summary>A popup (<c>window.open</c>, <c>target=_blank</c>) was cancelled.</summary>
    NewWindowBlocked,

    /// <summary>A download (or Save As) was cancelled.</summary>
    DownloadBlocked,

    /// <summary>A permission request was denied.</summary>
    PermissionDenied,

    /// <summary>A script dialog (alert, confirm, prompt, beforeunload) was suppressed.</summary>
    ScriptDialogSuppressed,

    /// <summary>An HTTP authentication or client-certificate request was cancelled.</summary>
    AuthenticationCancelled,

    /// <summary>A request with a bad server certificate was cancelled.</summary>
    CertificateErrorCancelled,

    /// <summary>A launch of an external URI scheme was cancelled.</summary>
    ExternalSchemeBlocked,

    /// <summary>A screen capture request was cancelled.</summary>
    ScreenCaptureBlocked,

    /// <summary>The page was zoomed in the view (Ctrl+wheel, pinch); <see cref="HtmlViewActivity.Detail"/>: the factor (ADR 0734).</summary>
    Zoomed,

    /// <summary>A link was handed to the session to follow (<see cref="HtmlViewActivity.Detail"/>: the outcome).</summary>
    LinkFollowed,

    /// <summary>A browser process failure and what was done about it.</summary>
    ProcessFailed,

    /// <summary>The outline asked to scroll to a heading (<see cref="HtmlViewActivity.Detail"/>: which one and the outcome:
    /// shown, not found, timed out or failed; folio-y2u.7, ADR 0533).</summary>
    HeadingRevealed,

    /// <summary>Ctrl+C, Ctrl+Insert or the menu's Copy asked for Folio's copy (<see cref="HtmlViewActivity.Detail"/>: which; ADR 0623).</summary>
    CopyRequested,

    /// <summary>The selection was read for a copy (<see cref="HtmlViewActivity.Detail"/>: in which world, or why not; ADR 0623).</summary>
    SelectionRead,

    /// <summary>The page was read or set up for printing as shown (<see cref="HtmlViewActivity.Detail"/>: what and how; ADR 0849).</summary>
    PrintPrepared,
}

/// <summary>One report of <see cref="HtmlPreviewView.Activity"/>.</summary>
public sealed record HtmlViewActivity(HtmlViewActivityKind Kind, string? Uri, string? Detail = null);

/// <summary>
/// The isolated rendered view of an HTML document (SPEC 5.6; folio-7kw.6, ADR 0400 to 0406): one WebView2 from the
/// <see cref="UserContentWebEnvironment"/>, with no bridge, that loads the document from its folder host
/// (<see cref="UserContentHost"/>) and nothing else unless the user allows remote content. A WPF bar above it holds the
/// per-document "Disable scripts" toggle, Reload, the remote-content bar and the find bar (WebView2's Find API, ADR 0824).
/// </summary>
/// <remarks>
/// <para>Threads (ADR 0135): this element belongs to the UI thread; the controller, its <c>CoreWebView2</c> and every handler live
/// on the user-content WebView2 thread. The request filter answers from files read on the thread pool (read whole and closed,
/// ADR 0375) and from the buffer (<see cref="HtmlPreviewSession.GetDocumentContent"/>).</para>
/// <para>Every rule is in <see cref="UserContentPolicy"/> (Core, unit tested); this class only applies it.</para>
/// </remarks>
public sealed partial class HtmlPreviewView : Decorator, IAsyncDisposable, IHtmlViewSelection, IHtmlViewPrinting, ILivePrintTarget
{
    private const string ForbiddenHeaders = "Content-Type: text/plain\r\nCache-Control: no-store";
    private static readonly TimeSpan ChildWindowGoneTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ScrollReadTimeout = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan HeadingRevealTimeout = TimeSpan.FromSeconds(2);

    private readonly UserContentWebEnvironment _environment;
    private readonly WebViewThread _webThread;
    private readonly HtmlPreviewSession _session;
    private readonly WebViewHostWindow _host = new();
    private readonly UiThreadMailbox _ui;
    private readonly HtmlViewKeys _keys;
    private readonly EditorKeyRouter _shellRouter = new(); // WebView2 thread only
    private readonly Border _hostBorder;
    private readonly TextBlock _failure;
    private readonly PageStoppedNotice _stopped;

    // WebView2 thread only.
    private CoreWebView2Controller? _controller;
    private CoreWebView2? _core;
    private CoreWebView2Environment? _coreEnvironment;
    private nint _parent;
    private HtmlViewState? _navigated;           // the state of the newest navigation Folio started
    private ulong _pendingNavigationId;
    private long _pendingRevision;              // the revision of the newest load Folio started, until it completes
    private long _navigationRevision;           // the revision the navigation with _pendingNavigationId carries
    private (double X, double Y)? _restoreScroll; // the reader's place, carried to the load in flight (ADR 0402)
    private DispatcherTimer? _scrollTimer;          // follow mode's poll, only while it is on (SetScrollWatch)
    private (double X, double Y)? _watchedScroll;   // the position the poll saw last; null after anything Folio did to the page
    private bool _pollingScroll;
    private int? _pendingHeading;               // an outline reveal waiting for the load in flight (ADR 0533)
    private double _hostZoom = 1.0;             // the tab's zoom as last set on the controller (ADR 0734)
    private readonly PageRecovery _recovery;     // how often a crashed page is loaded again (ADR 0865)
    private bool _recreating;
    private bool _navigating;                   // between Folio's NavigationStarting and NavigationCompleted

    // UI thread only.
    private readonly List<(long Revision, TaskCompletionSource Done)> _loadWaiters = [];
    private long _wantedRevision;
    private long _userRequests;
    private long _loadedRevision;
    private bool _initialized;

    // Any thread.
    private volatile bool _disposed;
    private volatile bool _wantVisible;
    private volatile int _pixelWidth;
    private volatile int _pixelHeight;
    private int _boundsPosted;
    private int _movePosted;
    private long _loadedRevisionShared;

    internal HtmlPreviewView(UserContentWebEnvironment environment, HtmlPreviewSession session, HtmlViewKeys keys, PageRecovery? recovery = null)
    {
        _recovery = recovery ?? new PageRecovery();
        _userRequests = session?.UserRequests ?? 0;
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _keys = keys ?? throw new ArgumentNullException(nameof(keys));
        _webThread = environment.WebThread;
        _ui = UiThreadMailbox.ForCurrentThread();
        DataContext = session;
        _host.PixelSizeChanged += OnHostPixelSizeChanged;
        _host.RootMoved += OnRootMoved;
        _host.FocusEntered += OnFocusEntered;
        AutomationProperties.SetName(_host, "Rendered HTML document");
        AutomationProperties.SetAutomationId(_host, "HtmlRenderedView");
        _failure = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(24),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };
        _failure.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        AutomationProperties.SetAutomationId(_failure, "HtmlFailure");
        var pageArea = new Grid();
        pageArea.Children.Add(_host);
        pageArea.Children.Add(_failure);
        _stopped = new PageStoppedNotice("HtmlStopped", TryAgain) { Visibility = Visibility.Collapsed };
        pageArea.Children.Add(_stopped);
        _hostBorder = new Border { Child = pageArea };
        Child = BuildLayout(_hostBorder, BuildFindBar());
        AutomationProperties.SetAutomationId(this, "HtmlPreview");
        AutomationProperties.SetName(this, "Rendered HTML");
        IsVisibleChanged += OnIsVisibleChanged;
        _session.StateChanged += OnStateChanged;
        _session.HeadingRevealRequested += OnHeadingRevealRequested;
        _session.ZoomChanged += OnSessionZoomChanged;
        _session.Find.CommandRequested += OnFindCommand;
        _session.AttachSelectionReader(this); // Copy as Rich Text (folio-u6y.8, ADR 0623)
        _session.AttachPrintView(this); // printing a scripted page as shown (folio-o6j, ADR 0849)
    }

    /// <summary>The element the page is drawn in (below the toolbar): for automation captures.</summary>
    public FrameworkElement PageElement => _hostBorder;

    /// <summary>The session this view shows.</summary>
    public HtmlPreviewSession Session => _session;

    /// <summary>Lockdown reports. Raised on the user-content WebView2 thread (<see cref="HtmlViewActivityKind.LinkFollowed"/> on the UI thread).</summary>
    public event EventHandler<HtmlViewActivity>? Activity;

    /// <summary>The page (browser) got keyboard focus. Raised on the UI thread.</summary>
    public event Action<HtmlPreviewView>? PageGotFocus;

    /// <summary>
    /// The page was scrolled by something other than Folio (the reader, or the page itself), seen by <see cref="SetScrollWatch"/>'s poll.
    /// Raised on the UI thread. Follow mode holds its switches for it (ADR 0835): the isolated view has no bridge and the host cannot
    /// see the wheel in the browser's child window, so the scroll position is read, as <see cref="ReadScrollAsync"/> already does.
    /// </summary>
    public event EventHandler? UserScrolled;

    /// <summary>A shell command's gesture was pressed in the page (ADR 0406). Raised on the UI thread with the command id.</summary>
    public event Action<HtmlPreviewView, string>? CommandRequested;

    /// <summary>An Alt access key, a lone Alt or F10 was pressed in the page (ADR 0136). Raised on the UI thread.</summary>
    internal event Action<HtmlPreviewView, KeyDecision>? ShellKeyRequested;

    /// <summary>The window's shell keys (menu access keys). Read on the WebView2 thread; set by the window host.</summary>
    internal Func<ShellKeyMap> ShellKeysSource { get; set; } = static () => ShellKeyMap.Empty;

    /// <summary>True while a controller exists. Any thread.</summary>
    public bool HasWebView => Volatile.Read(ref _hasWebView) != 0;

    private int _hasWebView;

    /// <summary>The newest revision whose load completed (any thread).</summary>
    public long LoadedRevision => Interlocked.Read(ref _loadedRevisionShared);

    /// <summary>Creates the WebView2 on the user-content thread, locks it down and loads the document.</summary>
    public async Task InitializeAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_initialized) throw new InvalidOperationException("InitializeAsync was already called.");
        _initialized = true;
        _wantVisible = IsVisible;
        nint parent = await _host.Built.ConfigureAwait(true);
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _webThread.InvokeAsync(() => CreateControlAsync(parent)).ConfigureAwait(true);
        RequestLoad(_session.State);
    }

    /// <summary>
    /// Completes when the current state's document has finished loading (navigation completed, success or not), or at once when
    /// the state has nothing to show. UI thread. For render-complete waits (Folio.Snap, tests).
    /// </summary>
    public Task WaitForLoadAsync(CancellationToken cancellationToken)
    {
        HtmlViewState state = _session.State;
        if (state.DocumentUri is null || _loadedRevision >= state.Revision || _host.Visibility != Visibility.Visible) return Task.CompletedTask; // nothing will load while a failure is shown
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _loadWaiters.Add((state.Revision, done));
        if (!_initialized || !IsVisible)
        {
            // Loads happen only while shown; the waiter completes when it is.
        }

        return done.Task.WaitAsync(cancellationToken);
    }

    /// <summary>Shows why the view could not start in place of the page (UI thread).</summary>
    public void ShowFailure(string message)
    {
        _failure.Text = message + Environment.NewLine + "The document is still open; the Raw view and Save work. Details are in the log.";
        _failure.Visibility = Visibility.Visible;
        _host.Visibility = Visibility.Collapsed;
        foreach ((_, TaskCompletionSource done) in _loadWaiters) done.TrySetResult();
        _loadWaiters.Clear();
    }

    /// <summary>The page crashed too often: says so in place of it and offers to load it again (ADR 0865). UI thread.</summary>
    private void ShowStopped(string message)
    {
        _stopped.Text = "Folio stopped showing this page. " + message + Environment.NewLine +
            "The document is still open; the Raw view and Save work. Turning on Disable scripts may help. Details are in the log.";
        _stopped.Visibility = Visibility.Visible;
        _host.Visibility = Visibility.Collapsed;
        foreach ((_, TaskCompletionSource done) in _loadWaiters) done.TrySetResult();
        _loadWaiters.Clear();
    }

    /// <summary>The user wants the page back after <see cref="ShowStopped"/>. UI thread.</summary>
    private void TryAgain()
    {
        if (_disposed || _stopped.Visibility != Visibility.Visible) return;
        _stopped.Visibility = Visibility.Collapsed;
        _host.Visibility = Visibility.Visible;
        _webThread.Post(() =>
        {
            if (!_disposed && _recovery.TryAgain(_wantVisible)) _ = LoadAgainAsync();
        });
    }

    /// <summary>Gives the page the keyboard (WPF focus to the host window, Win32 focus to the browser).</summary>
    public void FocusPage()
    {
        if (_disposed) return;
        if (!_host.IsKeyboardFocused) _host.Focus();
        OnFocusEntered(CoreWebView2MoveFocusReason.Programmatic);
    }

    /// <summary>True when WPF keyboard focus is in the host window (the page) of this view.</summary>
    public bool IsPageFocused => _host.IsKeyboardFocusWithin;

    /// <summary>Runs <paramref name="action"/> with the page's <c>CoreWebView2</c> on its WebView2 thread. Any thread.</summary>
    /// <exception cref="InvalidOperationException">There is no page.</exception>
    public Task<T> InvokeAsync<T>(Func<CoreWebView2, Task<T>> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return _webThread.InvokeAsync(() => action(_core ?? throw new InvalidOperationException("The HTML view has no page.")));
    }

    /// <summary>Runs <paramref name="action"/> with the page's <c>CoreWebView2</c> on its WebView2 thread. Any thread.</summary>
    public Task<T> InvokeAsync<T>(Func<CoreWebView2, T> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return _webThread.InvokeAsync(() => action(_core ?? throw new InvalidOperationException("The HTML view has no page.")));
    }

    /// <summary>The page's pixels as PNG, or null when there is no page or it has no size. Any thread.</summary>
    public Task<byte[]?> CapturePngAsync() => _webThread.InvokeAsync(async () =>
    {
        if (_core is not { } core || _pixelWidth < 1 || _pixelHeight < 1 || !_recovery.MayLoad) return null;
        using var stream = new MemoryStream();
        await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream).ConfigureAwait(true);
        return (byte[]?)stream.ToArray();
    });

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        _session.StateChanged -= OnStateChanged;
        _session.HeadingRevealRequested -= OnHeadingRevealRequested;
        _session.ZoomChanged -= OnSessionZoomChanged;
        _session.Find.CommandRequested -= OnFindCommand;
        _session.AttachSelectionReader(null);
        _session.AttachPrintView(null);
        IsVisibleChanged -= OnIsVisibleChanged;
        _host.PixelSizeChanged -= OnHostPixelSizeChanged;
        _host.RootMoved -= OnRootMoved;
        _host.FocusEntered -= OnFocusEntered;
        foreach ((_, TaskCompletionSource done) in _loadWaiters) done.TrySetCanceled();
        _loadWaiters.Clear();
        if (!_webThread.Dispatcher.HasShutdownStarted)
        {
            await _webThread.InvokeAsync(() =>
            {
                TearDownControl();
                return true;
            }).ConfigureAwait(true);
        }

        long t0 = Stopwatch.GetTimestamp();
        while (_host.HasChildWindow && Stopwatch.GetElapsedTime(t0) < ChildWindowGoneTimeout)
        {
            await Task.Delay(20).ConfigureAwait(true);
        }

        ((Grid)_hostBorder.Child).Children.Remove(_host);
        _host.Dispose();
    }

    // ---- Layout (UI thread) ---------------------------------------------------------------------------

    private static UIElement BuildLayout(UIElement page, UIElement findBar)
    {
        var scripts = new CheckBox
        {
            Content = "Disable scripts",
            Margin = new Thickness(8, 4, 12, 4),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Turn JavaScript off for this document and reload it",
        };
        scripts.SetBinding(ToggleButton.IsCheckedProperty, new Binding(nameof(HtmlPreviewSession.ScriptsDisabled)) { Mode = BindingMode.TwoWay });
        AutomationProperties.SetAutomationId(scripts, "HtmlDisableScripts");
        AutomationProperties.SetName(scripts, "Disable scripts in this document");

        var reload = new Button { Content = "Reload", Margin = new Thickness(0, 4, 8, 4), Padding = new Thickness(10, 2, 10, 2) };
        reload.SetBinding(Button.CommandProperty, new Binding(nameof(HtmlPreviewSession.ReloadCommand)));
        AutomationProperties.SetAutomationId(reload, "HtmlReload");
        AutomationProperties.SetName(reload, "Reload the rendered HTML");

        var notice = new TextBlock { Margin = new Thickness(8, 4, 8, 4), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        notice.SetBinding(TextBlock.TextProperty, new Binding(nameof(HtmlPreviewSession.Notice)));
        notice.SetBinding(VisibilityProperty, new Binding(nameof(HtmlPreviewSession.Notice)) { Converter = NullToCollapsed.Instance });
        notice.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        AutomationProperties.SetAutomationId(notice, "HtmlNotice");

        var toolbar = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(scripts, Dock.Left);
        DockPanel.SetDock(reload, Dock.Left);
        toolbar.Children.Add(scripts);
        toolbar.Children.Add(reload);
        toolbar.Children.Add(notice);

        var remoteText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 4, 8, 4) };
        remoteText.SetBinding(TextBlock.TextProperty, new Binding(nameof(HtmlPreviewSession.RemoteBarText)));
        AutomationProperties.SetAutomationId(remoteText, "HtmlRemoteBarText");
        var loadRemote = new Button { Content = "Load remote content for this document", Margin = new Thickness(0, 4, 8, 4), Padding = new Thickness(10, 2, 10, 2) };
        loadRemote.SetBinding(Button.CommandProperty, new Binding(nameof(HtmlPreviewSession.LoadRemoteCommand)));
        AutomationProperties.SetAutomationId(loadRemote, "HtmlLoadRemote");
        var remoteBar = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(loadRemote, Dock.Right);
        remoteBar.Children.Add(loadRemote);
        remoteBar.Children.Add(remoteText);
        var remoteBorder = new Border { Child = remoteBar, BorderThickness = new Thickness(0, 1, 0, 0) };
        remoteBorder.SetResourceReference(Border.BackgroundProperty, "SystemFillColorCautionBackgroundBrush");
        remoteBorder.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        remoteBorder.SetBinding(VisibilityProperty, new Binding(nameof(HtmlPreviewSession.IsRemoteBarVisible)) { Converter = new BooleanToVisibilityConverter() });
        AutomationProperties.SetAutomationId(remoteBorder, "HtmlRemoteBar");

        var top = new StackPanel();
        var toolbarBorder = new Border { Child = toolbar, BorderThickness = new Thickness(0, 0, 0, 1) };
        toolbarBorder.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        top.Children.Add(toolbarBorder);
        top.Children.Add(remoteBorder);
        top.Children.Add(findBar);

        var root = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);
        root.Children.Add(page);
        return root;
    }

    private sealed class NullToCollapsed : IValueConverter
    {
        public static readonly NullToCollapsed Instance = new();

        public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
            value is null ? Visibility.Collapsed : Visibility.Visible;

        public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
            throw new NotSupportedException();
    }

    // ---- UI-thread notifications --------------------------------------------------------------------

    private void OnStateChanged(object? sender, HtmlViewState state)
    {
        // Reload and Disable scripts are the user's; a rewritten file is not: an agent that writes every second must not make a
        // crashing page crash every second (ADR 0865).
        bool asked = _session.UserRequests != _userRequests;
        _userRequests = _session.UserRequests;
        if (asked) TryAgain();
        RequestLoad(state);
    }

    /// <summary>Loads <paramref name="state"/> if the view is shown; otherwise when it is shown next (no work for a hidden view).</summary>
    private void RequestLoad(HtmlViewState state)
    {
        if (_disposed || !_initialized) return;
        _wantedRevision = state.Revision;
        if (!IsVisible) return;
        _webThread.Post(() => Navigate(state));
    }

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        bool visible = (bool)e.NewValue;
        _wantVisible = visible;
        if (_disposed) return;
        _webThread.Post(() =>
        {
            if (_controller is { } controller && controller.IsVisible != _wantVisible) Try(() => controller.IsVisible = _wantVisible);
            if (_wantVisible && !_disposed && _recovery.Shown()) _ = LoadAgainAsync();
        });
        if (visible && _initialized && _loadedRevision < _session.State.Revision)
        {
            RequestLoad(_session.State);
        }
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
        _webThread.Post(() => Try(() => _controller?.MoveFocus(reason)));
    }

    private void OnLoaded(long revision)
    {
        if (revision > _loadedRevision) _loadedRevision = revision;
        for (int i = _loadWaiters.Count - 1; i >= 0; i--)
        {
            if (_loadWaiters[i].Revision <= _loadedRevision)
            {
                _loadWaiters[i].Done.TrySetResult();
                _loadWaiters.RemoveAt(i);
            }
        }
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
        // The tab's content zoom (ADR 0734). Set by the host, it is the view's default across navigations and Ctrl+0.
        _hostZoom = _session.Zoom;
        controller.ZoomFactor = _hostZoom;
        controller.ZoomFactorChanged += OnZoomFactorChanged;
        ApplyBounds();
        controller.IsVisible = _wantVisible;
        controller.MoveFocusRequested += OnMoveFocusRequested;
        controller.AcceleratorKeyPressed += OnAcceleratorKeyPressed;
        controller.GotFocus += OnControllerGotFocus;
        CoreWebView2 core = controller.CoreWebView2;

        // Everything is in place before the first navigation (ARCHITECTURE 5.3, 5.5).
        UserContentLockdown.ApplySettings(core.Settings, _session.State.ScriptsEnabled);
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        core.WebResourceRequested += OnWebResourceRequested;
        core.NavigationStarting += OnNavigationStarting;
        core.FrameNavigationStarting += OnFrameNavigationStarting;
        core.NavigationCompleted += OnNavigationCompleted;
        core.NewWindowRequested += OnNewWindowRequested;
        core.DownloadStarting += OnDownloadStarting;
        core.SaveAsUIShowing += OnSaveAsUIShowing;
        core.PermissionRequested += OnPermissionRequested;
        core.ScriptDialogOpening += OnScriptDialogOpening;
        core.BasicAuthenticationRequested += OnBasicAuthenticationRequested;
        core.ClientCertificateRequested += OnClientCertificateRequested;
        core.ServerCertificateErrorDetected += OnServerCertificateErrorDetected;
        core.LaunchingExternalUriScheme += OnLaunchingExternalUriScheme;
        core.ScreenCaptureStarting += OnScreenCaptureStarting;
        core.ContextMenuRequested += OnContextMenuRequested;
        core.ProcessFailed += OnProcessFailed;
        _core = core;
        Volatile.Write(ref _hasWebView, 1);
    }

    private void TearDownControl()
    {
        _scrollTimer?.Stop();
        _scrollTimer = null;
        if (_core is { } core)
        {
            Try(() =>
            {
                core.WebResourceRequested -= OnWebResourceRequested;
                core.NavigationStarting -= OnNavigationStarting;
                core.FrameNavigationStarting -= OnFrameNavigationStarting;
                core.NavigationCompleted -= OnNavigationCompleted;
                core.NewWindowRequested -= OnNewWindowRequested;
                core.DownloadStarting -= OnDownloadStarting;
                core.SaveAsUIShowing -= OnSaveAsUIShowing;
                core.PermissionRequested -= OnPermissionRequested;
                core.ScriptDialogOpening -= OnScriptDialogOpening;
                core.BasicAuthenticationRequested -= OnBasicAuthenticationRequested;
                core.ClientCertificateRequested -= OnClientCertificateRequested;
                core.ServerCertificateErrorDetected -= OnServerCertificateErrorDetected;
                core.LaunchingExternalUriScheme -= OnLaunchingExternalUriScheme;
                core.ScreenCaptureStarting -= OnScreenCaptureStarting;
                core.ContextMenuRequested -= OnContextMenuRequested;
                core.ProcessFailed -= OnProcessFailed;
            });
        }

        UnhookFind();
        UnhookCopy();

        _core = null;
        _coreEnvironment = null;
        Volatile.Write(ref _hasWebView, 0);
        if (_controller is { } controller)
        {
            Try(() => controller.MoveFocusRequested -= OnMoveFocusRequested);
            Try(() => controller.ZoomFactorChanged -= OnZoomFactorChanged);
            Try(() => controller.AcceleratorKeyPressed -= OnAcceleratorKeyPressed);
            Try(() => controller.GotFocus -= OnControllerGotFocus);
            Try(controller.Close);
            _controller = null;
        }
    }

    private void ApplyBounds()
    {
        if (_controller is { } controller)
        {
            Try(() => controller.Bounds = new System.Drawing.Rectangle(0, 0, _pixelWidth, _pixelHeight));
        }
    }

    // ---- Loading (WebView2 thread) -----------------------------------------------------------------------

    /// <param name="force">Load even if this revision was loaded or is loading (recovery after a process failure).</param>
    private async void Navigate(HtmlViewState state, bool force = false)
    {
        if (_disposed || _core is not { } core || !_recovery.MayLoad) return; // what brings the page back loads the newest state
        if (_navigated is { } current && (current.Revision > state.Revision || (!force && current.Revision == state.Revision))) return;
        HtmlViewState? previous = _navigated;
        _navigated = state;

        // Keep the reader's place across a reload of the same document (ADR 0402): read it before leaving the page. A hostile or
        // hung page cannot hold this up: the read gives up after a short time. While an earlier load is still on its way, the page
        // in the view may already be the new, unscrolled one: the place that load carries is still the reader's, so it is kept
        // rather than read again (two reloads close together, e.g. an agent writing a file in two steps; folio-e6o). A restore
        // still waiting for the page to grow answers with its target (UserContentScripts.ReadScroll) for the same reason.
        (double X, double Y)? carried = _pendingRevision != 0 ? _restoreScroll : null;
        _restoreScroll = null;
        _watchedScroll = null; // a load is Folio's own doing: the next read is the new baseline
        string kept = "";
        if (previous?.DocumentUri is { } before && before == state.DocumentUri)
        {
            if (carried is { } place)
            {
                _restoreScroll = place;
                kept = $", keeps scroll {Describe(place)} of the load in flight";
            }
            else
            {
                ScrollRead? read = await ReadScrollAsync(core).ConfigureAwait(true);
                if (_disposed || !ReferenceEquals(_core, core) || !ReferenceEquals(_navigated, state)) return;
                _restoreScroll = read is { } r ? (r.X, r.Y) : null;
                kept = read is { } got ? $", keeps scroll {Describe((got.X, got.Y))}{(got.RestorePending ? " (a restore still waiting)" : "")}" : ", scroll read gave up";
            }
        }

        Try(() => core.Settings.IsScriptEnabled = state.ScriptsEnabled);
        string target = state.DocumentUri?.AbsoluteUri ?? "about:blank";
        _pendingRevision = state.Revision;
        Report(new HtmlViewActivity(HtmlViewActivityKind.Loading, target, $"revision {state.Revision}{kept}"));
        Try(() => core.Navigate(target));
    }

    // ---- Follow mode: has the reader scrolled? (folio-d64.3.2, ADR 0835) --------------------------------------------------

    /// <summary>How often the scroll position is read while the watch is on.</summary>
    internal static readonly TimeSpan ScrollWatchInterval = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Starts or stops reading the page's scroll position once a second (any thread). Only follow mode turns it on, so a window that
    /// does not follow runs no script in the page. A change of position that Folio did not make raises <see cref="UserScrolled"/>.
    /// </summary>
    internal void SetScrollWatch(bool on)
    {
        if (_disposed || _webThread.Dispatcher.HasShutdownStarted) return;
        _webThread.Dispatcher.BeginInvoke(DispatcherPriority.Normal, () =>
        {
            _watchedScroll = null;
            if (on && !_disposed)
            {
                _scrollTimer ??= new DispatcherTimer(ScrollWatchInterval, DispatcherPriority.Background, (_, _) => PollScroll(), _webThread.Dispatcher);
                _scrollTimer.Start();
            }
            else
            {
                _scrollTimer?.Stop();
            }
        });
    }

    /// <summary>WebView2 thread. Reads the position; a difference from the last read, with nothing of Folio's in between, is the reader's.</summary>
    private async void PollScroll()
    {
        if (_disposed || !_recovery.MayLoad || _pollingScroll || _navigating || _pendingRevision != 0 || _core is not { } core) return;
        _pollingScroll = true;
        try
        {
            ScrollRead? now = await ReadScrollAsync(core).ConfigureAwait(true);
            if (_disposed || now is not { } read) return;
            if (read.RestorePending)
            {
                // Folio's restore is still moving the page as it grows: not the reader; the next read after it is the baseline.
                _watchedScroll = null;
                return;
            }

            (double X, double Y) position = (read.X, read.Y);
            if (_watchedScroll is { } last && (Math.Abs(last.X - position.X) > 0.5 || Math.Abs(last.Y - position.Y) > 0.5))
            {
                _ui.Post(() =>
                {
                    if (!_disposed) UserScrolled?.Invoke(this, EventArgs.Empty);
                });
            }

            _watchedScroll = position;
        }
        finally
        {
            _pollingScroll = false;
        }
    }

    // ---- Outline: scroll to a heading (folio-y2u.7, ADR 0533) ------------------------------------------------------------

    /// <summary>The outline picked the <paramref name="headingIndex"/>-th heading (UI thread): scroll there on the WebView2 thread.</summary>
    private void OnHeadingRevealRequested(object? sender, int headingIndex)
    {
        if (_disposed || _webThread.Dispatcher.HasShutdownStarted) return;
        _webThread.Dispatcher.BeginInvoke(DispatcherPriority.Normal, () => RevealHeading(headingIndex));
    }

    /// <summary>
    /// WebView2 thread. Runs the scroll now, or, while a load of the document is on its way (or before the first one), keeps the
    /// newest request and runs it when that load completes, so the old page is not scrolled and the new one not left at the old place.
    /// </summary>
    private void RevealHeading(int headingIndex)
    {
        if (_disposed) return;
        bool loading = _pendingRevision != 0 || (_navigated?.Revision ?? 0) > Interlocked.Read(ref _loadedRevisionShared);
        if (_core is not { } core || loading)
        {
            _pendingHeading = headingIndex;
            return;
        }

        RunHeadingReveal(core, headingIndex);
    }

    /// <summary>
    /// WebView2 thread. The script is <see cref="UserContentScripts.RevealHeading"/>: a constant template with the index as its only
    /// variable, never text from the document or a page. Only the JSON <c>true</c> is read back. A hung page cannot hold anything
    /// up: the result is awaited asynchronously and given up after <see cref="HeadingRevealTimeout"/>.
    /// </summary>
    private async void RunHeadingReveal(CoreWebView2 core, int headingIndex)
    {
        _watchedScroll = null; // the outline's scroll is not the reader's
        string outcome;
        try
        {
            Task<string> run = core.ExecuteScriptAsync(UserContentScripts.RevealHeading(headingIndex));
            if (await Task.WhenAny(run, Task.Delay(HeadingRevealTimeout)).ConfigureAwait(true) != run)
            {
                outcome = "timed out";
            }
            else
            {
                outcome = UserContentScripts.IsRevealed(await run.ConfigureAwait(true)) ? "shown" : "not found";
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            outcome = "failed: " + ex.GetType().Name;
        }

        // No Uri: the core may have closed while the script ran, and reading its Source would then throw.
        _watchedScroll = null;
        Report(new HtmlViewActivity(HtmlViewActivityKind.HeadingRevealed, null, $"heading {headingIndex}: {outcome}"));
    }

    /// <summary>WebView2 thread. <see cref="UserContentScripts.ReadScroll"/>, given up after <see cref="ScrollReadTimeout"/>.</summary>
    private static async Task<ScrollRead?> ReadScrollAsync(CoreWebView2 core)
    {
        try
        {
            Task<string> read = core.ExecuteScriptAsync(UserContentScripts.ReadScroll);
            if (await Task.WhenAny(read, Task.Delay(ScrollReadTimeout)).ConfigureAwait(true) != read) return null;
            return UserContentScripts.ParseScroll(await read.ConfigureAwait(true));
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    private static string Describe((double X, double Y) place) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{place.X:0.#},{place.Y:0.#}");

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        string uri = e.Uri;
        HtmlViewState? state = _navigated;
        if (uri == "about:blank" || (state?.DocumentUri is { } document && UserContentPolicy.ClassifyNavigation(uri, document) == UserNavigationAction.Allow))
        {
            // Folio's own load, or the page reloading itself (location.reload, a meta refresh to itself): it gets the newest content.
            _pendingNavigationId = e.NavigationId;
            _navigating = true;
            if (_pendingRevision == 0 && state is not null) _pendingRevision = state.Revision;
            _navigationRevision = _pendingRevision;
            return;
        }

        e.Cancel = true;
        UserNavigationAction action = state?.DocumentUri is { } doc ? UserContentPolicy.ClassifyNavigation(uri, doc) : UserNavigationAction.Block;
        Report(new HtmlViewActivity(HtmlViewActivityKind.NavigationBlocked, uri, $"{action}, user initiated {e.IsUserInitiated}"));
        FollowLink(uri, action, e.IsUserInitiated);
    }

    private void OnFrameNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        HtmlViewState state = _session.State;
        string uri = e.Uri;
        if (state.Host is { } host && (UserContentPolicy.IsAllowedFrameNavigation(uri, host, state.RemoteAllowed) || IsLocalFrameScheme(uri, host)))
        {
            return;
        }

        e.Cancel = true;
        Report(new HtmlViewActivity(HtmlViewActivityKind.FrameNavigationBlocked, uri));
    }

    /// <summary>Inline frames (<c>data:</c>) and blob URLs the document itself created (<c>blob:https://&lt;own host&gt;/...</c>).</summary>
    private static bool IsLocalFrameScheme(string uri, string host) =>
        uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
        || uri.StartsWith($"blob:https://{host}/", StringComparison.OrdinalIgnoreCase);

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (e.NavigationId != _pendingNavigationId) return;
        long revision = _navigationRevision;
        // Folio started a newer load after this one and its NavigationStarting has not come yet: this page is about to be replaced,
        // so the reader's place, an outline pick and the "loading" state stay with that load (folio-e6o).
        bool superseded = _pendingRevision > revision;
        if (!superseded)
        {
            _navigating = false;
            _pendingRevision = 0;
        }

        bool ok = e.IsSuccess;
        _watchedScroll = null;
        Report(new HtmlViewActivity(HtmlViewActivityKind.Loaded, _core?.Source,
            (ok ? $"revision {revision}" : $"revision {revision}: {e.WebErrorStatus}") + (superseded ? $", superseded by revision {_pendingRevision}" : "")));
        int? heading = superseded ? null : _pendingHeading;
        if (!superseded) _pendingHeading = null;
        if (ok && heading is { } index && _core is { } target)
        {
            // An outline pick made while this load was on its way wins over keeping the old place (ADR 0533).
            _restoreScroll = null;
            RunHeadingReveal(target, index);
        }
        else if (ok && !superseded && _restoreScroll is { } scroll && _core is { } core)
        {
            _restoreScroll = null;
            // Instant, whatever the page's scroll-behavior: a smooth restore could still be animating when an outline pick
            // scrolls the view, and would then carry it back to the old place (folio-y2u.7). Tried again while the page grows
            // (images, fonts, its own scripts) until it is tall enough, unless the reader or the page scrolls first (folio-e6o).
            string script = UserContentScripts.RestoreScroll(scroll.X, scroll.Y);
            Try(() => _ = core.ExecuteScriptAsync(script));
        }

        if (ok && !superseded)
        {
            // An open find bar searches the new page with the same query (an agent rewrote the file, Reload; ADR 0824).
            _ui.Post(() =>
            {
                if (!_disposed) _session.Find.OnDocumentReloaded();
            });
        }

        if (revision > 0)
        {
            long current;
            do
            {
                current = Interlocked.Read(ref _loadedRevisionShared);
            }
            while (revision > current && Interlocked.CompareExchange(ref _loadedRevisionShared, revision, current) != current);

            _ui.Post(() => OnLoaded(revision));
        }
    }

    // ---- Requests (WebView2 thread; files are read on the thread pool) -------------------------------------------------

    private void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (_coreEnvironment is not { } environment) return;
        string uri = e.Request.Uri;
        HtmlViewState state = _session.State;
        UserRequestAction action = state.Host is { } host ? UserContentPolicy.ClassifyRequest(uri, host, state.RemoteAllowed) : UserRequestAction.Block;
        switch (action)
        {
            case UserRequestAction.Network:
                Report(new HtmlViewActivity(HtmlViewActivityKind.RemoteAllowed, uri, e.ResourceContext.ToString()));
                FetchRemote(e, environment, uri);
                return;
            case UserRequestAction.BlockedRemote:
                e.Response = environment.CreateWebResourceResponse(null, 403, "Forbidden", ForbiddenHeaders);
                Report(new HtmlViewActivity(HtmlViewActivityKind.RemoteBlocked, uri, e.ResourceContext.ToString()));
                _session.NoteBlockedRemote(uri);
                return;
            case UserRequestAction.ServeLocal:
                ServeLocal(e, environment, state, uri);
                return;
            default:
                e.Response = environment.CreateWebResourceResponse(null, 403, "Forbidden", ForbiddenHeaders);
                Report(new HtmlViewActivity(HtmlViewActivityKind.RequestBlocked, uri, e.ResourceContext.ToString()));
                return;
        }
    }

    /// <summary>
    /// Answers an allowed remote request with what the host's fetcher got (ADR 0407): the host resolves the name, refuses
    /// loopback, private and other non-public addresses, and connects to the address it checked, so Chromium never connects to a
    /// remote host itself. The request is read here (method, headers, body up to the cap); the fetch runs on the thread pool; the
    /// answer is set back on this thread. Every path sets a response: a deferral completed without one would let WebView2 fetch
    /// the request itself.
    /// </summary>
    private async void FetchRemote(CoreWebView2WebResourceRequestedEventArgs e, CoreWebView2Environment environment, string uri)
    {
        CoreWebView2Deferral deferral = e.GetDeferral();
        Interlocked.Increment(ref _requestsInFlight);
        try
        {
            RemoteResourceProxy remote = RemoteContentProxies.Pages;
            if (e.Request.Headers.Contains("Service-Worker"))
            {
                // As for the folder (ADR 0401): no service worker, which would outlive the page and answer requests itself.
                e.Response = environment.CreateWebResourceResponse(null, 403, "Forbidden", ForbiddenHeaders);
                Report(new HtmlViewActivity(HtmlViewActivityKind.RequestBlocked, uri, "service worker script"));
                return;
            }

            string method = e.Request.Method;
            List<KeyValuePair<string, string>> headers = [.. e.Request.Headers];
            byte[]? body = ReadRequestBody(e.Request.Content, remote.Options.MaxRequestBytes);
            RemoteFetchResponse answer = await Task.Run(() => remote.FetchAsync(new RemoteFetchRequest(method, uri, headers, body))).ConfigureAwait(true);
            Stream? content = answer.Body is { } bytes ? new MemoryStream(bytes, writable: false) : null;
            e.Response = environment.CreateWebResourceResponse(content, answer.StatusCode, answer.ReasonPhrase, answer.HeadersText);
            if (answer.Outcome != RemoteFetchOutcome.Fetched)
            {
                Report(new HtmlViewActivity(HtmlViewActivityKind.RemoteRefused, uri, answer.Problem));
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            Try(() => e.Response = environment.CreateWebResourceResponse(null, 403, "Forbidden", ForbiddenHeaders));
            Report(new HtmlViewActivity(HtmlViewActivityKind.RemoteRefused, uri, ex.Message));
        }
        finally
        {
            Interlocked.Decrement(ref _requestsInFlight);
            Try(deferral.Complete);
        }
    }

    /// <summary>The request body, or null when there is none; one byte over <paramref name="cap"/> so the fetcher refuses it.</summary>
    private static byte[]? ReadRequestBody(Stream? content, long cap)
    {
        if (content is null)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        byte[] chunk = new byte[81920];
        int read;
        while (buffer.Length <= cap && (read = content.Read(chunk, 0, chunk.Length)) > 0)
        {
            buffer.Write(chunk, 0, read);
        }

        return buffer.Length == 0 ? null : buffer.ToArray();
    }

    private void ServeLocal(CoreWebView2WebResourceRequestedEventArgs e, CoreWebView2Environment environment, HtmlViewState state, string uri)
    {
        string method = e.Request.Method;
        if (method is not ("GET" or "HEAD"))
        {
            e.Response = environment.CreateWebResourceResponse(null, 405, "Method Not Allowed", ForbiddenHeaders);
            Report(new HtmlViewActivity(HtmlViewActivityKind.FileRefused, uri, "method " + method));
            return;
        }

        // A service worker would outlive the page and answer the folder's requests itself, bypassing this filter's answers
        // (ADR 0401): its script is refused, so registration fails.
        if (e.Request.Headers.Contains("Service-Worker"))
        {
            e.Response = environment.CreateWebResourceResponse(null, 403, "Forbidden", ForbiddenHeaders);
            Report(new HtmlViewActivity(HtmlViewActivityKind.RequestBlocked, uri, "service worker script"));
            return;
        }

        bool isDocument = state.DocumentUri is { } document && Uri.TryCreate(uri, UriKind.Absolute, out Uri? target)
            && string.Equals(target.AbsolutePath, document.AbsolutePath, StringComparison.Ordinal);
        string? folder = state.Folder;
        string host = state.Host!;
        string headersCommon = "Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\n"
            + "Content-Security-Policy: " + UserContentPolicy.ContentSecurityPolicy(state.ScriptsEnabled) + "\r\n"
            + "Permissions-Policy: " + UserContentPolicy.PermissionsPolicy;
        // The load this request belongs to: Folio's navigation in progress or shown (a request of the page being replaced carries
        // the older revision, which the session ignores; folio-7kw.9).
        long pageRevision = _navigationRevision;
        CoreWebView2Deferral deferral = e.GetDeferral();
        Interlocked.Increment(ref _requestsInFlight);
        _ = Task.Run(() =>
        {
            // Off the WebView2 thread: the document's bytes from the buffer, any other file read whole and closed (ADR 0375).
            if (isDocument)
            {
                return (Bytes: _session.GetDocumentContent(), Type: "text/html; charset=utf-8", Status: 200, Reason: (string?)null);
            }

            if (folder is null)
            {
                return (Bytes: (byte[]?)null, Type: (string?)null, Status: 404, Reason: "no folder");
            }

            DocumentFileResult file = UserContentFiles.Resolve(folder, host, uri);
            if (!file.IsServed)
            {
                return (Bytes: null, Type: null, Status: file.Problem == DocumentFileProblem.NotFound ? 404 : 403, Reason: file.Reason);
            }

            try
            {
                byte[]? bytes = UserContentFiles.Read(file.Path!);
                if (bytes is not null)
                {
                    _session.NoteServedFile(pageRevision, file.Path!); // watched for changes on disk (folio-7kw.9)
                }

                return bytes is null
                    ? (Bytes: null, Type: null, Status: 403, Reason: "file too large")
                    : (Bytes: bytes, Type: file.ContentType, Status: 200, Reason: null);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return (Bytes: null, Type: null, Status: 404, Reason: ex.Message);
            }
        }).ContinueWith(
            read => _webThread.Post(() =>
            {
                try
                {
                    var (bytes, type, status, reason) = read.Result;
                    if (bytes is null)
                    {
                        e.Response = environment.CreateWebResourceResponse(null, status, status == 404 ? "Not Found" : "Forbidden", ForbiddenHeaders);
                        Report(new HtmlViewActivity(HtmlViewActivityKind.FileRefused, uri, reason));
                    }
                    else
                    {
                        Stream? body = method == "HEAD" ? null : new MemoryStream(bytes, writable: false);
                        e.Response = environment.CreateWebResourceResponse(body, 200, "OK", $"Content-Type: {type}\r\n{headersCommon}");
                        Report(new HtmlViewActivity(HtmlViewActivityKind.Served, uri, isDocument ? "document" : type));
                    }
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or AggregateException)
                {
                    // The view closed while the file was read: nothing to answer.
                }
                finally
                {
                    Interlocked.Decrement(ref _requestsInFlight);
                    Try(deferral.Complete);
                }
            }),
            TaskScheduler.Default);
    }

    // ---- Everything else a page can ask for (WebView2 thread) -------------------------------------------------------

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        // Handled with no NewWindow: no window opens; window.open gets a dummy that closes at once.
        e.Handled = true;
        string uri = e.Uri;
        UserNavigationAction action = _navigated?.DocumentUri is { } document ? UserContentPolicy.ClassifyNavigation(uri, document) : UserNavigationAction.Block;
        Report(new HtmlViewActivity(HtmlViewActivityKind.NewWindowBlocked, uri, $"{action}, user initiated {e.IsUserInitiated}"));
        if (action == UserNavigationAction.Allow) action = UserNavigationAction.Block; // the document in a new window: nothing to do
        FollowLink(uri, action, e.IsUserInitiated);
    }

    private void FollowLink(string uri, UserNavigationAction action, bool isUserInitiated)
    {
        if (action is not (UserNavigationAction.OpenExternal or UserNavigationAction.OpenInFolio) || !Uri.TryCreate(uri, UriKind.Absolute, out Uri? target))
        {
            return;
        }

        // Never awaited here: the session (UI thread) decides, the browser goes on at once.
        _ui.Post(async () =>
        {
            if (_disposed) return;
            HtmlLinkOutcome outcome = await _session.FollowLinkAsync(target, action, isUserInitiated).ConfigureAwait(true);
            Report(new HtmlViewActivity(HtmlViewActivityKind.LinkFollowed, uri, outcome.ToString()));
        });
    }

    private void OnDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        e.Cancel = true;
        e.Handled = true;
        Report(new HtmlViewActivity(HtmlViewActivityKind.DownloadBlocked, e.DownloadOperation?.Uri));
    }

    private void OnSaveAsUIShowing(object? sender, CoreWebView2SaveAsUIShowingEventArgs e)
    {
        e.Cancel = true;
        Report(new HtmlViewActivity(HtmlViewActivityKind.DownloadBlocked, _core?.Source, "save as"));
    }

    private void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        e.State = CoreWebView2PermissionState.Deny;
        e.Handled = true;
        Report(new HtmlViewActivity(HtmlViewActivityKind.PermissionDenied, e.Uri, e.PermissionKind.ToString()));
    }

    private void OnScriptDialogOpening(object? sender, CoreWebView2ScriptDialogOpeningEventArgs e)
    {
        // Not accepted: alert returns, confirm and beforeunload answer false, prompt answers null. Returns at once, so the page
        // (and its browser) never waits for anyone.
        Report(new HtmlViewActivity(HtmlViewActivityKind.ScriptDialogSuppressed, e.Uri, e.Kind.ToString()));
    }

    private void OnBasicAuthenticationRequested(object? sender, CoreWebView2BasicAuthenticationRequestedEventArgs e)
    {
        e.Cancel = true;
        Report(new HtmlViewActivity(HtmlViewActivityKind.AuthenticationCancelled, e.Uri, "http authentication"));
    }

    private void OnClientCertificateRequested(object? sender, CoreWebView2ClientCertificateRequestedEventArgs e)
    {
        e.Cancel = true;
        e.Handled = true;
        Report(new HtmlViewActivity(HtmlViewActivityKind.AuthenticationCancelled, e.Host, "client certificate"));
    }

    private void OnServerCertificateErrorDetected(object? sender, CoreWebView2ServerCertificateErrorDetectedEventArgs e)
    {
        e.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
        Report(new HtmlViewActivity(HtmlViewActivityKind.CertificateErrorCancelled, e.RequestUri, e.ErrorStatus.ToString()));
    }

    private void OnLaunchingExternalUriScheme(object? sender, CoreWebView2LaunchingExternalUriSchemeEventArgs e)
    {
        e.Cancel = true;
        Report(new HtmlViewActivity(HtmlViewActivityKind.ExternalSchemeBlocked, e.Uri));
    }

    private void OnScreenCaptureStarting(object? sender, CoreWebView2ScreenCaptureStartingEventArgs e)
    {
        e.Cancel = true;
        e.Handled = true;
        Report(new HtmlViewActivity(HtmlViewActivityKind.ScreenCaptureBlocked, _core?.Source));
    }

    private void OnContextMenuRequested(object? sender, CoreWebView2ContextMenuRequestedEventArgs e)
    {
        UserContentLockdown.ReduceContextMenu(e.MenuItems);
        ReplaceCopyItem(e.MenuItems); // the browser's Copy becomes Folio's cleaned copy (ADR 0623)
    }

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        CoreWebView2ProcessFailedKind kind = e.ProcessFailedKind;
        string? source = null;
        Try(() => source = _core?.Source); // closed after a browser process exit
        Report(new HtmlViewActivity(HtmlViewActivityKind.ProcessFailed, source, $"{kind}, reason {e.Reason}, exit code {e.ExitCode}"));
        switch (kind)
        {
            case CoreWebView2ProcessFailedKind.RenderProcessExited:
                _webThread.Dispatcher.BeginInvoke(DispatcherPriority.Normal, () => Recover(browserGone: false));
                break;
            case CoreWebView2ProcessFailedKind.BrowserProcessExited:
                _webThread.Dispatcher.BeginInvoke(DispatcherPriority.Normal, () => Recover(browserGone: true));
                break;
        }
    }

    /// <summary>The page is gone: load it again now, when the view is shown next, or not until the user asks (ADR 0865).</summary>
    private void Recover(bool browserGone)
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

        _pendingRevision = 0;
        _navigating = false;
        switch (_recovery.PageLost(_wantVisible))
        {
            case PageLossAction.Reload:
                _ = LoadAgainAsync();
                break;
            case PageLossAction.WaitUntilShown:
                Report(new HtmlViewActivity(HtmlViewActivityKind.ProcessFailed, null, "the view is hidden: the page loads when it is shown"));
                break;
            case PageLossAction.Stop:
                Report(new HtmlViewActivity(HtmlViewActivityKind.ProcessFailed, null, "it happened too often: the page is not loaded again until the user asks"));
                Stopped("It stopped working several times in a short time.");
                break;
        }
    }

    private void Stopped(string message) => _ui.Post(() =>
    {
        if (!_disposed) ShowStopped(message);
    });

    /// <summary>Loads the page, in a new WebView when the old one is gone. A failure stops the view.</summary>
    private async Task LoadAgainAsync()
    {
        try
        {
            if (_core is null)
            {
                // A renderer and a browser exit can both be on their way here: one new WebView is enough.
                if (_recreating) return;
                _recreating = true;
                try
                {
                    _navigated = null;
                    await CreateControlAsync(_parent).ConfigureAwait(true);
                }
                finally
                {
                    _recreating = false;
                }
            }

            Navigate(_session.State, force: true);
        }
        catch (Exception ex) when (!_disposed)
        {
            _recovery.Fail();
            Report(new HtmlViewActivity(HtmlViewActivityKind.ProcessFailed, null, "loading the page again failed: " + ex.Message));
            Stopped("It could not be started again: " + ex.Message);
        }
    }

    // ---- Focus and keys (WebView2 thread) ---------------------------------------------------------------

    private void OnMoveFocusRequested(object? sender, CoreWebView2MoveFocusRequestedEventArgs e)
    {
        // Tab past the page's last (or before its first) element: focus moves on in the shell, out of the page.
        if (e.Reason is not (CoreWebView2MoveFocusReason.Next or CoreWebView2MoveFocusReason.Previous)) return;
        e.Handled = true;
        FocusNavigationDirection direction = e.Reason == CoreWebView2MoveFocusReason.Next ? FocusNavigationDirection.Next : FocusNavigationDirection.Previous;
        _ui.Post(() => _host.MoveFocus(new TraversalRequest(direction)));
    }

    private void OnControllerGotFocus(object? sender, object e) => _ui.Post(() =>
    {
        if (!_disposed) PageGotFocus?.Invoke(this);
    });

    /// <summary>
    /// Shell keys in the page (ADR 0406). Synchronous and blocking the browser while it runs, so it decides from the event and
    /// immutable tables only, and posts the action to the UI thread without waiting.
    /// </summary>
    private void OnAcceleratorKeyPressed(object? sender, CoreWebView2AcceleratorKeyPressedEventArgs e)
    {
        AcceleratorKey key;
        try
        {
            CoreWebView2PhysicalKeyStatus status = e.PhysicalKeyStatus;
            key = new AcceleratorKey(
                e.KeyEventKind,
                (int)e.VirtualKey,
                IsRepeat: status.WasKeyDown != 0,
                Alt: status.IsMenuKeyDown != 0,
                Ctrl: KeyState.IsDown(KeyState.VkControl),
                Shift: KeyState.IsDown(KeyState.VkShift),
                Win: KeyState.IsDown(KeyState.VkLeftWin) || KeyState.IsDown(KeyState.VkRightWin),
                PointerDowns: _host.PointerDowns);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return;
        }

        HtmlKeyDecision decision = _keys.Route(key);
        if (decision.Handled)
        {
            e.Handled = true;
            switch (decision.Action)
            {
                case HtmlKeyAction.Reload:
                    _ui.Post(() => _session.Reload());
                    break;
                case HtmlKeyAction.Copy:
                    RequestCopy("keyboard");
                    break;
                case HtmlKeyAction.Command when decision.CommandId is { } id:
                    _ui.Post(() =>
                    {
                        if (!_disposed) CommandRequested?.Invoke(this, id);
                    });
                    break;
            }

            return;
        }

        KeyDecision shell = _shellRouter.Route(key, ShellKeysSource());
        if (!shell.Handled) return;
        e.Handled = true;
        if (shell.Route is KeyRoute.ShellAccessKey or KeyRoute.ShellActivateMenu)
        {
            _ui.Post(() =>
            {
                if (!_disposed) ShellKeyRequested?.Invoke(this, shell);
            });
        }
    }

    // ---- Content zoom (ADR 0734) ------------------------------------------------------------------------

    /// <summary>The tab's zoom changed (a zoom command, the editor page, the setting): the view shows it. UI thread.</summary>
    private void OnSessionZoomChanged(object? sender, double zoom)
    {
        if (_disposed || _webThread.Dispatcher.HasShutdownStarted) return;
        _webThread.Post(() =>
        {
            _hostZoom = zoom;
            if (_controller is { } controller && controller.ZoomFactor != zoom)
            {
                Try(() => controller.ZoomFactor = zoom);
            }
        });
    }

    /// <summary>
    /// The view's zoom changed without the host setting it. Ctrl+wheel or a pinch in the page (IsZoomControlEnabled) becomes the
    /// tab's zoom, and is set back as the host zoom so a reload keeps it (user zoom alone lasts only for the current page). A change
    /// WebView2 makes while loading (it remembers a zoom per site) is undone: the tab's zoom wins. WebView2 thread.
    /// </summary>
    private void OnZoomFactorChanged(object? sender, object e)
    {
        if (_controller is not { } controller) return;
        double factor;
        try
        {
            factor = controller.ZoomFactor;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return;
        }

        if (Math.Abs(factor - _hostZoom) < 0.005) return;
        if (_navigating)
        {
            Try(() => controller.ZoomFactor = _hostZoom);
            return;
        }

        _hostZoom = factor;
        Try(() => controller.ZoomFactor = factor);
        Report(new HtmlViewActivity(HtmlViewActivityKind.Zoomed, null, factor.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        _ui.Post(() =>
        {
            if (!_disposed) _session.ReportViewZoom(factor);
        });
    }

    /// <summary>The zoom factor of the view now (tests). Any thread.</summary>
    internal Task<double> ReadZoomFactorAsync() => _webThread.InvokeAsync(() => _controller?.ZoomFactor ?? double.NaN);

    private void Report(HtmlViewActivity activity) => Activity?.Invoke(this, activity);

    private static void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            // The CoreWebView2 is closed (browser process gone, controller closed) or refused the call.
        }
    }
}
