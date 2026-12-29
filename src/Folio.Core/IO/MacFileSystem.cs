using System.Runtime.InteropServices;
using Folio.Core.Paths;

namespace Folio.Core.IO;

/// <summary>
/// The macOS file system calls behind Folio's saves and renames (ADR 0870), for what .NET does not offer there: a rename that never
/// replaces, an atomic exchange of two files, and carrying a file's metadata over to its replacement.
/// </summary>
/// <remarks>Every member needs <see cref="IsSupported"/>. Failures are thrown as the exceptions .NET's own file calls use.</remarks>
internal static partial class MacFileSystem
{
    // sys/errno.h
    private const int EPerm = 1;
    private const int ENoEnt = 2;
    private const int EAcces = 13;
    private const int EExist = 17;
    private const int ENotSup = 45;

    // sys/stdio.h
    private const uint RenameSwap = 0x2;
    private const uint RenameExcl = 0x4;

    // copyfile.h: COPYFILE_ACL | COPYFILE_STAT | COPYFILE_XATTR
    private const uint CopyfileMetadata = 0x7;

    // sys/attr.h
    private const ushort AttrBitMapCount = 5;
    private const uint AttrCmnDevId = 0x00000002;
    private const uint AttrCmnCreationTime = 0x00000200;
    private const uint AttrCmnModificationTime = 0x00000400;
    private const uint AttrCmnOwnerId = 0x00008000;
    private const uint AttrCmnGroupId = 0x00010000;
    private const uint AttrCmnAccessMask = 0x00020000;
    private const uint AttrCmnFlags = 0x00040000;
    private const uint AttrCmnFileId = 0x02000000;
    private const uint AttrFileLinkCount = 0x00000001;

    // sys/stat.h: UF_IMMUTABLE | UF_APPEND | SF_IMMUTABLE | SF_APPEND ("Locked" in Finder is UF_IMMUTABLE)
    private const uint LockedFlags = 0x00000002 | 0x00000004 | 0x00020000 | 0x00040000;

    private const uint PermissionBits = 0x1FF; // 0777

    // sys/unistd.h: access(2) also answers for the right to delete, which replacing a file needs
    private const int DeleteOk = 1 << 12;

    private const int MaxCarryAttempts = 3;

    /// <summary>True on macOS, also for a Mac Catalyst app (where <see cref="OperatingSystem.IsMacOS"/> is false).</summary>
    public static bool IsSupported => OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst();

    /// <summary>
    /// Renames a file or folder within one volume and fails when <paramref name="target"/> exists; the check and the rename are one
    /// step. A change of letter case only is allowed.
    /// </summary>
    /// <exception cref="IOException">The target exists, or the rename failed; nothing was changed.</exception>
    /// <exception cref="UnauthorizedAccessException">Access was denied; nothing was changed.</exception>
    public static void RenameExclusive(string source, string target, bool isDirectory)
    {
        if (RenameX(source, target, RenameExcl) == 0)
        {
            return;
        }

        int errno = Marshal.GetLastPInvokeError();
        if (errno != ENotSup)
        {
            throw Error(errno, source, target);
        }

        RenameOverPlaceholder(source, target, isDirectory);
    }

    /// <summary>
    /// Exchanges two existing files in one step: each name always leads to a whole file, and whatever was at
    /// <paramref name="b"/> at that moment is afterwards at <paramref name="a"/>.
    /// </summary>
    /// <exception cref="IOException">One is missing, or the volume cannot exchange files (HFS+, ExFAT, FAT); nothing was changed.</exception>
    /// <exception cref="UnauthorizedAccessException">Access was denied, or a file is locked; nothing was changed.</exception>
    public static void Exchange(string a, string b)
    {
        if (RenameX(a, b, RenameSwap) != 0)
        {
            throw Error(Marshal.GetLastPInvokeError(), a, b);
        }
    }

