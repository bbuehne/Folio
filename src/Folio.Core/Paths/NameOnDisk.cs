using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Folio.Core.Paths;

/// <summary>
/// The name a file or folder has in its own folder. A path can reach the same entry in other ways: another case, on a Mac
/// another spelling of an accented letter, or on Windows a short (8.3) name that the volume made. Rules about names must look at the real one.
/// </summary>
internal static partial class NameOnDisk
{
    private const int MaxPath = 260;

    /// <summary>
    /// The name of the last component of <paramref name="fullPath"/> as its folder lists it; null when there is no such entry or it
    /// cannot be read. Reads the folder entry only, never the file. On Windows this is the long name, whichever name was given.
    /// </summary>
    /// <param name="fullPath">A full path without wildcards.</param>
    public static string? Of(string fullPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(fullPath);
        return OperatingSystem.IsWindows() ? OfWindows(fullPath) : OfOther(fullPath);
    }

    [SupportedOSPlatform("windows")]
    private static unsafe string? OfWindows(string fullPath)
    {
        FindData data;
        nint handle = FindFirstFile(Extended(fullPath), &data);
        if (handle == -1)
        {
            return null;
        }

        FindClose(handle);
        return new string(data.FileName);
    }

    /// <summary>The <c>\\?\</c> form of a path near or over MAX_PATH; others unchanged.</summary>
    private static string Extended(string path) =>
        path.Length < MaxPath - 12 || path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal) ? path
        : path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..]
        : @"\\?\" + path;

    private static string? OfOther(string fullPath)
    {
        string name = Path.GetFileName(fullPath);
        string? parent = Path.GetDirectoryName(fullPath);
        try
        {
            string[] names = parent is null ? [] : [.. Directory.EnumerateFileSystemEntries(parent).Select(e => Path.GetFileName(e))];
            return names.FirstOrDefault(n => string.Equals(n, name, StringComparison.Ordinal))
                ?? names.FirstOrDefault(n => PathIdentity.Equals(n, name));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // https://learn.microsoft.com/windows/win32/api/fileapi/nf-fileapi-findfirstfilew
    [LibraryImport("kernel32.dll", EntryPoint = "FindFirstFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [SupportedOSPlatform("windows")]
    private static unsafe partial nint FindFirstFile(string fileName, FindData* data);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    [SupportedOSPlatform("windows")]
    private static partial bool FindClose(nint handle);

    // https://learn.microsoft.com/windows/win32/api/minwinbase/ns-minwinbase-win32_find_dataw
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private unsafe struct FindData
    {
        public uint FileAttributes;
        public uint CreationTimeLow;
        public uint CreationTimeHigh;
        public uint LastAccessTimeLow;
        public uint LastAccessTimeHigh;
        public uint LastWriteTimeLow;
        public uint LastWriteTimeHigh;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint Reserved0;
        public uint Reserved1;
        public fixed char FileName[MaxPath];
        public fixed char AlternateFileName[14];
    }
}
