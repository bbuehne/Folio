using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// The UI-thread child window a WebView2 controller on the WebView2 thread is parented to (ADR 0135). A plain
/// <c>WS_CHILD | WS_CLIPCHILDREN</c> window owned by the UI thread: WPF sizes, shows and hides it like any
/// <see cref="HwndHost"/>; the browser's window is its child, and the controller's own synchronous window calls run
/// on the WebView2 thread. Reports its client size in device pixels and moves of its top-level window, so the owner
/// can update the controller's bounds and call <c>NotifyParentWindowPositionChanged</c>.
/// </summary>
internal sealed partial class WebViewHostWindow : HwndHost
{
    private const int WsChild = 0x40000000;
    private const int WsVisible = 0x10000000;
    private const int WsClipChildren = 0x02000000;
    private const int WsClipSiblings = 0x04000000;
    private const int WmSize = 0x0005;
    private const int WmMove = 0x0003;
    private const int WmWindowPosChanged = 0x0047;
    private const int WmSetFocus = 0x0007;
    private const int WmChar = 0x0102;
    private const int WmParentNotify = 0x0210;
    private const uint GaRoot = 2;
    private const uint GwChild = 5;

    private readonly TaskCompletionSource<nint> _built = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private HwndSource? _root;
    private long _pointerDowns;
    private bool _tabbingIn;

    /// <summary>Completes with the window handle once WPF has built it (the element is in a window).</summary>
    public Task<nint> Built => _built.Task;

    /// <summary>The client size in device pixels changed. Raised on the UI thread.</summary>
    public event Action<int, int>? PixelSizeChanged;

    /// <summary>The top-level window moved. Raised on the UI thread.</summary>
    public event Action? RootMoved;

    /// <summary>
    /// WPF gave this element keyboard focus, Win32 focus landed on this window itself (<c>WM_SETFOCUS</c>, as when
    /// focus is restored to it on reactivation of its top-level window), or Tab navigation entered it. Raised on the UI
    /// thread. The window takes no input itself, so the owner passes focus on to the browser with
    /// <c>MoveFocus(reason)</c>: <see cref="CoreWebView2MoveFocusReason.Programmatic"/> (the page element that had the
    /// keyboard last, ADR 0136) except for Tab and Shift+Tab, which give <see cref="CoreWebView2MoveFocusReason.Next"/>
    /// (the page's first element) and <see cref="CoreWebView2MoveFocusReason.Previous"/> (its last; ADR 0821 addendum,
    /// folio-hi5).
    /// </summary>
    public event Action<CoreWebView2MoveFocusReason>? FocusEntered;

    /// <summary>
    /// A character arrived at this window itself: it was typed after the window got the focus and before the browser took it over. The
    /// browser never sees it (ADR 0887). A UTF-16 code unit; raised on the UI thread.
    /// </summary>
    public event Action<char>? CharArrived;

    /// <summary>
    /// Mouse-button presses over the browser's windows (<c>WM_PARENTNOTIFY</c>, which the ancestors of the clicked
    /// window receive). Any thread; the key router reads it to tell Alt+click from a lone Alt (ADR 0136).
    /// </summary>
    public long PointerDowns => Interlocked.Read(ref _pointerDowns);

