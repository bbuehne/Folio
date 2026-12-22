using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Folio.App.Wpf.Controls;
using Folio.Core.Latex;
using Folio.Core.Preview;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Latex;
using Folio.ViewModels.Search;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.WebHost;

/// <summary>What the PDF view did (for the log and the security tests).</summary>
public enum PdfViewActivityKind
{
    /// <summary>The page (Folio's PDF viewer) is being loaded.</summary>
    Loading,

    /// <summary>The page said it is ready; the current PDF state was sent.</summary>
    PageReady,

    /// <summary>A message was sent to the page (<see cref="PdfViewActivity.Detail"/>: its type).</summary>
    Sent,

    /// <summary>A message from the page was accepted (<see cref="PdfViewActivity.Detail"/>: its kind).</summary>
    Received,

    /// <summary>A message from the page was refused: not protocol v1, wrong origin, or a frame (<see cref="PdfViewActivity.Detail"/>: why).</summary>
    MessageRefused,

    /// <summary>A file of the page's folder, or the PDF, was served.</summary>
    Served,

    /// <summary>A request was refused (another origin, a file outside the folder, an old revision...).</summary>
    RequestRefused,

    /// <summary>A navigation away from the page was cancelled (a link in the PDF; it went to the link policy).</summary>
    NavigationBlocked,

    /// <summary>A frame navigation, popup, download, permission, dialog or external scheme was refused.</summary>
    Blocked,

    /// <summary>A link was handed to the session (<see cref="PdfViewActivity.Detail"/>: followed or not).</summary>
    LinkFollowed,

    /// <summary>A browser process failure and what was done about it.</summary>
    ProcessFailed,
}

/// <summary>One report of <see cref="PdfPreviewView.Activity"/>.</summary>
public sealed record PdfViewActivity(PdfViewActivityKind Kind, string? Uri, string? Detail = null);

/// <summary>
/// The PDF view of a LaTeX tab (SPEC 5.5; folio-7kw.4, ADR 0203): Folio's pdf.js page in a WebView2 of the user-content environment
/// (the same environment, thread and network lockdown as the isolated HTML view, ADR 0400, 0820), on its own origin
/// (<see cref="PdfViewHosting.Host"/>), with no bridge: no host objects, no injected scripts, and WebView2's plain web messages as
/// the only channel, validated on arrival (<see cref="PdfViewChannel"/>). Above it, the WPF bars (consent, download, build status,
/// find); below it, the error panel.
/// </summary>
/// <remarks>
/// <para>Threads (ADR 0135): this element belongs to the UI thread; the controller, its <c>CoreWebView2</c> and every handler live on
/// the user-content WebView2 thread. The request filter answers the page's files read from <c>web\pdfview</c> (read whole and
/// closed, on the thread pool) and the PDF from the session's memory.</para>
/// <para>Every rule is in Core (<see cref="PdfViewHosting"/>, <see cref="PdfViewChannel"/>) and unit tested; this class applies them.</para>
/// </remarks>
public sealed class PdfPreviewView : Decorator, IAsyncDisposable
{
    private const string ForbiddenHeaders = "Content-Type: text/plain\r\nCache-Control: no-store";
    private static readonly TimeSpan ChildWindowGoneTimeout = TimeSpan.FromSeconds(2);

    private readonly UserContentWebEnvironment _environment;
    private readonly WebViewThread _webThread;
    private readonly LatexPreviewSession _session;
    private readonly string _pageFolder;
    private readonly WebViewHostWindow _host = new();
    private readonly UiThreadMailbox _ui;
    private readonly HtmlViewKeys _keys;
    private readonly EditorKeyRouter _shellRouter = new(); // WebView2 thread only
    private readonly Border _hostBorder;
    private readonly TextBlock _overlay;
    private readonly PageStoppedNotice _stopped;
    private readonly LatexErrorPanel _errors;
    private TextBox? _findInput;

    // WebView2 thread only.
    private CoreWebView2Controller? _controller;
    private CoreWebView2? _core;
    private CoreWebView2Environment? _coreEnvironment;
    private nint _parent;
    private bool _pageReady;
    private readonly PageRecovery _recovery; // how often a crashed page is loaded again (ADR 0865)
    private bool _recreating;

    // UI thread only.
    private readonly List<(long Revision, TaskCompletionSource Done)> _openWaiters = [];
    private long _openedRevision;
    private bool _initialized;

