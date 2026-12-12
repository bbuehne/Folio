using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// Holds the clipboard open from another thread the way another program does: through its own window (a message-only
/// window), not <c>OpenClipboard(NULL)</c>. Measured on Windows 11 (2026-12-12, folio-9om): a holder that opened with a
/// NULL owner does NOT stop another <c>OpenClipboard(NULL)</c>, in the same process or another one, so the first version
/// of the read tests held nothing (CI: no exception in 9 ms); a holder with a window makes every other open fail with
/// ERROR_ACCESS_DENIED, from this process or another, which is what Folio meets when clipboard history holds it.
/// Shared by the real-clipboard read and write tests (folio-9om, folio-264).
/// </summary>
internal sealed class ClipboardHolder : IDisposable
{
    private const nint HwndMessage = -3;

    private readonly ManualResetEventSlim _opened = new();
    private readonly Stopwatch _clock;
    private readonly Thread _thread;
    private Exception? _failure;

    public ClipboardHolder(TimeSpan hold, Stopwatch clock)
    {
        _clock = clock;
        _thread = new Thread(() => Run(hold)) { IsBackground = true, Name = "clipboard holder" };
        _thread.Start();
        if (!_opened.Wait(TimeSpan.FromSeconds(5)) || _failure is not null)
        {
            throw new InvalidOperationException("The test could not open the clipboard to hold it.", _failure);
        }
    }

    /// <summary>When (on the shared clock) the holder began closing the clipboard; nobody else could open it before.</summary>
    public TimeSpan ClosingAt { get; private set; } = TimeSpan.MaxValue;

    /// <summary>Precondition: an <c>OpenClipboard(NULL)</c>, as Folio's reader does it, really fails now.</summary>
    public static void AssertClipboardIsHeld()
    {
        if (OpenClipboard(0))
        {
            CloseClipboard();
            Assert.Fail("The clipboard was meant to be held by the test's holder, but this thread could open it.");
        }

        Assert.Equal(5, Marshal.GetLastPInvokeError()); // ERROR_ACCESS_DENIED
    }

    private void Run(TimeSpan hold)
    {
        nint window = CreateWindowExW(0, "STATIC", string.Empty, 0, 0, 0, 0, 0, HwndMessage, 0, 0, 0);
        try
        {
            if (window == 0)
            {
                throw new InvalidOperationException($"CreateWindowEx failed: {Marshal.GetLastPInvokeError()}");
            }

            bool open = false;
            for (int i = 0; i < 100 && !(open = OpenClipboard(window)); i++)
            {
                Thread.Sleep(10);
            }

            if (!open)
            {
                throw new InvalidOperationException($"OpenClipboard failed: {Marshal.GetLastPInvokeError()}");
            }

            _opened.Set();
            Thread.Sleep(hold);
            ClosingAt = _clock.Elapsed;
            CloseClipboard();
        }
        catch (Exception e)
        {
            _failure = e;
            _opened.Set();
        }
        finally
        {
            if (window != 0)
            {
                DestroyWindow(window);
            }
        }
    }

    /// <summary>Waits for the holder to release the clipboard and rethrows its failure.</summary>
    public void Dispose()
    {
        _thread.Join(TimeSpan.FromSeconds(10));
        _opened.Dispose();
        if (_failure is not null)
        {
            throw new InvalidOperationException("The clipboard holder failed.", _failure);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(nint owner);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowExW(int exStyle, string className, string windowName, int style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint window);
}
