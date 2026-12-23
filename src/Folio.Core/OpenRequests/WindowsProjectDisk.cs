using System.IO.Enumeration;

namespace Folio.Core.OpenRequests;

/// <summary><see cref="IProjectDisk"/> on the real disk of a Windows computer.</summary>
public sealed class WindowsProjectDisk : IProjectDisk
{
    private static readonly EnumerationOptions AllEntries = new()
    {
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false,
    };

    public string? UserProfile => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify);

    public bool IsLocalDrive(string root)
    {
        try
        {
            // Reads what Windows knows about the drive letter; a mapped network drive says so without being contacted.
            return new DriveInfo(root).DriveType is DriveType.Fixed or DriveType.Removable or DriveType.Ram;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public FolderEntry? Find(string folder, string name)
    {
        try
        {
            // Listing the folder gives the name as stored and never follows the entry.
            FileSystemInfo? found = new FileSystemEnumerable<FileSystemInfo>(folder, static (ref FileSystemEntry entry) => entry.ToFileSystemInfo(), AllEntries)
            {
                ShouldIncludePredicate = (ref FileSystemEntry entry) => entry.FileName.Equals(name, StringComparison.OrdinalIgnoreCase),
            }.FirstOrDefault();
            if (found is null || (found.Attributes & FileAttributes.Device) != 0)
            {
                return null;
            }

            string? target = (found.Attributes & FileAttributes.ReparsePoint) != 0 ? found.LinkTarget : null;
            return new FolderEntry(found.Name, (found.Attributes & FileAttributes.Directory) != 0, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
