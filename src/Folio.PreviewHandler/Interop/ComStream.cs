using System.Runtime.InteropServices;

namespace Folio.PreviewHandler.Interop;

/// <summary>
/// Reads an <c>IStream</c> through its vtable (ISequentialStream::Read is slot 3, IStream::Stat slot 12; objidl.h).
/// Never writes, seeks or commits: the preview handler only ever reads the stream Explorer gives it.
/// </summary>
internal static unsafe class ComStream
{
    public static readonly Guid IID_IStream = new("0000000c-0000-0000-C000-000000000046");

    private const uint STATFLAG_NONAME = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct StatStg
    {
        public nint Name;
        public uint Type;
        public ulong Size;
        public long Modified;
        public long Created;
        public long Accessed;
        public uint Mode;
        public uint LocksSupported;
        public Guid Clsid;
        public uint StateBits;
        public uint Reserved;
    }

    /// <summary>The stream's size from <c>Stat</c>, or null when the stream does not say.</summary>
    public static long? Size(nint stream)
    {
        StatStg stat = default;
        void** vtable = *(void***)stream;
        var statFn = (delegate* unmanaged[Stdcall]<nint, StatStg*, uint, int>)vtable[12];
        int hr = statFn(stream, &stat, STATFLAG_NONAME);
        if (stat.Name != 0)
        {
            NativeMethods.CoTaskMemFree(stat.Name);
        }

        return hr >= 0 && stat.Size <= long.MaxValue ? (long)stat.Size : null;
    }

    /// <summary>
    /// Reads from the current position until the end or until <paramref name="limit"/> bytes were read (so a caller that
    /// passes its maximum plus one can tell "too large"). Throws <see cref="COMException"/> when a read fails.
    /// </summary>
    public static byte[] ReadUpTo(nint stream, long limit, CancellationToken cancellation)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        void** vtable = *(void***)stream;
        var readFn = (delegate* unmanaged[Stdcall]<nint, byte*, uint, uint*, int>)vtable[3];
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[64 * 1024];
        while (buffer.Length < limit)
        {
            cancellation.ThrowIfCancellationRequested();
            uint want = (uint)Math.Min(chunk.Length, limit - buffer.Length);
            uint got = 0;
            int hr;
            fixed (byte* p = chunk)
            {
                hr = readFn(stream, p, want, &got);
            }

            if (hr < 0)
            {
                throw new COMException("Reading the preview stream failed.", hr);
            }

            if (got == 0)
            {
                break;
            }

            buffer.Write(chunk, 0, (int)got);
        }

        return buffer.ToArray();
    }
}
