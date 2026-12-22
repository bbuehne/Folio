using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using Folio.Core.Export;
using Folio.Core.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// The capture surface's WebView2 (folio-5ct, ADR 0621 second amendment): <c>capture.html</c> in a controller of the app
/// environment, parented to a window of its own on the WebView2 thread that is never on screen and never active:
/// <list type="bullet">
/// <item>a popup with <see cref="CaptureWindowGeometry.ExStyle"/> (tool window, no-activate, click-through), so it is not in the
/// taskbar or Alt+Tab and Windows never activates it;</item>
/// <item>placed off every monitor, left of the virtual screen (<see cref="CaptureWindowGeometry.Place"/>), and checked with
/// <c>MonitorFromRect(MONITOR_DEFAULTTONULL)</c> after every move and before every capture: when a monitor would show it, the
/// capture is refused (the block keeps its source) rather than drawn where the user could see it;</item>
/// <item>shown with <c>SW_SHOWNOACTIVATE</c> (WebView2 does not render into a hidden window or an invisible controller), moved
/// and sized only with <c>SWP_NOACTIVATE | SWP_NOZORDER</c>; the controller is never given focus.</item>
/// </list>
/// The page gets the app pages' lockdown (no navigation off the app origin, every other request refused, no dev tools, menus
/// or browser keys) and no bridge: its only channel is web messages from the app origin, which go to
/// <see cref="ReceiveAsync"/> as they are. It never loads user HTML. Everything WebView2 runs on the environment's WebView2
/// thread; the members may be called from any thread.
/// </summary>
internal sealed partial class WebViewCaptureView : ICaptureSurfaceView
{
    private const uint MonitorDefaultToNull = 0;
    private const int SmXVirtualScreen = 76;
    private const int SmYVirtualScreen = 77;
    private const int SmCxVirtualScreen = 78;
    private const int SmCyVirtualScreen = 79;

    private readonly AppWebEnvironment _environment;
    private readonly ILogger _log;
    private readonly string _buildId;
    private readonly Channel<string> _messages = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private nint _hwnd;
    private CoreWebView2Controller? _controller;
    private CoreWebView2? _core;
    private RequestBlocker? _requests;
    private NavigationGuard? _navigation;
    private int _disposed;

    private WebViewCaptureView(AppWebEnvironment environment, ILogger log, string buildId)
    {
        _environment = environment;
        _log = log;
        _buildId = buildId;
    }

    /// <summary>The window's handle (diagnostics and tests); 0 before creation and after disposal.</summary>
    public nint Handle => _hwnd;

