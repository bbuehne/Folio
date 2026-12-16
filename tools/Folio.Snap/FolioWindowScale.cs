using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Folio.Snap;

/// <summary>
/// The display scale (device pixels per DIP) of Folio's windows, for the blank check of owned-window captures (folio-fwz): it says
/// how many rows of the image are the title bar. Read with <c>GetDpiForWindow</c> from the first visible top-level window of the
/// process; Folio's windows are per-monitor DPI aware and all open on the test monitor (FOLIO_TEST_MONITOR), so any one of them has
/// the monitor's scale. Null when no window is found (the check then leaves out the top third of the image instead).
/// </summary>
internal static unsafe partial class FolioWindowScale
{
    public static double? Of(int processId)
    {
        var search = new Search((uint)processId);
        GCHandle handle = GCHandle.Alloc(search);
        try
        {
            _ = EnumWindows(&Visit, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }

        return search.Dpi is > 0 and var dpi ? dpi / 96.0 : null;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Visit(nint hwnd, nint context)
    {
        var search = (Search)GCHandle.FromIntPtr(context).Target!;
        _ = GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid != search.ProcessId || IsWindowVisible(hwnd) == 0)
        {
            return 1; // keep going
        }

        search.Dpi = GetDpiForWindow(hwnd);
        return search.Dpi > 0 ? 0 : 1;
    }

    private sealed class Search(uint processId)
    {
        public uint ProcessId { get; } = processId;

        public uint Dpi { get; set; }
    }

    [LibraryImport("user32.dll")]
    private static partial int EnumWindows(delegate* unmanaged[Stdcall]<nint, nint, int> callback, nint context);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint hwnd, out uint processId);

    [LibraryImport("user32.dll")]
    private static partial int IsWindowVisible(nint hwnd);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint hwnd);
}
