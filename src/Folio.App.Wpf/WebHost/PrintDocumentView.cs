using System.IO;
using System.Windows.Interop;
using Folio.Core.Export;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.WebHost;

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

    private const string ForbiddenHeaders = "Content-Type: text/plain";
    private const string DocumentHeaders =
        "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff";

    private const int WsPopup = unchecked((int)0x80000000);
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    private const int WindowSize = 1024;

    private readonly byte[] _document;
    private readonly List<string> _refused = [];
    private readonly TaskCompletionSource _loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private HwndSource? _window;
    private CoreWebView2Controller? _controller;
    private CoreWebView2Environment? _environment;
    private bool _disposed;

    private PrintDocumentView(string html) => _document = new System.Text.UTF8Encoding(false).GetBytes(html);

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
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(work);
        cancellationToken.ThrowIfCancellationRequested();
        CoreWebView2Environment core = await environment.GetAsync().ConfigureAwait(false);
        return await environment.WebThread.InvokeAsync(async () =>
        {
            using var view = new PrintDocumentView(html);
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
        core.FrameNavigationStarting += OnNavigationStarting;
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

        core.Navigate(DocumentUri);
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

        // Only the document itself, and only by GET: everything else (images and fonts are data: URLs, which never get here)
        // is refused, so no request can leave the view.
        if (e.Request.Method == "GET" && string.Equals(e.Request.Uri, DocumentUri, StringComparison.Ordinal)
            && e.ResourceContext == CoreWebView2WebResourceContext.Document)
        {
            e.Response = environment.CreateWebResourceResponse(new MemoryStream(_document, writable: false), 200, "OK", DocumentHeaders);
            return;
        }

        _refused.Add(e.Request.Uri);
        e.Response = environment.CreateWebResourceResponse(null, 403, "Forbidden", ForbiddenHeaders);
    }

    /// <summary>The document's own address is the only place the view may go (top level and frames alike).</summary>
    private static void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (!string.Equals(e.Uri, DocumentUri, StringComparison.Ordinal))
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
