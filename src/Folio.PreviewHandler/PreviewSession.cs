using System.Runtime.InteropServices;
using Folio.Core.Logging;
using Folio.Core.Settings;
using Folio.PreviewHandler.Interop;
using Microsoft.Extensions.Logging;

namespace Folio.PreviewHandler;

/// <summary>
/// One preview handler instance's work, on the server's STA (ADR 0736). Explorer's calls only record what they are given
/// and start or stop work; they return at once. The file is read on a background thread (with a time limit), WebView2
/// starts asynchronously, and the result is drawn when both are ready. A plain window behind the WebView2 shows the
/// theme's background and, when WebView2 cannot be used, a short message instead of the preview.
/// </summary>
internal sealed class PreviewSession : IWindowMessages
{
    /// <summary>Window property (the seq of the last page that finished drawing): how tests see a finished preview.</summary>
    public const string RenderedProperty = "Folio.PreviewHandler.Rendered";

    /// <summary>Window property set to 1 while the plain fallback message is shown instead of the page.</summary>
    public const string FallbackProperty = "Folio.PreviewHandler.Fallback";

    private static int s_nextSeq;

    private readonly PreviewServices _services;
    private readonly ILogger _log;
    private nint _marshaledStream;
    private string? _filePath;
    private bool _initialized;
    private nint _parent;
    private Rect _rect;
    private nint _window;
    private PreviewWebView? _webView;
    private CancellationTokenSource? _work;
    private string _theme = PreviewTheme.Light;
    private string? _fallbackText;
    private uint? _explorerBackground;

    public PreviewSession(PreviewServices services)
    {
        _services = services;
        _log = services.Log;
    }

    /// <summary>The preview window (a child of Explorer's), or 0.</summary>
    public nint Window => _window;

    /// <summary>True when the preview's window or the pane it is in no longer exists, although nobody called <see cref="Unload"/>.</summary>
    public bool IsAbandoned => _window != 0 && (!NativeMethods.IsWindow(_window) || !NativeMethods.IsWindow(_parent));

    public int InitializeWithStream(nint stream)
    {
        if (_initialized)
        {
            return HResult.AlreadyInitialized;
        }

        if (stream == 0)
        {
            return HResult.E_INVALIDARG;
        }

        // The stream is read on a background thread (never on this STA, whose window shares Explorer's input queue), so
        // it is marshaled for that thread now. Nothing is read until DoPreview (the documented contract).
        nint marshaled;
        int hr;
        unsafe
        {
            Guid iid = ComStream.IID_IStream;
            hr = NativeMethods.CoMarshalInterThreadInterfaceInStream(&iid, stream, &marshaled);
        }

        if (hr < 0)
        {
            return hr;
        }

        _marshaledStream = marshaled;
        _initialized = true;
        return HResult.S_OK;
    }

    public int InitializeWithFile(string path)
    {
        if (_initialized)
        {
            return HResult.AlreadyInitialized;
        }

        _filePath = path;
        _initialized = true;
        return HResult.S_OK;
    }

    public void SetWindow(nint parent, Rect rect)
    {
        _parent = parent;
        _rect = rect;
        if (_window != 0)
        {
            NativeMethods.SetParent(_window, parent);
            Place();
        }
    }

    public void SetRect(Rect rect)
    {
        _rect = rect;
        Place();
    }

    public void SetBackground(uint color)
    {
        _explorerBackground = color;
        Invalidate();
    }

    public int DoPreview()
    {
        if (!_initialized)
        {
            return HResult.E_UNEXPECTED;
        }

        if (_parent == 0 || !NativeMethods.IsWindow(_parent))
        {
            return HResult.E_FAIL;
        }

        if (_window == 0)
        {
            _window = StaLoop.CreateWindow(
                StaLoop.HostClassName,
                NativeMethods.WS_CHILD | NativeMethods.WS_VISIBLE | NativeMethods.WS_CLIPCHILDREN | NativeMethods.WS_CLIPSIBLINGS,
                _parent,
                NativeMethods.WS_EX_NOPARENTNOTIFY,
                this,
                _rect.Width,
                _rect.Height);
            Place();
            _services.Started(this);
        }

        _work?.Cancel();
        _work = new CancellationTokenSource();
        _ = RunAsync(_work.Token);
        return HResult.S_OK;
    }

