using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Folio.PreviewHandler.Tests.Infrastructure;

/// <summary>
/// Stands in for Explorer's preview pane: a WPF window on its own STA dispatcher thread (it keeps pumping, as Explorer's
/// UI thread does), off-screen, not in the taskbar, never activated (WS_EX_NOACTIVATE), so tests never take focus from the
/// person at the machine. The handler's window becomes a child of <see cref="Hwnd"/>. <see cref="OpenLowIntegrity"/> puts
/// the same kind of window in a Low-integrity helper process instead, for a Low handler.
/// </summary>
internal sealed class PaneWindow : IDisposable
{
    private readonly Thread? _thread;
    private readonly Dispatcher? _dispatcher;
    private readonly Window? _window;
    private readonly Process? _process;

    private PaneWindow(Thread thread, Dispatcher dispatcher, Window window, nint hwnd)
    {
        _thread = thread;
        _dispatcher = dispatcher;
        _window = window;
        Hwnd = hwnd;
    }

    private PaneWindow(Process process, nint hwnd)
    {
        _process = process;
        Hwnd = hwnd;
    }

    /// <summary>
    /// Opens the pane in Folio.PreviewHandler.TestPane.exe started at Low integrity: what Explorer's Low preview host gives a
    /// handler as its parent (folio-4x5.18). A Low handler cannot create a child of this test process's (Medium) windows.
    /// </summary>
    public static PaneWindow OpenLowIntegrity(int width = 900, int height = 700)
    {
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        string exe = Path.Combine(AppContext.BaseDirectory, "Folio.PreviewHandler.TestPane.exe");
        Process process = LowIntegrity.Start(exe, [width.ToString(invariant), height.ToString(invariant), Environment.ProcessId.ToString(invariant)]);
        nint hwnd = 0;
        bool found = WaitUntil(() =>
        {
            for (nint candidate = FindWindowEx(0, 0, "FolioPreviewHandlerTestPane", null); candidate != 0; candidate = FindWindowEx(0, candidate, "FolioPreviewHandlerTestPane", null))
            {
                _ = GetWindowThreadProcessId(candidate, out uint pid);
                if (pid == (uint)process.Id)
                {
                    hwnd = candidate;
                    return true;
                }
            }

            return false;
        }, TimeSpan.FromSeconds(30));
        if (!found)
        {
            process.Kill();
            process.Dispose();
            throw new InvalidOperationException("The Low-integrity test pane did not open its window.");
        }

        return new PaneWindow(process, hwnd);
    }

    /// <summary>The Low-integrity pane process, or null for the in-process WPF pane.</summary>
    public Process? LowProcess => _process;

    public nint Hwnd { get; }

    /// <summary>Opens a window with a client area of <paramref name="width"/> by <paramref name="height"/> device pixels.</summary>
    public static PaneWindow Open(int width = 900, int height = 700)
    {
        var ready = new TaskCompletionSource<PaneWindow>();
        var thread = new Thread(() =>
        {
            try
            {
                var window = new Window
                {
                    WindowStyle = WindowStyle.None,
                    ResizeMode = ResizeMode.NoResize,
                    ShowActivated = false,
                    ShowInTaskbar = false,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = -32000,
                    Top = -32000,
                    Background = Brushes.Magenta, // anything the handler does not cover shows up in a capture
                    Title = "Folio preview handler test pane",
                };
                window.SourceInitialized += (_, _) =>
                {
                    nint handle = new WindowInteropHelper(window).Handle;
                    long style = GetWindowLongPtr(handle, -20).ToInt64();
                    SetWindowLongPtr(handle, -20, new IntPtr(style | 0x08000000 /* NOACTIVATE */ | 0x00000080 /* TOOLWINDOW */));
                };
                window.Show();
                nint hwnd = new WindowInteropHelper(window).Handle;
                SetWindowPos(hwnd, 0, -32000, -32000, width, height, 0x0010 /* NOACTIVATE */ | 0x0004 /* NOZORDER */);
                ready.SetResult(new PaneWindow(Thread.CurrentThread, Dispatcher.CurrentDispatcher, window, hwnd));
                Dispatcher.Run();
            }
            catch (Exception e)
            {
                ready.TrySetException(e);
            }
        })
        {
            IsBackground = true,
            Name = "Test preview pane",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
    }

    /// <summary>The handler's window (class FolioPreviewHandlerHost) under this pane, or 0.</summary>
    public nint HandlerWindow() => FindWindowEx(Hwnd, 0, "FolioPreviewHandlerHost", null);

    /// <summary>A property the handler sets on its window (<c>Folio.PreviewHandler.Rendered</c>, <c>.Fallback</c>).</summary>
    public static nint Property(nint window, string name) => window == 0 ? 0 : GetProp(window, name);

    /// <summary>Waits until <paramref name="condition"/> holds; false on timeout.</summary>
    public static bool WaitUntil(Func<bool> condition, TimeSpan timeout)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < timeout)
        {
            if (condition())
            {
                return true;
            }

            Thread.Sleep(50);
        }

