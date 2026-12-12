using System.Runtime.InteropServices;
using System.Text;

namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>
/// Captures another thread's call stack as "module+offset" frames (x64 only), for stall attribution
/// (folio-72m.29): suspend, read the context, unwind with <c>RtlLookupFunctionEntry</c> and
/// <c>RtlVirtualUnwind</c> (which also covers JIT-compiled code through the runtime's registered
/// function tables), resume, then name the frames. Frames in ReadyToRun framework assemblies resolve to
/// their DLL; JIT-compiled code has no module and shows as "jit". Diagnostic only: call it while the
/// target is blocked in a kernel wait, never while it may hold a loader or code-heap lock.
/// </summary>
internal sealed class NativeStack : IDisposable
{
    private const int ContextSize = 0x4D0;
    private const int ContextFlagsOffset = 0x30;
    private const int RspOffset = 0x98;
    private const int RipOffset = 0xF8;
    private const uint ContextFull = 0x10000B; // CONTEXT_AMD64 | CONTROL | INTEGER | FLOATING_POINT
    private const uint ThreadAccess = 0x0002 | 0x0008 | 0x0010 | 0x0040; // SUSPEND_RESUME | GET_CONTEXT | QUERY_INFORMATION | SET_INFORMATION
    private const int MaxFrames = 48;

    private readonly IntPtr _thread;
    private readonly IntPtr _allocation;
    private readonly IntPtr _context;
    private readonly ulong[] _frames = new ulong[MaxFrames];

    public NativeStack(uint threadId)
    {
        _thread = OpenThread(ThreadAccess, false, threadId);
        _allocation = Marshal.AllocHGlobal(ContextSize + 16);
        _context = (IntPtr)((_allocation.ToInt64() + 15) & ~15L);
        // Warm up the unwinder and these P/Invoke stubs on this thread, so the walk below neither
        // JIT-compiles nor allocates while the target is suspended.
        RtlCaptureContext(_context);
        Walk();
    }

    /// <summary>Returns the target's frames, innermost first, or a reason it could not.</summary>
    public string Capture() => Capture(_thread);

    /// <summary>Captures another thread of this process (opened for the call).</summary>
    public string CaptureOther(uint threadId)
    {
        IntPtr thread = OpenThread(ThreadAccess, false, threadId);
        if (thread == IntPtr.Zero) return "no thread handle";
        try
        {
            return Capture(thread);
        }
        finally
        {
            CloseHandle(thread);
        }
    }

    private string Capture(IntPtr thread)
    {
        if (thread == IntPtr.Zero) return "no thread handle";
        if (SuspendThread(thread) == uint.MaxValue) return "SuspendThread failed";
        int count;
        try
        {
            for (int i = 0; i < ContextSize; i += 8) Marshal.WriteInt64(_context, i, 0);
            Marshal.WriteInt32(_context, ContextFlagsOffset, unchecked((int)ContextFull));
            if (!GetThreadContext(thread, _context)) return "GetThreadContext failed";
            count = Walk();
        }
        finally
        {
            ResumeThread(thread);
        }

        var sb = new StringBuilder();
        if (count > 0)
        {
            // folio-8gx.11: a thread in a kernel wait whose instruction pointer is in ordinary code (not a system call stub)
            // entered the kernel on a page fault at that instruction. Whether the page is in the process's working set at
            // this moment tells a page fault in progress from a stack captured just after one.
            sb.Append(IsResident(_frames[0]) ? "(ip page resident) " : "(ip page NOT resident: page fault in progress) ");
        }

        for (int i = 0; i < count; i++)
        {
            if (i > 0) sb.Append(" < ");
            sb.Append(Name(_frames[i]));
        }

        return sb.ToString();
    }

    /// <summary>Whether the page holding <paramref name="address"/> is valid in this process's working set (QueryWorkingSetEx).</summary>
    public static bool IsResident(ulong address)
    {
        ulong[] info = [address, 0]; // PSAPI_WORKING_SET_EX_INFORMATION { VirtualAddress, VirtualAttributes }
        if (!QueryWorkingSetEx(GetCurrentProcess(), info, 16)) return true; // unknown: claim nothing
        return (info[1] & 1) != 0; // VirtualAttributes.Valid
    }

    private int Walk()
    {
        int count = 0;
        while (count < MaxFrames)
        {
            ulong rip = (ulong)Marshal.ReadInt64(_context, RipOffset);
            if (rip == 0) break;
            _frames[count++] = rip;
            IntPtr entry = RtlLookupFunctionEntry(rip, out ulong imageBase, IntPtr.Zero);
            if (entry == IntPtr.Zero)
            {
                // Leaf function: the return address is on top of the stack.
                long rsp = Marshal.ReadInt64(_context, RspOffset);
                Marshal.WriteInt64(_context, RipOffset, Marshal.ReadInt64((IntPtr)rsp));
                Marshal.WriteInt64(_context, RspOffset, rsp + 8);
            }
            else
            {
                RtlVirtualUnwind(0, imageBase, rip, entry, _context, out _, out _, IntPtr.Zero);
            }
        }

        return count;
    }
    private static string Name(ulong address)
    {
        // GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | UNCHANGED_REFCOUNT
        if (!GetModuleHandleExW(0x4 | 0x2, (IntPtr)(long)address, out IntPtr module))
        {
            return JitMethodMap.Find(address) ?? $"jit 0x{address:X}";
        }

        var path = new StringBuilder(260);
        _ = GetModuleFileNameW(module, path, path.Capacity);
        return $"{Path.GetFileName(path.ToString())}+0x{address - (ulong)module.ToInt64():X}";
    }

    public void Dispose()
    {
        if (_thread != IntPtr.Zero) CloseHandle(_thread);
        Marshal.FreeHGlobal(_allocation);
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenThread(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint threadId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint SuspendThread(IntPtr thread);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint ResumeThread(IntPtr thread);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetThreadContext(IntPtr thread, IntPtr context);

    [DllImport("kernel32.dll")]
    private static extern void RtlCaptureContext(IntPtr context);

    [DllImport("ntdll.dll")]
    private static extern IntPtr RtlLookupFunctionEntry(ulong controlPc, out ulong imageBase, IntPtr historyTable);

    [DllImport("ntdll.dll")]
    private static extern IntPtr RtlVirtualUnwind(
        uint handlerType, ulong imageBase, ulong controlPc, IntPtr functionEntry, IntPtr context,
        out IntPtr handlerData, out ulong establisherFrame, IntPtr contextPointers);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetModuleHandleExW(uint flags, IntPtr address, out IntPtr module);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetModuleFileNameW(IntPtr module, StringBuilder name, int size);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", EntryPoint = "K32QueryWorkingSetEx")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryWorkingSetEx(IntPtr process, [In, Out] ulong[] info, int size);
}