    public void Unload()
    {
        _work?.Cancel();
        _work = null;
        _webView?.Dispose();
        _webView = null;
        if (_window != 0)
        {
            nint window = _window;
            _window = 0;
            NativeMethods.RemoveProp(window, RenderedProperty);
            NativeMethods.RemoveProp(window, FallbackProperty);
            NativeMethods.DestroyWindow(window);
            _services.Ended(this);
        }

        ReleaseStream();
        _filePath = null;
        _initialized = false;
        _fallbackText = null;
    }

    public void Focus()
    {
        bool backwards = (NativeMethods.GetKeyState(NativeMethods.VK_SHIFT) & 0x8000) != 0;
        _webView?.Focus(backwards);
    }

    public nint? OnMessage(nint hwnd, uint message, nint wParam, nint lParam)
    {
        switch (message)
        {
            case NativeMethods.WM_SIZE:
                _webView?.SetBounds((int)(lParam & 0xFFFF), (int)((lParam >> 16) & 0xFFFF));
                return 0;
            case NativeMethods.WM_ERASEBKGND:
                return 1;
            case NativeMethods.WM_PAINT:
                Paint(hwnd);
                return 0;
            default:
                return null;
        }
    }

    private async Task RunAsync(CancellationToken cancellation)
    {
        try
        {
            FolioSettings settings = _services.ReadSettings();
            _theme = PreviewTheme.Current(_services.Paths.IsOverridden); // Windows' mode, not settings.Theme (ADR 0736 amendment 2)
            _fallbackText = null;
            Invalidate();
            long limit = settings.LargeFile.PreviewThresholdBytes;

            Task<PreviewContent> content = LoadAsync(limit, cancellation);
            Task<PreviewWebView?> view = EnsureWebViewAsync(cancellation);
            PreviewContent shown = await WithTimeout(content, PreviewServices.ReadTimeout, cancellation).ConfigureAwait(true)
                ?? PreviewContent.ForNotice("Folio could not read this file in time.");
            PreviewWebView? webView = await view.ConfigureAwait(true);
            cancellation.ThrowIfCancellationRequested();
            if (webView is null)
            {
                return; // the fallback message is shown
            }

            if (!await webView.Loaded.ConfigureAwait(true))
            {
                cancellation.ThrowIfCancellationRequested();
                ShowFallback("Folio could not load its preview page.");
                return;
            }

            cancellation.ThrowIfCancellationRequested();
            int seq = Interlocked.Increment(ref s_nextSeq);
            webView.Show(seq, _theme, shown);
            _log.LogInformation("Preview {Seq} shown ({Kind}, theme {Theme})", seq, shown.Text is null ? "notice" : "markdown", _theme);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Unloaded or a newer DoPreview: nothing to show.
        }
        catch (Exception e)
        {
            _log.LogError(e, "The preview failed");
            if (!cancellation.IsCancellationRequested)
            {
                ShowFallback("Folio could not show a preview of this file.");
            }
        }
    }

