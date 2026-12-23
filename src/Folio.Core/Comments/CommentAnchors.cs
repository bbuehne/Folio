using System.Runtime.InteropServices;
using Folio.Core.Text;

namespace Folio.Core.Comments;

/// <summary>
/// Makes an anchor from a passage and finds it again in a text that may have changed (ADR 0869). Pure functions of their arguments.
/// <list type="number">
/// <item><b>Found:</b> the passage is there. Of several, the one whose surroundings fit best, then the nearest to the old line.</item>
/// <item><b>Changed:</b> the passage is gone, but text from before and after it is still there, each once and in order.</item>
/// <item><b>Lost:</b> anything else. Never a guess.</item>
/// </list>
/// A passage that occurs elsewhere as well does not win over its own surroundings: when the only copies left are in other places and the
/// old surroundings still stand, the result is <b>changed</b>.
/// <para>Texts may mix <c>\r\n</c>, <c>\n</c> and <c>\r</c>: they are compared as <c>\n</c>, and positions are those of the text as
/// given. The work grows with the length of the text, not with its square: see <see cref="MaxWork"/>.</para>
/// </summary>
public static class CommentAnchors
{
    /// <summary>The smallest piece of the surroundings that counts as evidence, and how much of it must not be white space.</summary>
    private const int MinPiece = 24;
    private const int MinPieceInk = 12;

    /// <summary>A whole context shorter than <see cref="MinPiece"/> (a title at the start of the file) needs this much instead.</summary>
    private const int MinShortContextInk = 6;

    /// <summary>How far each next piece of the surroundings is from the passage than the one before.</summary>
    private const int PieceStep = 8;

    /// <summary>A passage at least this long that occurs once is itself, wherever it was moved to.</summary>
    private const int DistinctLength = 32;

    /// <summary>
    /// Characters compared for all occurrences of a passage before the search stops comparing surroundings and takes the nearest one
    /// (uncertain). Reached only by a text such as 5 MB of one character.
    /// </summary>
    private const long MaxWork = 400_000_000;

    /// <summary>Hashing a character costs about this many times as much as comparing one.</summary>
    private const int HashWeight = 8;

    /// <summary>Characters searched between two looks at the cancellation token.</summary>
    private const int SearchChunk = 1 << 20;

    /// <summary>
    /// The anchor of the passage at <paramref name="range"/>. Null when the range is empty, is not in the text, or holds half a
    /// surrogate pair that is broken in the text itself. A range that cuts a pair in two is widened to the whole character.
    /// </summary>
    public static CommentAnchor? Create(string text, CommentRange range)
    {
        ArgumentNullException.ThrowIfNull(text);
        var source = new NormalizedText(text, CancellationToken.None);
        string all = source.Text;
        if (source.OffsetOf(range.StartLine, range.StartColumn) is not { } start
            || source.OffsetOf(range.EndLine, range.EndColumn) is not { } end || end <= start)
        {
            return null;
        }

        start -= CutsPair(all, start) ? 1 : 0;
        end += CutsPair(all, end) ? 1 : 0;
        ReadOnlySpan<char> passage = all.AsSpan(start, end - start);
        if (CommentText.HasBrokenSurrogate(passage))
        {
            return null;
        }

        string quote = passage.ToString();
        string? quoteEnd = null, hash = null;
        if (passage.Length > CommentLimits.MaxQuoteLength)
        {
            const int Part = CommentLimits.MaxQuoteLength / 2;
            int first = CutsPair(all, start + Part) ? Part - 1 : Part;
            int last = CutsPair(all, end - Part) ? Part - 1 : Part;
            quote = passage[..first].ToString();
            quoteEnd = passage[^last..].ToString();
            hash = HashOf(passage);
        }

        int from = Math.Max(0, start - CommentLimits.ContextLength);
        from += CutsPair(all, from) ? 1 : 0;
        int to = Math.Min(all.Length, end + CommentLimits.ContextLength);
        to -= CutsPair(all, to) ? 1 : 0;
        return new CommentAnchor
        {
            Quote = quote,
            QuoteEnd = quoteEnd,
            Hash = hash,
            Length = passage.Length,
            Before = AfterLastBroken(all.AsSpan(from, start - from)).ToString(),
            After = BeforeFirstBroken(all.AsSpan(end, to - end)).ToString(),
            StartLine = source.LineOf(start),
            EndLine = source.LineOf(end),
        };
    }

