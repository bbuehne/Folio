namespace Folio.Core.Links;

/// <summary>What is wrong with a link (<see cref="LinkProblem"/>).</summary>
public enum LinkProblemKind
{
    /// <summary>The linked file or folder does not exist.</summary>
    MissingFile = 0,

    /// <summary>The image (or other embedded picture) does not exist.</summary>
    MissingImage,

    /// <summary>The file exists but has no heading or id the <c>#fragment</c> names.</summary>
    MissingAnchor,

    /// <summary>
    /// A note, not an error: the file exists only with different letter case (<c>Readme.md</c> for <c>README.md</c>). It opens on
    /// Windows and in Folio; it would not on a case-sensitive file system (Linux, a case-sensitive macOS volume, most web servers).
    /// </summary>
    CaseMismatch,

    /// <summary>
    /// A note (folio-d64.10.1): a root-absolute link (<c>/docs/a.md</c>). The preview never opens it, so a click does nothing; it is not
    /// checked against the file system.
    /// </summary>
    RootAbsoluteLink,

    /// <summary>A note (folio-d64.10.1): a link to a drive path (<c>C:/x.md</c>, <c>C:\x.md</c>); the preview never opens it.</summary>
    DrivePathLink,

    /// <summary>A note (folio-d64.10.1): a network (UNC) link (<c>\\server\share\a.md</c>, <c>//server/share</c>); the preview never opens it.</summary>
    NetworkLink,
}

/// <summary>A broken or questionable relative link found in the workspace (the Problems panel, folio-d64.10).</summary>
/// <param name="SourcePath">Full path of the document that contains the link.</param>
/// <param name="SourceRelativePath">That path from the workspace root, '/'-separated.</param>
/// <param name="Line">1-based line of the link.</param>
/// <param name="Column">1-based column of the link.</param>
/// <param name="Target">The link as written (decoded escapes, not percent-decoded).</param>
/// <param name="Kind">What is wrong.</param>
/// <param name="Message">One sentence for the panel and screen readers.</param>
/// <param name="Context">The source line, shortened.</param>
public sealed record LinkProblem(
    string SourcePath,
    string SourceRelativePath,
    int Line,
    int Column,
    string Target,
    LinkProblemKind Kind,
    string Message,
    string Context)
{
    /// <summary>
    /// True for a note (letter case, or a link the preview refuses to open) rather than a broken link. Notes are listed but never
    /// counted as errors.
    /// </summary>
    public bool IsNote => Kind is LinkProblemKind.CaseMismatch or LinkProblemKind.RootAbsoluteLink or LinkProblemKind.DrivePathLink or LinkProblemKind.NetworkLink;
}

/// <summary>A link from a workspace document to another one (the Backlinks section, folio-d64.10).</summary>
/// <param name="SourcePath">Full path of the document that links.</param>
/// <param name="SourceRelativePath">That path from the workspace root, '/'-separated.</param>
/// <param name="Line">1-based line of the link.</param>
/// <param name="Column">1-based column of the link.</param>
/// <param name="Target">The link as written.</param>
/// <param name="Fragment">The decoded <c>#fragment</c>, if any.</param>
/// <param name="Context">The source line, shortened.</param>
public sealed record Backlink(string SourcePath, string SourceRelativePath, int Line, int Column, string Target, string? Fragment, string Context);

/// <summary>
/// The bounds of a <see cref="LinkIndex"/> (ADR 0845). Defaults: 100,000 files listed, 5,000 Markdown and HTML documents read, 1 MiB
/// per document, 5,000 links per document, 5,000 problems kept.
/// </summary>
public sealed record LinkIndexLimits
{
    /// <summary>Files listed at most (all types: they are the targets links are checked against). Listing stops there.</summary>
    public int MaxFiles { get; init; } = 100_000;

    /// <summary>Markdown and HTML documents read at most, in listing order; later ones are counted, not read.</summary>
    public int MaxDocuments { get; init; } = 5_000;