    /// <summary>
    /// Creates the window and the WebView2, loads the capture page and waits for its <c>ready</c>. Any thread.
    /// </summary>
    /// <exception cref="InvalidOperationException">No off-screen place was found, or the window could not be created.</exception>
    public static async Task<ICaptureSurfaceView> CreateAsync(AppWebEnvironment environment, ILogger log, string buildId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(log);
        var view = new WebViewCaptureView(environment, log, buildId);
        try
        {
            await environment.WebThread.InvokeAsync(view.CreateOnThreadAsync).WaitAsync(cancellationToken).ConfigureAwait(false);
            await view._ready.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return view;
        }
        catch
        {
            await view.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public Task PostAsync(string json, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(json);
        return _environment.WebThread.InvokeAsync(() =>
        {
            (_core ?? throw new InvalidOperationException("The capture surface is closed.")).PostWebMessageAsJson(json);
            return true;
        }).WaitAsync(cancellationToken);
    }

    public async Task<string> ReceiveAsync(CancellationToken cancellationToken) =>
        await _messages.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);

    public Task ResizeAsync(double cssWidth, double cssHeight, CancellationToken cancellationToken) =>
        _environment.WebThread.InvokeAsync(() =>
        {
            CoreWebView2Controller controller = _controller ?? throw new InvalidOperationException("The capture surface is closed.");
            (int width, int height) = CaptureWindowGeometry.Size(cssWidth, cssHeight, controller.RasterizationScale);
            MoveOffScreen(width, height);
            controller.Bounds = new System.Drawing.Rectangle(0, 0, width, height);
            return true;
        }).WaitAsync(cancellationToken);

    public async Task<byte[]?> CaptureAsync(CaptureShot shot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(shot);
        byte[] png = await _environment.WebThread.InvokeAsync(async () =>
        {
            CoreWebView2 core = _core ?? throw new InvalidOperationException("The capture surface is closed.");
            // Never capture (so never draw for) a surface a monitor could show: refuse instead.
            if (!IsOffScreen())
            {
                throw new InvalidOperationException("The capture surface is not off screen.");
            }

            using var stream = new MemoryStream();
            await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream).ConfigureAwait(true);
            return stream.ToArray();
        }).WaitAsync(cancellationToken).ConfigureAwait(false);
        return await Task.Run(() => PreviewBlockPictures.CutShot(png, shot), cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _messages.Writer.TryComplete();
        _ready.TrySetCanceled();
        try
        {
            await _environment.WebThread.InvokeAsync(() =>
            {
                if (_core is { } core)
                {
                    Try(() => core.WebMessageReceived -= OnWebMessageReceived);
                    Try(() => core.ProcessFailed -= OnProcessFailed);
                }

                Try(() => _requests?.Dispose());
                Try(() => _navigation?.Dispose());
                if (_controller is { } controller)
                {
                    Try(() => controller.GotFocus -= OnGotFocus);
                    Try(controller.Close);
                }

                _core = null;
                _controller = null;
                if (_hwnd != 0)
                {
                    DestroyWindow(_hwnd);
                    _hwnd = 0;
                }

                return true;
            }).ConfigureAwait(false);
        }
        catch (Exception e) when (e is InvalidOperationException or TaskCanceledException)
        {
            // The WebView2 thread is shutting down with the app: the window and the controller go with it.
        }
    }

    // ---- WebView2 thread ---------------------------------------------------------------------------

    private async Task<bool> CreateOnThreadAsync()
    {
        (int width, int height) = CaptureWindowGeometry.Size(CaptureSurfaceDriver.DefaultContentWidth + CaptureSurfaceDriver.Margin, CaptureSurfaceDriver.InitialHeight, 1);
        ScreenRect place = Placement(width, height) ?? throw new InvalidOperationException("There is no place off every monitor for the capture surface.");
        nint hwnd = CreateWindowExW(
            CaptureWindowGeometry.ExStyle, "Static", "Folio capture surface", CaptureWindowGeometry.Style,
            place.Left, place.Top, place.Width, place.Height, 0, 0, 0, 0);
        if (hwnd == 0) throw new InvalidOperationException($"Creating the capture surface window failed (error {Marshal.GetLastPInvokeError()}).");
        _hwnd = hwnd;
        if (!IsOffScreen()) throw new InvalidOperationException("The capture surface window is not off screen.");
        // Shown, so WebView2 draws into it, but never activated, and where no monitor shows it.
        ShowWindow(hwnd, CaptureWindowGeometry.ShowCommand);

        CoreWebView2Environment environment = await _environment.GetAsync().ConfigureAwait(true);
        CoreWebView2Controller controller = await environment.CreateCoreWebView2ControllerAsync(hwnd).ConfigureAwait(true);
        if (Volatile.Read(ref _disposed) != 0)
        {
            Try(controller.Close);
            return false;
        }

        _controller = controller;
        controller.DefaultBackgroundColor = System.Drawing.Color.White;
        controller.Bounds = new System.Drawing.Rectangle(0, 0, place.Width, place.Height);
        controller.IsVisible = true;
        controller.GotFocus += OnGotFocus;
        CoreWebView2 core = controller.CoreWebView2;
        AppPageLockdown.ApplySettings(core.Settings, developerFeatures: false);
        AppPageLockdown.MapAppHost(core, _environment.WebRoot);
        // Nothing beyond the app origin: no document folder, no remote content.
        _requests = new RequestBlocker(core, environment, Report);
        _navigation = new NavigationGuard(core, Report);
        core.WebMessageReceived += OnWebMessageReceived;
        core.ProcessFailed += OnProcessFailed;
        _core = core;
        core.Navigate(AppPagePolicy.CapturePageUri(_buildId).AbsoluteUri);
        return true;
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (AppPagePolicy.CheckWebMessage(sender, _core, e.Source) != WebMessageVerdict.Accept)
        {
            _log.LogWarning("Capture surface: a message from {Source} was dropped", LogPrivacy.SiteOf(e.Source));
            return;
        }

        string json = e.WebMessageAsJson;
        if (CaptureSurfaceMessages.Parse(json) is CaptureReadyAnswer)
        {
            _ready.TrySetResult();
        }

        _messages.Writer.TryWrite(json);
    }

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        _log.LogWarning("Capture surface: the WebView2 {Kind} process failed ({Reason})", e.ProcessFailedKind, e.Reason);
        var failure = new InvalidOperationException($"The capture surface's WebView2 process failed ({e.ProcessFailedKind}).");
        _ready.TrySetException(failure);
        _messages.Writer.TryComplete(failure);
    }