    private async Task<PreviewWebView?> EnsureWebViewAsync(CancellationToken cancellation)
    {
        if (_webView is not null)
        {
            return _webView;
        }

        try
        {
            PreviewWebView view = await PreviewWebView.CreateAsync(_services, _window, _theme, cancellation).ConfigureAwait(true);
            if (cancellation.IsCancellationRequested || _window == 0)
            {
                view.Dispose();
                cancellation.ThrowIfCancellationRequested();
            }

            _webView = view;
            Rect client = ClientRect(_window);
            view.SetBounds(client.Width, client.Height);
            nint window = _window;
            view.Rendered += (seq, errors) =>
            {
                if (_webView == view && _window == window)
                {
                    NativeMethods.SetProp(window, RenderedProperty, seq);
                    _log.LogInformation("Preview {Seq} drawn ({Errors} block errors)", seq, errors);
                }
            };
            view.Failed += message =>
            {
                if (_webView == view)
                {
                    _webView = null;
                    view.Dispose();
                    ShowFallback(message);
                }
            };
            return view;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e) when (e is TimeoutException or COMException or Microsoft.Web.WebView2.Core.WebView2RuntimeNotFoundException or InvalidOperationException or UnauthorizedAccessException or IOException)
        {
            _log.LogWarning(e, "WebView2 is not available for the preview (user data {Folder})", LogPrivacy.OwnPath(_services.UserDataFolder));
            ShowFallback(WebViewFailureMessage(e, _services.LogsDirectory));
            return null;
        }
    }

    /// <summary>
    /// The plain message shown when WebView2 cannot be started: what failed and where the log is. Only a missing runtime
    /// says the runtime is missing (folio-4x5.18: a runtime that is installed but fails, for example on a folder it may not
    /// write, used to be reported as missing).
    /// </summary>
    internal static string WebViewFailureMessage(Exception e, string logsDirectory)
    {
        string log = string.IsNullOrEmpty(logsDirectory) ? string.Empty : $" Details are in the log in {logsDirectory}.";
        return e switch
        {
            TimeoutException => "The preview took too long to start. Select the file again to retry." + log,
            Microsoft.Web.WebView2.Core.WebView2RuntimeNotFoundException =>
                "Folio's preview needs the Microsoft Edge WebView2 Runtime, which is not installed." + log,
            UnauthorizedAccessException => "Folio's preview could not start WebView2: access to its data folder was denied." + log,
            _ => $"Folio's preview could not start WebView2 (error 0x{e.HResult:X8})." + log,
        };
    }