    /// <summary>
    /// Gives <paramref name="replacement"/> the permissions, ACL, extended attributes (Finder tags among them), flags and creation
    /// time of <paramref name="original"/>. Its own modification time stays.
    /// </summary>
    /// <param name="original">The file about to be replaced.</param>
    /// <param name="replacement">The new file, owned by this user.</param>
    /// <param name="requireSameOwner">Fail when the owner, group or permissions could not be kept.</param>
    /// <exception cref="IOException">Something could not be carried over.</exception>
    /// <exception cref="UnauthorizedAccessException">Access was denied, or the original is locked or may not be deleted.</exception>
    public static void CarryMetadata(string original, string replacement, bool requireSameOwner)
    {
        FileAttributeBuffer own = ReadAttributes(replacement);
        FileAttributeBuffer from;
        for (int attempt = 1; ; attempt++)
        {
            from = ReadAttributes(original);

            // Copying a lock, or an ACL that denies deleting, would leave a replacement that can be neither moved nor deleted.
            if ((from.Flags & LockedFlags) != 0)
            {
                throw new UnauthorizedAccessException($"'{original}' is locked.");
            }

            if (Access(original, DeleteOk) != 0)
            {
                throw Error(Marshal.GetLastPInvokeError(), original, original);
            }

            if (CopyFile(original, replacement, 0, CopyfileMetadata) == 0)
            {
                break;
            }

            // The copy fails (EBADF was seen) when another program renames its version over the original meanwhile: use that one.
            int errno = Marshal.GetLastPInvokeError();
            if (attempt == MaxCarryAttempts || ReadAttributes(original).FileId == from.FileId)
            {
                throw Error(errno, original, replacement);
            }
        }

        var request = new AttributeList { BitmapCount = AttrBitMapCount, Common = AttrCmnCreationTime | AttrCmnModificationTime };
        var times = new FileTimes { Creation = from.Creation, Modification = own.Modification };
        if (SetAttrList(replacement, in request, in times, (nuint)Marshal.SizeOf<FileTimes>(), 0) != 0)
        {
            // A volume that does not store a creation time. The old modification time must not stay on new content.
            File.SetLastWriteTimeUtc(replacement, DateTime.UtcNow);
        }

        if (requireSameOwner)
        {
            FileAttributeBuffer now = ReadAttributes(replacement);
            if (now.Owner != from.Owner || now.Group != from.Group || (now.AccessMask & PermissionBits) != (from.AccessMask & PermissionBits))
            {
                throw new IOException($"The owner or permissions of '{original}' cannot be kept on a replacement.");
            }
        }
    }

    /// <summary>Whether the file (following a symbolic link) is locked: "Locked" in Finder, or a flag that forbids replacing it just the same.</summary>
    public static bool IsLocked(string path) => (ReadAttributes(path).Flags & LockedFlags) != 0;

    /// <summary>The number of hard links of the file (following a symbolic link).</summary>
    public static int GetLinkCount(string path) => (int)Math.Min(ReadAttributes(path).LinkCount, int.MaxValue);

    /// <summary>The volume and file number that identify the file (following a symbolic link).</summary>
    public static (uint Volume, ulong Index) GetIdentity(string path)
    {
        FileAttributeBuffer attributes = ReadAttributes(path);
        return (attributes.Device, attributes.FileId);
    }

    /// <summary>
    /// For volumes without an exclusive rename (ExFAT, FAT): takes the name by creating an empty file or folder, which does fail when
    /// the name exists, then renames over it. The empty entry is visible for a moment.
    /// </summary>
    internal static void RenameOverPlaceholder(string source, string target, bool isDirectory)
    {
        bool sameName = PathIdentity.Equals(source, target) && Exists(target) && GetIdentity(source) == GetIdentity(target);
        if (!sameName)
        {
            if (isDirectory)
            {
                if (MakeDirectory(target, 0x1C0 /* 0700 */) != 0)
                {
                    throw Error(Marshal.GetLastPInvokeError(), source, target);
                }
            }
            else
            {
                // CreateNew alone makes sure the name was free; other programs may use the file from the start.
                new FileStream(target, FileMode.CreateNew, FileAccess.Write, SharedFile.Sharing, bufferSize: 0).Dispose();
            }
        }

        if (RenameX(source, target, 0) == 0)
        {
            return;
        }

        int errno = Marshal.GetLastPInvokeError();
        if (!sameName)
        {
            RemovePlaceholder(target, isDirectory);
        }

        throw Error(errno, source, target);
    }

