using Folio.Core.Documents;
using Folio.Core.Workspace;

namespace Folio.Core.Search;

/// <summary>What to search for and where (SPEC 5.7). Immutable.</summary>
public sealed record FindInFilesQuery
{
    /// <summary>The workspace folder to search.</summary>
    public required string Root { get; init; }

    /// <summary>The text or regular expression (.NET syntax) to find. Must not be empty.</summary>
    public required string Pattern { get; init; }

    /// <summary>Default false: <see cref="Pattern"/> is literal text.</summary>
    public bool IsRegex { get; init; }

    /// <summary>Default false: case-insensitive (invariant culture).</summary>
    public bool MatchCase { get; init; }

    /// <summary>Default false. True: a match must not be preceded or followed by a word character (letter, digit, '_'; ADR 0502).</summary>
    public bool WholeWord { get; init; }

    /// <summary>"Files to include": comma-separated globs (<see cref="PathGlobSet"/>); empty for all files.</summary>
    public string? Include { get; init; }

    /// <summary>"Files to exclude": comma-separated globs (<see cref="PathGlobSet"/>); empty for none.</summary>
    public string? Exclude { get; init; }

    /// <summary>Default true: honour .gitignore files and .git/info/exclude (ADR 0500).</summary>
    public bool UseIgnoreFiles { get; init; } = true;

    /// <summary>Folder names skipped at any depth; null for <see cref="WorkspaceDefaults.ExcludedDirectoryNames"/>.</summary>
    public IReadOnlyList<string>? ExcludedDirectoryNames { get; init; }
}

/// <summary>Limits of one search (ADR 0501). The defaults are what the app uses; tests lower them.</summary>
public sealed record FindInFilesLimits
{
    /// <summary>Default 10,000: the search stops after this many matches and reports <see cref="FindInFilesSummary.Truncated"/>.</summary>
    public int MaxMatches { get; init; } = 10_000;

    /// <summary>Default 10 MiB: larger files are not searched and are counted in <see cref="FindInFilesSummary.SkippedLargeFiles"/>.</summary>
    public long MaxFileBytes { get; init; } = 10L * 1024 * 1024;

    /// <summary>
    /// Default 1 s: the .NET regex match timeout (each match attempt). A file whose search times out is reported in
    /// <see cref="FindInFilesSummary.TimedOutFiles"/> with the matches found before it, and the search goes on.
    /// </summary>
    public TimeSpan RegexMatchTimeout { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Default min(processor count, 8): files read and searched at the same time.</summary>
    public int MaxDegreeOfParallelism { get; init; } = Math.Clamp(Environment.ProcessorCount, 1, 8);

    /// <summary>Default 250: preview lines longer than this are cut to a window around the match.</summary>
    public int PreviewMaxChars { get; init; } = 250;

    /// <summary>Default 40: characters kept before the match when a long preview line is cut.</summary>
    public int PreviewContextChars { get; init; } = 40;

    /// <summary>
    /// Default 256 KiB: files larger than this are first sniffed (8 KiB read) and skipped without a full read when they look
    /// binary (ADR 0501).
    /// </summary>
    public long SniffFirstAboveBytes { get; init; } = 256 * 1024;
}

/// <summary>
/// One match. Lines and columns are 1-based and count UTF-16 code units after decoding (BOM removed), with line breaks at
/// CRLF, CR and LF, as Monaco counts them (ADR 0502), so the panel can open the file at exactly this range.
/// </summary>
/// <param name="Line">1-based line of the first character.</param>
/// <param name="Column">1-based UTF-16 column of the first character.</param>
/// <param name="Length">Length in UTF-16 code units (spans line breaks for a multi-line regex match).</param>
/// <param name="EndLine">1-based line just after the last character.</param>
/// <param name="EndColumn">1-based UTF-16 column just after the last character (exclusive end, a Monaco range end).</param>
/// <param name="Preview">The line of the match, cut to a window around it when it is long; no line break.</param>
/// <param name="PreviewOffset">UTF-16 offset in the line where <see cref="Preview"/> starts (0 when not cut at the start).</param>
/// <param name="PreviewMatchStart">Start of the match in <see cref="Preview"/>.</param>
/// <param name="PreviewMatchLength">Length of the highlighted part in <see cref="Preview"/> (cut at the preview's end).</param>
public sealed record SearchMatch(
    int Line,
    int Column,
    int Length,
    int EndLine,
    int EndColumn,
    string Preview,
    int PreviewOffset,
    int PreviewMatchStart,
    int PreviewMatchLength);

/// <summary>All matches of one file, in file order. Only files with at least one match are reported.</summary>
/// <param name="FullPath">Absolute path, to open the file.</param>
/// <param name="RelativePath">Path from the workspace root, '/'-separated, for display and grouping.</param>
/// <param name="Encoding">The encoding the file was decoded with (the one the editor would use).</param>
/// <param name="Matches">Matches in file order.</param>
/// <param name="TimedOut">True when the regex timed out in this file; <paramref name="Matches"/> holds those found before.</param>
public sealed record FileSearchResult(
    string FullPath,
    string RelativePath,
    DocumentEncoding Encoding,
    IReadOnlyList<SearchMatch> Matches,
    bool TimedOut)
{
    /// <summary>
    /// SHA-256 of the exact bytes searched (<see cref="Text.ContentHash"/>), or null when not known. Replace in Files compares it
    /// with the file when it plans the replacements, so a file an agent rewrote after the search is refused (ADR 0825).
    /// </summary>
    public string? ContentSha256 { get; init; }
}

/// <summary>How a search ended.</summary>
public enum FindInFilesStatus
{
    /// <summary>Every file was searched, or the match cap was hit (<see cref="FindInFilesSummary.Truncated"/>).</summary>
    Completed = 0,

