using System.Runtime.InteropServices;
using System.Text;

namespace Folio.Core.Paths;

/// <summary>A mounted volume: the folder it is mounted on, and whether macOS calls it local.</summary>
internal readonly record struct MacVolume(string MountPoint, bool IsLocal);

/// <summary>
/// Which volume of a Mac a path is on, and whether that is a network volume (ADR 0342, amendment 2026-12-23). Reads the system's table of
/// mounted volumes as it is, which contacts no server: a volume whose server is gone holds nobody up.
/// </summary>
internal static partial class MacVolumes
{
    // sys/mount.h
    private const uint MntLocal = 0x1000;
    private const int MntNoWait = 2;

    // struct statfs with 64-bit inodes, the same on Apple silicon and Intel
    private const int EntrySize = 2168;
    private const int FlagsOffset = 64;
    private const int MountPointOffset = 88;
    private const int MountPointSize = 1024;

    /// <summary>Room for volumes mounted between the two calls.</summary>
    private const int Spare = 8;

    private const string DataVolume = "/System/Volumes/Data";

    /// <summary>True when the full path <paramref name="path"/> is on a volume that is not local, or below an automatic mount. A symbolic
    /// link on the way is not followed, as a junction is not on Windows. False when the system does not say.</summary>
    public static bool IsNetwork(string path) => IsNetwork(path, Mounted());

    /// <summary>The same with the mounted volumes given.</summary>
    internal static bool IsNetwork(string path, IReadOnlyList<MacVolume> volumes)
    {
        if (MacPlaces.Of(path) is { Kind: MacPlaceKind.AutomaticMount })
        {
            return true; // which asks another computer only once somebody looks there
        }

        string wanted = Plain(path);
        MacVolume? holder = null;
        int deepest = -1;
        foreach (MacVolume volume in volumes)
        {
            string mount = Plain(volume.MountPoint);
            int depth = mount.AsSpan().Count('/');
            bool holds = PathIdentity.Equals(wanted, mount, PathCase.InsensitiveAnyForm)
                || PathIdentity.Below(wanted, mount, PathCase.InsensitiveAnyForm, '/') is not null;
            if (holds && depth >= deepest) // of two on one folder the later one is on top
            {
                (holder, deepest) = (volume, depth);
            }
        }

        return holder is { IsLocal: false };
    }

    /// <summary>The volumes mounted now, in the system's order; empty when it does not say.</summary>
    internal static IReadOnlyList<MacVolume> Mounted()
    {
        int count = GetFsStat(null, 0);
        if (count <= 0)
        {
            return [];
        }

        byte[] buffer = new byte[(count + Spare) * EntrySize];
        count = GetFsStat(buffer, buffer.Length);
        var volumes = new List<MacVolume>(Math.Max(count, 0));
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> entry = buffer.AsSpan(i * EntrySize, EntrySize);
            ReadOnlySpan<byte> name = entry.Slice(MountPointOffset, MountPointSize);
            int end = name.IndexOf((byte)0);
            volumes.Add(new MacVolume(Encoding.UTF8.GetString(end < 0 ? name : name[..end]), (MemoryMarshal.Read<uint>(entry[FlagsOffset..]) & MntLocal) != 0));
        }

        return volumes;
    }

    /// <summary>The path without the second name of the volume with the user's files, and with no separator at the end, so that <c>/</c>
    /// is empty.</summary>
    private static string Plain(string path)
    {
        while (path.StartsWith(DataVolume, StringComparison.OrdinalIgnoreCase) && (path.Length == DataVolume.Length || path[DataVolume.Length] == '/'))
        {
            path = path[DataVolume.Length..];
        }

        return path.TrimEnd('/');
    }

    private static int GetFsStat(byte[]? buffer, int size) =>
        RuntimeInformation.ProcessArchitecture == Architecture.X64 ? GetFsStatIntel(buffer, size, MntNoWait) : GetFsStatArm(buffer, size, MntNoWait);

    // man 2 getfsstat
    [LibraryImport("libc", EntryPoint = "getfsstat")]
    private static partial int GetFsStatArm(byte[]? buffer, int size, int flags);

    // On Intel the plain name stands for the old structure with 32-bit inodes.
    [LibraryImport("libc", EntryPoint = "getfsstat$INODE64")]
    private static partial int GetFsStatIntel(byte[]? buffer, int size, int flags);
}
