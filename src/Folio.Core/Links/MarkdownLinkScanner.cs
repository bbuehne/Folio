using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Folio.Core.Links;

/// <summary>
/// Finds the links, images and heading anchors of a Markdown document for the link checker and backlinks (folio-d64.10, ADR 0845).
/// A small line-based reader of the CommonMark/GFM block structure the preview's parser (remark in the web layer) builds: front matter,
/// fenced, math and indented code, HTML blocks and comments, block quotes, list items, ATX and setext headings, link reference
/// definitions. Headings get the preview's ids through <see cref="HeadingSlugger"/> applied to the heading's plain text the way
/// <c>mdast-util-to-string</c> produces it (link text and image alt kept, URLs and footnote references dropped, inline HTML kept as
/// written, character references and backslash escapes decoded). Links: inline <c>[text](target)</c>, images, full, collapsed and
/// shortcut references resolved through their definitions (reported where they are used, as the preview renders them), and
/// <c>href</c>/<c>src</c>/<c>id</c>/<c>name</c> in raw HTML. It is not a full CommonMark parser: the shared vectors in
/// <c>tests/link-parity/heading-slugs.json</c> are checked against both this and the web layer's own parse, and the ADR lists what
/// is known to differ (multi-line link text, emphasis edge cases with unmatched underscores).
/// </summary>
public static partial class MarkdownLinkScanner
{
    /// <summary>Links recorded per document by default; the rest are dropped and <see cref="ScannedLinks.LinksTruncated"/> is set.</summary>
    public const int DefaultMaxLinks = 5000;