    /// <summary>Cancelled (a new search, or the user); the results already delivered stay valid.</summary>
    Cancelled,

    /// <summary>The query is not valid (empty pattern, invalid regex, missing folder); nothing was searched. See the error.</summary>
    InvalidQuery,

    /// <summary>The root folder could not be listed. See the error.</summary>
    Failed,
}

/// <summary>Totals of a finished search.</summary>
public sealed record FindInFilesSummary
{
    /// <summary>How the search ended.</summary>
    public FindInFilesStatus Status { get; init; }

    /// <summary>For <see cref="FindInFilesStatus.InvalidQuery"/> and <see cref="FindInFilesStatus.Failed"/>: a sentence for the user.</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>Files read and searched (text files within the size limit).</summary>
    public int FilesSearched { get; init; }

    /// <summary>Files with at least one reported match.</summary>
    public int FilesWithMatches { get; init; }

    /// <summary>Matches reported (never more than <see cref="FindInFilesLimits.MaxMatches"/>).</summary>
    public int MatchCount { get; init; }

    /// <summary>True when the match cap stopped the search; more matches exist.</summary>
    public bool Truncated { get; init; }

    /// <summary>Files skipped because they look binary (the editor would refuse them too).</summary>
    public int SkippedBinaryFiles { get; init; }

    /// <summary>Files skipped because they are larger than <see cref="FindInFilesLimits.MaxFileBytes"/>.</summary>
    public int SkippedLargeFiles { get; init; }

    /// <summary>Files that could not be read (locked, access denied, deleted during the search).</summary>
    public int UnreadableFiles { get; init; }

    /// <summary>Files in which the regex timed out (their earlier matches are reported).</summary>
    public IReadOnlyList<string> TimedOutFiles { get; init; } = [];

    /// <summary>Folders left out by ignore files.</summary>
    public int IgnoredDirectories { get; init; }

    /// <summary>Folders left out by name or by the exclude globs.</summary>
    public int ExcludedDirectories { get; init; }

    /// <summary>Folders that could not be listed.</summary>
    public int UnreadableDirectories { get; init; }

    /// <summary>Wall time from start to end.</summary>
    public TimeSpan Elapsed { get; init; }
}
