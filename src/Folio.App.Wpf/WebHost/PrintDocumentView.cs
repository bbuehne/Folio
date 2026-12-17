using System.IO;
using System.Windows.Interop;
using Folio.Core.Export;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.WebHost;

/// <summary>What a <see cref="PrintDocumentView"/> does with a request (folio-06s.2, ADR 0830).</summary>
internal enum PrintViewRequest
{
    /// <summary>Refused with 403 and recorded.</summary>
    Refuse,

    /// <summary>Answered with the view's one document.</summary>
    Serve,

    /// <summary>Left to the browser: a built-in file of the engine's PDF viewer.</summary>
    EngineInternal,
}

/// <summary>The <c>prefers-color-scheme</c> a <see cref="PrintDocumentView"/> lays its document out for (folio-pq3, ADR 0614).</summary>
internal enum PrintColorScheme
{
    /// <summary>The system's preference, as the isolated HTML view uses.</summary>
    System,

    /// <summary><c>prefers-color-scheme: light</c> (<c>print.theme</c> light).</summary>
    Light,

    /// <summary><c>prefers-color-scheme: dark</c> (tests: proves the emulation takes effect on a light system).</summary>
    Dark,
}

/// <summary>
/// A hidden, locked-down WebView2 that shows one exported document and nothing else, so a PDF or a print job contains exactly
/// the rendered document and none of the editor (folio-u6y.1, ADR 0611). It lives in the user-content environment (its own
/// browser process and data folder, apart from the app pages) on that environment's WebView2 thread.
/// </summary>
/// <remarks>
/// What the view cannot do: it has no bridge (no web messages, no host objects), runs no script (scripts are off, and the
/// document's own policy has <c>default-src 'none'</c>), and reaches no network: the document is answered from memory at a
/// name that does not exist (<see cref="DocumentUri"/>), and every other request, navigation, new window, download and
/// permission is refused. The window it sits in is never shown.
/// </remarks>
internal sealed class PrintDocumentView : IDisposable
{
    /// <summary>The address the document is served at. <c>.invalid</c> never resolves, so nothing can reach a real host by it.</summary>
    internal const string DocumentUri = "https://folio-print.invalid/document.html";

    /// <summary>The address a compiled PDF is served at for printing (folio-06s.2, ADR 0830).</summary>
    internal const string PdfDocumentUri = "https://folio-print.invalid/document.pdf";

    /// <summary>
    /// Waits until the engine's PDF viewer has laid the PDF out, probing with <paramref name="laidOutPages"/> (a print to memory
    /// that returns the page count) every 150 ms within <paramref name="limit"/> (folio-l3a). Navigation completing, and even a
    /// print call being accepted, do not mean the viewer is ready: main CI 49964680452 printed 1 page of a 3-page PDF. Ready means
    /// the known page count (<paramref name="expectedPages"/>, from the PDF view) or, when that is unknown, the same non-zero count
    /// on three probes in a row. Returns the count; throws <see cref="TimeoutException"/> when the viewer never gets there, so a
    /// print never goes out with the wrong pages.
    /// </summary>
    internal static async Task<int> WaitForPdfLayoutAsync(
        Func<Task<int>> laidOutPages, int? expectedPages, TimeSpan limit, CancellationToken cancellationToken, TimeSpan? probeInterval = null)
    {
        ArgumentNullException.ThrowIfNull(laidOutPages);
        TimeSpan interval = probeInterval ?? TimeSpan.FromMilliseconds(150);
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        int last = -1, same = 0;
        while (true)
        {
            int pages = await laidOutPages().ConfigureAwait(true);
            if (expectedPages is int expected ? pages == expected : pages > 0 && (same = pages == last ? same + 1 : 1) >= 3)
            {
                return pages;
            }

            last = pages;
            if (elapsed.Elapsed + interval >= limit)
            {
                throw new TimeoutException(expectedPages is int e
                    ? $"The print engine laid out {pages} of the PDF's {e} pages in time."
                    : $"The print engine did not settle on the PDF's page count in time (last {pages}).");
            }

            await Task.Delay(interval, cancellationToken).ConfigureAwait(true);
        }
    }

    /// <summary>The pages of a PDF the engine wrote (it writes each page object uncompressed).</summary>
    internal static int CountEnginePdfPages(byte[] pdf) =>
        System.Text.RegularExpressions.Regex.Matches(System.Text.Encoding.Latin1.GetString(pdf), @"/Type\s*/Page(?![s\w])").Count;

