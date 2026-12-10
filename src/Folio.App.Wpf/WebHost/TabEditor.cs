using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Folio.App.Wpf.Automation;
using Folio.ViewModels;
using Folio.ViewModels.Editor;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// One live editor: a tab's <see cref="EditorWebView"/> and the <see cref="BridgeSession"/> that ties it to the tab
/// (ADR 0130). Also the tab's <see cref="IAutomationSurface"/> (ADR 0112): render-complete is the page's
/// <c>view.ready</c> for its newest <c>doc.open</c>, and the capture is <c>CapturePreviewAsync</c>.
/// Created and owned by <see cref="EditorHostService"/>; placed in a window by <see cref="WindowEditorHost"/>.
/// UI thread only.
/// </summary>
internal sealed class TabEditor : IAutomationSurface, IAsyncDisposable
{
    private readonly ILogger _log;
    private readonly DispatcherTimer _suspendTimer;
    private IDisposable? _surfaceRegistration;
    private bool _disposed;

    public TabEditor(DocumentTabViewModel tab, EditorWebView view, BridgeSession session, TimeSpan suspendDelay, ILogger log)
    {
        Tab = tab;
        View = view;
        Session = session;
        _log = log;
        CreatedAt = Stopwatch.GetTimestamp();
        _suspendTimer = new DispatcherTimer(DispatcherPriority.Background, view.Dispatcher) { Interval = suspendDelay };
        _suspendTimer.Tick += OnSuspendTimer;
    }

    public DocumentTabViewModel Tab { get; }

    public EditorWebView View { get; }

    public BridgeSession Session { get; }

    /// <summary>The window host the view is in, or null while it is not placed.</summary>
    public WindowEditorHost? Owner { get; set; }

    /// <summary>True once <see cref="EditorHostService.ReleaseAsync(TabEditor, bool)"/> started on it; it is no longer the tab's live editor.</summary>
    public bool IsReleased { get; set; }

    /// <summary>The release in progress or done (drain, then dispose), or null while the editor is live.</summary>
    public Task? Releasing { get; set; }

    /// <summary>Recency for the live-editor cap (higher is more recent).</summary>
    public long LastShown { get; set; }

    /// <summary><see cref="Stopwatch"/> timestamp of creation, for the open-time log line.</summary>
    public long CreatedAt { get; }

    /// <summary>True while the editor is the shown one of its window.</summary>
    public bool IsShown => View.Visibility == Visibility.Visible;

    public FrameworkElement Element => View;

    public Task WaitForRenderCompleteAsync(CancellationToken cancellationToken) => Session.WaitForRenderCompleteAsync(cancellationToken);

    public async Task<BitmapSource?> CaptureAsync(CancellationToken cancellationToken)
    {
        if (View.CoreWebView2 is not { } core)
        {
            return null;
        }

        using var stream = new MemoryStream();
        await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        stream.Position = 0;
        BitmapFrame frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        frame.Freeze();
        return frame;
    }

    /// <summary>Registers the automation surface under <paramref name="window"/> (again after a move).</summary>
    public void RegisterSurface(Window window)
    {
        _surfaceRegistration?.Dispose();
        _surfaceRegistration = AutomationSurfaces.Register(window, this);
    }

    /// <summary>Shows the page and wakes it (ADR 0018, 0091).</summary>
    public void Show()
    {
        _suspendTimer.Stop();
        View.Visibility = Visibility.Visible;
        View.Resume();
    }

    /// <summary>Hides the page; it is suspended after the delay unless shown again first.</summary>
    public void Hide()
    {
        if (View.Visibility == Visibility.Collapsed)
        {
            return;
        }

        View.Visibility = Visibility.Collapsed;
        _suspendTimer.Stop();
        _suspendTimer.Start();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _suspendTimer.Stop();
        _suspendTimer.Tick -= OnSuspendTimer;
        _surfaceRegistration?.Dispose();
        _surfaceRegistration = null;
        Session.Dispose();
        await View.DisposeAsync().ConfigureAwait(true);
    }

    private async void OnSuspendTimer(object? sender, EventArgs e)
    {
        _suspendTimer.Stop();
        if (_disposed || IsShown)
        {
            return;
        }

        try
        {
            bool suspended = await View.TrySuspendAsync().ConfigureAwait(true);
            _log.LogDebug("Editor of {Title} hidden: suspended {Suspended}", Tab.Title, suspended);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // Shown or closed in between: nothing to suspend.
        }
    }
}