    /// <summary>True while the window has a child window (the browser's), which belongs to another process.</summary>
    public bool HasChildWindow => Handle != 0 && GetWindow(Handle, GwChild) != 0;

    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        nint hwnd = CreateWindowExW(0, "Static", "", WsChild | WsVisible | WsClipChildren | WsClipSiblings, 0, 0, 0, 0, hwndParent.Handle, 0, 0, 0);
        if (hwnd == 0) throw new InvalidOperationException($"Creating the WebView2 host window failed (error {Marshal.GetLastPInvokeError()}).");
        _root = HwndSource.FromHwnd(GetAncestor(hwndParent.Handle, GaRoot));
        _root?.AddHook(RootHook);
        _built.TrySetResult(hwnd);
        return new HandleRef(this, hwnd);
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        _root?.RemoveHook(RootHook);
        _root = null;
        DestroyWindow(hwnd.Handle);
    }

    protected override nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WmSize)
        {
            long size = lParam;
            PixelSizeChanged?.Invoke((int)(size & 0xFFFF), (int)((size >> 16) & 0xFFFF));
        }
        else if (msg == WmSetFocus)
        {
            // The WPF WebView2 control did the same in its WndProc (WebView2.WndProc, SDK 1.0.4370.26). This window
            // holding Win32 focus means typing goes nowhere (folio-72m.36).
            if (!_tabbingIn) FocusEntered?.Invoke(CoreWebView2MoveFocusReason.Programmatic);
        }
        else if (msg == WmChar)
        {
            CharArrived?.Invoke((char)wParam);
        }
        else if (msg == WmParentNotify && IsButtonDown((int)(wParam & 0xFFFF)))
        {
            Interlocked.Increment(ref _pointerDowns);
        }

        return base.WndProc(hwnd, msg, wParam, lParam, ref handled);
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        if (ReferenceEquals(e.NewFocus, this) && !_tabbingIn) FocusEntered?.Invoke(CoreWebView2MoveFocusReason.Programmatic);
    }

    /// <summary>
    /// Tab, Shift+Tab or an arrow key reached this element. WPF only enters an <see cref="HwndHost"/> whose <c>TabInto</c>
    /// returns true. The base returns false, so WPF went on to the next element, and Tab from the tab header skipped the page and
    /// reached the status bar (CI run 49069739111, folio-1nw). The element takes WPF focus, and the owner passes focus to the
    /// browser with the reason <see cref="TabIntoReason"/> gives: the page's first element for Tab, its last for Shift+Tab, as a
    /// browser does (folio-hi5). The <see cref="FocusEntered"/> that taking WPF focus would raise (Programmatic) is held back,
    /// so it cannot follow the Next or Previous on the WebView2 thread and put focus back on the last-focused element.
    /// </summary>
    protected override bool TabIntoCore(TraversalRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _tabbingIn = true;
        try
        {
            if (!IsKeyboardFocused) Focus();
        }
        finally
        {
            _tabbingIn = false;
        }

        FocusEntered?.Invoke(TabIntoReason(request.FocusNavigationDirection));
        return true;
    }

    /// <summary>
    /// The <c>MoveFocus</c> reason for a <c>TabInto</c> request (folio-hi5). WPF's <c>KeyboardNavigation</c> does not pass
    /// Tab's own direction to an <see cref="IKeyboardInputSink"/>: it calls <c>TabInto(First)</c> for Next or First and
    /// <c>TabInto(Last)</c> for Previous or Last, and passes an arrow-key direction (Left, Right, Up, Down) as it is, with
    /// <c>Wrapped</c> set. So First and Next mean "Tab came in from before" (the page's first element, as
    /// <see cref="CoreWebView2MoveFocusReason.Next"/> gives), Last and Previous "Shift+Tab came in from after" (its last,
    /// <see cref="CoreWebView2MoveFocusReason.Previous"/>), and an arrow key keeps
    /// <see cref="CoreWebView2MoveFocusReason.Programmatic"/> (the element that had the keyboard last, ADR 0136).
    /// </summary>
    internal static CoreWebView2MoveFocusReason TabIntoReason(FocusNavigationDirection direction) => direction switch
    {
        FocusNavigationDirection.First or FocusNavigationDirection.Next => CoreWebView2MoveFocusReason.Next,
        FocusNavigationDirection.Last or FocusNavigationDirection.Previous => CoreWebView2MoveFocusReason.Previous,
        _ => CoreWebView2MoveFocusReason.Programmatic,
    };

    /// <summary>WM_LBUTTONDOWN, WM_RBUTTONDOWN, WM_MBUTTONDOWN, WM_XBUTTONDOWN, WM_POINTERDOWN.</summary>
    internal static bool IsButtonDown(int message) => message is 0x0201 or 0x0204 or 0x0207 or 0x020B or 0x0246;

    private nint RootHook(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg is WmMove or WmWindowPosChanged) RootMoved?.Invoke();
        return 0;
    }

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint CreateWindowExW(int exStyle, string className, string windowName, int style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    private static partial nint GetAncestor(nint hwnd, uint flags);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint hwnd, uint command);
}
