using System.Runtime.InteropServices;
using Folio.Core.Clipboard;

namespace Folio.App.Wpf.Services;

/// <summary>One clipboard format and the exact bytes to place for it (see <see cref="ClipboardEncoding"/>).</summary>
/// <param name="Format">A standard format id (CF_UNICODETEXT = 13) or one from <see cref="Win32ClipboardWriter.RegisterFormat"/>.</param>
/// <param name="Bytes">The block's content.</param>
internal sealed record ClipboardBlock(uint Format, byte[] Bytes);

/// <summary>
/// Writes the clipboard through Win32 (folio-264, ADR 0812 amendment). WPF's <c>Clipboard.SetDataObject</c> retries the OLE
/// set and flush 10 times, 100 ms apart, with <c>Thread.Sleep</c> on the calling (UI) thread while another program holds the
/// clipboard, which froze the window for about a second (measured, ADR 0812). Here one attempt is one open: a message-only
/// window of the calling thread opens the clipboard (a NULL owner would make <c>SetClipboardData</c> fail after
/// <c>EmptyClipboard</c>), empties it, places every format as a memory block and closes it, or fails at once with an
/// HRESULT that <see cref="ClipboardRetry"/> classifies; the waits between attempts are the caller's (asynchronous).
/// The blocks are rendered when placed (no delayed rendering), so, as after WPF's <c>OleFlushClipboard</c>, they stay on
/// the clipboard when the window, the thread or Folio is gone. No OLE is involved, so any thread will do.
/// </summary>
internal static partial class Win32ClipboardWriter
{
    /// <summary>CF_UNICODETEXT; Windows synthesizes CF_TEXT, CF_OEMTEXT and CF_LOCALE from it for readers that ask.</summary>
    public const uint UnicodeText = 13;

    private const nint HwndMessage = -3;
    private const uint GmemMoveable = 0x0002;
    private const int EFail = unchecked((int)0x80004005);

    /// <summary>
    /// Replaces the clipboard content with <paramref name="formats"/>, placed in the order given (the order readers see in
    /// <c>EnumClipboardFormats</c>, richest first). A clipboard held by another window is a failure attempt with
    /// HRESULT_FROM_WIN32(ERROR_ACCESS_DENIED) and is left untouched; a failure after the open (out of memory, a refused
    /// format) is a failure attempt with that code, and the clipboard may then hold only the formats placed before it.
    /// </summary>
    public static ClipboardAttempt<bool> Write(IReadOnlyList<ClipboardBlock> formats)
    {
        ArgumentNullException.ThrowIfNull(formats);
        nint window = CreateWindowExW(0, "STATIC", string.Empty, 0, 0, 0, 0, 0, HwndMessage, 0, 0, 0);
        if (window == 0)
        {
            return ClipboardAttempt<bool>.Failure(LastErrorHResult(EFail));
        }

        try
        {
            if (!OpenClipboard(window))
            {
                return ClipboardAttempt<bool>.Failure(LastErrorHResult(ClipboardRetry.AccessDenied));
            }

            try
            {
                if (!EmptyClipboard())
                {
                    return ClipboardAttempt<bool>.Failure(LastErrorHResult(EFail));
                }

                foreach (ClipboardBlock block in formats)
                {
                    int hresult = Place(block);
                    if (hresult < 0)
                    {
                        return ClipboardAttempt<bool>.Failure(hresult);
                    }
                }

                return ClipboardAttempt<bool>.Success(true);
            }
            finally
            {
                CloseClipboard();
            }
        }
        finally
        {
            // The blocks are owned by the system now; the owner window is only needed while the clipboard is open.
            DestroyWindow(window);
        }
    }

    /// <summary>The id of a registered clipboard format (for example "HTML Format"), or 0 when it cannot be registered.</summary>
    public static uint RegisterFormat(string name) => RegisterClipboardFormatW(name);

    /// <summary>Copies one block into a movable global allocation and hands it to the clipboard; 0 or a failure HRESULT.</summary>
    private static int Place(ClipboardBlock block)
    {
        if (block.Format == 0)
        {
            return EFail;
        }

        nint memory = GlobalAlloc(GmemMoveable, (nuint)Math.Max(block.Bytes.Length, 1));
        if (memory == 0)
        {
            return LastErrorHResult(EFail);
        }

        nint pointer = GlobalLock(memory);
        if (pointer == 0)
        {
            int locked = LastErrorHResult(EFail);
            GlobalFree(memory);
            return locked;
        }

        Marshal.Copy(block.Bytes, 0, pointer, block.Bytes.Length);
        GlobalUnlock(memory);
        if (SetClipboardData(block.Format, memory) == 0)
        {
            // Not taken: the memory is still ours.
            int refused = LastErrorHResult(EFail);
            GlobalFree(memory);
            return refused;
        }

        return 0;
    }

    private static int LastErrorHResult(int fallback)
    {
        // HRESULT_FROM_WIN32.
        int error = Marshal.GetLastPInvokeError();
        return error <= 0 ? fallback : unchecked((int)(0x80070000u | ((uint)error & 0xFFFFu)));
    }

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowExW(int exStyle, string className, string windowName, int style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint window);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(nint owner);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EmptyClipboard();

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial nint SetClipboardData(uint format, nint memory);

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormatW(string format);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint GlobalAlloc(uint flags, nuint bytes);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint GlobalLock(nint memory);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(nint memory);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint GlobalFree(nint memory);
}
