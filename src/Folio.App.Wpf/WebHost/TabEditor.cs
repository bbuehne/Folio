using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Folio.App.Wpf.Automation;
using Folio.ViewModels;
using Folio.ViewModels.Documents;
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
    private readonly Func<TabEditor, HtmlPreviewView?>? _createHtmlView;
    private readonly Func<TabEditor, PdfPreviewView?>? _createPdfView;
    private IDisposable? _surfaceRegistration;
    private IDisposable? _htmlSurfaceRegistration;
    private IDisposable? _pdfSurfaceRegistration;
    private Window? _surfaceWindow;
    private bool _disposed;

    /// <param name="createHtmlView">Creates the isolated HTML view of an HTML tab (SPEC 5.6, ADR 0406); null when there is no
    /// user-content environment (the HTML tab then has no rendered view).</param>
    /// <param name="createPdfView">Creates the PDF view of a LaTeX tab (SPEC 5.5, ADR 0203); null when there is no user-content
    /// environment.</param>
    public TabEditor(
        DocumentTabViewModel tab,
        EditorWebView view,
        BridgeSession session,
        TimeSpan suspendDelay,
        ILogger log,
        Func<TabEditor, HtmlPreviewView?>? createHtmlView = null,
        Func<TabEditor, PdfPreviewView?>? createPdfView = null)
    {
        Tab = tab;
        View = view;
        Session = session;
        _log = log;
        _createHtmlView = createHtmlView;
        _createPdfView = createPdfView;
        CreatedAt = Stopwatch.GetTimestamp();
        _suspendTimer = new DispatcherTimer(DispatcherPriority.Background, view.Dispatcher) { Interval = suspendDelay };
        _suspendTimer.Tick += OnSuspendTimer;
        Tab.PropertyChanged += OnTabPropertyChanged;
    }

    /// <summary>The isolated HTML view of an HTML tab, created the first time the tab shows a rendered view; null otherwise.</summary>
    public HtmlPreviewView? HtmlView { get; private set; }

    /// <summary>The tab's view mode or format changed: the window lays the editor and the HTML view out again (ADR 0406).</summary>
    public event Action<TabEditor>? LayoutChanged;

    /// <summary>The PDF view of a LaTeX tab, created the first time the tab shows a rendered view; null otherwise (folio-7kw.4).</summary>
    public PdfPreviewView? PdfView { get; private set; }

    /// <summary>The view laid out beside the editor page: the HTML view or the PDF view, or null.</summary>
    public FrameworkElement? SideView => (FrameworkElement?)HtmlView ?? PdfView;

    /// <summary>True when the tab is an HTML document whose rendered view is the isolated WebView2.</summary>
    public bool IsHtml => Tab.Format.Kind == FormatKind.Html;

    /// <summary>True when the tab is a LaTeX document whose rendered view is the PDF view (ADR 0203).</summary>
    public bool IsLatex => Tab.Format.Kind == FormatKind.LaTeX;

    /// <summary>
    /// Which of the two panes the tab shows (ADR 0406, 0203): the editor page (Monaco; for other tabs also their preview, which
    /// the page lays out itself) and the side view (the isolated HTML view, or the PDF view of LaTeX). Raw editor only, Rendered
    /// the side view only, Split both.
    /// </summary>
    /// <remarks>While the page shows a version of local history (ADR 0833) or a diff (ADR 0868), the editor page alone: both live in
    /// the page, so an HTML or LaTeX tab in Rendered mode would otherwise not show them.</remarks>
    public (bool Editor, bool Html) Panes => !Tab.Format.HasIsolatedRenderedView ? (true, false) : Tab.IsHistoryViewOpen || Tab.IsDiffViewOpen ? (true, false) : Tab.ViewMode switch
    {
        ViewMode.Rendered => (false, true),
        ViewMode.Split => (true, true),
        _ => (true, false),
    };

    /// <summary>
    /// Creates the HTML view when the tab needs one and has none yet, or disposes it when the tab is no longer HTML (Save As
    /// to another type). Returns the view when it was just created (the caller places it), else null.
    /// </summary>
    public HtmlPreviewView? EnsureHtmlView()
    {
        if (_disposed)
        {
            return null;
        }

        if (!IsHtml)
        {
            if (HtmlView is { } stale)
            {
                HtmlView = null;
                _htmlSurfaceRegistration?.Dispose();
                _htmlSurfaceRegistration = null;
                if (stale.Parent is System.Windows.Controls.Panel panel) panel.Children.Remove(stale);
                _ = DisposeHtmlViewAsync(stale);
            }

            return null;
        }

        if (HtmlView is not null || !Panes.Html || _createHtmlView is null)
        {
            return null;
        }

        HtmlView = _createHtmlView(this);
        if (HtmlView is not null && _surfaceWindow is not null)
        {
            _htmlSurfaceRegistration = AutomationSurfaces.Register(_surfaceWindow, new HtmlSurface(HtmlView));
        }

        return HtmlView;
    }

    /// <summary>
    /// Creates the PDF view when a LaTeX tab needs one and has none yet, or disposes it when the tab is no longer LaTeX (Save As
    /// to another type). Returns the view when it was just created (the caller places it), else null.
    /// </summary>
    public PdfPreviewView? EnsurePdfView()
    {
        if (_disposed)
        {
            return null;
        }

        if (!IsLatex)
        {
            if (PdfView is { } stale)
            {
                PdfView = null;
                _pdfSurfaceRegistration?.Dispose();
                _pdfSurfaceRegistration = null;
                if (stale.Parent is System.Windows.Controls.Panel panel) panel.Children.Remove(stale);
                _ = DisposePdfViewAsync(stale);
            }

            return null;
        }

        if (PdfView is not null || !Panes.Html || _createPdfView is null)
        {
            return null;
        }

        PdfView = _createPdfView(this);
        if (PdfView is not null && _surfaceWindow is not null)
        {
            _pdfSurfaceRegistration = AutomationSurfaces.Register(_surfaceWindow, new PdfSurface(PdfView));
        }

        return PdfView;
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

    /// <summary>Has the keyboard and keeps what is typed until the page has opened the document (ADR 0885); null from then on.</summary>
    public EarlyKeysBox? EarlyKeys { get; set; } = new();

    /// <summary>
    /// Where the keyboard goes in place of the page: <see cref="EarlyKeys"/>, unless nobody types here (the rendered view alone) or could
    /// see it (the document could not be opened).
    /// </summary>
    public EarlyKeysBox? KeyboardStandIn => Tab.ViewMode != ViewMode.Rendered && Session.OpenFailure is null ? EarlyKeys : null;

    /// <summary>True while the editor is the shown one of its window.</summary>
    public bool IsShown => View.Visibility == Visibility.Visible;

    public FrameworkElement Element => View;

    public async Task WaitForRenderCompleteAsync(CancellationToken cancellationToken)
    {
        await Session.WaitForRenderCompleteAsync(cancellationToken).ConfigureAwait(true);

        // The bridge events say the newest document version is rendered, but not that the page is redrawing themed
        // blocks (Mermaid, Vega) after a theme change: that sends no event (ADR 0324). Ask the page itself, and
        // require two reads in a row so a change that is still on its way to the page is seen.
        for (int confirmed = 0; confirmed < 2;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string? state;
            try
            {
                state = await View.InvokeAsync(core => core.ExecuteScriptAsync("document.documentElement.dataset.folioRenderState"))
                    .ConfigureAwait(true);
            }
            catch (InvalidOperationException)
            {
                return; // no page any more (closed or being recreated): nothing left to wait for
            }

            if (state == "\"complete\"")
            {
                confirmed++;
            }
            else
            {
                confirmed = 0;
            }

            if (confirmed < 2)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(25), cancellationToken).ConfigureAwait(true);
            }
        }
    }

    public async Task<BitmapSource?> CaptureAsync(CancellationToken cancellationToken)
    {
        // An HTML tab in Rendered mode keeps its editor page alive at zero width (ADR 0406): nothing to capture.
        if (View.ActualWidth < 1 || View.ActualHeight < 1)
        {
            return null;
        }

        // Captured on the WebView2 thread (ADR 0135), decoded here.
        if (await View.CapturePngAsync().ConfigureAwait(true) is not { } png)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        using var stream = new MemoryStream(png, writable: false);
        BitmapFrame frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        frame.Freeze();
        return frame;
    }

    /// <summary>Registers the automation surface under <paramref name="window"/> (again after a move).</summary>
    public void RegisterSurface(Window window)
    {
        _surfaceRegistration?.Dispose();
        _surfaceRegistration = AutomationSurfaces.Register(window, this);
        _surfaceWindow = window;
        _htmlSurfaceRegistration?.Dispose();
        _htmlSurfaceRegistration = HtmlView is { } html ? AutomationSurfaces.Register(window, new HtmlSurface(html)) : null;
        _pdfSurfaceRegistration?.Dispose();
        _pdfSurfaceRegistration = PdfView is { } pdf ? AutomationSurfaces.Register(window, new PdfSurface(pdf)) : null;
    }

    /// <summary>Shows the page and wakes it (ADR 0018, 0091). A page that could not open the document stays hidden: the window shows why
    /// in its place, and nobody can type into it (ADR 0854).</summary>
    public void Show()
    {
        _suspendTimer.Stop();
        View.Visibility = Session.OpenFailure is null ? Visibility.Visible : Visibility.Collapsed;
        View.Resume();
        if (HtmlView is { } html) html.Visibility = Panes.Html ? Visibility.Visible : Visibility.Collapsed;
        if (PdfView is { } pdf) pdf.Visibility = Panes.Html ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Hides the page; it is suspended after the delay unless shown again first.</summary>
    public void Hide()
    {
        if (View.Visibility == Visibility.Collapsed)
        {
            return;
        }

        View.Visibility = Visibility.Collapsed;
        if (HtmlView is { } html) html.Visibility = Visibility.Collapsed;
        if (PdfView is { } pdf) pdf.Visibility = Visibility.Collapsed;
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
        Tab.PropertyChanged -= OnTabPropertyChanged;
        _suspendTimer.Stop();
        _suspendTimer.Tick -= OnSuspendTimer;
        _surfaceRegistration?.Dispose();
        _surfaceRegistration = null;
        _htmlSurfaceRegistration?.Dispose();
        _htmlSurfaceRegistration = null;
        _pdfSurfaceRegistration?.Dispose();
        _pdfSurfaceRegistration = null;
        Session.Dispose();
        if (HtmlView is { } html)
        {
            HtmlView = null;
            await DisposeHtmlViewAsync(html).ConfigureAwait(true);
        }

        if (PdfView is { } pdf)
        {
            PdfView = null;
            await DisposePdfViewAsync(pdf).ConfigureAwait(true);
        }

        await View.DisposeAsync().ConfigureAwait(true);
    }

    private async Task DisposeHtmlViewAsync(HtmlPreviewView html)
    {
        try
        {
            await html.DisposeAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Disposing the HTML view of {Title} failed", Tab.Title);
        }
        finally
        {
            html.Session.Dispose();
        }
    }

    private async Task DisposePdfViewAsync(PdfPreviewView pdf)
    {
        try
        {
            await pdf.DisposeAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Disposing the PDF view of {Title} failed", Tab.Title);
        }
        finally
        {
            pdf.Session.Dispose();
        }
    }

    private void OnTabPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (!_disposed && e.PropertyName is nameof(DocumentTabViewModel.ViewMode) or nameof(DocumentTabViewModel.Format) or nameof(DocumentTabViewModel.IsHistoryViewOpen)
            or nameof(DocumentTabViewModel.IsDiffViewOpen))
        {
            LayoutChanged?.Invoke(this);
        }
    }

    /// <summary>The HTML view as an automation surface (ADR 0112): render-complete is its document's load, the capture its pixels.</summary>
    private sealed class HtmlSurface(HtmlPreviewView view) : IAutomationSurface
    {
        public FrameworkElement Element => view.PageElement;

        public Task WaitForRenderCompleteAsync(CancellationToken cancellationToken) => view.WaitForLoadAsync(cancellationToken);

        public async Task<BitmapSource?> CaptureAsync(CancellationToken cancellationToken)
        {
            if (await view.CapturePngAsync().ConfigureAwait(true) is not { } png)
            {
                return null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            using var stream = new MemoryStream(png, writable: false);
            BitmapFrame frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            frame.Freeze();
            return frame;
        }
    }

    /// <summary>
    /// The PDF view as an automation surface (ADR 0112): render-complete is the page showing the session's current PDF (or the
    /// page being ready when there is none), then the page's own render state; the capture is its pixels.
    /// </summary>
    private sealed class PdfSurface(PdfPreviewView view) : IAutomationSurface
    {
        public FrameworkElement Element => view.PageElement;

        public async Task WaitForRenderCompleteAsync(CancellationToken cancellationToken)
        {
            while (!view.IsPageReady || view.Session.IsBuilding)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Delay(50, cancellationToken).ConfigureAwait(true);
            }

            await view.WaitForPdfAsync(cancellationToken).ConfigureAwait(true);
            for (int confirmed = 0; confirmed < 2;)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string state;
                try
                {
                    state = await view.InvokeAsync(core => core.ExecuteScriptAsync("document.documentElement.dataset.folioRenderState")).ConfigureAwait(true);
                }
                catch (InvalidOperationException)
                {
                    return;
                }

                confirmed = state == "\"complete\"" ? confirmed + 1 : 0;
                if (confirmed < 2) await Task.Delay(TimeSpan.FromMilliseconds(25), cancellationToken).ConfigureAwait(true);
            }
        }

        public async Task<BitmapSource?> CaptureAsync(CancellationToken cancellationToken)
        {
            if (await view.CapturePngAsync().ConfigureAwait(true) is not { } png)
            {
                return null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            using var stream = new MemoryStream(png, writable: false);
            BitmapFrame frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            frame.Freeze();
            return frame;
        }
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