    private void OnGotFocus(object? sender, object e) =>
        // Nothing gives it focus; should Windows or WebView2 ever do, it is in the log.
        _log.LogWarning("Capture surface: the off-screen WebView2 received focus");

    private void Report(WebHostActivity activity) =>
        _log.LogDebug("Capture surface: {Kind} {Uri} {Detail}", activity.Kind, activity.Uri, activity.Detail);

    private static ScreenRect VirtualScreen()
    {
        int left = GetSystemMetrics(SmXVirtualScreen);
        int top = GetSystemMetrics(SmYVirtualScreen);
        return new ScreenRect(left, top, left + GetSystemMetrics(SmCxVirtualScreen), top + GetSystemMetrics(SmCyVirtualScreen));
    }

    /// <summary>Left of the virtual screen (which holds every monitor), so off all of them by construction.</summary>
    private static ScreenRect? Placement(int width, int height)
    {
        ScreenRect screen = VirtualScreen();
        return CaptureWindowGeometry.Place(screen, [screen], width, height);
    }

    private void MoveOffScreen(int width, int height)
    {
        ScreenRect place = Placement(width, height) ?? throw new InvalidOperationException("There is no place off every monitor for the capture surface.");
        if (!SetWindowPos(_hwnd, 0, place.Left, place.Top, place.Width, place.Height, CaptureWindowGeometry.MoveFlags))
        {
            throw new InvalidOperationException($"Moving the capture surface failed (error {Marshal.GetLastPInvokeError()}).");
        }

        if (!IsOffScreen()) throw new InvalidOperationException("The capture surface is not off screen.");
        Try(() => _controller?.NotifyParentWindowPositionChanged());
    }

    /// <summary>True when the window's rectangle touches no monitor (checked by Windows, not by our arithmetic).</summary>
    private bool IsOffScreen()
    {
        if (_hwnd == 0 || !GetWindowRect(_hwnd, out Rect rect)) return false;
        // Monitors that come and go (a new display to the left) are caught here: move first, then capture.
        if (MonitorFromRect(in rect, MonitorDefaultToNull) == 0) return true;
        if (Placement(rect.Right - rect.Left, rect.Bottom - rect.Top) is not { } place) return false;
        return SetWindowPos(_hwnd, 0, place.Left, place.Top, place.Width, place.Height, CaptureWindowGeometry.MoveFlags)
            && GetWindowRect(_hwnd, out Rect moved) && MonitorFromRect(in moved, MonitorDefaultToNull) == 0;
    }

    private static void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e) when (e is InvalidOperationException or COMException)
        {
            // Already closed (browser process gone or controller closed).
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint CreateWindowExW(int exStyle, string className, string windowName, int style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint hwnd, int command);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint hwnd, out Rect rect);

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromRect(in Rect rect, uint flags);

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);
}
