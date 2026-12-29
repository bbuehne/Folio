using Folio.Core.IO;

namespace Folio.Core.Documents;

/// <summary>Why a file on disk may not be written, as far as the file itself says so (ADR 0180). Folio never takes any of it away.</summary>
public enum FileProtection
{
    None,

    /// <summary>The read-only attribute; on a Mac, no permission to write.</summary>
    ReadOnly,

    /// <summary>Only on a Mac: "Locked" in Finder. The permissions say nothing about it, and neither does .NET (folio-kgc.56).</summary>
    Locked,
}

public static class FileProtections
{
    /// <summary>What protects the file at <paramref name="path"/>. Throws what <see cref="File.GetAttributes(string)"/> throws.</summary>
    public static FileProtection Read(string path)
    {
        FileAttributes attributes = File.GetAttributes(path);
        return MacFileSystem.IsSupported && MacFileSystem.IsLocked(path) ? FileProtection.Locked
            : attributes.HasFlag(FileAttributes.ReadOnly) ? FileProtection.ReadOnly
            : FileProtection.None;
    }
}
