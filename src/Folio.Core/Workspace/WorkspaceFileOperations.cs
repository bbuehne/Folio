namespace Folio.Core.Workspace;

/// <summary>A workspace file operation was refused or failed; <see cref="Exception.Message"/> is written for the user.</summary>
public sealed class WorkspaceOperationException : IOException
{
    /// <summary>Creates the exception.</summary>
    public WorkspaceOperationException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with the error that caused it.</summary>
    public WorkspaceOperationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates the exception.</summary>
    public WorkspaceOperationException()
    {
    }
}

/// <summary>
/// New file, new folder and rename for the workspace tree (SPEC 5.7, ADR 0521). None of them ever replaces or overwrites an
/// existing entry: a new file is created with <see cref="FileMode.CreateNew"/>, and a rename is a move without the replace flag,
/// so the operating system refuses it atomically when the target exists. Deleting goes to the Recycle Bin only
/// (<see cref="IRecycleBin"/>).
/// </summary>
public static class WorkspaceFileOperations
{
    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³",
    };

    /// <summary>
    /// Why <paramref name="name"/> cannot be a file or folder name, or null when it can. Refused: empty or blank, "." and "..",
    /// path separators and the other characters Windows forbids, control characters, a trailing space or dot (Windows would
    /// silently drop it and create a different name), and reserved device names (CON, NUL, COM1, ...; with or without an
    /// extension).
    /// </summary>
    public static string? ValidateName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "Enter a name.";
        }

        if (name is "." or "..")
        {
            return $"\"{name}\" cannot be used as a name.";
        }

        if (name.IndexOfAny(['/', '\\']) >= 0)
        {
            return "A name cannot contain \\ or /. Create the folder first, then the file inside it.";
        }

        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Any(c => c < 32 || c is '<' or '>' or ':' or '"' or '|' or '?' or '*'))
        {
            return "A name cannot contain any of these characters: \\ / : * ? \" < > |";
        }

        if (name.EndsWith(' ') || name.EndsWith('.'))
        {
            return "A name cannot end with a space or a dot.";
        }

        if (name.Length > 255)
        {
            return "The name is too long (at most 255 characters).";
        }

        int dot = name.IndexOf('.');
        string stem = (dot < 0 ? name : name[..dot]).TrimEnd(' ');
        if (ReservedNames.Contains(stem))
        {
            return $"\"{stem}\" is a name Windows reserves for a device.";
        }

        return null;
    }

    /// <summary>Creates an empty file named <paramref name="name"/> in <paramref name="folder"/>; returns its full path.</summary>
    /// <exception cref="WorkspaceOperationException">The name is not valid, the folder is missing, or the name is taken.</exception>
    public static string CreateFile(string folder, string name)
    {
        string target = TargetIn(folder, name);
        if (Directory.Exists(target))
        {
            throw new WorkspaceOperationException($"A folder named \"{name}\" already exists here.");
        }

        try
        {
            // CreateNew: the OS refuses when the file exists, even if it appeared after the check above.
            using var stream = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        }
        catch (IOException ex) when (File.Exists(target))
        {
            throw new WorkspaceOperationException($"A file named \"{name}\" already exists here.", ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new WorkspaceOperationException($"\"{name}\" could not be created: {ex.Message}", ex);
        }

        return target;
    }

    /// <summary>Creates a folder named <paramref name="name"/> in <paramref name="folder"/>; returns its full path.</summary>
    /// <exception cref="WorkspaceOperationException">The name is not valid, the parent is missing, or the name is taken.</exception>
    public static string CreateFolder(string folder, string name)
    {
        string target = TargetIn(folder, name);
        if (File.Exists(target) || Directory.Exists(target))
        {
            throw new WorkspaceOperationException($"\"{name}\" already exists here.");
        }

        try
        {
            Directory.CreateDirectory(target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new WorkspaceOperationException($"The folder \"{name}\" could not be created: {ex.Message}", ex);
        }

        return target;
    }

    /// <summary>
    /// Renames the file or folder at <paramref name="path"/> to <paramref name="newName"/> in the same folder and returns the new
    /// full path. Never overwrites: when another entry has the new name the rename is refused (a change of letter case only is a
    /// rename of the same entry and is allowed). Renaming to the same name returns the path unchanged.
    /// </summary>
    /// <exception cref="WorkspaceOperationException">Refused or failed; nothing was changed.</exception>
    public static string Rename(string path, string newName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string folder = Path.GetDirectoryName(source)
            ?? throw new WorkspaceOperationException("A drive or share root cannot be renamed.");
        string oldName = Path.GetFileName(source);
        bool isDirectory = Directory.Exists(source);
        if (!isDirectory && !File.Exists(source))
        {
            throw new WorkspaceOperationException($"\"{oldName}\" no longer exists.");
        }

        if (string.Equals(oldName, newName, StringComparison.Ordinal))
        {
            return source;
        }

        string target = TargetIn(folder, newName);
        bool caseOnly = string.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase);
        if (!caseOnly && (File.Exists(target) || Directory.Exists(target)))
        {
            throw new WorkspaceOperationException($"\"{newName}\" already exists here. Nothing was renamed.");
        }

        try
        {
            if (isDirectory)
            {
                Directory.Move(source, target);
            }
            else
            {
                // overwrite: false - MoveFileEx without MOVEFILE_REPLACE_EXISTING, so a file that appeared since the check is
                // never replaced: the move fails instead.
                File.Move(source, target, overwrite: false);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            string reason = !caseOnly && (File.Exists(target) || Directory.Exists(target))
                ? $"\"{newName}\" already exists here."
                : ex.Message;
            throw new WorkspaceOperationException($"\"{oldName}\" could not be renamed: {reason} Nothing was renamed.", ex);
        }

        return target;
    }

    /// <summary>
    /// Where <paramref name="path"/> is after <paramref name="oldPath"/> moved to <paramref name="newPath"/>: the new path for
    /// the entry itself or anything under it (when it was a folder), null for paths it does not affect. Case-insensitive.
    /// </summary>
    public static string? MapMovedPath(string path, string oldPath, string newPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(oldPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(newPath);
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string from = Path.TrimEndingDirectorySeparator(Path.GetFullPath(oldPath));
        string to = Path.TrimEndingDirectorySeparator(Path.GetFullPath(newPath));
        if (string.Equals(full, from, StringComparison.OrdinalIgnoreCase))
        {
            return to;
        }

        string prefix = from + Path.DirectorySeparatorChar;
        return full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? Path.Combine(to, full[prefix.Length..]) : null;
    }

    /// <summary>True when <paramref name="path"/> is <paramref name="folderOrFile"/> or inside it. Case-insensitive.</summary>
    public static bool IsSameOrUnder(string path, string folderOrFile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(folderOrFile);
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folderOrFile));
        return string.Equals(full, root, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static string TargetIn(string folder, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        if (ValidateName(name) is { } problem)
        {
            throw new WorkspaceOperationException(problem);
        }

        string fullFolder = Path.GetFullPath(folder);
        if (!Directory.Exists(fullFolder))
        {
            throw new WorkspaceOperationException($"The folder \"{fullFolder}\" no longer exists.");
        }

        return Path.Combine(fullFolder, name);
    }
}