    // Any thread.
    private volatile bool _disposed;
    private volatile bool _wantVisible;
    private volatile int _pixelWidth;
    private volatile int _pixelHeight;
    private int _boundsPosted;
    private int _movePosted;
    private int _hasWebView;
    private int _pageReadyShared;

    internal PdfPreviewView(UserContentWebEnvironment environment, LatexPreviewSession session, HtmlViewKeys keys, string pageFolder, PageRecovery? recovery = null)
    {
        _recovery = recovery ?? new PageRecovery();
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _keys = keys ?? throw new ArgumentNullException(nameof(keys));
        _pageFolder = pageFolder ?? throw new ArgumentNullException(nameof(pageFolder));
        _webThread = environment.WebThread;
        _ui = UiThreadMailbox.ForCurrentThread();
        DataContext = session;
        _host.PixelSizeChanged += OnHostPixelSizeChanged;
        _host.RootMoved += OnRootMoved;
        _host.FocusEntered += OnFocusEntered;
        AutomationProperties.SetName(_host, "Compiled PDF");
        AutomationProperties.SetAutomationId(_host, "PdfRenderedView");
        _overlay = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(24),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };
        _overlay.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        AutomationProperties.SetAutomationId(_overlay, "PdfOverlay");
        var pageArea = new Grid();
        pageArea.Children.Add(_host);
        pageArea.Children.Add(_overlay);
        _stopped = new PageStoppedNotice("PdfStopped", TryAgain) { Visibility = Visibility.Collapsed };
        pageArea.Children.Add(_stopped);
        _hostBorder = new Border { Child = pageArea };
        _errors = new LatexErrorPanel();
        Child = BuildLayout();
        AutomationProperties.SetAutomationId(this, "PdfPreview");
        AutomationProperties.SetName(this, "LaTeX PDF view");
        IsVisibleChanged += OnIsVisibleChanged;
        _session.PdfChanged += OnPdfChanged;
        _session.RevealRequested += OnRevealRequested;
        _session.ZoomChanged += OnZoomChanged;
        _session.ThemeChanged += OnThemeChanged;
        _session.PropertyChanged += OnSessionPropertyChanged;
        _session.Find.CommandRequested += OnFindCommand;
        // No overlay now: the page gets the current state, its no-PDF note included, when it says ready (PdfChannelOpen).
    }

    /// <summary>The element the page is drawn in (between the bars and the error panel): for automation captures.</summary>
    public FrameworkElement PageElement => _hostBorder;

    /// <summary>The session this view shows.</summary>
    public LatexPreviewSession Session => _session;

    /// <summary>The error panel (tests).</summary>
    internal LatexErrorPanel ErrorPanel => _errors;

    /// <summary>The find bar's text box (tests).</summary>
    internal TextBox? FindInput => _findInput;

    /// <summary>Lockdown and channel reports. Raised on the user-content WebView2 thread (<see cref="PdfViewActivityKind.LinkFollowed"/> on the UI thread).</summary>
    public event EventHandler<PdfViewActivity>? Activity;

    /// <summary>The page (browser) got keyboard focus. Raised on the UI thread.</summary>
    public event Action<PdfPreviewView>? PageGotFocus;

    /// <summary>A shell command's gesture was pressed in the page (ADR 0406). Raised on the UI thread with the command id.</summary>
    public event Action<PdfPreviewView, string>? CommandRequested;

    /// <summary>An Alt access key, a lone Alt or F10 was pressed in the page (ADR 0136). Raised on the UI thread.</summary>
    internal event Action<PdfPreviewView, KeyDecision>? ShellKeyRequested;

    /// <summary>The window's shell keys (menu access keys). Read on the WebView2 thread; set by the window host.</summary>
    internal Func<ShellKeyMap> ShellKeysSource { get; set; } = static () => ShellKeyMap.Empty;

    /// <summary>True while a controller exists. Any thread.</summary>
    public bool HasWebView => Volatile.Read(ref _hasWebView) != 0;

    /// <summary>True once the page said it is ready (and until it is reloaded). Any thread.</summary>
    public bool IsPageReady => Volatile.Read(ref _pageReadyShared) != 0;

    /// <summary>The newest revision the page reported shown. UI thread.</summary>
    public long OpenedRevision => _openedRevision;

    /// <summary>Creates the WebView2 on the user-content thread, locks it down and loads Folio's PDF page.</summary>
    public async Task InitializeAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_initialized) throw new InvalidOperationException("InitializeAsync was already called.");
        _initialized = true;
        _wantVisible = IsVisible;
        nint parent = await _host.Built.ConfigureAwait(true);
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _webThread.InvokeAsync(() => CreateControlAsync(parent)).ConfigureAwait(true);
        _webThread.Post(LoadPage);
    }

    /// <summary>
    /// Completes when the page shows the session's current PDF (its <c>opened</c> for that revision), or at once when there is no PDF.
    /// UI thread. For render-complete waits (Folio.Snap, tests).
    /// </summary>
    public Task WaitForPdfAsync(CancellationToken cancellationToken)
    {
        long wanted = _session.PdfState.Revision;
        if (wanted == 0 || _openedRevision >= wanted || _host.Visibility != Visibility.Visible) return Task.CompletedTask; // nothing will load while a failure is shown
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _openWaiters.Add((wanted, done));
        return done.Task.WaitAsync(cancellationToken);
    }

    /// <summary>Shows why the view could not start in place of the page (UI thread).</summary>
    public void ShowFailure(string message)
    {
        _overlay.Text = message + Environment.NewLine + "The document is still open; the Raw view and Save work. Details are in the log.";
        _overlay.Visibility = Visibility.Visible;
        _host.Visibility = Visibility.Collapsed;
        foreach ((_, TaskCompletionSource done) in _openWaiters) done.TrySetResult();
        _openWaiters.Clear();
    }

    /// <summary>The page crashed too often: says so in place of it and offers to load it again (ADR 0865). UI thread.</summary>
    private void ShowStopped(string message)
    {
        _stopped.Text = "Folio stopped showing this PDF. " + message + Environment.NewLine +
            "The document is still open; the Raw view and Save work. Details are in the log.";
        _stopped.Visibility = Visibility.Visible;
        _host.Visibility = Visibility.Collapsed;
        foreach ((_, TaskCompletionSource done) in _openWaiters) done.TrySetResult();
        _openWaiters.Clear();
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
    public Task<T> InvokeAsync<T>(Func<CoreWebView2, Task<T>> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return _webThread.InvokeAsync(() => action(_core ?? throw new InvalidOperationException("The PDF view has no page.")));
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
        _session.PdfChanged -= OnPdfChanged;
        _session.RevealRequested -= OnRevealRequested;
        _session.ZoomChanged -= OnZoomChanged;
        _session.ThemeChanged -= OnThemeChanged;
        _session.PropertyChanged -= OnSessionPropertyChanged;
        _session.Find.CommandRequested -= OnFindCommand;
        IsVisibleChanged -= OnIsVisibleChanged;
        _host.PixelSizeChanged -= OnHostPixelSizeChanged;
        _host.RootMoved -= OnRootMoved;
        _host.FocusEntered -= OnFocusEntered;
        foreach ((_, TaskCompletionSource done) in _openWaiters) done.TrySetCanceled();
        _openWaiters.Clear();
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

    // ---- Layout (UI thread) ---------------------------------------------------------------------------------------------------

    private DockPanel BuildLayout()
    {
        var bars = new LatexBuildBar();
        Border findBar = IsolatedFindBar.Build(
            "Pdf",
            "Find in the PDF",
            "Text to find in the compiled PDF. Enter: next match, Shift+Enter: previous, Escape: close.",
            out TextBox input);
        _findInput = input;
        findBar.PreviewKeyDown += OnFindBarKeyDown;

        var top = new StackPanel();
        top.Children.Add(bars);
        top.Children.Add(findBar);

        var root = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(_errors, Dock.Bottom);
        root.Children.Add(top);
        root.Children.Add(_errors);
        root.Children.Add(_hostBorder);
        return root;
    }

    /// <summary>
    /// While there is no PDF, the page shows why, in its own document (folio-06s.5): a WPF overlay where the page's window is can never
    /// be seen (airspace). The WPF overlay is only for <see cref="ShowFailure"/>, which removes the page. UI thread.
    /// </summary>
    private void UpdateNoPdfNote()
    {
        if (_session.PdfState.Revision == 0)
        {
            SendWhenReady(_session.PdfChannelOpen, "clear");
        }
    }

    private void OnSessionPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(LatexPreviewSession.NoPdfNote))
        {
            UpdateNoPdfNote();
        }
    }

    private void OnFindBarKeyDown(object sender, KeyEventArgs e)
    {
        HtmlFindViewModel find = _session.Find;
        switch (e.Key)
        {
            case Key.Enter when Keyboard.Modifiers == ModifierKeys.Shift:
                find.Previous();
                e.Handled = true;
                break;
            case Key.Enter when Keyboard.Modifiers == ModifierKeys.None:
                find.Next();
                e.Handled = true;
                break;
            case Key.Escape when Keyboard.Modifiers == ModifierKeys.None:
                find.Close();
                FocusPage();
                e.Handled = true;
                break;
        }
    }

    // ---- Session to page (UI thread to the WebView2 thread) ----------------------------------------------------------------------

    private void OnPdfChanged(object? sender, LatexPdfState state) => SendWhenReady(_session.PdfChannelOpen, "open");

    /// <summary>Show in PDF (SyncTeX, folio-7kw.5): the page scrolls to the boxes and highlights them; the PDF gets the keyboard.</summary>
    private void OnRevealRequested(object? sender, LatexPdfReveal reveal)
    {
        SendWhenReady(() => PdfViewChannel.Reveal(reveal.Revision, reveal.Page, reveal.Boxes), "reveal");
    }

    private void OnZoomChanged(object? sender, double zoom) => SendWhenReady(() => PdfViewChannel.Zoom(zoom), "zoom");

    private void OnThemeChanged(object? sender, bool dark) => SendWhenReady(() => PdfViewChannel.Theme(dark), "theme");

    private void OnFindCommand(object? sender, HtmlFindCommand command)
    {
        if (_disposed) return;
        if (command.Operation == HtmlFindOperation.FocusInput)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (_disposed || _findInput is not { } input) return;
                input.Focus();
                input.SelectAll();
            });
            return;
        }

        PdfFindOperation operation = command.Operation switch
        {
            HtmlFindOperation.Next => PdfFindOperation.Next,
            HtmlFindOperation.Previous => PdfFindOperation.Previous,
            HtmlFindOperation.Stop => PdfFindOperation.Stop,
            _ => PdfFindOperation.Start,
        };
        SendWhenReady(() => PdfViewChannel.Find(operation, command.Query, command.MatchCase, command.WholeWord), "find");
    }

    /// <summary>Sends a host message once the page listens; before that the page gets the current state when it says ready.</summary>
    private void SendWhenReady(Func<string> message, string type)
    {
        if (_disposed || _webThread.Dispatcher.HasShutdownStarted) return;
        _webThread.Post(() =>
        {
            if (!_pageReady || _core is not { } core) return;
            Try(() => core.PostWebMessageAsJson(message()));
            Report(new PdfViewActivity(PdfViewActivityKind.Sent, null, type));
        });
    }

    // ---- Page to session (WebView2 thread to the UI thread) ----------------------------------------------------------------------

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string source;
        string json;
        try
        {
            source = e.Source;
            json = e.WebMessageAsJson;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            return;
        }

        // Only Folio's page, top frame, on its own origin (frames cannot exist: frame navigations are refused).
        if (!source.StartsWith("https://" + PdfViewHosting.Host + "/", StringComparison.Ordinal))
        {
            Report(new PdfViewActivity(PdfViewActivityKind.MessageRefused, source, "origin"));
            return;
        }

        PdfPageMessage? message = PdfViewChannel.ParsePageMessage(json);
        if (message is null)
        {
            Report(new PdfViewActivity(PdfViewActivityKind.MessageRefused, source, "not protocol v1 (" + json.Length + " chars)"));
            return;
        }

        if (message is PdfPageReady)
        {
            _pageReady = true;
            Volatile.Write(ref _pageReadyShared, 1);
            Report(new PdfViewActivity(PdfViewActivityKind.PageReady, source));
            // The page starts with nothing: send what the session shows now.
            if (_core is { } core)
            {
                Try(() => core.PostWebMessageAsJson(_session.PdfChannelOpen()));
                Report(new PdfViewActivity(PdfViewActivityKind.Sent, null, "open"));
                // A Show in PDF asked before the page listened (the first compile of a new view, folio-7kw.5).
                if (_session.LastReveal is { } reveal && reveal.Revision == _session.PdfState.Revision)
                {
                    Try(() => core.PostWebMessageAsJson(PdfViewChannel.Reveal(reveal.Revision, reveal.Page, reveal.Boxes)));
                    Report(new PdfViewActivity(PdfViewActivityKind.Sent, null, "reveal"));
                }
            }

            return;
        }

        Report(new PdfViewActivity(PdfViewActivityKind.Received, null, message.GetType().Name));
        _ui.Post(() =>
        {
            if (_disposed) return;
            _session.OnPageMessage(message);
            if (message is PdfPageOpened opened) OnOpened(opened.Revision);
            if (message is PdfPageFailed failed) OnOpened(failed.Revision); // the waiters of a revision that will not show
        });
    }

    private void OnOpened(long revision)
    {
        if (revision > _openedRevision) _openedRevision = revision;
        for (int i = _openWaiters.Count - 1; i >= 0; i--)
        {
            if (_openWaiters[i].Revision <= _openedRevision)
            {
                _openWaiters[i].Done.TrySetResult();
                _openWaiters.RemoveAt(i);
            }
        }
    }

    // ---- UI-thread notifications --------------------------------------------------------------------------------------------------

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        _wantVisible = (bool)e.NewValue;
        if (_disposed) return;
        _webThread.Post(() =>
        {
            if (_controller is { } controller && controller.IsVisible != _wantVisible) Try(() => controller.IsVisible = _wantVisible);
            if (_wantVisible && !_disposed && _recovery.Shown()) _ = LoadAgainAsync();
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
        _webThread.Post(() => Try(() => _controller?.MoveFocus(reason)));
    }

    // ---- Creation and lockdown (WebView2 thread) ---------------------------------------------------------------------------------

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
        // The page scales the PDF itself (the tab's zoom, ADR 0734): the browser zoom stays at 100%.
        controller.ZoomFactor = 1.0;
        ApplyBounds();
        controller.IsVisible = _wantVisible;
        controller.MoveFocusRequested += OnMoveFocusRequested;
        controller.AcceleratorKeyPressed += OnAcceleratorKeyPressed;
        controller.GotFocus += OnControllerGotFocus;
        CoreWebView2 core = controller.CoreWebView2;

        // Everything is in place before the first navigation (ARCHITECTURE 5.3, 5.5; ADR 0203).
        ApplySettings(core.Settings);
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        core.WebResourceRequested += OnWebResourceRequested;
        core.WebMessageReceived += OnWebMessageReceived;
        core.NavigationStarting += OnNavigationStarting;
        core.FrameNavigationStarting += OnFrameNavigationStarting;
        core.NewWindowRequested += OnNewWindowRequested;
        core.DownloadStarting += OnDownloadStarting;
        core.PermissionRequested += OnPermissionRequested;
        core.ScriptDialogOpening += OnScriptDialogOpening;
        core.LaunchingExternalUriScheme += OnLaunchingExternalUriScheme;
        core.ContextMenuRequested += OnContextMenuRequested;
        core.ProcessFailed += OnProcessFailed;
        _core = core;
        Volatile.Write(ref _hasWebView, 1);
    }

    /// <summary>
    /// The PDF view's settings (ADR 0203): like an isolated HTML view (<see cref="UserContentLockdown"/>) with scripts on (they are
    /// Folio's: pdf.js) and web messages on (the narrow channel); still no host objects, no dev tools, no browser keys, no autofill,
    /// no status bar. Browser zoom is off: Ctrl+wheel reaches the page, which asks the host for the tab's zoom.
    /// </summary>
    internal static void ApplySettings(CoreWebView2Settings settings)
    {
        UserContentLockdown.ApplySettings(settings, scriptsEnabled: true);
        settings.IsWebMessageEnabled = true;
        settings.AreHostObjectsAllowed = false;
        settings.IsZoomControlEnabled = false;
        settings.IsPinchZoomEnabled = false;
    }

    private void TearDownControl()
    {
        if (_core is { } core)
        {
            Try(() =>
            {
                core.WebResourceRequested -= OnWebResourceRequested;
                core.WebMessageReceived -= OnWebMessageReceived;
                core.NavigationStarting -= OnNavigationStarting;
                core.FrameNavigationStarting -= OnFrameNavigationStarting;
                core.NewWindowRequested -= OnNewWindowRequested;
                core.DownloadStarting -= OnDownloadStarting;
                core.PermissionRequested -= OnPermissionRequested;
                core.ScriptDialogOpening -= OnScriptDialogOpening;
                core.LaunchingExternalUriScheme -= OnLaunchingExternalUriScheme;
                core.ContextMenuRequested -= OnContextMenuRequested;
                core.ProcessFailed -= OnProcessFailed;
            });
        }

        _core = null;
        _coreEnvironment = null;
        _pageReady = false;
        Volatile.Write(ref _pageReadyShared, 0);
        Volatile.Write(ref _hasWebView, 0);
        if (_controller is { } controller)
        {
            Try(() => controller.MoveFocusRequested -= OnMoveFocusRequested);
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

    private void LoadPage()
    {
        if (_disposed || _core is not { } core || !_recovery.MayLoad) return; // what brings the page back loads it
        _pageReady = false;
        Volatile.Write(ref _pageReadyShared, 0);
        Report(new PdfViewActivity(PdfViewActivityKind.Loading, PdfViewHosting.PageUrl));
        Try(() => core.Navigate(PdfViewHosting.PageUrl));
    }

    // ---- Requests (WebView2 thread; files are read on the thread pool) ------------------------------------------------------------

    private void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (_coreEnvironment is not { } environment) return;
        string uri = e.Request.Uri;
        string method = e.Request.Method;
        PdfViewRequest request = PdfViewHosting.Classify(uri, method, _pageFolder);
        if (request.Kind == PdfViewRequestKind.Refused || e.Request.Headers.Contains("Service-Worker"))
        {
            e.Response = environment.CreateWebResourceResponse(null, 403, "Forbidden", ForbiddenHeaders);
            Report(new PdfViewActivity(PdfViewActivityKind.RequestRefused, uri, request.Reason ?? "service worker script"));
            return;
        }

        if (request.Kind == PdfViewRequestKind.Document)
        {
            // From memory: only the newest revision, which the session read whole when the compile finished.
            if (_session.GetPdfBytes(request.Revision) is not { } pdf)
            {
                e.Response = environment.CreateWebResourceResponse(null, 404, "Not Found", ForbiddenHeaders);
                Report(new PdfViewActivity(PdfViewActivityKind.RequestRefused, uri, "not the newest revision"));
                return;
            }

            Stream? body = method == "HEAD" ? null : new MemoryStream(pdf, writable: false);
            e.Response = environment.CreateWebResourceResponse(body, 200, "OK", PdfViewHosting.HeadersFor(request));
            Report(new PdfViewActivity(PdfViewActivityKind.Served, uri, $"PDF, {pdf.Length} bytes"));
            return;
        }

        string path = request.FilePath!;
        CoreWebView2Deferral deferral = e.GetDeferral();
        _ = Task.Run(() =>
        {
            try
            {
                // Folio's own page files, read whole and closed with the shared mode every Folio read uses (ADR 0814).
                return PdfViewHosting.ReadPageFile(request);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }).ContinueWith(
            read => _webThread.Post(() =>
            {
                try
                {
                    byte[]? bytes = read.Result;
                    if (bytes is null)
                    {
                        e.Response = environment.CreateWebResourceResponse(null, 404, "Not Found", ForbiddenHeaders);
                        Report(new PdfViewActivity(PdfViewActivityKind.RequestRefused, uri, "no such file"));
                    }
                    else
                    {
                        Stream? body = method == "HEAD" ? null : new MemoryStream(bytes, writable: false);
                        e.Response = environment.CreateWebResourceResponse(body, 200, "OK", PdfViewHosting.HeadersFor(request));
                        Report(new PdfViewActivity(PdfViewActivityKind.Served, uri, request.ContentType));
                    }
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or AggregateException)
                {
                    // The view closed while the file was read: nothing to answer.
                }
                finally
                {
                    Try(deferral.Complete);
                }
            }),
            TaskScheduler.Default);
    }

    // ---- Navigation and everything else a page can ask for (WebView2 thread) ------------------------------------------------------

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        string uri = e.Uri;
        if (string.Equals(uri, PdfViewHosting.PageUrl, StringComparison.Ordinal))
        {
            return; // Folio's own load of the page (or a reload after a crash)
        }

        // A link in the PDF (pdf.js draws them as top-frame anchors): never navigated here; web and mail links go to the session.
        e.Cancel = true;
        bool user = e.IsUserInitiated;
        Report(new PdfViewActivity(PdfViewActivityKind.NavigationBlocked, uri, $"user initiated {user}"));
        FollowLink(uri, user);
    }

    private void FollowLink(string uri, bool isUserInitiated)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out Uri? target))
        {
            return;
        }

        _ui.Post(async () =>
        {
            if (_disposed) return;
            bool followed = await _session.FollowLinkAsync(target, isUserInitiated).ConfigureAwait(true);
            Report(new PdfViewActivity(PdfViewActivityKind.LinkFollowed, uri, followed ? "opened" : "refused"));
        });
    }

    private void OnFrameNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        e.Cancel = true;
        Report(new PdfViewActivity(PdfViewActivityKind.Blocked, e.Uri, "frame"));
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        Report(new PdfViewActivity(PdfViewActivityKind.Blocked, e.Uri, "new window"));
        FollowLink(e.Uri, e.IsUserInitiated);
    }

    private void OnDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        e.Cancel = true;
        e.Handled = true;
        Report(new PdfViewActivity(PdfViewActivityKind.Blocked, e.DownloadOperation?.Uri, "download"));
    }

    private void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        e.State = CoreWebView2PermissionState.Deny;
        e.Handled = true;
        Report(new PdfViewActivity(PdfViewActivityKind.Blocked, e.Uri, "permission " + e.PermissionKind));
    }

    private void OnScriptDialogOpening(object? sender, CoreWebView2ScriptDialogOpeningEventArgs e) =>
        Report(new PdfViewActivity(PdfViewActivityKind.Blocked, e.Uri, "script dialog " + e.Kind));

    private void OnLaunchingExternalUriScheme(object? sender, CoreWebView2LaunchingExternalUriSchemeEventArgs e)
    {
        e.Cancel = true;
        Report(new PdfViewActivity(PdfViewActivityKind.Blocked, e.Uri, "external scheme"));
    }

    private void OnContextMenuRequested(object? sender, CoreWebView2ContextMenuRequestedEventArgs e) =>
        UserContentLockdown.ReduceContextMenu(e.MenuItems);

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        CoreWebView2ProcessFailedKind kind = e.ProcessFailedKind;
        Report(new PdfViewActivity(PdfViewActivityKind.ProcessFailed, null, $"{kind}, reason {e.Reason}, exit code {e.ExitCode}"));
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

        _pageReady = false;
        Volatile.Write(ref _pageReadyShared, 0);
        switch (_recovery.PageLost(_wantVisible))
        {
            case PageLossAction.Reload:
                _ = LoadAgainAsync();
                break;
            case PageLossAction.WaitUntilShown:
                Report(new PdfViewActivity(PdfViewActivityKind.ProcessFailed, null, "the view is hidden: the page loads when it is shown"));
                break;
            case PageLossAction.Stop:
                Report(new PdfViewActivity(PdfViewActivityKind.ProcessFailed, null, "it happened too often: the page is not loaded again until the user asks"));
                Stopped("Its page stopped working several times in a short time.");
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
                    await CreateControlAsync(_parent).ConfigureAwait(true);
                }
                finally
                {
                    _recreating = false;
                }
            }

            LoadPage();
        }
        catch (Exception ex) when (!_disposed)
        {
            _recovery.Fail();
            Report(new PdfViewActivity(PdfViewActivityKind.ProcessFailed, null, "loading the page again failed: " + ex.Message));
            Stopped("Its page could not be started again: " + ex.Message);
        }
    }

    // ---- Focus and keys (WebView2 thread) ----------------------------------------------------------------------------------------

    private void OnMoveFocusRequested(object? sender, CoreWebView2MoveFocusRequestedEventArgs e)
    {
        if (e.Reason is not (CoreWebView2MoveFocusReason.Next or CoreWebView2MoveFocusReason.Previous)) return;
        e.Handled = true;
        FocusNavigationDirection direction = e.Reason == CoreWebView2MoveFocusReason.Next ? FocusNavigationDirection.Next : FocusNavigationDirection.Previous;
        _ui.Post(() => _host.MoveFocus(new TraversalRequest(direction)));
    }

    private void OnControllerGotFocus(object? sender, object e) => _ui.Post(() =>
    {
        if (!_disposed) PageGotFocus?.Invoke(this);
    });

    /// <summary>Shell keys in the page (ADR 0406), as in the HTML view; F5 and Ctrl+R build.</summary>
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
                    _ui.Post(() =>
                    {
                        if (!_disposed) _session.BuildCommand.Execute(null);
                    });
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

    private void Report(PdfViewActivity activity) => Activity?.Invoke(this, activity);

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
