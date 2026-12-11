using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Folio.PreviewHandler.Interop;

// The COM interfaces of a preview handler (shobjidl_core.h, propsys.h, oleidl.h, unknwn.h), declared for .NET's
// source-generated COM (ComWrappers, no built-in COM interop). Every method keeps its HRESULT ([PreserveSig]): the
// implementations catch every exception themselves and choose the HRESULT, so nothing is ever thrown across COM.
// Method order is the vtable order of the Windows SDK headers; tests/Folio.PreviewHandler.Tests calls every method
// through the system's own proxies from another process, which would fail on a wrong slot.

/// <summary>A Win32 RECT.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Rect
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;

    public Rect(int left, int top, int right, int bottom)
    {
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
    }

    public readonly int Width => Math.Max(0, Right - Left);

    public readonly int Height => Math.Max(0, Bottom - Top);

    public override readonly string ToString() => $"({Left},{Top})-({Right},{Bottom})";
}

/// <summary>IClassFactory (unknwn.h).</summary>
[GeneratedComInterface]
[Guid("00000001-0000-0000-C000-000000000046")]
internal unsafe partial interface IClassFactory
{
    [PreserveSig]
    int CreateInstance(nint outer, Guid* riid, nint* instance);

    [PreserveSig]
    int LockServer(int fLock);
}

/// <summary>IPreviewHandler (shobjidl_core.h).</summary>
[GeneratedComInterface]
[Guid("8895b1c6-b41f-4c1c-a562-0d564250836f")]
internal unsafe partial interface IPreviewHandler
{
    [PreserveSig]
    int SetWindow(nint hwnd, Rect* rect);

    [PreserveSig]
    int SetRect(Rect* rect);

    [PreserveSig]
    int DoPreview();

    [PreserveSig]
    int Unload();

    [PreserveSig]
    int SetFocus();

    [PreserveSig]
    int QueryFocus(nint* hwnd);

    [PreserveSig]
    int TranslateAccelerator(nint msg);
}

/// <summary>IInitializeWithStream (propsys.h): the stream is an <c>IStream*</c>.</summary>
[GeneratedComInterface]
[Guid("b824b49d-22ac-4161-ac8a-9916e8fa3f7f")]
internal partial interface IInitializeWithStream
{
    [PreserveSig]
    int Initialize(nint stream, uint mode);
}

/// <summary>IInitializeWithFile (propsys.h).</summary>
[GeneratedComInterface]
[Guid("b7d14566-0509-4cce-a71f-0a554233bd9b")]
internal unsafe partial interface IInitializeWithFile
{
    [PreserveSig]
    int Initialize(char* path, uint mode);
}

/// <summary>IObjectWithSite (ocidl.h).</summary>
[GeneratedComInterface]
[Guid("FC4801A3-2BA9-11CF-A229-00AA003D7352")]
internal unsafe partial interface IObjectWithSite
{
    [PreserveSig]
    int SetSite(nint site);

    [PreserveSig]
    int GetSite(Guid* riid, nint* site);
}

/// <summary>IOleWindow (oleidl.h).</summary>
[GeneratedComInterface]
[Guid("00000114-0000-0000-C000-000000000046")]
internal unsafe partial interface IOleWindow
{
    [PreserveSig]
    int GetWindow(nint* hwnd);

    [PreserveSig]
    int ContextSensitiveHelp(int enterMode);
}

/// <summary>IPreviewHandlerVisuals (shobjidl_core.h): colours are COLORREF (0x00BBGGRR); the font is a LOGFONTW*.</summary>
[GeneratedComInterface]
[Guid("196bf9a5-b346-4ef0-aa1e-5dcdb76768b1")]
internal partial interface IPreviewHandlerVisuals
{
    [PreserveSig]
    int SetBackgroundColor(uint color);

    [PreserveSig]
    int SetFont(nint logFont);

    [PreserveSig]
    int SetTextColor(uint color);
}

/// <summary>HRESULTs the handler returns.</summary>
internal static class HResult
{
    public const int S_OK = 0;
    public const int S_FALSE = 1;
    public const int E_NOTIMPL = unchecked((int)0x80004001);
    public const int E_NOINTERFACE = unchecked((int)0x80004002);
    public const int E_POINTER = unchecked((int)0x80004003);
    public const int E_FAIL = unchecked((int)0x80004005);
    public const int E_UNEXPECTED = unchecked((int)0x8000FFFF);
    public const int E_INVALIDARG = unchecked((int)0x80070057);
    public const int CLASS_E_NOAGGREGATION = unchecked((int)0x80040110);

    /// <summary>HRESULT_FROM_WIN32(ERROR_ALREADY_INITIALIZED): the documented answer to a second Initialize.</summary>
    public const int AlreadyInitialized = unchecked((int)0x800704DF);
}
