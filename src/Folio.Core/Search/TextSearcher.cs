using System.Text.RegularExpressions;

namespace Folio.Core.Search;

/// <summary>A match found for Replace in Files: its offset and length in the text, and the text that replaces it.</summary>
internal readonly record struct ReplaceSpan(int Index, int Length, string Replacement);

/// <summary>
/// Finds the matches of one query in decoded text and maps them to Monaco line/column positions (ADR 0502). Thread-safe
/// (a <see cref="Regex"/> instance is safe to share); one instance serves every file of a search.
/// </summary>
internal sealed class TextSearcher
{
    private const int CancellationCheckLines = 512;

    private readonly Regex _regex;
    private readonly bool _wholeText;
    private readonly int _previewMaxChars;
    private readonly int _previewContextChars;

    private TextSearcher(Regex regex, bool wholeText, int previewMaxChars, int previewContextChars)
    {
        _regex = regex;
        _wholeText = wholeText;
        _previewMaxChars = previewMaxChars;
        _previewContextChars = previewContextChars;
    }

    /// <summary>Builds the searcher, or a user-facing error for an empty pattern or an invalid regular expression. Never throws for content.</summary>
    public static bool TryCreate(FindInFilesQuery query, FindInFilesLimits limits, out TextSearcher? searcher, out string? error)
    {
        searcher = null;
        error = null;
        if (string.IsNullOrEmpty(query.Pattern))
        {
            error = "Type the text to find.";
            return false;
        }

        string body = query.IsRegex ? query.Pattern : Regex.Escape(query.Pattern);
        if (query.WholeWord)
        {
            body = @"(?<!\w)(?:" + body + @")(?!\w)";
        }

        // A literal pattern never depends on line boundaries, so it is matched over the whole text (fast). A regex is matched line
        // by line so that ^ and $ mean line start and end before CR as well (as in Monaco's find), unless it mentions a line
        // break (\n or \r, escaped or literal), which makes it a multi-line search over the whole text.
        bool multiline = query.IsRegex && (query.Pattern.Contains("\\n", StringComparison.Ordinal)
            || query.Pattern.Contains("\\r", StringComparison.Ordinal)
            || query.Pattern.AsSpan().IndexOfAny('\n', '\r') >= 0);
        bool wholeText = !query.IsRegex || multiline;

        RegexOptions options = RegexOptions.CultureInvariant | RegexOptions.Compiled;
        if (!query.MatchCase)
        {
            options |= RegexOptions.IgnoreCase;
        }

        if (multiline)
        {
            options |= RegexOptions.Multiline;
        }

        try
        {
            searcher = new TextSearcher(new Regex(body, options, limits.RegexMatchTimeout), wholeText, limits.PreviewMaxChars, limits.PreviewContextChars);
            return true;
        }
        catch (ArgumentException ex)
        {
            error = ex is RegexParseException parse
                ? $"The regular expression is not valid at position {parse.Offset}: {parse.Error}."
                : $"The regular expression is not valid: {ex.Message}";
            return false;
        }
    }

