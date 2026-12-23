namespace Folio.Core.IO;

/// <summary>
/// Renames a file or folder within one volume and never replaces what is at the target, also when it appeared a moment ago.
/// </summary>
/// <remarks>
/// On Windows <c>File.Move(overwrite: false)</c> is exactly that. On macOS .NET looks first and renames afterwards, so two moves to
/// one name can both succeed and one file is lost; there the system's exclusive rename is used (ADR 0870).
/// </remarks>
public static class ExclusiveMove
{
    /// <summary>Renames the file <paramref name="source"/> to <paramref name="target"/>.</summary>
    /// <exception cref="IOException">The target exists, or the move failed; nothing was changed.</exception>
    /// <exception cref="UnauthorizedAccessException">Access was denied; nothing was changed.</exception>
    public static void MoveFile(string source, string target)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        ArgumentException.ThrowIfNullOrEmpty(target);
        if (MacFileSystem.IsSupported)
        {
            MacFileSystem.RenameExclusive(source, target, isDirectory: false);
            return;
        }

        File.Move(source, target, overwrite: false);
    }

    /// <summary>Renames the folder <paramref name="source"/> to <paramref name="target"/>.</summary>
    /// <exception cref="IOException">The target exists, or the move failed; nothing was changed.</exception>
    /// <exception cref="UnauthorizedAccessException">Access was denied; nothing was changed.</exception>
    public static void MoveDirectory(string source, string target)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        ArgumentException.ThrowIfNullOrEmpty(target);
        if (MacFileSystem.IsSupported)
        {
            MacFileSystem.RenameExclusive(source, target, isDirectory: true);
            return;
        }

        Directory.Move(source, target);
    }
}
