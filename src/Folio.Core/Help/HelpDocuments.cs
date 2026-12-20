using Folio.Core.IO;
using Folio.Core.Paths;

namespace Folio.Core.Help;

/// <summary>A help document that ships with Folio (folio-tdo).</summary>
public enum HelpDocument
{
    /// <summary>docs/USER_GUIDE.md: the whole guide (Help > User Guide, F1).</summary>
    UserGuide,

    /// <summary>docs/GETTING_STARTED.md: the short start (Help > Getting Started, and the first run after Setup).</summary>
    GettingStarted,
}

/// <summary>
/// The help documents that ship beside Folio.exe in <c>docs\</c> (copied there by the build from the repository's <c>docs\</c>
/// folder, with the pictures the guide shows), and the copies Folio shows. A tab never shows the shipped file itself: the
/// document is copied, byte for byte, into <see cref="AppPaths.HelpDirectory"/> and marked read-only, so Folio opens it
/// read-only (ADR 0180) and a save can never reach the install folder. The pictures are copied beside it, keeping their
/// relative paths, so the document's links to them still work. Never throws for file problems.
/// </summary>
public sealed class HelpDocuments(AppPaths paths, string applicationDirectory)
{
    /// <summary>The folder beside Folio.exe that holds the shipped documents.</summary>
    public const string FolderName = "docs";

    /// <summary>The User Guide's file name.</summary>
    public const string UserGuideFileName = "USER_GUIDE.md";

    /// <summary>The Getting Started document's file name.</summary>
    public const string GettingStartedFileName = "GETTING_STARTED.md";

    private readonly AppPaths _paths = paths ?? throw new ArgumentNullException(nameof(paths));
    private readonly string _applicationDirectory = applicationDirectory ?? throw new ArgumentNullException(nameof(applicationDirectory));

    /// <summary>The file name of <paramref name="document"/>.</summary>
    public static string FileName(HelpDocument document) => document switch
    {
        HelpDocument.UserGuide => UserGuideFileName,
        HelpDocument.GettingStarted => GettingStartedFileName,
        _ => throw new ArgumentOutOfRangeException(nameof(document), document, null),
    };

    /// <summary>The folder the shipped documents are read from.</summary>
    public string SourceDirectory => Path.Combine(_applicationDirectory, FolderName);

    /// <summary>True when this build ships <paramref name="document"/>.</summary>
    public bool IsAvailable(HelpDocument document)
    {
        try
        {
            return File.Exists(Path.Combine(SourceDirectory, FileName(document)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>True when <paramref name="path"/> is a copy this class wrote (inside <see cref="AppPaths.HelpDirectory"/>).</summary>
    public bool IsHelpCopy(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        try
        {
            string folder = Path.GetFullPath(_paths.HelpDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return Path.GetFullPath(path).StartsWith(folder, PathIdentity.Comparison);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>
    /// Copies <paramref name="document"/> (exact bytes) and the pictures beside it into <see cref="AppPaths.HelpDirectory"/>,
    /// marks the document read-only and returns its full path; null when this build does not ship it or the copy failed.
    /// The document is rewritten each time (an update may have changed it); a picture is copied when it is missing or differs
    /// in size or time.
    /// </summary>
    public string? Materialize(HelpDocument document)
    {
        string source = Path.Combine(SourceDirectory, FileName(document));
        string target = Path.Combine(_paths.HelpDirectory, FileName(document));
        try
        {
            if (!File.Exists(source))
            {
                return null;
            }

            byte[] bytes = SharedFile.ReadAllBytes(source);
            Directory.CreateDirectory(_paths.HelpDirectory);
            CopyPictures();
            if (File.Exists(target))
            {
                File.SetAttributes(target, File.GetAttributes(target) & ~FileAttributes.ReadOnly);
            }

            AtomicFile.WriteAllBytes(target, bytes);
            File.SetAttributes(target, File.GetAttributes(target) | FileAttributes.ReadOnly);
            return target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Every file under the source folder that is not a Markdown document (the guide's pictures), kept at its relative path.</summary>
    private void CopyPictures()
    {
        foreach (string file in Directory.EnumerateFiles(SourceDirectory, "*", SearchOption.AllDirectories))
        {
            if (string.Equals(Path.GetExtension(file), ".md", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string relative = Path.GetRelativePath(SourceDirectory, file);
            string copy = Path.Combine(_paths.HelpDirectory, relative);
            var from = new FileInfo(file);
            var to = new FileInfo(copy);
            if (to.Exists && to.Length == from.Length && to.LastWriteTimeUtc == from.LastWriteTimeUtc)
            {
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy, overwrite: true);
            File.SetLastWriteTimeUtc(copy, from.LastWriteTimeUtc);
        }
    }
}