    /// <summary>
    /// Appends up to <paramref name="maxMatches"/> matches of <paramref name="text"/> to <paramref name="matches"/> in file order.
    /// Zero-length matches are skipped.
    /// </summary>
    /// <returns>False when the regex timed out (the matches found before stay in the list).</returns>
    /// <exception cref="OperationCanceledException">Cancelled.</exception>
    public bool Search(string text, List<SearchMatch> matches, int maxMatches, CancellationToken cancellationToken)
    {
        LineMap? lines = _wholeText ? null : new LineMap(text);
        try
        {
            if (_wholeText)
            {
                int seen = 0;
                foreach (ValueMatch m in _regex.EnumerateMatches(text))
                {
                    if (m.Length == 0)
                    {
                        continue;
                    }

                    if ((++seen & 1023) == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    lines ??= new LineMap(text);
                    matches.Add(Create(text, lines, m.Index, m.Length));
                    if (matches.Count >= maxMatches)
                    {
                        break;
                    }
                }

                return true;
            }

            for (int line = 0; line < lines!.Count; line++)
            {
                if ((line % CancellationCheckLines) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                int start = lines!.StartOf(line);
                ReadOnlySpan<char> content = text.AsSpan(start, lines.ContentEndOf(line) - start);
                foreach (ValueMatch m in _regex.EnumerateMatches(content))
                {
                    if (m.Length == 0)
                    {
                        continue;
                    }

                    matches.Add(Create(text, lines, start + m.Index, m.Length));
                    if (matches.Count >= maxMatches)
                    {
                        return true;
                    }
                }
            }

            return true;
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    /// <summary>
    /// Replace in Files (ADR 0825): appends the matches of <paramref name="text"/> with their replacement text, with exactly the
    /// matches <see cref="Search"/> finds (the same regex, the same line-by-line or whole-text matching, zero-length matches
    /// skipped). With <paramref name="expand"/> (a regular expression), <paramref name="replacement"/> is expanded per match
    /// with <see cref="Match.Result"/>; in line-by-line matching the input of <c>$`</c>, <c>$'</c> and <c>$_</c> is the line.
    /// </summary>
    /// <returns>False when the regex timed out (the spans found before stay in the list).</returns>
    /// <exception cref="OperationCanceledException">Cancelled.</exception>
    internal bool FindReplacements(string text, string replacement, bool expand, List<ReplaceSpan> spans, int maxSpans, CancellationToken cancellationToken)
    {
        try
        {
            if (_wholeText)
            {
                return Collect(text, 0, replacement, expand, spans, maxSpans, cancellationToken);
            }

            var lines = new LineMap(text);
            for (int line = 0; line < lines.Count; line++)
            {
                if ((line % CancellationCheckLines) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                int start = lines.StartOf(line);
                int length = lines.ContentEndOf(line) - start;
                if (length == 0)
                {
                    continue;
                }

                if (!Collect(text.Substring(start, length), start, replacement, expand, spans, maxSpans, cancellationToken))
                {
                    return true;
                }
            }

            return true;
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    /// <summary>Adds the matches of <paramref name="input"/> (at <paramref name="offset"/> in the text); false when the cap is reached.</summary>
    private bool Collect(string input, int offset, string replacement, bool expand, List<ReplaceSpan> spans, int maxSpans, CancellationToken cancellationToken)
    {
        int seen = 0;
        for (Match m = _regex.Match(input); m.Success; m = m.NextMatch())
        {
            if ((++seen & 1023) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (m.Length == 0)
            {
                continue;
            }

            spans.Add(new ReplaceSpan(offset + m.Index, m.Length, expand ? m.Result(replacement) : replacement));
            if (spans.Count >= maxSpans)
            {
                return false;
            }
        }

        return true;
    }

    private SearchMatch Create(string text, LineMap lines, int index, int length)
    {
        int line = lines.LineOf(index);
        int lineStart = lines.StartOf(line);
        int end = index + length;
        int endLine = lines.LineOf(end);
        int column = index - lineStart + 1;
        int endColumn = end - lines.StartOf(endLine) + 1;

        ReadOnlySpan<char> lineText = text.AsSpan(lineStart, lines.ContentEndOf(line) - lineStart);
        int matchInLine = index - lineStart;
        int visibleLength = Math.Max(0, Math.Min(length, lineText.Length - matchInLine));
        (string preview, int offset) = Preview(lineText, matchInLine);
        int previewMatchStart = matchInLine - offset;
        int previewMatchLength = Math.Max(0, Math.Min(visibleLength, preview.Length - previewMatchStart));
        return new SearchMatch(line + 1, column, length, endLine + 1, endColumn, preview, offset, previewMatchStart, previewMatchLength);
    }

    private (string Preview, int Offset) Preview(ReadOnlySpan<char> line, int matchStart)
    {
        if (line.Length <= _previewMaxChars)
        {
            return (line.ToString(), 0);
        }

        int start = Math.Max(0, matchStart - _previewContextChars);
        if (start > 0 && char.IsLowSurrogate(line[start]))
        {
            start--;
        }

        int end = Math.Min(line.Length, start + _previewMaxChars);
        if (end < line.Length && end > start && char.IsHighSurrogate(line[end - 1]))
        {
            end--;
        }

        return (line[start..end].ToString(), start);
    }

    /// <summary>Line starts of a text, with Monaco's line breaks: CRLF, CR, LF.</summary>
    internal sealed class LineMap
    {
        private readonly string _text;
        private readonly List<int> _starts = [0];

        public LineMap(string text)
        {
            _text = text;
            int i = 0;
            while (true)
            {
                int found = text.AsSpan(i).IndexOfAny('\r', '\n');
                if (found < 0)
                {
                    break;
                }

                i += found;
                i += text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? 2 : 1;
                _starts.Add(i);
            }
        }

        public int Count => _starts.Count;

        public int StartOf(int line) => _starts[line];

        /// <summary>End of the line's content (before its terminator).</summary>
        public int ContentEndOf(int line)
        {
            if (line + 1 >= _starts.Count)
            {
                return _text.Length;
            }

            int next = _starts[line + 1];
            return next >= 2 && _text[next - 2] == '\r' && _text[next - 1] == '\n' ? next - 2 : next - 1;
        }

        /// <summary>0-based line of a UTF-16 offset (an offset inside a CRLF pair belongs to the line it ends).</summary>
        public int LineOf(int offset)
        {
            int index = _starts.BinarySearch(offset);
            return index >= 0 ? index : ~index - 1;
        }
    }
}
