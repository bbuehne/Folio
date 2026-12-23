using System.Runtime.InteropServices;

namespace Folio.UiTests;

/// <summary>The Windows clipboard's Unicode text and HTML Format, through the Win32 API (the test project has no WPF or Windows Forms).</summary>
internal static partial class ClipboardText
{
    private const uint CfUnicodeText = 13;
    private const uint GmemMoveable = 0x0002;

    public static string? Get() => WithClipboard(() =>
    {
        if (!IsClipboardFormatAvailable(CfUnicodeText)) return null;
        nint handle = GetClipboardData(CfUnicodeText);
        if (handle == 0) return null;
        nint data = GlobalLock(handle);
        try
        {
            return data == 0 ? null : Marshal.PtrToStringUni(data);
        }
        finally
        {
            GlobalUnlock(handle);
        }
    });

    /// <summary>The raw bytes of the clipboard's "HTML Format" (CF_HTML), or null.</summary>
    public static byte[]? GetHtml() => WithClipboard(() =>
    {
        nint handle = GetClipboardData(RegisterClipboardFormat("HTML Format"));
        if (handle == 0) return null;
        nint data = GlobalLock(handle);
        try
        {
            if (data == 0) return null;
            byte[] bytes = new byte[checked((int)GlobalSize(handle))];
            Marshal.Copy(data, bytes, 0, bytes.Length);
            int end = Array.IndexOf(bytes, (byte)0); // readers stop at NUL; the block may be longer than the text
            return end < 0 ? bytes : bytes[..end];
        }
        finally
        {
            GlobalUnlock(handle);
        }
    });

    public static void Set(string text) => WithClipboard(() =>
    {
        if (!EmptyClipboard()) throw new InvalidOperationException($"EmptyClipboard failed ({Marshal.GetLastPInvokeError()}).");
        int bytes = (text.Length + 1) * 2;
        nint handle = GlobalAlloc(GmemMoveable, (nuint)bytes);
        if (handle == 0) throw new OutOfMemoryException("GlobalAlloc failed.");
        nint data = GlobalLock(handle);
        Marshal.Copy(text.ToCharArray(), 0, data, text.Length);
        Marshal.WriteInt16(data, text.Length * 2, 0);
        GlobalUnlock(handle);
        if (SetClipboardData(CfUnicodeText, handle) == 0)
        {
            GlobalFree(handle);
            throw new InvalidOperationException($"SetClipboardData failed ({Marshal.GetLastPInvokeError()}).");
        }

        return true;
    });

    /// <summary>Opens the clipboard (retrying while another program holds it, up to 5 s), runs <paramref name="body"/>, closes it.</summary>
    private static T WithClipboard<T>(Func<T> body)
    {
        DateTime until = DateTime.UtcNow.AddSeconds(5);
        while (!OpenClipboard(0))
        {
            if (DateTime.UtcNow > until) throw new TimeoutException("The clipboard stayed held by another program.");
            Thread.Sleep(50);
        }

        try
        {
            return body();
        }
        finally
        {
            CloseClipboard();
        }
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(nint owner);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EmptyClipboard();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsClipboardFormatAvailable(uint format);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial nint GetClipboardData(uint format);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial nint SetClipboardData(uint format, nint memory);

    [LibraryImport("user32.dll", EntryPoint = "RegisterClipboardFormatW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormat(string name);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nuint GlobalSize(nint memory);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint GlobalAlloc(uint flags, nuint bytes);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint GlobalFree(nint memory);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint GlobalLock(nint memory);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(nint memory);
}
