using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Folio.Core.IO;
using Microsoft.Win32.SafeHandles;

namespace Folio.Core.Documents;

/// <summary>Hard-link count of a file, which .NET does not expose (needed by ADR 0031's save strategy).</summary>
internal static partial class FileLinks
{
    /// <summary>
    /// Number of hard links (names) the file has, or 1 when it cannot be determined (neither Windows nor macOS,
    /// or the file cannot be opened for reading). Opens the file with full sharing and closes it at once.
    /// </summary>
    public static int GetLinkCount(string path)
    {
        if (!OperatingSystem.IsWindows() && !MacFileSystem.IsSupported)
        {
            return 1;
        }

        try
        {
            if (!OperatingSystem.IsWindows())
            {
                return MacFileSystem.GetLinkCount(path);
            }

            using SafeFileHandle handle = File.OpenHandle(
                path, FileMode.Open, FileAccess.Read, SharedFile.Sharing);
            return GetLinkCountWindows(handle);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 1;
        }
    }

    /// <summary>
    /// The file's identity (volume serial number and file index): two paths with the same identity are the same file, whatever
    /// names, hard links or 8.3 aliases lead to it. False when it cannot be determined (neither Windows nor macOS, cannot be opened).
    /// </summary>
    public static bool TryGetIdentity(string path, out (uint Volume, ulong Index) identity)
    {
        identity = default;
        if (!OperatingSystem.IsWindows() && !MacFileSystem.IsSupported)
        {
            return false;
        }

        try
        {
            if (!OperatingSystem.IsWindows())
            {
                identity = MacFileSystem.GetIdentity(path);
                return true;
            }

            using SafeFileHandle handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, SharedFile.Sharing);
            if (!GetFileInformationByHandle(handle, out ByHandleFileInformation info))
            {
                return false;
            }

            identity = (info.VolumeSerialNumber, ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    [SupportedOSPlatform("windows")]
    private static int GetLinkCountWindows(SafeFileHandle handle) =>
        GetFileInformationByHandle(handle, out ByHandleFileInformation info) ? (int)Math.Min(info.NumberOfLinks, int.MaxValue) : 1;

    // https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-getfileinformationbyhandle
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    [SupportedOSPlatform("windows")]
    private static partial bool GetFileInformationByHandle(SafeFileHandle hFile, out ByHandleFileInformation lpFileInformation);

    // https://learn.microsoft.com/en-us/windows/win32/api/fileapi/ns-fileapi-by_handle_file_information
    [StructLayout(LayoutKind.Sequential)]
    private struct ByHandleFileInformation
    {
        // FILETIME is two DWORDs with 4-byte alignment; ulong would misalign the layout.
        public uint FileAttributes;
        public uint CreationTimeLow;
        public uint CreationTimeHigh;
        public uint LastAccessTimeLow;
        public uint LastAccessTimeHigh;
        public uint LastWriteTimeLow;
        public uint LastWriteTimeHigh;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }
}
