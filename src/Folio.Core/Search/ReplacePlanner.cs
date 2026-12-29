using System.Globalization;
using System.Text;
using Folio.Core.Documents;
using Folio.Core.IO;
using Folio.Core.Text;
using Microsoft.Win32.SafeHandles;

namespace Folio.Core.Search;

/// <summary>
/// Plans Replace in Files (folio-5al, ADR 0825): finds the matches of a Find in Files query in a file or a text, with exactly
/// the matching of Find in Files (the same <see cref="TextSearcher"/>: .NET <see cref="System.Text.RegularExpressions.Regex"/>,
/// the same options, the same match timeout, ADR 0502), and computes each match's replacement and a before/after preview.
/// Nothing here writes; <see cref="ReplaceInFilesApplier"/> does, after the user confirmed the preview.
/// </summary>
/// <remarks>Thread-safe: one planner serves every file of a preview, on the thread pool.</remarks>
public sealed class ReplacePlanner
{
    /// <summary>A file with more matches than this is not changed (its preview would be unreadable anyway).</summary>
    public const int MaxEditsPerFile = 10_000;

    private const int PrefixChars = 40;
    private const int SuffixChars = 80;
    private const int SpanChars = 120;
    private const string LineBreakMark = "⏎";
    private const string Ellipsis = "…";

    private readonly TextSearcher _searcher;
    private readonly FindInFilesLimits _limits;

    private ReplacePlanner(FindInFilesQuery query, string replacement, TextSearcher searcher, FindInFilesLimits limits)
    {
        Query = query;
        Replacement = replacement;
        _searcher = searcher;
        _limits = limits;
    }

    /// <summary>The query whose matches are replaced.</summary>
    public FindInFilesQuery Query { get; }

    /// <summary>The Replace box: literal text, or with <see cref="FindInFilesQuery.IsRegex"/> a .NET replacement pattern.</summary>
    public string Replacement { get; }

    /// <summary>Builds a planner, or the user-facing error of the query (empty pattern, invalid regex). Never throws for content.</summary>
    public static bool TryCreate(FindInFilesQuery query, string replacement, FindInFilesLimits? limits, out ReplacePlanner? planner, out string? error)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(replacement);
        limits ??= new FindInFilesLimits();
        planner = null;
        if (!TextSearcher.TryCreate(query, limits, out TextSearcher? searcher, out error))
        {
            return false;
        }

