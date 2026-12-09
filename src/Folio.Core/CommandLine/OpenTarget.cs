namespace Folio.Core.CommandLine;

/// <summary>
/// One file or folder to open. <see cref="Path"/> is always fully qualified (resolved against the
/// launching process's working directory). <see cref="Line"/> is the 1-based line to reveal, or null.
/// Whether the path is a file or a folder is not known here: the parser does no file system access.
/// The shell ignores <see cref="Line"/> for folders.
/// </summary>
public sealed record OpenTarget(string Path, int? Line);
