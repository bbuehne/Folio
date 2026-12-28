using System.Runtime.InteropServices;

namespace Folio.App.Maui.WebHost;

/// <summary>Messages to Objective-C objects that the bindings do not have, and the one system call beside them.</summary>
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

    /// <summary>Ends a process at once. Any thread.</summary>
    public static bool EndProcess(int id) => id > 1 && Kill(id, Sigkill) == 0;

    [LibraryImport("libc", EntryPoint = "kill")]
    private static partial int Kill(int id, int signal);
}