        planner = new ReplacePlanner(query, replacement, searcher!, limits);
        return true;
    }

    /// <summary>
    /// The replacements in <paramref name="text"/> (an open tab's buffer), in text order. <paramref name="status"/> is
    /// <see cref="ReplaceFileStatus.Ready"/>, <see cref="ReplaceFileStatus.NoMatches"/>, <see cref="ReplaceFileStatus.TimedOut"/>
    /// or <see cref="ReplaceFileStatus.TooManyMatches"/>; the list is empty unless Ready.
    /// </summary>
    /// <exception cref="OperationCanceledException">Cancelled.</exception>
    public IReadOnlyList<ReplaceEdit> PlanText(string text, out ReplaceFileStatus status, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        var spans = new List<ReplaceSpan>();
        bool completed;
        try
        {
            completed = _searcher.FindReplacements(text, Replacement, Query.IsRegex, spans, MaxEditsPerFile + 1, cancellationToken);
        }
        catch (ArgumentException)
        {
            // Match.Result refuses nothing documented; kept so a replacement pattern can never throw out of a plan.
            status = ReplaceFileStatus.TimedOut;
            return [];
        }

        if (!completed)
        {
            status = ReplaceFileStatus.TimedOut;
            return [];
        }

        if (spans.Count > MaxEditsPerFile)
        {
            status = ReplaceFileStatus.TooManyMatches;
            return [];
        }

        if (spans.Count == 0)
        {
            status = ReplaceFileStatus.NoMatches;
            return [];
        }

        var lines = new TextSearcher.LineMap(text);
        var edits = new ReplaceEdit[spans.Count];
        for (int i = 0; i < spans.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            edits[i] = CreateEdit(text, lines, spans[i]);
        }

        status = ReplaceFileStatus.Ready;
        return edits;
    }

    /// <summary>
    /// Reads a file on disk (one short read, ADR 0375) and plans its replacements. <paramref name="searchedSha256"/> is the hash
    /// of the bytes the search read (<see cref="FileSearchResult.ContentSha256"/>): different bytes now make the plan
    /// <see cref="ReplaceFileStatus.ChangedSinceSearch"/>. Never throws for the file's content or for I/O errors; they are in
    /// the plan's status.
    /// </summary>
    /// <exception cref="OperationCanceledException">Cancelled.</exception>
    public FileReplacePlan PlanFile(string fullPath, string relativePath, string? searchedSha256, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        ArgumentNullException.ThrowIfNull(relativePath);
        cancellationToken.ThrowIfCancellationRequested();

        FileReplacePlan Refuse(ReplaceFileStatus status, string reason, FileFingerprint? fingerprint = null, DocumentEncoding? encoding = null) =>
            new(fullPath, relativePath, status, reason, fingerprint, encoding, []);

        FileSnapshot? snapshot;
        try
        {
            snapshot = FileSnapshot.Read(fullPath, _limits.MaxFileBytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Refuse(ReplaceFileStatus.Unreadable, UnreadableReason(ex));
        }

        if (snapshot is null)
        {
            return Refuse(ReplaceFileStatus.TooLarge, $"Larger than {_limits.MaxFileBytes / (1024 * 1024)} MB, so it was not searched.");
        }

        FileFingerprint fingerprint = snapshot.Fingerprint;
        if (searchedSha256 is not null && !string.Equals(searchedSha256, fingerprint.Sha256, StringComparison.Ordinal))
        {
            return Refuse(ReplaceFileStatus.ChangedSinceSearch, ChangedSinceSearchReason, fingerprint);
        }

        if (snapshot.ReadOnly)
        {
            return Refuse(ReplaceFileStatus.ReadOnlyFile, ReadOnlyReasonText, fingerprint);
        }

        DocumentLoadResult decoded = DocumentCodec.Decode(snapshot.Bytes, cancellationToken: cancellationToken);
        if (decoded.Status != DocumentLoadStatus.Loaded || decoded.Document is not { } document)
        {
            return Refuse(ReplaceFileStatus.Binary, "Looks like a binary file.", fingerprint);
        }

        if (document.IsReadOnly)
        {
            return Refuse(ReplaceFileStatus.NotRoundTrippable, NotRoundTrippableReason(document), fingerprint, document.Encoding);
        }

        IReadOnlyList<ReplaceEdit> edits = PlanText(document.Text, out ReplaceFileStatus status, cancellationToken);
        return status switch
        {
            ReplaceFileStatus.Ready => new FileReplacePlan(fullPath, relativePath, status, null, fingerprint, document.Encoding, edits),
            ReplaceFileStatus.NoMatches => Refuse(status, "No longer has a match: search again.", fingerprint, document.Encoding),
            ReplaceFileStatus.TooManyMatches => Refuse(status, string.Create(CultureInfo.CurrentCulture, $"More than {MaxEditsPerFile:N0} matches: narrow the search."), fingerprint, document.Encoding),
            _ => Refuse(ReplaceFileStatus.TimedOut, TimedOutReason, fingerprint, document.Encoding),
        };
    }

    /// <summary>
    /// The document an open tab gets: <paramref name="document"/> with <paramref name="edits"/> (planned on its text by
    /// <see cref="PlanText"/>) applied as one batch. False, with a reason, when the document is read-only or an edit cannot be
    /// expressed as an editor range (a match that starts or ends between the CR and LF of one line break).
    /// </summary>
    public static bool TryApplyToDocument(TextDocument document, IReadOnlyList<ReplaceEdit> edits, out TextDocument? result, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(edits);
        result = null;
        if (document.IsReadOnly)
        {
            reason = "The tab is read-only, so it was not changed.";
            return false;
        }

        var textEdits = new List<TextEdit>(edits.Count);
        foreach (ReplaceEdit edit in edits)
        {
            int end = edit.Index + edit.Length;
            if (edit.Index < 0 || end > document.Text.Length || SplitsCrLf(document.Text, edit.Index) || SplitsCrLf(document.Text, end))
            {
                reason = "A match starts or ends inside a line break (between CR and LF); change it in the editor instead.";
                return false;
            }

            (int startLine, int startColumn) = document.PositionOf(edit.Index);
            (int endLine, int endColumn) = document.PositionOf(end);
            textEdits.Add(new TextEdit(startLine, startColumn, endLine, endColumn, edit.Replacement));
        }

        try
        {
            result = document.ApplyEdits(textEdits);
            reason = null;
            return true;
        }
        catch (ArgumentException ex)
        {
            reason = $"The matches could not be applied to the tab: {ex.Message}";
            return false;
        }
    }

    /// <summary>The reason given for a file changed since the search.</summary>
    public const string ChangedSinceSearchReason = "Changed since the search: search again.";
    /// <summary>The reason given for a read-only file.</summary>
    public static string ReadOnlyReasonText { get; } = SystemWords.IsMac ? "Read-only or locked file (Folio never changes that)." : "Read-only file (Folio never clears the read-only attribute).";
    /// <summary>The reason given for a file in which the regex timed out.</summary>
    public const string TimedOutReason = "The regular expression timed out in this file, so not every match is known; nothing in it was changed.";

    internal static string UnreadableReason(Exception ex) => ex switch
    {
        FileNotFoundException or DirectoryNotFoundException => "No longer exists.",
        UnauthorizedAccessException => "Access denied.",
        _ => $"Could not be read: {ex.Message}",
    };

    internal static string NotRoundTrippableReason(TextDocument document) => document.ReadOnlyReason == ReadOnlyReason.InvalidEncodedData
        ? $"Has bytes that are not valid {document.Encoding.DisplayName}; Folio opens it read-only (ADR 0016), so it was not changed."
        : "Would not save back to the same bytes; Folio opens it read-only (ADR 0016), so it was not changed.";

    private static bool SplitsCrLf(string text, int offset) =>
        offset > 0 && offset < text.Length && text[offset - 1] == '\r' && text[offset] == '\n';

    private static ReplaceEdit CreateEdit(string text, TextSearcher.LineMap lines, ReplaceSpan span)
    {
        int end = span.Index + span.Length;
        int line = lines.LineOf(span.Index);
        int lineStart = lines.StartOf(line);
        int endLine = lines.LineOf(end);
        int suffixEnd = Math.Max(end, lines.ContentEndOf(endLine));

        string prefix = text[lineStart..span.Index];
        if (prefix.Length > PrefixChars)
        {
            int cut = prefix.Length - PrefixChars;
            cut += char.IsLowSurrogate(prefix[cut]) ? 1 : 0;
            prefix = Ellipsis + prefix[cut..];
        }

        string suffix = text[end..suffixEnd];
        if (suffix.Length > SuffixChars)
        {
            int keep = SuffixChars - (char.IsHighSurrogate(suffix[SuffixChars - 1]) ? 1 : 0);
            suffix = suffix[..keep] + Ellipsis;
        }

        var preview = new ReplacePreview(prefix, Show(text.AsSpan(span.Index, span.Length)), Show(span.Replacement), suffix);
        return new ReplaceEdit(
            span.Index,
            span.Length,
            span.Replacement,
            line + 1,
            span.Index - lineStart + 1,
            endLine + 1,
            end - lines.StartOf(endLine) + 1,
            preview);
    }

    /// <summary>A match or replacement for the preview: line breaks as one mark each, cut when long.</summary>
    private static string Show(ReadOnlySpan<char> value)
    {
        var builder = new StringBuilder(Math.Min(value.Length, SpanChars + 1));
        for (int i = 0; i < value.Length; i++)
        {
            if (builder.Length >= SpanChars)
            {
                if (char.IsLowSurrogate(value[i]) && builder.Length > 0)
                {
                    builder.Length--;
                }

                builder.Append(Ellipsis);
                break;
            }

            char c = value[i];
            if (c == '\r' || c == '\n')
            {
                builder.Append(LineBreakMark);
                if (c == '\r' && i + 1 < value.Length && value[i + 1] == '\n')
                {
                    i++;
                }
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    /// <summary>A file's bytes with what the file system reported right after the read, read with one short-lived handle.</summary>
    internal sealed class FileSnapshot
    {
        private FileSnapshot(byte[] bytes, FileFingerprint fingerprint, bool readOnly)
        {
            Bytes = bytes;
            Fingerprint = fingerprint;
            ReadOnly = readOnly;
        }

        public byte[] Bytes { get; }

        public FileFingerprint Fingerprint { get; }

        /// <summary>The read-only attribute, or a locked file on a Mac (ADR 0180).</summary>
        public bool ReadOnly { get; }

        /// <summary>Reads the file; null when it is larger than <paramref name="maxBytes"/>.</summary>
        /// <exception cref="IOException">Not found, locked, or another I/O error.</exception>
        /// <exception cref="UnauthorizedAccessException">Access denied.</exception>
        public static FileSnapshot? Read(string fullPath, long maxBytes)
        {
            byte[] buffer;
            int count;
            DateTime lastWrite;
            bool readOnly;
            using (SafeFileHandle handle = File.OpenHandle(fullPath, FileMode.Open, FileAccess.Read, SharedFile.Sharing))
            {
                long length = RandomAccess.GetLength(handle);
                if (length > maxBytes)
                {
                    return null;
                }

                buffer = SharedFile.ReadFromStart(handle, length, maxBytes + 1, out count);
                lastWrite = File.GetLastWriteTimeUtc(handle);
                readOnly = File.GetAttributes(handle).HasFlag(FileAttributes.ReadOnly) || (MacFileSystem.IsSupported && MacFileSystem.IsLocked(fullPath));
            }

            if (count > maxBytes)
            {
                return null;
            }

            byte[] bytes = SharedFile.Exact(buffer, count);
            return new FileSnapshot(bytes, new FileFingerprint(ContentHash.Compute(bytes), bytes.LongLength, lastWrite), readOnly);
        }
    }
}