    private static readonly HashSet<string> BlockTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "address", "article", "aside", "base", "basefont", "blockquote", "body", "caption", "center", "col", "colgroup", "dd",
        "details", "dialog", "dir", "div", "dl", "dt", "fieldset", "figcaption", "figure", "footer", "form", "frame", "frameset",
        "h1", "h2", "h3", "h4", "h5", "h6", "head", "header", "hr", "html", "iframe", "legend", "li", "link", "main", "menu",
        "menuitem", "nav", "noframes", "ol", "optgroup", "option", "p", "param", "search", "section", "summary", "table", "tbody",
        "td", "tfoot", "th", "thead", "title", "tr", "track", "ul",
    };

    [GeneratedRegex(@"^ {0,3}(#{1,6})([ \t].*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex AtxHeading();

    [GeneratedRegex(@"^ {0,3}(=+|-+)[ \t]*$", RegexOptions.CultureInvariant)]
    private static partial Regex SetextUnderline();

    [GeneratedRegex(@"^ {0,3}(?:(?:\*[ \t]*){3,}|(?:-[ \t]*){3,}|(?:_[ \t]*){3,})$", RegexOptions.CultureInvariant)]
    private static partial Regex ThematicBreak();

    [GeneratedRegex(@"^ {0,3}(`{3,}|~{3,}|\${2,})(.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex FenceOpen();

    [GeneratedRegex(@"^ {0,3}\[\^([^\]\s]+)\]:(.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex FootnoteDefinition();

    [GeneratedRegex(@"^ {0,3}\[((?:[^\]\\]|\\.)+)\]:[ \t]*(?:<([^<>\n]*)>|(\S+))(?:[ \t]+.*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex Definition();

    [GeneratedRegex(@"\G<([A-Za-z][A-Za-z0-9-]*)((?:\s+[A-Za-z_:][A-Za-z0-9_.:-]*(?:\s*=\s*(?:[^\s""'=<>`]+|'[^']*'|""[^""]*""))?)*)\s*/?>", RegexOptions.CultureInvariant)]
    private static partial Regex OpenTag();

    [GeneratedRegex(@"\G</[A-Za-z][A-Za-z0-9-]*\s*>", RegexOptions.CultureInvariant)]
    private static partial Regex CloseTag();

    [GeneratedRegex(@"\G(?:<!--.*?-->|<\?.*?\?>|<![A-Za-z][^>]*>|<!\[CDATA\[.*?\]\]>)", RegexOptions.CultureInvariant)]
    private static partial Regex OtherInlineHtml();

    [GeneratedRegex(@"([A-Za-z_:][A-Za-z0-9_.:-]*)(?:\s*=\s*(?:([^\s""'=<>`]+)|'([^']*)'|""([^""]*)""))?", RegexOptions.CultureInvariant)]
    private static partial Regex Attribute();

    [GeneratedRegex(@"\G(?:<[A-Za-z][A-Za-z0-9+.-]{1,31}:[^\s<>]*>|<[A-Za-z0-9.!#$%&'*+/=?^_`{|}~-]+@[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?)*>)", RegexOptions.CultureInvariant)]
    private static partial Regex Autolink();

    [GeneratedRegex(@"\G&(?:#[0-9]{1,7}|#[xX][0-9a-fA-F]{1,6}|[A-Za-z][A-Za-z0-9]{1,31});", RegexOptions.CultureInvariant)]
    private static partial Regex CharacterReference();

    [GeneratedRegex(@"^ {0,3}<(script|pre|style|textarea)(?:[\s>]|$)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex RawTextBlockStart();

    [GeneratedRegex(@"^ {0,3}</?([A-Za-z][A-Za-z0-9-]*)(?:[\s>]|/>|$)", RegexOptions.CultureInvariant)]
    private static partial Regex BlockTagStart();

    private enum Role
    {
        Skip,
        Inline,
        Html,
    }

    private enum HtmlEnd
    {
        None,
        BlankLine,
        Contains,
    }

    private readonly record struct ContentLine(int LineNumber, int Offset, string Content, Role Role, string Raw);

    /// <summary>Scans <paramref name="text"/>. Pure and thread-safe.</summary>
    /// <param name="text">The document's text.</param>
    /// <param name="maxLinks">Links recorded at most.</param>
    public static ScannedLinks Scan(string text, int maxLinks = DefaultMaxLinks)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(maxLinks);
        string[] lines = SplitLines(text);
        var definitions = new Dictionary<string, string>(StringComparer.Ordinal);
        var footnotes = new HashSet<string>(StringComparer.Ordinal);
        var headings = new List<string>();
        List<ContentLine> content = ReadBlocks(lines, definitions, footnotes, headings);

        var slugger = new HeadingSlugger();
        var slugs = new List<string>(headings.Count);
        foreach (string heading in headings)
        {
            slugs.Add(slugger.Slug(PlainText(heading, definitions, footnotes)));
        }

        var collector = new Collector(maxLinks, definitions, footnotes);
        foreach (ContentLine line in content)
        {
            if (line.Role == Role.Skip)
            {
                continue;
            }

            collector.Line = line;
            collector.ScanInline(line.Content, 0, line.Content.Length, tagsOnly: line.Role == Role.Html);
        }

        return new ScannedLinks(collector.Links, slugs, collector.Ids, hasBaseElement: false, linksTruncated: collector.Truncated);
    }

    /// <summary>The heading's plain text as <c>mdast-util-to-string</c> gives it (before slugging). Exposed for tests.</summary>
    internal static string PlainText(string inline, IReadOnlyDictionary<string, string>? definitions = null, IReadOnlySet<string>? footnotes = null)
    {
        var builder = new StringBuilder(inline.Length);
        AppendPlain(inline, definitions ?? new Dictionary<string, string>(), footnotes ?? new HashSet<string>(), builder);
        return builder.ToString().Trim(' ', '\t', '\n');
    }

    private static string[] SplitLines(string text) => text.ReplaceLineEndings("\n").Split('\n');

    private static List<ContentLine> ReadBlocks(string[] lines, Dictionary<string, string> definitions, HashSet<string> footnotes, List<string> headings)
    {
        var result = new List<ContentLine>(lines.Length);
        int start = 0;
        if (lines.Length > 1 && lines[0].TrimEnd(' ', '\t') == "---")
        {
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].TrimEnd(' ', '\t') == "---")
                {
                    start = i + 1; // YAML front matter (remark-frontmatter): not Markdown
                    break;
                }
            }
        }

        char fenceChar = '\0';
        int fenceLength = 0;
        HtmlEnd htmlEnd = HtmlEnd.None;
        string htmlEndText = string.Empty;
        Role htmlRole = Role.Html;
        bool indentedCode = false;
        bool inList = false;
        bool previousBlank = true;
        var paragraph = new List<(int Line, string Text)>();
        int paragraphListIndent = -1;

        for (int index = start; index < lines.Length; index++)
        {
            string raw = lines[index];
            int lineNumber = index + 1;
            (string quoted, int quoteOffset) = StripBlockQuotes(raw);

            if (fenceChar != '\0')
            {
                if (IsFenceClose(quoted, fenceChar, fenceLength))
                {
                    fenceChar = '\0';
                }

                continue;
            }

            if (htmlEnd != HtmlEnd.None)
            {
                if (htmlEnd == HtmlEnd.BlankLine && string.IsNullOrWhiteSpace(quoted))
                {
                    htmlEnd = HtmlEnd.None;
                    previousBlank = true;
                    continue;
                }

                result.Add(new ContentLine(lineNumber, quoteOffset, quoted, htmlRole, raw));
                if (htmlEnd == HtmlEnd.Contains && quoted.Contains(htmlEndText, StringComparison.OrdinalIgnoreCase))
                {
                    htmlEnd = HtmlEnd.None;
                }

                continue;
            }

            if (string.IsNullOrWhiteSpace(quoted))
            {
                paragraph.Clear();
                previousBlank = true;
                continue;
            }

            int indent = IndentWidth(quoted);
            if (indentedCode)
            {
                if (indent >= 4)
                {
                    continue;
                }

                indentedCode = false;
            }

            if (indent >= 4 && paragraph.Count == 0 && !inList)
            {
                indentedCode = true;
                previousBlank = false;
                continue;
            }

            // A setext underline closes the paragraph above it as a heading; it wins over a thematic break.
            if (paragraph.Count > 0 && SetextUnderline().IsMatch(quoted))
            {
                bool underListItem = paragraphListIndent >= 0 && indent < paragraphListIndent;
                if (!underListItem || quoted.TrimStart()[0] == '=')
                {
                    headings.Add(string.Join('\n', paragraph.Select(p => p.Text.TrimStart(' ', '\t'))));
                    paragraph.Clear();
                    previousBlank = false;
                    continue;
                }
            }

            if (ThematicBreak().IsMatch(quoted))
            {
                paragraph.Clear();
                previousBlank = false;
                continue;
            }

            (string body, int listOffset, bool listMarker) = StripListMarker(quoted);
            if (listMarker)
            {
                inList = true;
            }
            else if (indent == 0 && previousBlank)
            {
                inList = false;
            }

            previousBlank = false;
            int offset = quoteOffset + listOffset;

            Match fence = FenceOpen().Match(body);
            if (fence.Success && !(fence.Groups[1].Value[0] == '`' && fence.Groups[2].Value.Contains('`', StringComparison.Ordinal))
                && !(fence.Groups[1].Value[0] == '$' && fence.Groups[2].Value.Contains('$', StringComparison.Ordinal)))
            {
                fenceChar = fence.Groups[1].Value[0];
                fenceLength = fence.Groups[1].Length;
                paragraph.Clear();
                continue;
            }

            Match atx = AtxHeading().Match(body);
            if (atx.Success)
            {
                headings.Add(AtxContent(atx.Groups[2].Value));
                result.Add(new ContentLine(lineNumber, offset, body, Role.Inline, raw));
                paragraph.Clear();
                continue;
            }

            if (HtmlBlockStart(body, paragraph.Count > 0, out HtmlEnd end, out string endText, out Role role))
            {
                paragraph.Clear();
                result.Add(new ContentLine(lineNumber, offset, body, role, raw));
                bool endsHere = end == HtmlEnd.Contains && body.IndexOf(endText, body.IndexOf('<', StringComparison.Ordinal) + 2, StringComparison.OrdinalIgnoreCase) >= 0;
                if (!endsHere)
                {
                    htmlEnd = end;
                    htmlEndText = endText;
                    htmlRole = role;
                }

                continue;
            }

            if (paragraph.Count == 0)
            {
                Match footnote = FootnoteDefinition().Match(body);
                if (footnote.Success)
                {
                    footnotes.Add(NormalizeLabel(footnote.Groups[1].Value));
                    int contentStart = footnote.Groups[2].Index;
                    result.Add(new ContentLine(lineNumber, offset + contentStart, footnote.Groups[2].Value, Role.Inline, raw));
                    continue;
                }

                Match definition = Definition().Match(body);
                if (definition.Success && !string.IsNullOrWhiteSpace(definition.Groups[1].Value))
                {
                    string label = NormalizeLabel(definition.Groups[1].Value);
                    string destination = definition.Groups[2].Success ? definition.Groups[2].Value : definition.Groups[3].Value;
                    definitions.TryAdd(label, Unescape(destination)); // the first definition of a label wins
                    continue;
                }

                paragraphListIndent = listMarker ? listOffset : -1;
            }

            paragraph.Add((lineNumber, body));
            result.Add(new ContentLine(lineNumber, offset, body, Role.Inline, raw));
        }

        return result;
    }

    private static (string Content, int Offset) StripBlockQuotes(string raw)
    {
        int i = 0;
        while (true)
        {
            int j = i;
            int spaces = 0;
            while (j < raw.Length && raw[j] == ' ' && spaces < 3)
            {
                j++;
                spaces++;
            }

            if (j < raw.Length && raw[j] == '>')
            {
                i = j + 1;
                if (i < raw.Length && (raw[i] == ' ' || raw[i] == '\t'))
                {
                    i++;
                }

                continue;
            }

            return (raw[i..], i);
        }
    }

    private static (string Body, int Offset, bool Marker) StripListMarker(string line)
    {
        int i = 0;
        while (i < line.Length && i < 3 && line[i] == ' ')
        {
            i++;
        }

        int markerEnd;
        if (i < line.Length && line[i] is '-' or '+' or '*')
        {
            markerEnd = i + 1;
        }
        else
        {
            int digits = i;
            while (digits < line.Length && digits - i < 9 && char.IsAsciiDigit(line[digits]))
            {
                digits++;
            }

            if (digits == i || digits >= line.Length || line[digits] is not ('.' or ')'))
            {
                return (line, 0, false);
            }

            markerEnd = digits + 1;
        }

        if (markerEnd < line.Length && line[markerEnd] is not (' ' or '\t'))
        {
            return (line, 0, false);
        }

        int contentStart = markerEnd;
        int spaces = 0;
        while (contentStart < line.Length && line[contentStart] is ' ' or '\t' && spaces < 4)
        {
            contentStart++;
            spaces++;
        }

        if (spaces == 4 && contentStart < line.Length)
        {
            contentStart = markerEnd + 1; // five or more spaces: the content is indented code, one space belongs to the marker
        }

        return (line[contentStart..], contentStart, true);
    }

    private static int IndentWidth(string line)
    {
        int width = 0;
        foreach (char c in line)
        {
            if (c == ' ')
            {
                width++;
            }
            else if (c == '\t')
            {
                width += 4 - (width % 4);
            }
            else
            {
                break;
            }
        }

        return width;
    }

    private static bool IsFenceClose(string line, char fenceChar, int fenceLength)
    {
        string trimmed = line.Trim(' ', '\t');
        if (trimmed.Length < fenceLength)
        {
            return false;
        }

        foreach (char c in trimmed)
        {
            if (c != fenceChar)
            {
                return false;
            }
        }

        return true;
    }

    private static string AtxContent(string value)
    {
        string content = value.Trim(' ', '\t');
        int end = content.Length;
        while (end > 0 && content[end - 1] == '#')
        {
            end--;
        }

        if (end == 0)
        {
            return string.Empty; // only the closing sequence
        }

        if (end < content.Length && content[end - 1] is ' ' or '\t')
        {
            return content[..end].TrimEnd(' ', '\t');
        }

        return content;
    }

    private static bool HtmlBlockStart(string line, bool inParagraph, out HtmlEnd end, out string endText, out Role role)
    {
        end = HtmlEnd.None;
        endText = string.Empty;
        role = Role.Html;
        string trimmed = line.TrimStart(' ');
        if (line.Length - trimmed.Length > 3 || trimmed.Length < 2 || trimmed[0] != '<')
        {
            return false;
        }

        Match raw = RawTextBlockStart().Match(line);
        if (raw.Success)
        {
            end = HtmlEnd.Contains;
            endText = "</" + raw.Groups[1].Value;
            return true;
        }

        if (trimmed.StartsWith("<!--", StringComparison.Ordinal))
        {
            end = HtmlEnd.Contains;
            endText = "-->";
            role = Role.Skip;
            return true;
        }

        if (trimmed.StartsWith("<?", StringComparison.Ordinal))
        {
            end = HtmlEnd.Contains;
            endText = "?>";
            role = Role.Skip;
            return true;
        }

        if (trimmed.StartsWith("<![CDATA[", StringComparison.Ordinal))
        {
            end = HtmlEnd.Contains;
            endText = "]]>";
            role = Role.Skip;
            return true;
        }

        if (trimmed.Length > 2 && trimmed[1] == '!' && char.IsAsciiLetter(trimmed[2]))
        {
            end = HtmlEnd.Contains;
            endText = ">";
            role = Role.Skip;
            return true;
        }

        Match block = BlockTagStart().Match(line);
        if (block.Success && BlockTags.Contains(block.Groups[1].Value))
        {
            end = HtmlEnd.BlankLine;
            return true;
        }

        // Any other complete tag alone on its line starts a block, but cannot interrupt a paragraph (CommonMark type 7).
        if (!inParagraph)
        {
            Match open = OpenTag().Match(trimmed);
            Match close = CloseTag().Match(trimmed);
            Match tag = open.Success ? open : close;
            if (tag.Success && string.IsNullOrWhiteSpace(trimmed[tag.Length..]))
            {
                end = HtmlEnd.BlankLine;
                return true;
            }
        }

        return false;
    }

    private static string NormalizeLabel(string label)
    {
        var builder = new StringBuilder(label.Length);
        bool space = false;
        foreach (char c in label.Trim())
        {
            if (char.IsWhiteSpace(c))
            {
                space = true;
                continue;
            }

            if (space && builder.Length > 0)
            {
                builder.Append(' ');
            }

            space = false;
            builder.Append(c);
        }

        return builder.ToString().ToUpperInvariant().ToLowerInvariant();
    }

    /// <summary>Backslash escapes and character references decoded, as CommonMark does for link destinations and attribute values.</summary>
    private static string Unescape(string value)
    {
        if (value.IndexOf('\\') < 0 && value.IndexOf('&') < 0)
        {
            return value;
        }

        var builder = new StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c == '\\' && i + 1 < value.Length && IsAsciiPunctuation(value[i + 1]))
            {
                builder.Append(value[++i]);
            }
            else if (c == '&' && CharacterReference().Match(value, i) is { Success: true } reference)
            {
                builder.Append(WebUtility.HtmlDecode(reference.Value));
                i += reference.Length - 1;
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    /// <summary>The characters CommonMark lets a backslash escape: ASCII punctuation.</summary>
    private static bool IsAsciiPunctuation(char c) => c is (>= '!' and <= '/') or (>= ':' and <= '@') or (>= '[' and <= '`') or (>= '{' and <= '~');

    // ---- Plain text of a heading (mdast-util-to-string) ----

    private static void AppendPlain(string s, IReadOnlyDictionary<string, string> definitions, IReadOnlySet<string> footnotes, StringBuilder output)
    {
        int i = 0;
        while (i < s.Length)
        {
            char c = s[i];
            switch (c)
            {
                case '\\':
                    if (i + 1 < s.Length && IsAsciiPunctuation(s[i + 1]))
                    {
                        output.Append(s[i + 1]);
                        i += 2;
                    }
                    else
                    {
                        output.Append(i + 1 < s.Length ? "\\" : string.Empty); // a backslash at the end of a line is a hard break
                        i++;
                    }

                    continue;
                case '`':
                    i = AppendCodeSpan(s, i, output);
                    continue;
                case '!' when i + 1 < s.Length && s[i + 1] == '[':
                    if (TryParseLink(s, i + 1, definitions, out LinkSyntax image))
                    {
                        AppendPlain(s[image.LabelStart..image.LabelEnd], definitions, footnotes, output); // the image's alt text
                        i = image.End;
                        continue;
                    }

                    break;
                case '[':
                    if (i + 1 < s.Length && s[i + 1] == '^' && FootnoteReferenceEnd(s, i, footnotes) is int footnoteEnd)
                    {
                        i = footnoteEnd; // a footnote reference has no text
                        continue;
                    }

                    if (TryParseLink(s, i, definitions, out LinkSyntax link))
                    {
                        AppendPlain(s[link.LabelStart..link.LabelEnd], definitions, footnotes, output);
                        i = link.End;
                        continue;
                    }

                    break;
                case '<':
                    if (Autolink().Match(s, i) is { Success: true } autolink)
                    {
                        output.Append(s, i + 1, autolink.Length - 2);
                        i += autolink.Length;
                        continue;
                    }

                    break;
                case '&':
                    if (CharacterReference().Match(s, i) is { Success: true } reference)
                    {
                        output.Append(WebUtility.HtmlDecode(reference.Value));
                        i += reference.Length;
                        continue;
                    }

                    break;
                case '_':
                    int run = i;
                    while (run < s.Length && s[run] == '_')
                    {
                        run++;
                    }

                    if (!IsEmphasisDelimiter(s, i, run))
                    {
                        output.Append(s, i, run - i);
                    }

                    i = run;
                    continue;
            }

            output.Append(c);
            i++;
        }
    }

    // A run of underscores that can open or close emphasis (CommonMark's flanking rules for '_'); intraword ones are text.
    private static bool IsEmphasisDelimiter(string s, int start, int end)
    {
        char before = start > 0 ? s[start - 1] : ' ';
        char after = end < s.Length ? s[end] : ' ';
        bool beforeSpace = char.IsWhiteSpace(before);
        bool afterSpace = char.IsWhiteSpace(after);
        bool beforePunct = char.IsPunctuation(before) || char.IsSymbol(before);
        bool afterPunct = char.IsPunctuation(after) || char.IsSymbol(after);
        bool leftFlanking = !afterSpace && (!afterPunct || beforeSpace || beforePunct);
        bool rightFlanking = !beforeSpace && (!beforePunct || afterSpace || afterPunct);
        bool canOpen = leftFlanking && (!rightFlanking || beforePunct);
        bool canClose = rightFlanking && (!leftFlanking || afterPunct);
        return canOpen || canClose;
    }

    private static int AppendCodeSpan(string s, int start, StringBuilder output)
    {
        int run = start;
        while (run < s.Length && s[run] == '`')
        {
            run++;
        }

        int length = run - start;
        int close = FindBacktickRun(s, run, length);
        if (close < 0)
        {
            output.Append(s, start, length);
            return run;
        }

        string code = s[run..close].Replace('\n', ' ');
        if (code.Length >= 2 && code[0] == ' ' && code[^1] == ' ' && code.Trim(' ').Length > 0)
        {
            code = code[1..^1];
        }

        output.Append(code);
        return close + length;
    }

    /// <summary>Index of the next backtick run of exactly <paramref name="length"/> at or after <paramref name="from"/>, or -1.</summary>
    private static int FindBacktickRun(string s, int from, int length)
    {
        int i = from;
        while (i < s.Length)
        {
            if (s[i] != '`')
            {
                i++;
                continue;
            }

            int run = i;
            while (run < s.Length && s[run] == '`')
            {
                run++;
            }

            if (run - i == length)
            {
                return i;
            }

            i = run;
        }

        return -1;
    }

    private static int? FootnoteReferenceEnd(string s, int start, IReadOnlySet<string> footnotes)
    {
        int close = s.IndexOf(']', start + 2);
        if (close < 0)
        {
            return null;
        }

        string label = s[(start + 2)..close];
        return label.Length > 0 && !label.Any(char.IsWhiteSpace) && footnotes.Contains(NormalizeLabel(label)) ? close + 1 : null;
    }

    // ---- Link syntax ----

    private readonly record struct LinkSyntax(int LabelStart, int LabelEnd, int End, string Destination);

    /// <summary>A link starting at the '[' at <paramref name="open"/>: inline, full, collapsed or shortcut reference.</summary>
    private static bool TryParseLink(string s, int open, IReadOnlyDictionary<string, string> definitions, out LinkSyntax link)
    {
        link = default;
        int close = FindClosingBracket(s, open);
        if (close < 0)
        {
            return false;
        }

        int after = close + 1;
        if (after < s.Length && s[after] == '(' && TryParseDestination(s, after, out string destination, out int end))
        {
            link = new LinkSyntax(open + 1, close, end, destination);
            return true;
        }

        string label = s[(open + 1)..close];
        if (after < s.Length && s[after] == '[')
        {
            int refClose = s.IndexOf(']', after + 1);
            if (refClose >= 0)
            {
                string reference = s[(after + 1)..refClose];
                if (definitions.TryGetValue(NormalizeLabel(reference.Length == 0 ? label : reference), out string? target))
                {
                    link = new LinkSyntax(open + 1, close, refClose + 1, target);
                    return true;
                }

                return false;
            }
        }

        if (label.Length > 0 && definitions.TryGetValue(NormalizeLabel(label), out string? shortcut))
        {
            link = new LinkSyntax(open + 1, close, after, shortcut);
            return true;
        }

        return false;
    }

    private static int FindClosingBracket(string s, int open)
    {
        int depth = 0;
        for (int i = open + 1; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\\')
            {
                i++;
            }
            else if (c == '`')
            {
                int run = i;
                while (run < s.Length && s[run] == '`')
                {
                    run++;
                }

                int closeRun = FindBacktickRun(s, run, run - i);
                i = closeRun < 0 ? run - 1 : closeRun + (run - i) - 1;
            }
            else if (c == '[')
            {
                depth++;
            }
            else if (c == ']')
            {
                if (depth == 0)
                {
                    return i;
                }

                depth--;
            }
        }

        return -1;
    }

    private static bool TryParseDestination(string s, int paren, out string destination, out int end)
    {
        destination = string.Empty;
        end = -1;
        int i = paren + 1;
        while (i < s.Length && s[i] is ' ' or '\t')
        {
            i++;
        }

        string raw;
        if (i < s.Length && s[i] == '<')
        {
            int close = i + 1;
            while (close < s.Length && s[close] != '>' && s[close] != '<')
            {
                close += s[close] == '\\' ? 2 : 1;
            }

            if (close >= s.Length || s[close] != '>')
            {
                return false;
            }

            raw = s[(i + 1)..close];
            i = close + 1;
        }
        else
        {
            int start = i;
            int depth = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    i += 2;
                    continue;
                }

                if (char.IsWhiteSpace(c) || char.IsControl(c))
                {
                    break;
                }

                if (c == '(')
                {
                    depth++;
                }
                else if (c == ')')
                {
                    if (depth == 0)
                    {
                        break;
                    }

                    depth--;
                }

                i++;
            }

            raw = s[start..i];
        }

        while (i < s.Length && s[i] is ' ' or '\t')
        {
            i++;
        }

        if (i < s.Length && s[i] is '"' or '\'' or '(')
        {
            char closer = s[i] == '(' ? ')' : s[i];
            int j = i + 1;
            while (j < s.Length && s[j] != closer)
            {
                j += s[j] == '\\' ? 2 : 1;
            }

            if (j >= s.Length)
            {
                return false;
            }

            i = j + 1;
            while (i < s.Length && s[i] is ' ' or '\t')
            {
                i++;
            }
        }

        if (i >= s.Length || s[i] != ')')
        {
            return false;
        }

        destination = Unescape(raw);
        end = i + 1;
        return true;
    }

    /// <summary>Collects links and explicit ids from the content lines.</summary>
    private sealed class Collector(int maxLinks, IReadOnlyDictionary<string, string> definitions, IReadOnlySet<string> footnotes)
    {
        public List<LinkReference> Links { get; } = [];

        public HashSet<string> Ids { get; } = new(StringComparer.Ordinal);

        public bool Truncated { get; private set; }

        public ContentLine Line { get; set; }

        public void ScanInline(string s, int start, int end, bool tagsOnly)
        {
            int i = start;
            while (i < end)
            {
                char c = s[i];
                if (!tagsOnly)
                {
                    if (c == '\\')
                    {
                        i += 2;
                        continue;
                    }

                    if (c == '`')
                    {
                        int run = i;
                        while (run < end && s[run] == '`')
                        {
                            run++;
                        }

                        int close = FindBacktickRun(s[..end], run, run - i);
                        i = close < 0 ? run : close + (run - i);
                        continue;
                    }

                    if (c == '[' || (c == '!' && i + 1 < end && s[i + 1] == '['))
                    {
                        int open = c == '!' ? i + 1 : i;
                        if (open + 1 < end && s[open + 1] == '^' && FootnoteReferenceEnd(s[..end], open, footnotes) is int footnoteEnd)
                        {
                            i = footnoteEnd;
                            continue;
                        }

                        if (TryParseLink(s[..end], open, definitions, out LinkSyntax link))
                        {
                            Add(i, link.Destination, c == '!' ? LinkReferenceKind.Image : LinkReferenceKind.Link);
                            ScanInline(s, link.LabelStart, link.LabelEnd, tagsOnly: false); // an image inside a link's text (a badge)
                            i = link.End;
                            continue;
                        }

                        i = open + 1;
                        continue;
                    }
                }

                if (c == '<')
                {
                    if (!tagsOnly && Autolink().Match(s, i) is { Success: true, Length: var autolinkLength } && i + autolinkLength <= end)
                    {
                        i += autolinkLength; // <https://...>: an absolute URL, never checked
                        continue;
                    }

                    Match tag = OpenTag().Match(s, i);
                    if (tag.Success && i + tag.Length <= end)
                    {
                        AddTag(i, tag.Groups[1].Value, tag.Groups[2].Value);
                        i += tag.Length;
                        continue;
                    }

                    Match other = OtherInlineHtml().Match(s, i);
                    if (other.Success && i + other.Length <= end)
                    {
                        i += other.Length;
                        continue;
                    }
                }

                i++;
            }
        }

        private void AddTag(int position, string tagName, string attributes)
        {
            string tag = tagName.ToLowerInvariant();
            foreach (Match attribute in Attribute().Matches(attributes))
            {
                string name = attribute.Groups[1].Value.ToLowerInvariant();
                string value = Unescape(attribute.Groups[2].Success ? attribute.Groups[2].Value
                    : attribute.Groups[3].Success ? attribute.Groups[3].Value : attribute.Groups[4].Value);
                switch (name)
                {
                    case "id":
                    case "name" when tag == "a":
                        if (value.Length > 0)
                        {
                            Ids.Add(value);
                        }

                        break;
                    case "href":
                        Add(position, value, LinkReferenceKind.Link);
                        break;
                    case "src":
                        Add(position, value, HtmlLinkScanner.KindOfSource(tag));
                        break;
                    case "poster":
                        Add(position, value, LinkReferenceKind.Image);
                        break;
                }
            }
        }

        private void Add(int position, string target, LinkReferenceKind kind)
        {
            if (string.IsNullOrWhiteSpace(target))
            {
                return;
            }

            if (Links.Count >= maxLinks)
            {
                Truncated = true;
                return;
            }

            Links.Add(new LinkReference(Line.LineNumber, Line.Offset + position + 1, target, kind, ScannedLinks.ContextOf(Line.Raw)));
        }
    }
}