        return condition();
    }

    /// <summary>The handler window's size in device pixels.</summary>
    public static (int Width, int Height) ClientSize(nint window)
    {
        GetClientRect(window, out RECT rect);
        return (rect.Right - rect.Left, rect.Bottom - rect.Top);
    }

    /// <summary>The pane's pixels now (PrintWindow with PW_RENDERFULLCONTENT: child windows of other processes included).</summary>
    public BitmapSource Capture()
    {
        GetWindowRect(Hwnd, out RECT rect);
        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;
        nint screen = GetDC(0);
        nint memory = CreateCompatibleDC(screen);
        nint bitmap = CreateCompatibleBitmap(screen, width, height);
        nint old = SelectObject(memory, bitmap);
        try
        {
            if (!PrintWindow(Hwnd, memory, 2))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "PrintWindow failed.");
            }

            BitmapSource source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally
        {
            SelectObject(memory, old);
            DeleteObject(bitmap);
            DeleteDC(memory);
            _ = ReleaseDC(0, screen);
        }
    }

    /// <summary>The colour at (<paramref name="x"/>, <paramref name="y"/>) of a capture.</summary>
    public static Color PixelAt(BitmapSource image, int x, int y)
    {
        var converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        byte[] pixel = new byte[4];
        converted.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return Color.FromArgb(255, pixel[2], pixel[1], pixel[0]);
    }

    /// <summary>Distinct colours in a capture (to tell a drawn document from a blank pane).</summary>
    public static int DistinctColours(BitmapSource image)
    {
        var converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        int stride = converted.PixelWidth * 4;
        byte[] pixels = new byte[stride * converted.PixelHeight];
        converted.CopyPixels(pixels, stride, 0);
        var colours = new HashSet<int>();
        for (int i = 0; i < pixels.Length; i += 4)
        {
            colours.Add(pixels[i] | (pixels[i + 1] << 8) | (pixels[i + 2] << 16));
        }

        return colours.Count;
    }

    public static void SavePng(BitmapSource image, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    public void Dispose()
    {
        if (_process is not null)
        {
            // Only the pane process this test started.
            try
            {
                _process.Kill();
                _process.WaitForExit(10_000);
            }
            catch (InvalidOperationException)
            {
                // already gone
            }

            _process.Dispose();
            return;
        }

        _dispatcher!.Invoke(() =>
        {
            _window!.Close();
            _dispatcher.InvokeShutdown();
        });
        _thread!.Join(TimeSpan.FromSeconds(10));
    }

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindowEx(nint parent, nint after, string className, string? title);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetPropW")]
    private static extern nint GetProp(nint hwnd, string name);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(nint hwnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hwnd, out RECT rect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PrintWindow(nint hwnd, nint hdc, uint flags);

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint hwnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint hwnd, nint hdc);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleDC(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleBitmap(nint hdc, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint hdc, nint obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(nint hdc);
}