    private static void RemovePlaceholder(string target, bool isDirectory)
    {
        try
        {
            if (isDirectory)
            {
                Directory.Delete(target, recursive: false);
            }
            else if (new FileInfo(target) is { Exists: true, Length: 0 })
            {
                File.Delete(target);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The rename's own error is the one to report.
        }
    }

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    private static FileAttributeBuffer ReadAttributes(string path)
    {
        var request = new AttributeList
        {
            BitmapCount = AttrBitMapCount,
            Common = AttrCmnDevId | AttrCmnCreationTime | AttrCmnModificationTime | AttrCmnOwnerId | AttrCmnGroupId | AttrCmnAccessMask | AttrCmnFlags | AttrCmnFileId,
            File = AttrFileLinkCount,
        };
        if (GetAttrList(path, in request, out FileAttributeBuffer buffer, (nuint)Marshal.SizeOf<FileAttributeBuffer>(), 0) != 0)
        {
            throw Error(Marshal.GetLastPInvokeError(), path, path);
        }

        return buffer;
    }

    /// <summary>The exception .NET's file calls throw for the same error; like there, HResult is the errno.</summary>
    private static Exception Error(int errno, string source, string target)
    {
        string message = $"{Marshal.GetPInvokeErrorMessage(errno)}: '{source}'" + (source == target ? string.Empty : $" to '{target}'");
        return errno switch
        {
            ENoEnt => new FileNotFoundException(message, source),
            EPerm or EAcces => new UnauthorizedAccessException(message),
            EExist => new IOException($"'{target}' already exists.", errno),
            _ => new IOException(message, errno),
        };
    }

    // man 2 rename
    [LibraryImport("libc", EntryPoint = "renamex_np", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int RenameX(string from, string to, uint flags);

    // man 2 access
    [LibraryImport("libc", EntryPoint = "access", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Access(string path, int mode);

    // man 3 copyfile
    [LibraryImport("libc", EntryPoint = "copyfile", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int CopyFile(string from, string to, nint state, uint flags);

    // man 2 mkdir
    [LibraryImport("libc", EntryPoint = "mkdir", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int MakeDirectory(string path, ushort mode);

    // man 2 getattrlist
    [LibraryImport("libc", EntryPoint = "getattrlist", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int GetAttrList(string path, in AttributeList request, out FileAttributeBuffer buffer, nuint size, nuint options);

    // man 2 setattrlist
    [LibraryImport("libc", EntryPoint = "setattrlist", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int SetAttrList(string path, in AttributeList request, in FileTimes times, nuint size, nuint options);

    /// <summary><c>struct attrlist</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct AttributeList
    {
        public ushort BitmapCount;
        public ushort Reserved;
        public uint Common;
        public uint Volume;
        public uint Directory;
        public uint File;
        public uint Fork;
    }

    /// <summary><c>struct timespec</c> (64-bit).</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TimeSpec
    {
        public long Seconds;
        public long Nanoseconds;
    }

    /// <summary>What <see cref="CarryMetadata"/> sets, in the order of the attribute bits.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct FileTimes
    {
        public TimeSpec Creation;
        public TimeSpec Modification;
    }

    /// <summary>What <see cref="ReadAttributes"/> asks for: the length, then the attributes in the order of their bits, 4-byte aligned.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct FileAttributeBuffer
    {
        public uint Length;
        public uint Device;
        public TimeSpec Creation;
        public TimeSpec Modification;
        public uint Owner;
        public uint Group;
        public uint AccessMask;
        public uint Flags;
        public ulong FileId;
        public uint LinkCount;
    }
}
