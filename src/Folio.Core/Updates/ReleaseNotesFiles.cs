using System.Text;
using Folio.Core.IO;
using Folio.Core.Paths;

namespace Folio.Core.Updates;

/// <summary>
/// The files behind the release notes (ADR 0822): the copy of the running version's notes that ships beside Folio.exe, and
/// the document Folio writes so that its own renderer can show it in a read-only tab. Never throws for file problems.
/// </summary>
public sealed class ReleaseNotesFiles(AppPaths paths, string applicationDirectory)
{
    /// <summary>File name of the running version's notes in the application folder (copied there by <c>tools/packaging/Pack-Folio.ps1</c>).</summary>
    public const string BundledFileName = "release-notes.md";

    private readonly AppPaths _paths = paths ?? throw new ArgumentNullException(nameof(paths));
    private readonly string _applicationDirectory = applicationDirectory ?? throw new ArgumentNullException(nameof(applicationDirectory));

    /// <summary>True when <paramref name="path"/> is a document this class wrote (inside <see cref="AppPaths.ReleaseNotesDirectory"/>).</summary>
    public bool IsReleaseNotesFile(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        try
        {
            string folder = Path.GetFullPath(_paths.ReleaseNotesDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return Path.GetFullPath(path).StartsWith(folder, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>The notes that ship with this build, or null when there are none (dev and test builds, a portable copy without them).</summary>
    public string? ReadBundled()
    {
        string path = Path.Combine(_applicationDirectory, BundledFileName);
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            byte[] bytes = SharedFile.ReadUpTo(path, ReleaseNotes.MaxMarkdownLength + 1);
            if (bytes.Length > ReleaseNotes.MaxMarkdownLength)
            {
                return null;
            }

            string text = new UTF8Encoding(false).GetString(bytes);
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Writes <paramref name="markdown"/> to <c>release-notes-{name}.md</c> in <see cref="AppPaths.ReleaseNotesDirectory"/>,
    /// marks it read-only (so Folio opens it read-only, ADR 0180) and returns its full path; null when it could not be written.
    /// </summary>
    /// <param name="name">A short file-name part, for example "0.9.2" or "0.9.2-installed"; anything unsafe in a file name is replaced.</param>
    public string? Materialize(string name, string markdown)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(markdown);
        string safe = new([.. name.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' ? c : '_')]);
        string path = Path.Combine(_paths.ReleaseNotesDirectory, "release-notes-" + safe + ".md");
        try
        {
            Directory.CreateDirectory(_paths.ReleaseNotesDirectory);
            if (File.Exists(path))
            {
                File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
            }

            AtomicFile.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(markdown));
            File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.ReadOnly);
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
