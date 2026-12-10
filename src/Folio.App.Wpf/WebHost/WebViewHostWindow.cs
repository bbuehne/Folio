using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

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
    private const uint GaRoot = 2;
    private const uint GwChild = 5;

    private readonly TaskCompletionSource<nint> _built = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private HwndSource? _root;

    /// <summary>Completes with the window handle once WPF has built it (the element is in a window).</summary>
    public Task<nint> Built => _built.Task;

    /// <summary>The client size in device pixels changed. Raised on the UI thread.</summary>
    public event Action<int, int>? PixelSizeChanged;

    /// <summary>The top-level window moved. Raised on the UI thread.</summary>
    public event Action? RootMoved;

    /// <summary>WPF gave this element keyboard focus. Raised on the UI thread.</summary>
    public event Action? FocusEntered;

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

        return base.WndProc(hwnd, msg, wParam, lParam, ref handled);
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        if (ReferenceEquals(e.NewFocus, this)) FocusEntered?.Invoke();
    }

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