    /// <summary>The page count of what the engine has laid out now: a print to memory (folio-l3a), with the viewer wait.</summary>
    internal static async Task<int> LaidOutPagesAsync(PrintDocumentView view, TimeSpan limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(view);
        CoreWebView2PrintSettings settings = view.Environment.CreatePrintSettings();
        settings.ShouldPrintHeaderAndFooter = false;
        using Stream stream = await WhileViewerStartsAsync(() => view.Core.PrintToPdfStreamAsync(settings), limit, null, cancellationToken).ConfigureAwait(true);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, cancellationToken).ConfigureAwait(true);
        return CountEnginePdfPages(copy.ToArray());
    }

    /// <summary>E_HANDLE: what the engine answers a print request while its PDF viewer has not attached to the page yet.</summary>
    internal const int ViewerNotReady = unchecked((int)0x80070006);

    /// <summary>
    /// Runs a print request against a PDF view, retrying it while the engine's PDF viewer is still starting (folio-06s.2, ADR 0830).
    /// The viewer attaches after the page's navigation completes, and with scripts off nothing tells the host when it is ready:
    /// a request made too early fails with E_HANDLE (main CI 49864362647). It is asked again after 50 ms, doubling to 500 ms,
    /// until <paramref name="limit"/>; then the last E_HANDLE is thrown. Nothing else is retried, so a real failure (or a print
    /// that ran) is never repeated. <paramref name="onRetry"/> gets the attempt number, for the log.
    /// </summary>
    internal static async Task<T> WhileViewerStartsAsync<T>(Func<Task<T>> request, TimeSpan limit, Action<int>? onRetry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        TimeSpan wait = TimeSpan.FromMilliseconds(50);
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return await request().ConfigureAwait(true);
            }
            catch (System.Runtime.InteropServices.COMException ex) when (ex.HResult == ViewerNotReady && elapsed.Elapsed + wait < limit)
            {
                onRetry?.Invoke(attempt);
                await Task.Delay(wait, cancellationToken).ConfigureAwait(true);
                wait = TimeSpan.FromTicks(Math.Min(wait.Ticks * 2, TimeSpan.FromMilliseconds(500).Ticks));
            }
        }
    }

    private const string ForbiddenHeaders = "Content-Type: text/plain";
    private const string DocumentHeaders =
        "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff";

    // No Accept-Ranges: the engine's PDF viewer takes the file whole, in the one response.
    private const string PdfHeaders =
        "Content-Type: application/pdf\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff";

    private const int WsPopup = unchecked((int)0x80000000);
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    private const int WindowSize = 1024;

    private readonly byte[] _document;
    private readonly bool _isPdf;
    private readonly string _uri;
    private readonly string _headers;
    private readonly List<string> _refused = [];
    private readonly TaskCompletionSource _loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private HwndSource? _window;
    private CoreWebView2Controller? _controller;
    private CoreWebView2Environment? _environment;
    private bool _disposed;

    private PrintDocumentView(byte[] document, bool isPdf)
    {
        _document = document;
        _isPdf = isPdf;
        _uri = isPdf ? PdfDocumentUri : DocumentUri;
        _headers = isPdf ? PdfHeaders : DocumentHeaders;
    }

    /// <summary>The address the view's one document is served at.</summary>
    internal string Uri => _uri;

    /// <summary>The page's own engine object, for the print calls (WebView2 thread only).</summary>
    internal CoreWebView2 Core => _controller?.CoreWebView2 ?? throw new InvalidOperationException("The print view is not open.");

    /// <summary>The requests the view refused (everything but the document itself), for tests and the log (WebView2 thread only).</summary>
    internal IReadOnlyList<string> RefusedRequests => _refused;

    /// <summary>The environment the view was made from, for <c>CreatePrintSettings</c> (WebView2 thread only).</summary>
    internal CoreWebView2Environment Environment => _environment ?? throw new InvalidOperationException("The print view is not open.");

    /// <summary>
    /// Opens the view on the environment's WebView2 thread, loads <paramref name="html"/> and calls <paramref name="work"/> once
    /// the document finished loading (images and fonts included); closes the view afterwards, whatever happens. Any thread.
    /// </summary>
    /// <param name="timeout">How long loading may take before the run fails.</param>
    public static Task<T> RunAsync<T>(UserContentWebEnvironment environment, string html, TimeSpan timeout, Func<PrintDocumentView, Task<T>> work, CancellationToken cancellationToken) =>
        RunAsync(environment, html, PrintColorScheme.System, timeout, work, cancellationToken);

    /// <summary>
    /// <see cref="RunAsync{T}(UserContentWebEnvironment, string, TimeSpan, Func{PrintDocumentView, Task{T}}, CancellationToken)"/>
    /// with the document laid out for <paramref name="colorScheme"/> (<c>prefers-color-scheme</c>, folio-pq3, ADR 0614).
    /// </summary>
    public static async Task<T> RunAsync<T>(
        UserContentWebEnvironment environment, string html, PrintColorScheme colorScheme, TimeSpan timeout, Func<PrintDocumentView, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(html);
        return await RunCoreAsync(environment, new System.Text.UTF8Encoding(false).GetBytes(html), isPdf: false, colorScheme, timeout, work, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Opens the view with a finished PDF (the compiled PDF of a LaTeX document, folio-06s.2, ADR 0830) shown by the engine's own
    /// PDF viewer, and calls <paramref name="work"/> once it loaded; closes the view afterwards. Scripts stay off, as for every
    /// print document; only the PDF itself and the viewer's built-in resources load. Any thread.
    /// </summary>
    public static Task<T> RunPdfAsync<T>(UserContentWebEnvironment environment, byte[] pdf, TimeSpan timeout, Func<PrintDocumentView, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        return RunCoreAsync(environment, pdf, isPdf: true, PrintColorScheme.System, timeout, work, cancellationToken);
    }

    private static async Task<T> RunCoreAsync<T>(
        UserContentWebEnvironment environment, byte[] document, bool isPdf, PrintColorScheme colorScheme, TimeSpan timeout, Func<PrintDocumentView, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(work);
        cancellationToken.ThrowIfCancellationRequested();
        CoreWebView2Environment core = await environment.GetAsync().ConfigureAwait(false);
        return await environment.WebThread.InvokeAsync(async () =>
        {
            using var view = new PrintDocumentView(document, isPdf);
            try
            {
                await view.OpenAsync(core, colorScheme, timeout, cancellationToken).ConfigureAwait(true);
                return await work(view).ConfigureAwait(true);
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }
        }).ConfigureAwait(false);
    }

    private async Task OpenAsync(CoreWebView2Environment environment, PrintColorScheme colorScheme, TimeSpan timeout, CancellationToken cancellationToken)
    {
        _environment = environment;
        // A top-level window that is never shown: WebView2 needs a window to attach to, the user never sees one.
        _window = new HwndSource(new HwndSourceParameters("Folio print view", WindowSize, WindowSize)
        {
            WindowStyle = WsPopup,
            ExtendedWindowStyle = WsExToolWindow | WsExNoActivate,
            PositionX = -32000,
            PositionY = -32000,
        });
        _controller = await environment.CreateCoreWebView2ControllerAsync(_window.Handle).ConfigureAwait(true);
        _controller.Bounds = new System.Drawing.Rectangle(0, 0, WindowSize, WindowSize);
        CoreWebView2 core = _controller.CoreWebView2;

        // Everything is in place before the first navigation.
        UserContentLockdown.ApplySettings(core.Settings, scriptsEnabled: false);
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        core.WebResourceRequested += OnWebResourceRequested;
        core.NavigationStarting += OnNavigationStarting;
        core.FrameNavigationStarting += OnFrameNavigationStarting;
        core.NavigationCompleted += OnNavigationCompleted;
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.DownloadStarting += (_, e) =>
        {
            e.Cancel = true;
            e.Handled = true;
        };
        core.PermissionRequested += (_, e) =>
        {
            e.State = CoreWebView2PermissionState.Deny;
            e.Handled = true;
        };
        core.BasicAuthenticationRequested += (_, e) => e.Cancel = true;
        core.ClientCertificateRequested += (_, e) => e.Cancel = true;
        core.ProcessFailed += (_, e) => _loaded.TrySetException(new InvalidOperationException($"The print engine stopped ({e.ProcessFailedKind})."));

        // The colour scheme the document is laid out for (ADR 0614). Emulated for this view only, through the DevTools protocol
        // (a host call: the document's scripts stay off): the profile's PreferredColorScheme would also change the isolated
        // HTML views that share the environment. Set before the navigation, so the first layout already uses it.
        if (colorScheme != PrintColorScheme.System)
        {
            string value = colorScheme == PrintColorScheme.Light ? "light" : "dark";
            await core.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia", EmulatedMediaCall(value)).ConfigureAwait(true);
        }

        core.Navigate(_uri);
        using var timer = new CancellationTokenSource(timeout);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(timer.Token, cancellationToken);
        try
        {
            await _loaded.Task.WaitAsync(linked.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (timer.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("The document took too long to load into the print engine.");
        }

        if (_isPdf)
        {
            return; // the PDF's fonts are embedded in it; there is no page font loading to wait for
        }

        // The load event does not wait for every font face: ask the engine (a host call, not the document's script) to wait until
        // the fonts the layout needs (the math fonts, inline as data: URLs) are in, so no page is laid out with a fallback face.
        // A failure here is not fatal: the document is already loaded and can be printed.
        try
        {
            await core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", FontsReadyCall).WaitAsync(timeout, cancellationToken).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException or TimeoutException)
        {
            // Printed with whatever loaded.
        }
    }

    private const string FontsReadyCall = """{"expression":"document.fonts.ready.then(() => true)","awaitPromise":true,"returnByValue":true}""";

    /// <summary>
    /// <c>Emulation.setEmulatedMedia</c> parameters: no media type override (printing uses print), one feature. The value is one of
    /// two constants, never input.
    /// </summary>
    private static string EmulatedMediaCall(string scheme) =>
        "{\"media\":\"\",\"features\":[{\"name\":\"prefers-color-scheme\",\"value\":\"" + scheme + "\"}]}";

    private void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (_environment is not { } environment)
        {
            return;
        }

        switch (Classify(e.Request.Method, e.Request.Uri, e.ResourceContext, _isPdf))
        {
            case PrintViewRequest.Serve:
                e.Response = environment.CreateWebResourceResponse(new MemoryStream(_document, writable: false), 200, "OK", _headers);
                return;
            case PrintViewRequest.EngineInternal:
                return; // the PDF viewer's own files, inside the browser: no network, nothing of the user's
            default:
                _refused.Add(e.Request.Uri);
                e.Response = environment.CreateWebResourceResponse(null, 403, "Forbidden", ForbiddenHeaders);
                return;
        }
    }

    /// <summary>
    /// What the view does with a request (pure, tested without a WebView2). The document itself is served, only by GET, and an
    /// HTML document only as the top-level document (its images and fonts are data: URLs, which never get here). A PDF may also be
    /// fetched again by the engine's PDF viewer, which then asks for it by another resource kind; and that viewer's own built-in
    /// files (<c>chrome-extension:</c>, <c>edge:</c>) load from inside the browser. Everything else is refused, so no request can
    /// leave the view.
    /// </summary>
    internal static PrintViewRequest Classify(string method, string uri, CoreWebView2WebResourceContext context, bool isPdf)
    {
        if (isPdf)
        {
            if (method == "GET" && string.Equals(uri, PdfDocumentUri, StringComparison.Ordinal))
            {
                return PrintViewRequest.Serve;
            }

            return method == "GET" && IsEngineInternal(uri) ? PrintViewRequest.EngineInternal : PrintViewRequest.Refuse;
        }

        return method == "GET" && string.Equals(uri, DocumentUri, StringComparison.Ordinal) && context == CoreWebView2WebResourceContext.Document
            ? PrintViewRequest.Serve
            : PrintViewRequest.Refuse;
    }

    /// <summary>
    /// Where the view may go (pure, tested without a WebView2): the top level only to its document; a frame of an HTML document
    /// nowhere but the document; a frame of a PDF also to the engine's built-in PDF viewer (which draws the PDF in a frame of its
    /// own) and <c>about:blank</c>.
    /// </summary>
    internal static bool MayNavigate(string uri, bool isTopLevel, bool isPdf)
    {
        string own = isPdf ? PdfDocumentUri : DocumentUri;
        if (string.Equals(uri, own, StringComparison.Ordinal))
        {
            return true;
        }

        return isPdf && !isTopLevel && (IsEngineInternal(uri) || string.Equals(uri, "about:blank", StringComparison.Ordinal));
    }

    /// <summary>The browser's own built-in pages and files: the PDF viewer lives there.</summary>
    private static bool IsEngineInternal(string uri) =>
        uri.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("edge://", StringComparison.OrdinalIgnoreCase);

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (!MayNavigate(e.Uri, isTopLevel: true, _isPdf))
        {
            e.Cancel = true;
        }
    }

    private void OnFrameNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (!MayNavigate(e.Uri, isTopLevel: false, _isPdf))
        {
            e.Cancel = true;
        }
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (e.IsSuccess)
        {
            _loaded.TrySetResult();
        }
        else
        {
            _loaded.TrySetException(new InvalidOperationException($"The print engine could not load the document ({e.WebErrorStatus})."));
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _controller?.Close();
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException or ObjectDisposedException)
        {
            // The browser process may already be gone; there is nothing left to close.
        }

        _window?.Dispose();
        _window = null;
        _controller = null;
    }
}