    /// <summary>Where <paramref name="anchor"/> is in <paramref name="text"/>.</summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static AnchorMatch Find(string text, CommentAnchor anchor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        return FindAll(text, [anchor], cancellationToken)[0];
    }

    /// <summary><see cref="Find"/> for several anchors in one text, in the same order; the text is prepared once.</summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static IReadOnlyList<AnchorMatch> FindAll(string text, IReadOnlyList<CommentAnchor> anchors, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(anchors);
        if (anchors.Count == 0)
        {
            return [];
        }

        var source = new NormalizedText(text, cancellationToken);
        return [.. anchors.Select(a => IsValid(a) ? Find(source, a, cancellationToken) : AnchorMatch.Lost)];
    }

    /// <summary>True when <paramref name="anchor"/> is one <see cref="Create"/> could have made (its sizes bound the search).</summary>
    internal static bool IsValid(CommentAnchor? anchor)
    {
        if (anchor is not { Quote.Length: > 0, Before.Length: <= CommentLimits.ContextLength, After.Length: <= CommentLimits.ContextLength, StartLine: >= 1 }
            || anchor.EndLine < anchor.StartLine
            || !IsPlain(anchor.Quote) || !IsPlain(anchor.Before) || !IsPlain(anchor.After))
        {
            return false;
        }

        return anchor.QuoteEnd is null
            ? anchor.Hash is null && anchor.Length == anchor.Quote.Length && anchor.Length <= CommentLimits.MaxQuoteLength
            : anchor.Hash is { Length: 64 } && anchor.QuoteEnd.Length > 0 && IsPlain(anchor.QuoteEnd)
                && anchor.Quote.Length <= CommentLimits.MaxQuoteLength / 2 && anchor.QuoteEnd.Length <= CommentLimits.MaxQuoteLength / 2
                && anchor.Length > CommentLimits.MaxQuoteLength;

        static bool IsPlain(string value) => !value.Contains('\r', StringComparison.Ordinal) && !CommentText.HasBrokenSurrogate(value);
    }

    // ---- the decision ------------------------------------------------------------------------------------------------

    private static AnchorMatch Find(NormalizedText source, CommentAnchor anchor, CancellationToken cancellationToken)
    {
        string text = source.Text;
        int full = anchor.Before.Length + anchor.After.Length;
        Occurrences all = Scan(source, anchor, 0, text.Length, cancellationToken);
        if (all.Count > 0)
        {
            // At least half of the surroundings are where they were. Very short ones (a passage that is nearly the whole text) say
            // nothing unless the passage still starts and ends the text as it did.
            bool strong = full >= MinPiece + 8
                ? all.Score * 2 >= full
                : all.Score == full && all.Start == anchor.Before.Length && all.Start + anchor.Length + anchor.After.Length == text.Length;
            if (strong && all.Score == full)
            {
                return source.Match(AnchorState.Found, all.Start, all.Start + anchor.Length, all.IsTie);
            }

            if (all.Count == 1 && anchor.Length >= DistinctLength)
            {
                return source.Match(AnchorState.Found, all.Start, all.Start + anchor.Length, uncertain: false);
            }

            // The occurrences may be other ones than the passage commented on ("TODO"), so its old surroundings are asked first.
            if (Between(text, anchor, cancellationToken) is { } place)
            {
                Occurrences inside = Scan(source, anchor, place.Start, place.End, cancellationToken);
                if (inside.Count > 0)
                {
                    return source.Match(AnchorState.Found, inside.Start, inside.Start + anchor.Length, inside.IsTie);
                }

                if (place.Support > all.Score)
                {
                    return source.Match(AnchorState.Changed, place.Start, place.End, place.Uncertain);
                }
            }

            return source.Match(AnchorState.Found, all.Start, all.Start + anchor.Length, all.IsTie || !strong);
        }

        return Between(text, anchor, cancellationToken) is { } changed
            ? source.Match(AnchorState.Changed, changed.Start, changed.End, changed.Uncertain)
            : AnchorMatch.Lost;
    }

    // ---- the passage itself ------------------------------------------------------------------------------------------

    /// <summary>The occurrences of a passage: how many, and the best one.</summary>
    /// <param name="Count">How many were looked at.</param>
    /// <param name="Start">Where the best one starts.</param>
    /// <param name="Score">How many characters around it are as they were.</param>
    /// <param name="IsTie">Others fit as well, and this one is not simply the one still on its old line.</param>
    private readonly record struct Occurrences(int Count, int Start, int Score, bool IsTie);

    private static Occurrences Scan(NormalizedText source, CommentAnchor anchor, int from, int to, CancellationToken cancellationToken)
    {
        string text = source.Text;
        int count = 0, best = -1, bestScore = -1, bestDistance = 0, sameScore = 0, sameDistance = 0;
        long work = 0;
        for (int at = IndexOf(text, anchor.Quote, from, to, cancellationToken); at >= 0; at = IndexOf(text, anchor.Quote, at + 1, to, cancellationToken))
        {
            work += MinPiece + anchor.Quote.Length;
            if (IsWhole(text, anchor, at, to, ref work))
            {
                count++;
                int score = Fit(text, anchor, at);
                work += score;
                int distance = Math.Abs(source.LineOf(at) - anchor.StartLine);
                if (score > bestScore || (score == bestScore && distance < bestDistance))
                {
                    sameScore = score > bestScore ? 1 : sameScore + 1;
                    (best, bestScore, bestDistance, sameDistance) = (at, score, distance, 1);
                }
                else if (score == bestScore)
                {
                    sameScore++;
                    sameDistance += distance == bestDistance ? 1 : 0;
                }
            }

            if (work > MaxWork)
            {
                return Nearest(source, anchor, from, to, cancellationToken);
            }
        }

        bool tie = sameScore > 1 && !(bestDistance == 0 && sameDistance == 1);
        return new Occurrences(count, best, bestScore, tie);
    }

    /// <summary>Too many occurrences to compare: the first one from the old line on, or the last one before it, whichever is nearer.</summary>
    private static Occurrences Nearest(NormalizedText source, CommentAnchor anchor, int from, int to, CancellationToken cancellationToken)
    {
        string text = source.Text;
        int origin = Math.Clamp(source.StartOfLine(anchor.StartLine), from, to);
        int next = IndexOf(text, anchor.Quote, origin, to, cancellationToken);
        int previous = text.AsSpan(from, Math.Min(to, origin + anchor.Quote.Length - 1) - from).LastIndexOf(anchor.Quote);
        previous += previous >= 0 ? from : 0;
        int best = -1, bestDistance = int.MaxValue;
        foreach (int at in (int[])[next, previous])
        {
            long work = 0;
            if (at >= 0 && IsWhole(text, anchor, at, to, ref work) && Math.Abs(source.LineOf(at) - anchor.StartLine) is var distance && distance < bestDistance)
            {
                (best, bestDistance) = (at, distance);
            }
        }

        // Two of a shortened passage's first part may both be something else; then it counts as not there, which never invents a place.
        return best < 0 ? default : new Occurrences(2, best, Fit(text, anchor, best), IsTie: true);
    }

    /// <summary>True when the whole passage starts at <paramref name="at"/>, where its <see cref="CommentAnchor.Quote"/> was found.</summary>
    private static bool IsWhole(string text, CommentAnchor anchor, int at, int to, ref long work)
    {
        if (anchor.QuoteEnd is not { } last)
        {
            return true;
        }

        if ((long)at + anchor.Length > to || !text.AsSpan(at + anchor.Length - last.Length, last.Length).SequenceEqual(last))
        {
            return false;
        }

        work += (long)anchor.Length * HashWeight;
        return string.Equals(HashOf(text.AsSpan(at, anchor.Length)), anchor.Hash, StringComparison.Ordinal);
    }

    /// <summary>How many characters next to the passage, before and after, are as they were.</summary>
    private static int Fit(string text, CommentAnchor anchor, int at) =>
        CommonSuffix(text.AsSpan(0, at), anchor.Before) + text.AsSpan(at + anchor.Length).CommonPrefixLength(anchor.After);

    // ---- its surroundings --------------------------------------------------------------------------------------------

    /// <summary>What stands between the old surroundings now.</summary>
    /// <param name="Start">Its start.</param>
    /// <param name="End">Its end; the same as the start when nothing stands there.</param>
    /// <param name="Support">How many characters of the surroundings were recognized.</param>
    /// <param name="Uncertain">Much more stands there than the passage, so part of it is probably something else.</param>
    private readonly record struct Place(int Start, int End, int Support, bool Uncertain);

    /// <summary>One side of the surroundings: the position next to the recognized part, and how much of it was recognized.</summary>
    private readonly record struct Edge(int At, int Support, bool IsWeak);

    private static Place? Between(string text, CommentAnchor anchor, CancellationToken cancellationToken)
    {
        if (EdgeBefore(text, anchor.Before, cancellationToken) is not { } before || EdgeAfter(text, anchor.After, cancellationToken) is not { } after)
        {
            return null;
        }

        int start = before.At, end = after.At;
        if (start > end)
        {
            // When a paragraph is deleted, the blank lines before and after it become one: both sides then claim the same white space.
            if (start - end > CommentLimits.ContextLength || !text.AsSpan(end, start - end).IsWhiteSpace())
            {
                return null; // not in order
            }

            end = start;
        }

        long usual = (4L * anchor.Length) + (before.IsWeak || after.IsWeak ? 400 : 4000);
        return new Place(start, end, before.Support + after.Support, end - start > usual);
    }

    private static Edge? EdgeBefore(string text, string context, CancellationToken cancellationToken)
    {
        // A context that is not full reached the start of the text: there it needs no search, however short it is.
        if (context.Length < CommentLimits.ContextLength && text.StartsWith(context, StringComparison.Ordinal))
        {
            return new Edge(context.Length, context.Length, context.Length < MinPiece);
        }

        if (context.Length < MinPiece)
        {
            return IsShortEvidence(context) && FindOnce(text, context, cancellationToken) is >= 0 and var only
                ? new Edge(only + context.Length, context.Length, IsWeak: true)
                : null;
        }

        // The piece next to the passage first, then ones further away: the text next to it is often rewritten with it.
        for (int end = context.Length; end >= MinPiece; end -= PieceStep)
        {
            if (CutsPair(context, end))
            {
                continue;
            }

            for (int length = MinPiece; ; length = Math.Min(length * 2, end))
            {
                ReadOnlySpan<char> piece = context.AsSpan(end - length, length);
                int at = Ink(piece) < MinPieceInk ? Several : FindOnce(text, piece, cancellationToken);
                if (at >= 0)
                {
                    int edge = at + length;
                    return new Edge(edge, CommonSuffix(text.AsSpan(0, edge), context.AsSpan(0, end)), IsWeak: false);
                }

                if (at == None)
                {
                    break; // a longer piece holds this one, so it is not there either
                }

                if (length == end)
                {
                    return null; // all that is left occurs more than once, and so does every part of it
                }
            }
        }

        return null;
    }

    private static Edge? EdgeAfter(string text, string context, CancellationToken cancellationToken)
    {
        if (context.Length < CommentLimits.ContextLength && text.EndsWith(context, StringComparison.Ordinal))
        {
            return new Edge(text.Length - context.Length, context.Length, context.Length < MinPiece);
        }

        if (context.Length < MinPiece)
        {
            return IsShortEvidence(context) && FindOnce(text, context, cancellationToken) is >= 0 and var only
                ? new Edge(only, context.Length, IsWeak: true)
                : null;
        }

        for (int start = 0; context.Length - start >= MinPiece; start += PieceStep)
        {
            if (CutsPair(context, start))
            {
                continue;
            }

            int left = context.Length - start;
            for (int length = MinPiece; ; length = Math.Min(length * 2, left))
            {
                ReadOnlySpan<char> piece = context.AsSpan(start, length);
                int at = Ink(piece) < MinPieceInk ? Several : FindOnce(text, piece, cancellationToken);
                if (at >= 0)
                {
                    return new Edge(at, text.AsSpan(at).CommonPrefixLength(context.AsSpan(start)), IsWeak: false);
                }

                if (at == None)
                {
                    break;
                }

                if (length == left)
                {
                    return null;
                }
            }
        }

        return null;
    }

    // ---- text helpers ------------------------------------------------------------------------------------------------

    private const int None = -1;
    private const int Several = -2;

    /// <summary>Where <paramref name="value"/> is when it occurs exactly once; <see cref="None"/> or <see cref="Several"/> otherwise.</summary>
    private static int FindOnce(string text, ReadOnlySpan<char> value, CancellationToken cancellationToken)
    {
        int first = IndexOf(text, value, 0, text.Length, cancellationToken);
        return first < 0 ? None : IndexOf(text, value, first + 1, text.Length, cancellationToken) < 0 ? first : Several;
    }

    private static int IndexOf(string text, ReadOnlySpan<char> value, int from, int to, CancellationToken cancellationToken)
    {
        while ((long)from + value.Length <= to)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int end = (int)Math.Min(to, (long)from + value.Length - 1 + SearchChunk);
            int at = text.AsSpan(from, end - from).IndexOf(value);
            if (at >= 0)
            {
                return from + at;
            }

            from = end - value.Length + 1;
        }

        return -1;
    }

    private static int CommonSuffix(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        int length = 0, most = Math.Min(a.Length, b.Length);
        while (length < most && a[a.Length - 1 - length] == b[b.Length - 1 - length])
        {
            length++;
        }

        return length;
    }

    private static bool IsShortEvidence(string context) => Ink(context) >= MinShortContextInk;

    private static int Ink(ReadOnlySpan<char> text)
    {
        int ink = 0;
        foreach (char c in text)
        {
            ink += char.IsWhiteSpace(c) ? 0 : 1;
        }

        return ink;
    }

    private static bool CutsPair(string text, int at) => at > 0 && at < text.Length && char.IsSurrogatePair(text[at - 1], text[at]);

    private static ReadOnlySpan<char> BeforeFirstBroken(ReadOnlySpan<char> text) =>
        CommentText.FirstBrokenSurrogate(text) is >= 0 and var broken ? text[..broken] : text;

    private static ReadOnlySpan<char> AfterLastBroken(ReadOnlySpan<char> text)
    {
        while (CommentText.FirstBrokenSurrogate(text) is >= 0 and var broken)
        {
            text = text[(broken + 1)..];
        }

        return text;
    }

    private static string HashOf(ReadOnlySpan<char> text) => ContentHash.Compute(MemoryMarshal.AsBytes(text));

    /// <summary>A text with every line end as <c>\n</c>, that knows its lines and where each position was in the original.</summary>
    private sealed class NormalizedText
    {
        private readonly List<int> _lineStarts = [0];
        private readonly List<int> _pairs = []; // positions in Text of each \n that was \r\n

        public NormalizedText(string original, CancellationToken cancellationToken)
        {
            Text = Normalize(original, cancellationToken);
            ReadOnlySpan<char> rest = Text;
            for (int from = 0; rest[from..].IndexOf('\n') is >= 0 and var at;)
            {
                from += at + 1;
                _lineStarts.Add(from);
            }
        }

        public string Text { get; }

        /// <summary>1-based line of an offset in <see cref="Text"/>.</summary>
        public int LineOf(int offset)
        {
            int index = _lineStarts.BinarySearch(offset);
            return index >= 0 ? index + 1 : ~index;
        }

        /// <summary>Offset of a line's start; the last line's for a line beyond the end.</summary>
        public int StartOfLine(int line) => _lineStarts[Math.Clamp(line, 1, _lineStarts.Count) - 1];

        /// <summary>Offset in <see cref="Text"/> of a 1-based position, or null when the text has no such position.</summary>
        public int? OffsetOf(int line, int column)
        {
            if (line < 1 || line > _lineStarts.Count || column < 1)
            {
                return null;
            }

            int start = _lineStarts[line - 1];
            int end = line < _lineStarts.Count ? _lineStarts[line] - 1 : Text.Length;
            return column - 1 <= end - start ? start + column - 1 : null;
        }

        public AnchorMatch Match(AnchorState state, int start, int end, bool uncertain)
        {
            int startLine = LineOf(start), endLine = LineOf(end);
            var range = new CommentRange(startLine, start - _lineStarts[startLine - 1] + 1, endLine, end - _lineStarts[endLine - 1] + 1);
            return new AnchorMatch(state, range, ToOriginal(start), ToOriginal(end), uncertain);
        }

        private int ToOriginal(int offset)
        {
            int index = _pairs.BinarySearch(offset);
            return offset + (index >= 0 ? index : ~index);
        }

        private string Normalize(string original, CancellationToken cancellationToken)
        {
            int at = original.IndexOf('\r', StringComparison.Ordinal);
            if (at < 0)
            {
                return original;
            }

            char[] buffer = new char[original.Length];
            int from = 0, length = 0;
            while (at >= 0)
            {
                if ((_pairs.Count & 0xFFFF) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                original.CopyTo(from, buffer, length, at - from);
                length += at - from;
                bool pair = at + 1 < original.Length && original[at + 1] == '\n';
                if (pair)
                {
                    _pairs.Add(length);
                }

                buffer[length++] = '\n';
                from = at + (pair ? 2 : 1);
                at = original.IndexOf('\r', from);
            }

            original.CopyTo(from, buffer, length, original.Length - from);
            return new string(buffer, 0, length + original.Length - from);
        }
    }
}
