using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Folio.PreviewHandler.TestPane;

/// <summary>
/// <c>Folio.PreviewHandler.TestPane.exe &lt;width&gt; &lt;height&gt; &lt;owner pid&gt;</c>: one top-level window of class
/// <see cref="ClassName"/> at (-32000, -32000), never activated, not in the taskbar, painted magenta (anything a preview does
/// not cover shows up in a capture). Exits when the window is closed or the owner process (the test) ends.
/// </summary>
internal static unsafe class Program
{
    public const string ClassName = "FolioPreviewHandlerTestPane";

    private const uint WS_POPUP = 0x80000000;
    private const uint WS_CLIPCHILDREN = 0x02000000;
    private const uint WS_EX_NOACTIVATE = 0x08000000;
    private const uint WS_EX_TOOLWINDOW = 0x00000080;
    private const int SW_SHOWNOACTIVATE = 4;
    private const uint WM_DESTROY = 0x0002;
    private const uint WM_TIMER = 0x0113;

    private static Process? s_owner;

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length != 3)
        {
            return 2;
        }

        int width = int.Parse(args[0], CultureInfo.InvariantCulture);
        int height = int.Parse(args[1], CultureInfo.InvariantCulture);
        try
        {
            s_owner = Process.GetProcessById(int.Parse(args[2], CultureInfo.InvariantCulture));
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            s_owner = null; // the test kills this process when it is done anyway
        }

        nint module = GetModuleHandleW(null);
        fixed (char* name = ClassName)
        {
            var windowClass = new WndClassEx
            {
                cbSize = (uint)sizeof(WndClassEx),
                lpfnWndProc = &WindowProc,
                hInstance = module,
                hbrBackground = CreateSolidBrush(0x00FF00FF), // magenta (COLORREF is 0x00BBGGRR)
                lpszClassName = name,
            };
            if (RegisterClassExW(&windowClass) == 0)
            {
                return 3;
            }

            nint hwnd = CreateWindowExW(WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW, name, name, WS_POPUP | WS_CLIPCHILDREN, -32000, -32000, width, height, 0, 0, module, 0);
            if (hwnd == 0)
            {
                return 4;
            }

            ShowWindow(hwnd, SW_SHOWNOACTIVATE);
            SetTimer(hwnd, 1, 500, 0);
            Msg msg;
            while (GetMessageW(&msg, 0, 0, 0) > 0)
            {
                TranslateMessage(&msg);
                DispatchMessageW(&msg);
            }
        }

        return 0;
    }

    private static bool OwnerExited()
    {
        try
        {
            return s_owner is { HasExited: true };
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    [UnmanagedCallersOnly]
    private static nint WindowProc(nint hwnd, uint message, nint wParam, nint lParam)
    {
        if (message == WM_TIMER && OwnerExited())
        {
            DestroyWindow(hwnd);
            return 0;
        }

        if (message == WM_DESTROY)
        {
            PostQuitMessage(0);
            return 0;
        }

        return DefWindowProcW(hwnd, message, wParam, lParam);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WndClassEx
    {
        public uint cbSize;
        public uint style;
        public delegate* unmanaged<nint, uint, nint, nint, nint> lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public nint hInstance;
        public nint hIcon;
        public nint hCursor;
        public nint hbrBackground;
        public char* lpszMenuName;
        public char* lpszClassName;
        public nint hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public nint hwnd;
        public uint message;
        public nint wParam;
        public nint lParam;
        public uint time;
        public int x;
        public int y;
        public uint lPrivate;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string? name);

    [DllImport("user32.dll")]
    private static extern ushort RegisterClassExW(WndClassEx* windowClass);

    [DllImport("user32.dll")]
    private static extern nint CreateWindowExW(uint exStyle, char* className, char* title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hwnd, int command);

    [DllImport("user32.dll")]
    private static extern nuint SetTimer(nint hwnd, nuint id, uint elapse, nint callback);

    [DllImport("user32.dll")]
    private static extern int GetMessageW(Msg* msg, nint hwnd, uint min, uint max);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(Msg* msg);

    [DllImport("user32.dll")]
    private static extern nint DispatchMessageW(Msg* msg);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(nint hwnd);

    [DllImport("user32.dll")]
    private static extern void PostQuitMessage(int exitCode);

    [DllImport("user32.dll")]
    private static extern nint DefWindowProcW(nint hwnd, uint message, nint wParam, nint lParam);

    [DllImport("gdi32.dll")]
    private static extern nint CreateSolidBrush(uint color);
}
