using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Folio.PreviewHandler.Interop;
using Microsoft.Extensions.Logging;

namespace Folio.PreviewHandler;

/// <summary>
/// The COM object Explorer talks to (ADR 0736). Every entry point catches everything and returns an HRESULT: an
/// exception never crosses COM, and this process failing only blanks the preview pane (Explorer talks to it through
/// proxies). Calls arrive on the server's STA, one at a time.
/// </summary>
[GeneratedComClass]
internal sealed unsafe partial class PreviewHandlerObject : IPreviewHandler, IInitializeWithStream, IInitializeWithFile, IObjectWithSite, IOleWindow, IPreviewHandlerVisuals
{
    private readonly PreviewSession _session;
    private readonly ILogger _log;
    private nint _site;

    public PreviewHandlerObject(PreviewServices services)
    {
        _session = new PreviewSession(services);
        _log = services.Log;
    }

    int IInitializeWithStream.Initialize(nint stream, uint mode) => Guard(nameof(IInitializeWithStream), () => _session.InitializeWithStream(stream));

    int IInitializeWithFile.Initialize(char* path, uint mode)
    {
        if (path is null)
        {
            return HResult.E_INVALIDARG;
        }

        string file = new(path);
        return Guard(nameof(IInitializeWithFile), () => _session.InitializeWithFile(file));
    }

    int IPreviewHandler.SetWindow(nint hwnd, Rect* rect)
    {
        if (rect is null)
        {
            return HResult.E_INVALIDARG;
        }

        Rect value = *rect;
        return Guard(nameof(IPreviewHandler.SetWindow), () =>
        {
            _session.SetWindow(hwnd, value);
            return HResult.S_OK;
        });
    }

    int IPreviewHandler.SetRect(Rect* rect)
    {
        if (rect is null)
        {
            return HResult.E_INVALIDARG;
        }

        Rect value = *rect;
        return Guard(nameof(IPreviewHandler.SetRect), () =>
        {
            _session.SetRect(value);
            return HResult.S_OK;
        });
    }

    int IPreviewHandler.DoPreview() => Guard(nameof(IPreviewHandler.DoPreview), _session.DoPreview);

    int IPreviewHandler.Unload() => Guard(nameof(IPreviewHandler.Unload), () =>
    {
        _session.Unload();
        ReleaseSite();
        return HResult.S_OK;
    });

    int IPreviewHandler.SetFocus() => Guard(nameof(IPreviewHandler.SetFocus), () =>
    {
        _session.Focus();
        return HResult.S_OK;
    });

    int IPreviewHandler.QueryFocus(nint* hwnd)
    {
        if (hwnd is null)
        {
            return HResult.E_INVALIDARG;
        }

        *hwnd = NativeMethods.GetFocus();
        return *hwnd == 0 ? HResult.S_FALSE : HResult.S_OK;
    }

    // Keys typed in the page stay in the page; nothing is an accelerator of this handler.
    int IPreviewHandler.TranslateAccelerator(nint msg) => HResult.S_FALSE;

    int IObjectWithSite.SetSite(nint site) => Guard(nameof(IObjectWithSite.SetSite), () =>
    {
        ReleaseSite();
        if (site != 0)
        {
            Marshal.AddRef(site);
            _site = site;
        }

        return HResult.S_OK;
    });

    int IObjectWithSite.GetSite(Guid* riid, nint* site)
    {
        if (site is null || riid is null)
        {
            return HResult.E_POINTER;
        }

        *site = 0;
        return _site == 0 ? HResult.E_FAIL : Marshal.QueryInterface(_site, in *riid, out *site);
    }

    int IOleWindow.GetWindow(nint* hwnd)
    {
        if (hwnd is null)
        {
            return HResult.E_INVALIDARG;
        }

        *hwnd = _session.Window;
        return *hwnd == 0 ? HResult.E_FAIL : HResult.S_OK;
    }

    int IOleWindow.ContextSensitiveHelp(int enterMode) => HResult.E_NOTIMPL;

    int IPreviewHandlerVisuals.SetBackgroundColor(uint color) => Guard(nameof(IPreviewHandlerVisuals.SetBackgroundColor), () =>
    {
        _session.SetBackground(color);
        return HResult.S_OK;
    });

    // The page's theme sets its own font and text colour (Folio's rendered view); Explorer's are not used.
    int IPreviewHandlerVisuals.SetFont(nint logFont) => HResult.S_OK;

    int IPreviewHandlerVisuals.SetTextColor(uint color) => HResult.S_OK;

    private void ReleaseSite()
    {
        nint site = _site;
        _site = 0;
        if (site != 0)
        {
            Marshal.Release(site);
        }
    }

    private int Guard(string method, Func<int> body)
    {
        try
        {
            return body();
        }
        catch (Exception e)
        {
            _log.LogError(e, "{Method} failed", method);
            return e.HResult < 0 ? e.HResult : HResult.E_FAIL;
        }
    }
}

/// <summary>The class object registered with COM: makes one <see cref="PreviewHandlerObject"/> per request.</summary>
[GeneratedComClass]
internal sealed unsafe partial class PreviewHandlerFactory(PreviewServices services, Action<object> created) : IClassFactory
{
    private static readonly StrategyBasedComWrappers Wrappers = new();

    int IClassFactory.CreateInstance(nint outer, Guid* riid, nint* instance)
    {
        if (instance is null || riid is null)
        {
            return HResult.E_POINTER;
        }

        *instance = 0;
        if (outer != 0)
        {
            return HResult.CLASS_E_NOAGGREGATION;
        }

        try
        {
            var handler = new PreviewHandlerObject(services);
            nint unknown = Wrappers.GetOrCreateComInterfaceForObject(handler, CreateComInterfaceFlags.None);
            try
            {
                int hr = Marshal.QueryInterface(unknown, in *riid, out *instance);
                if (hr >= 0)
                {
                    created(handler);
                }

                return hr;
            }
            finally
            {
                Marshal.Release(unknown);
            }
        }
        catch (Exception e)
        {
            services.Log.LogError(e, "CreateInstance failed");
            return HResult.E_FAIL;
        }
    }

    int IClassFactory.LockServer(int fLock) => HResult.S_OK;

    /// <summary>The factory's IUnknown, for <c>CoRegisterClassObject</c>. The caller releases it.</summary>
    public nint ToUnknown() => Wrappers.GetOrCreateComInterfaceForObject(this, CreateComInterfaceFlags.None);
}
