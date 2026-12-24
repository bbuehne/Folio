using Folio.Core.Paths;

namespace Folio.Core.Workspace;

/// <summary>
/// An immutable stack of ignore files for one folder tree, evaluated the way git does (ADR 0500): the deepest file that has a
/// matching rule decides, and within a file the last matching rule wins. Push the files from shallowest to deepest
/// (<c>.git/info/exclude</c> first, it has the lowest precedence). Thread-safe.
/// </summary>
/// <remarks>
/// Paths are '/'-separated and relative to the root the files' <see cref="GitIgnoreFile.BaseDirectory"/> values are relative
/// to. <see cref="IsIgnored"/> looks at the path alone; git also never re-includes anything inside an ignored folder, which
/// <see cref="IsIgnoredOrInIgnoredFolder"/> checks (the enumerator gets it for free by not entering ignored folders).
/// </remarks>
public sealed class IgnoreRules
{
    private readonly GitIgnoreFile[] _files;

    private IgnoreRules(GitIgnoreFile[] files) => _files = files;

    /// <summary>No rules: nothing is ignored.</summary>
    public static IgnoreRules Empty { get; } = new([]);

    /// <summary>True when the full path <paramref name="path"/> names a file git reads ignore rules from: a <c>.gitignore</c>, or
    /// <c>.git/info/exclude</c>.</summary>
    public static bool IsIgnoreFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return PathIdentity.Equals(Path.GetFileName(path), ".gitignore")
            || (PathIdentity.Equals(Path.GetFileName(path), "exclude")
                && Path.GetDirectoryName(path) is { } info && PathIdentity.Equals(Path.GetFileName(info), "info")
                && PathIdentity.Equals(Path.GetFileName(Path.GetDirectoryName(info)), ".git"));
    }

    /// <summary>The files, shallowest (lowest precedence) first.</summary>
    public IReadOnlyList<GitIgnoreFile> Files => _files;

    /// <summary>A new stack with <paramref name="file"/> on top (higher precedence than every file already here).</summary>
    public IgnoreRules Push(GitIgnoreFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (file.RuleCount == 0)
        {
            return this;
        }

        var files = new GitIgnoreFile[_files.Length + 1];
        _files.CopyTo(files, 0);
        files[^1] = file;
        return new IgnoreRules(files);
    }

    /// <summary>True when the rules ignore <paramref name="relativePath"/> itself (its folders are not checked).</summary>
    /// <param name="relativePath">'/'-separated path relative to the rules' root ('\' is accepted).</param>
    /// <param name="isDirectory">Whether the path is a folder (rules ending in '/' match only folders).</param>
    public bool IsIgnored(string relativePath, bool isDirectory)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        if (_files.Length == 0)
        {
            return false;
        }

        string path = PathIdentity.Composed(relativePath.Replace('\\', '/').Trim('/'));
        if (path.Length == 0)
        {
            return false;
        }

        string name = path[(path.LastIndexOf('/') + 1)..];
        for (int i = _files.Length - 1; i >= 0; i--)
        {
            GitIgnoreFile file = _files[i];
            string fromBase;
            if (file.BaseDirectory.Length == 0)
            {
                fromBase = path;
            }
            else if (PathIdentity.Below(path, file.BaseDirectory, PathIdentity.PlatformCase, '/') is { } rest)
            {
                fromBase = rest;
            }
            else
            {
                continue;
            }

            if (file.Decide(fromBase, name, isDirectory) is { } decision)
            {
                return decision;
            }
        }

        return false;
    }

    /// <summary>
    /// True when <paramref name="relativePath"/> or any folder above it is ignored. git never looks inside an ignored folder,
    /// so a negated rule cannot bring back a file in one ("It is not possible to re-include a file if a parent directory of
    /// that file is excluded", gitignore documentation). For callers that test single paths (the workspace tree, Quick Open).
    /// </summary>
    public bool IsIgnoredOrInIgnoredFolder(string relativePath, bool isDirectory)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        string path = relativePath.Replace('\\', '/').Trim('/');
        int slash = path.IndexOf('/', StringComparison.Ordinal);
        while (slash >= 0)
        {
            if (IsIgnored(path[..slash], isDirectory: true))
            {
                return true;
            }

            slash = path.IndexOf('/', slash + 1);
        }

        return IsIgnored(path, isDirectory);
    }
}