    private Task<PreviewContent> LoadAsync(long limit, CancellationToken cancellation)
    {
        if (_filePath is { } path)
        {
            return Task.Run(() => PreviewContent.FromFile(path, limit, cancellation), cancellation);
        }

        nint marshaled = _marshaledStream;
        _marshaledStream = 0;
        if (marshaled == 0)
        {
            return Task.FromResult(PreviewContent.ForNotice("Folio could not read this file."));
        }

        // A dedicated MTA thread: the stream proxy is unmarshaled there and read without touching the STA. If the read
        // hangs (a stalled network file) the thread is abandoned; the pane shows the timeout notice meanwhile.
        var result = new TaskCompletionSource<PreviewContent>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => result.TrySetResult(ReadMarshaledStream(marshaled, limit, cancellation)))
        {
            IsBackground = true,
            Name = "Folio preview stream reader",
        };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        return result.Task;
    }

    private PreviewContent ReadMarshaledStream(nint marshaled, long limit, CancellationToken cancellation)
    {
        nint stream = 0;
        int coInit = NativeMethods.CoInitializeEx(0, NativeMethods.COINIT_MULTITHREADED);
        try
        {
            int hr = Unmarshal(marshaled, out stream);
            if (hr < 0)
            {
                _log.LogWarning("The preview stream could not be unmarshaled (0x{Hr:X8})", hr);
                return PreviewContent.ForNotice("Folio could not read this file.");
            }

            long? size = ComStream.Size(stream);
            if (size > limit)
            {
                return PreviewContent.ForNotice(PreviewContent.TooLarge(size.Value, limit));
            }

            byte[] bytes = ComStream.ReadUpTo(stream, limit + 1, cancellation);
            return PreviewContent.FromBytes(bytes, limit, size, null);
        }
        catch (OperationCanceledException)
        {
            return PreviewContent.ForNotice(string.Empty);
        }
        catch (Exception e)
        {
            _log.LogWarning(e, "The preview stream could not be read");
            return PreviewContent.ForNotice("Folio could not read this file.");
        }
        finally
        {
            if (stream != 0)
            {
                Marshal.Release(stream);
            }

            if (coInit >= 0)
            {
                NativeMethods.CoUninitialize();
            }
        }
    }

    private static async Task<T?> WithTimeout<T>(Task<T> task, TimeSpan timeout, CancellationToken cancellation)
        where T : class
    {
        try
        {
            return await task.WaitAsync(timeout, cancellation).ConfigureAwait(true);
        }
        catch (TimeoutException)
        {
            return null;
        }
    }

    private void ReleaseStream()
    {
        nint marshaled = _marshaledStream;
        _marshaledStream = 0;
        if (marshaled == 0)
        {
            return;
        }

        // Never read: unmarshal here (this STA) only to release both the marshal stream and the interface.
        if (Unmarshal(marshaled, out nint stream) >= 0 && stream != 0)
        {
            Marshal.Release(stream);
        }
    }

    private static unsafe int Unmarshal(nint marshaled, out nint stream)
    {
        Guid iid = ComStream.IID_IStream;
        nint result;
        int hr = NativeMethods.CoGetInterfaceAndReleaseStream(marshaled, &iid, &result);
        stream = hr >= 0 ? result : 0;
        return hr;
    }

    private static unsafe Rect ClientRect(nint window)
    {
        Rect client;
        NativeMethods.GetClientRect(window, &client);
        return client;
    }

    private void ShowFallback(string text)
    {
        _log.LogInformation("Fallback message shown: {Text}", text);
        _fallbackText = text;
        _webView?.Dispose();
        _webView = null;
        if (_window != 0)
        {
            NativeMethods.SetProp(_window, FallbackProperty, 1);
        }

        Invalidate();
    }

    private void Place()
    {
        if (_window != 0)
        {
            NativeMethods.SetWindowPos(_window, 0, _rect.Left, _rect.Top, _rect.Width, _rect.Height,
                NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
        }
    }

    private unsafe void Invalidate()
    {
        if (_window != 0)
        {
            NativeMethods.InvalidateRect(_window, null, true);
        }
    }

    private unsafe void Paint(nint hwnd)
    {
        NativeMethods.PaintStruct paint;
        nint dc = NativeMethods.BeginPaint(hwnd, &paint);
        try
        {
            (byte r, byte g, byte b) = PreviewTheme.Background(_theme);
            uint background = _webView is null && _fallbackText is null && _explorerBackground is { } explorer
                ? explorer
                : (uint)(r | (g << 8) | (b << 16));
            Rect client;
            NativeMethods.GetClientRect(hwnd, &client);
            nint brush = NativeMethods.CreateSolidBrush(background);
            NativeMethods.FillRect(dc, &client, brush);
            NativeMethods.DeleteObject(brush);
            if (_fallbackText is { Length: > 0 } text)
            {
                bool dark = _theme != PreviewTheme.Light;
                NativeMethods.SetBkMode(dc, NativeMethods.TRANSPARENT);
                NativeMethods.SetTextColor(dc, dark ? 0x00D4D4D4u : 0x0028231Fu);
                nint oldFont = NativeMethods.SelectObject(dc, NativeMethods.GetStockObject(NativeMethods.DEFAULT_GUI_FONT));
                var area = new Rect(client.Left + 16, client.Top + 16, client.Right - 16, client.Bottom - 16);
                fixed (char* p = text)
                {
                    NativeMethods.DrawText(dc, p, text.Length, &area, NativeMethods.DT_CENTER | NativeMethods.DT_WORDBREAK | NativeMethods.DT_NOPREFIX);
                }

                NativeMethods.SelectObject(dc, oldFont);
            }
        }
        finally
        {
            NativeMethods.EndPaint(hwnd, &paint);
        }
    }
}
