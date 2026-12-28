using System.Runtime.InteropServices;
using System.Text;

namespace Folio.App.Maui.WebHost;

/// <summary>Messages to Objective-C objects that the bindings do not have, and the system calls beside them.</summary>
internal static partial class Messages
{
    private const string ObjC = "/usr/lib/libobjc.dylib";
    private const int Sigkill = 9;

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    public static partial nint Send(nint target, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    public static partial int SendInt32(nint target, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    public static partial void SendPointer(nint target, nint selector, nint value);

    /// <summary>
    /// Ends the process of a page at once. False when the number belongs to anything else: the page's own process may be gone, and macOS gives
    /// numbers out again. Any thread.
    /// </summary>
    public static bool EndPageProcess(int id) => id > 1 && IsPageProcess(id) && Kill(id, Sigkill) == 0;

    private static bool IsPageProcess(int id)
    {
        Span<byte> path = stackalloc byte[4096]; // PROC_PIDPATHINFO_MAXSIZE
        int length = ProcessPath(id, path, (uint)path.Length);
        return length > 0 && Path.GetFileName(Encoding.UTF8.GetString(path[..length])).StartsWith("com.apple.WebKit.WebContent", StringComparison.Ordinal);
    }

    [LibraryImport("libc", EntryPoint = "proc_pidpath")]
    private static partial int ProcessPath(int id, Span<byte> buffer, uint size);

    [LibraryImport("libc", EntryPoint = "kill")]
    private static partial int Kill(int id, int signal);
}
