using Folio.Core.Documents;

namespace Folio.Core.Search;

/// <summary>
/// One planned replacement in a text (Replace in Files, folio-5al, ADR 0825): the matched span, the text that replaces it, and
/// a before/after preview of its line.
/// </summary>
/// <param name="Index">UTF-16 offset of the match in the decoded text (BOM removed).</param>
/// <param name="Length">Length of the match in UTF-16 code units (never zero).</param>
/// <param name="Replacement">The text that replaces the match: the Replace box as typed, or with a regular expression its
/// substitutions (<c>$1</c>, <c>${name}</c>, <c>$$</c>, <c>$&amp;</c>) expanded for this match (.NET <c>Match.Result</c>).</param>
/// <param name="Line">1-based line of the first character (Monaco's counting, as Find in Files, ADR 0502).</param>
/// <param name="Column">1-based UTF-16 column of the first character.</param>
/// <param name="EndLine">1-based line just after the last character.</param>
/// <param name="EndColumn">1-based UTF-16 column just after the last character (exclusive).</param>
/// <param name="Preview">The line of the match before and after the replacement.</param>
public sealed record ReplaceEdit(
    int Index,
    int Length,
    string Replacement,
    int Line,
    int Column,
    int EndLine,
    int EndColumn,
    ReplacePreview Preview);

/// <summary>
/// The line of a match, cut around it when long: <see cref="Prefix"/> + <see cref="Removed"/> + <see cref="Suffix"/> is the line
/// before, <see cref="Prefix"/> + <see cref="Inserted"/> + <see cref="Suffix"/> the line after. Line breaks inside a
/// multi-line match or replacement are shown as "⏎". An ellipsis marks text left out.
/// </summary>
public sealed record ReplacePreview(string Prefix, string Removed, string Inserted, string Suffix)
{
    /// <summary>The line as it is now.</summary>
    public string Before => Prefix + Removed + Suffix;

    /// <summary>The line as it will be.</summary>
    public string After => Prefix + Inserted + Suffix;
}

/// <summary>What a file on disk held when it was planned: the stale check before each write compares all three.</summary>
/// <param name="Sha256">SHA-256 of the exact bytes (<see cref="Text.ContentHash"/>).</param>
/// <param name="Length">Size in bytes.</param>
/// <param name="LastWriteTimeUtc">Last write time reported by the file system right after the read.</param>
public sealed record FileFingerprint(string Sha256, long Length, DateTime LastWriteTimeUtc);

/// <summary>Whether a planned file can be changed, and if not, why.</summary>
public enum ReplaceFileStatus
{
    /// <summary>Ready: <see cref="FileReplacePlan.Edits"/> holds at least one replacement.</summary>
    Ready = 0,

    /// <summary>The file's bytes are not the ones the search read (an agent rewrote it): search again.</summary>
    ChangedSinceSearch,

    /// <summary>The pattern no longer matches anything in the file.</summary>
    NoMatches,

    /// <summary>The read-only attribute is set (ADR 0180). Folio never clears it.</summary>
    ReadOnlyFile,

    /// <summary>The file does not encode back to the same bytes, or has bytes invalid in its encoding (ADR 0016).</summary>
    NotRoundTrippable,

    /// <summary>The file looks binary.</summary>
    Binary,

    /// <summary>The file is larger than <see cref="FindInFilesLimits.MaxFileBytes"/>.</summary>
    TooLarge,

    /// <summary>The file could not be read (access denied, locked, deleted).</summary>
    Unreadable,

    /// <summary>The regular expression timed out in this file, so not every match is known; nothing in it is replaced.</summary>
    TimedOut,

    /// <summary>More matches than <see cref="ReplacePlanner.MaxEditsPerFile"/>; nothing in it is replaced.</summary>
    TooManyMatches,
}

/// <summary>
/// The planned replacements in one file on disk (Replace in Files, ADR 0825). Immutable. Only <see cref="ReplaceFileStatus.Ready"/>
/// plans can be applied, and only while the file still matches <see cref="Fingerprint"/>.
/// </summary>
/// <param name="FullPath">Absolute path.</param>
/// <param name="RelativePath">Path from the workspace root, '/'-separated.</param>
/// <param name="Status">Ready, or why the file is left alone.</param>
/// <param name="Reason">For a status other than Ready: a sentence for the user.</param>
/// <param name="Fingerprint">What the file held when planned (null when it could not be read).</param>
/// <param name="Encoding">The file's encoding (null when it could not be decoded).</param>
/// <param name="Edits">The replacements in file order (empty unless Ready).</param>
public sealed record FileReplacePlan(
    string FullPath,
    string RelativePath,
    ReplaceFileStatus Status,
    string? Reason,
    FileFingerprint? Fingerprint,
    DocumentEncoding? Encoding,
    IReadOnlyList<ReplaceEdit> Edits);

/// <summary>How applying one file ended.</summary>
public enum FileReplaceResult
{
    /// <summary>The file (or the tab's buffer) was changed.</summary>
    Replaced = 0,

    /// <summary>Left alone on purpose (stale, read-only, not round-trippable...); see the reason. Nothing was written.</summary>
    Skipped,

    /// <summary>The write was tried and failed; the file is as it was (ADR 0031). See the reason.</summary>
    Failed,
}

/// <summary>What happened to one file.</summary>
/// <param name="FullPath">Absolute path.</param>
/// <param name="RelativePath">Path from the workspace root, '/'-separated.</param>
/// <param name="Result">Replaced, skipped or failed.</param>
/// <param name="Replacements">Replacements made (0 unless Replaced).</param>
/// <param name="Reason">For Skipped and Failed: a sentence for the user. For Replaced: null, or where another program's version was kept (ADR 0853).</param>
public sealed record FileReplaceOutcome(string FullPath, string RelativePath, FileReplaceResult Result, int Replacements, string? Reason);

/// <summary>How restoring one file by Undo Replace in Files ended.</summary>
public enum UndoFileResult
{
    /// <summary>The file holds its bytes from before the replace again.</summary>
    Restored = 0,

    /// <summary>The file changed after the replace (or was deleted), so it was left alone.</summary>
    ChangedSince,

    /// <summary>Restoring failed; the file is as it was before the undo. See the reason.</summary>
    Failed,
}

/// <summary>What Undo did to one file.</summary>
public sealed record UndoFileOutcome(string FullPath, UndoFileResult Result, string? Reason);
