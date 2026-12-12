using System.Runtime.InteropServices;
using Folio.Core.Clipboard;

namespace Folio.App.Wpf.Services;

/// <summary>
/// Reads the clipboard through Win32 (folio-9om, ADR 0812). WPF's <c>Clipboard.GetText</c>, <c>ContainsImage</c> and
/// <c>GetData</c> retry only the OLE open; when the read that follows finds the clipboard held (Windows clipboard history
/// opens it right after every change) they answer "" or null instead of failing, so "busy" cannot be told from "empty".
/// Here <c>OpenClipboard</c> either succeeds, and every format is read under that one open, or fails with an HRESULT that
/// <see cref="ClipboardRetry"/> can classify. Works on any thread.
/// </summary>
internal static partial class Win32ClipboardReader
{
    /// <summary>CF_UNICODETEXT.</summary>
    public const uint UnicodeText = 13;

    /// <summary>CF_DIB: a BITMAPINFO followed by the pixels; Windows synthesizes it from CF_BITMAP and CF_DIBV5.</summary>
    public const uint Dib = 8;

    private const int EFail = unchecked((int)0x80004005);

    /// <summary>
    /// Opens the clipboard, runs <paramref name="read"/> while it is open, and closes it. A failed open is a failure
    /// attempt with HRESULT_FROM_WIN32 of the last error (ERROR_ACCESS_DENIED while another window has it open).
    /// <paramref name="read"/> returns a failure attempt for a read error and must not block.
    /// </summary>
    public static ClipboardAttempt<T> Open<T>(Func<ClipboardAttempt<T>> read)
    {
        if (!OpenClipboard(0))
        {
            return ClipboardAttempt<T>.Failure(LastErrorHResult(ClipboardRetry.AccessDenied));
        }

        try
        {
            return read();
        }
        finally
        {
            CloseClipboard();
        }
    }

    /// <summary>The id of a registered clipboard format (for example "PNG"), or 0 when it cannot be registered.</summary>
    public static uint RegisterFormat(string name) => RegisterClipboardFormatW(name);

    /// <summary>True when the open clipboard offers <paramref name="format"/>.</summary>
    public static bool Has(uint format) => format != 0 && IsClipboardFormatAvailable(format);

    /// <summary>
    /// The bytes of <paramref name="format"/> on the open clipboard (the whole global block, which may be padded past the
    /// data), or a failure attempt when it is offered but cannot be fetched. Call inside <see cref="Open{T}"/>.
    /// </summary>
    public static ClipboardAttempt<byte[]> ReadBytes(uint format)
    {
        nint handle = GetClipboardData(format);
        if (handle == 0)
        {
            return ClipboardAttempt<byte[]>.Failure(LastErrorHResult(EFail));
        }

        nint pointer = GlobalLock(handle);
        if (pointer == 0)
        {
            return ClipboardAttempt<byte[]>.Failure(LastErrorHResult(EFail));
        }

        try
        {
            nuint size = GlobalSize(handle);
            if (size > int.MaxValue)
            {
                return ClipboardAttempt<byte[]>.Failure(EFail);
            }

            var bytes = new byte[(int)size];
            Marshal.Copy(pointer, bytes, 0, bytes.Length);
            return ClipboardAttempt<byte[]>.Success(bytes);
        }
        finally
        {
            GlobalUnlock(handle);
        }
    }

    private static int LastErrorHResult(int fallback)
    {
        // HRESULT_FROM_WIN32.
        int error = Marshal.GetLastPInvokeError();
        return error <= 0 ? fallback : unchecked((int)(0x80070000u | ((uint)error & 0xFFFFu)));
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(nint owner);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsClipboardFormatAvailable(uint format);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial nint GetClipboardData(uint format);

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormatW(string format);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint GlobalLock(nint handle);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(nint handle);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nuint GlobalSize(nint handle);
}