    /// <summary>Documents larger than this are not read (counted as skipped).</summary>
    public long MaxDocumentBytes { get; init; } = 1024 * 1024;

    /// <summary>Links recorded per document.</summary>
    public int MaxLinksPerDocument { get; init; } = MarkdownLinkScanner.DefaultMaxLinks;

    /// <summary>Problems kept in a snapshot; the rest are counted.</summary>
    public int MaxProblems { get; init; } = 5_000;
}

/// <summary>An immutable result of a <see cref="LinkIndex"/> update. Readers never see a half-built one.</summary>
public sealed class LinkIndexSnapshot
{
    private readonly IReadOnlyDictionary<string, IReadOnlyList<Backlink>> _backlinks;

    internal LinkIndexSnapshot(
        IReadOnlyList<LinkProblem> problems,
        int problemsNotKept,
        IReadOnlyDictionary<string, IReadOnlyList<Backlink>> backlinks,
        int documentsRead,
        int documentsTooLarge,
        int documentsOverCap,
        int documentsUnreadable,
        int documentsWithTruncatedLinks,
        bool filesCapped,
        int linksChecked)
    {
        Problems = problems;
        ProblemsNotKept = problemsNotKept;
        _backlinks = backlinks;
        DocumentsRead = documentsRead;
        DocumentsTooLarge = documentsTooLarge;
        DocumentsOverCap = documentsOverCap;
        DocumentsUnreadable = documentsUnreadable;
        DocumentsWithTruncatedLinks = documentsWithTruncatedLinks;
        FilesCapped = filesCapped;
        LinksChecked = linksChecked;
    }

    /// <summary>The empty snapshot (before the first build).</summary>
    public static LinkIndexSnapshot Empty { get; } = new([], 0, new Dictionary<string, IReadOnlyList<Backlink>>(Watching.PathPolicy.Comparer), 0, 0, 0, 0, 0, false, 0);

    /// <summary>Problems sorted by document (relative path, ordinal ignoring case), line and column. At most <see cref="LinkIndexLimits.MaxProblems"/>.</summary>
    public IReadOnlyList<LinkProblem> Problems { get; }

    /// <summary>Problems found beyond <see cref="LinkIndexLimits.MaxProblems"/>.</summary>
    public int ProblemsNotKept { get; }

    /// <summary>Markdown and HTML documents whose links were checked.</summary>
    public int DocumentsRead { get; }

    /// <summary>Documents over <see cref="LinkIndexLimits.MaxDocumentBytes"/>, not read.</summary>
    public int DocumentsTooLarge { get; }

    /// <summary>Documents beyond <see cref="LinkIndexLimits.MaxDocuments"/>, not read.</summary>
    public int DocumentsOverCap { get; }

    /// <summary>Documents that could not be read or decoded as text.</summary>
    public int DocumentsUnreadable { get; }

    /// <summary>Documents with more links than <see cref="LinkIndexLimits.MaxLinksPerDocument"/>; the rest of their links were not checked (also one beyond the scanner's bounds, or with a link that could not be checked).</summary>
    public int DocumentsWithTruncatedLinks { get; }

    /// <summary>The folder has more files than <see cref="LinkIndexLimits.MaxFiles"/>: listing stopped there.</summary>
    public bool FilesCapped { get; }

    /// <summary>Relative links and fragments checked.</summary>
    public int LinksChecked { get; }

    /// <summary>The links from other workspace documents to <paramref name="fullPath"/> (case-insensitive path match), by source and line.</summary>
    public IReadOnlyList<Backlink> BacklinksTo(string fullPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        string key;
        try
        {
            key = Path.TrimEndingDirectorySeparator(Path.GetFullPath(fullPath));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return [];
        }

        return _backlinks.TryGetValue(key, out IReadOnlyList<Backlink>? list) ? list : [];
    }
}
