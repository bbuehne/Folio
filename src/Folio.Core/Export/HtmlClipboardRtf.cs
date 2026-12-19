using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace Folio.Core.Export;

/// <summary>
/// The RTF form of a cleaned clipboard selection of an HTML document (folio-u6y.8, ADR 0623): the host's port of the Markdown
/// page's writer (<c>src/Folio.Web/src/clipboard/rtf.ts</c>, ADR 0620), with the same vocabulary and the same output for the
/// same tree: paragraphs, headings (bold, 20/16/14/12/11/10 pt), bold, italic, underline, strike, superscript, subscript,
/// highlight, monospace code (Consolas), hyperlinks (a <c>HYPERLINK</c> field, http, https and mailto only), lists (one list
/// table entry per top-level list, nine levels), tables (single borders), quotes (indented), rules and line breaks.
/// Every piece of text is escaped (<see cref="Escape"/>), so nothing from the document can start a control word or a group.
/// A token image is <c>{\*\folioimage &lt;token&gt;}</c>, which <see cref="RichClipboard.BuildAsync"/> replaces; other images
/// are their alt text. Pure.
/// </summary>
public static partial class HtmlClipboardRtf
{
    private const int Body = 22;
    private const int Code = 20;
    private const int ListIndent = 360;
    private const int QuoteIndent = 567;
    private const int TableWidth = 9360;

    private static readonly Dictionary<string, int> HeadingHalfPoints = new(StringComparer.Ordinal)
    {
        ["h1"] = 40, ["h2"] = 32, ["h3"] = 28, ["h4"] = 24, ["h5"] = 22, ["h6"] = 20,
    };

    internal static readonly HashSet<string> BlockTags = new(StringComparer.Ordinal)
    {
        "p", "div", "h1", "h2", "h3", "h4", "h5", "h6", "pre", "blockquote", "ul", "ol", "li", "table", "thead", "tbody", "tfoot",
        "tr", "hr", "dl", "dt", "dd", "figure", "figcaption", "details", "summary", "section", "article", "header", "footer", "aside",
        "nav", "main", "address", "caption",
    };

    [GeneratedRegex("^folio-export-image-[0-9a-f]{32}-[0-9]+$", RegexOptions.CultureInvariant)]
    private static partial Regex ImageToken();

    [GeneratedRegex("[\\t\\n\\r ]+", RegexOptions.CultureInvariant)]
    private static partial Regex Whitespace();

    [GeneratedRegex("(?:\\\\line )+$", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingLines();

    [GeneratedRegex("text-align:(left|right|center)", RegexOptions.CultureInvariant)]
    private static partial Regex Align();

    /// <summary>The RTF document for <paramref name="root"/>, the cleaned selection.</summary>
    public static string Write(IElement root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var writer = new Writer();
        writer.Blocks(root, new Context(0, null, -1));
        return writer.Document();
    }

    /// <summary>
    /// Escapes text for RTF: <c>\</c>, <c>{</c>, <c>}</c> escaped, tab and line feed as <c>\tab</c> and <c>\line</c>, characters
    /// outside ASCII as <c>\uN?</c> (signed 16-bit), other control characters dropped.
    /// </summary>
    public static string Escape(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var builder = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (c is '\\' or '{' or '}')
            {
                builder.Append('\\').Append(c);
            }
            else if (c == '\t')
            {
                builder.Append("\\tab ");
            }
            else if (c == '\n')
            {
                builder.Append("\\line ");
            }
            else if (c < ' ' || c == '\x7f')
            {
                continue;
            }
            else if (c < 0x80)
            {
                builder.Append(c);
            }
            else
            {
                builder.Append(CultureInfo.InvariantCulture, $"\\u{(short)c}?");
            }
        }

        return builder.ToString();
    }

    private static bool IsBlock(IElement element) => BlockTags.Contains(element.LocalName);

    private sealed class ListDefinition(int id, int start)
    {
        public int Id { get; } = id;

        public int Start { get; } = start;

        public Dictionary<int, bool> Ordered { get; } = [];
    }

    private sealed record Context(int QuoteIndentTwips, ListDefinition? List, int Level)
    {
        public string Indent() => QuoteIndentTwips == 0 ? string.Empty : $"\\li{QuoteIndentTwips.ToString(CultureInfo.InvariantCulture)}";

        public Context Quote() => this with { QuoteIndentTwips = QuoteIndentTwips + QuoteIndent };

        public Context InList(ListDefinition list, int level) => this with { List = list, Level = level };
    }

    private sealed class Writer
    {
        private readonly List<ListDefinition> _lists = [];
        private readonly StringBuilder _body = new();

        public string Document()
        {
            const string fonts = "{\\fonttbl{\\f0\\fswiss\\fcharset0 Calibri;}{\\f1\\fmodern\\fcharset0 Consolas;}}";
            const string colours = "{\\colortbl;\\red5\\green99\\blue193;\\red87\\green96\\blue106;\\red208\\green215\\blue222;}";
            var lists = new StringBuilder();
            if (_lists.Count > 0)
            {
                lists.Append("{\\*\\listtable");
                foreach (ListDefinition list in _lists)
                {
                    lists.Append(ListTableEntry(list));
                }

                lists.Append("}{\\*\\listoverridetable");
                foreach (ListDefinition list in _lists)
                {
                    lists.Append(CultureInfo.InvariantCulture, $"{{\\listoverride\\listid{list.Id}\\listoverridecount0\\ls{list.Id}}}");
                }

                lists.Append('}');
            }

            return $"{{\\rtf1\\ansi\\ansicpg1252\\deff0\\uc1{fonts}{colours}{lists}\\f0\\fs{Body}\n{_body}}}";
        }

        private static string ListTableEntry(ListDefinition list)
        {
            var levels = new StringBuilder();
            for (int level = 0; level < 9; level++)
            {
                bool ordered = list.Ordered.GetValueOrDefault(level);
                int indent = ListIndent * (level + 2);
                int start = level == 0 ? list.Start : 1;
                string text = ordered
                    ? $"{{\\leveltext\\'02\\'0{level.ToString(CultureInfo.InvariantCulture)}.;}}{{\\levelnumbers\\'01;}}"
                    : "{\\leveltext\\'01\\u8226 ?;}{\\levelnumbers;}";
                string nfc = ordered ? "0" : "23";
                levels.Append(CultureInfo.InvariantCulture,
                    $"{{\\listlevel\\levelnfc{nfc}\\levelnfcn{nfc}\\leveljc0\\leveljcn0\\levelfollow0\\levelstartat{start}{text}\\fi-{ListIndent}\\li{indent}\\lin{indent}}}");
            }

            return string.Create(CultureInfo.InvariantCulture, $"{{\\list\\listtemplateid{list.Id}\\listhybrid{levels}{{\\listname ;}}\\listid{list.Id}}}");
        }

        // ---- blocks ----

        public void Blocks(INode parent, Context context)
        {
            var inline = new List<INode>();
            void Flush()
            {
                if (inline.Any(n => n.TextContent.Trim().Length > 0 || (n is IElement e && (e.LocalName == "img" || e.QuerySelector("img") is not null))))
                {
                    Paragraph(inline, context, $"\\fs{Body}");
                }

                inline.Clear();
            }

            foreach (INode child in parent.ChildNodes)
            {
                if (child is IElement element && IsBlock(element))
                {
                    Flush();
                    Block(element, context);
                }
                else
                {
                    inline.Add(child);
                }
            }

            Flush();
        }

        private void Block(IElement element, Context context)
        {
            string tag = element.LocalName;
            if (HeadingHalfPoints.TryGetValue(tag, out int heading))
            {
                Paragraph([.. element.ChildNodes], context, string.Create(CultureInfo.InvariantCulture, $"\\b\\fs{heading}\\sb240"));
                return;
            }

            switch (tag)
            {
                case "p":
                case "dt":
                case "figcaption":
                case "summary":
                case "caption":
                    Paragraph([.. element.ChildNodes], context, tag == "dt" ? $"\\b\\fs{Body}" : $"\\fs{Body}");
                    return;
                case "pre":
                    Paragraph([.. element.ChildNodes], context, $"\\f1\\fs{Code}", pre: true);
                    return;
                case "hr":
                    _body.Append(CultureInfo.InvariantCulture, $"{{\\pard\\plain{context.Indent()}\\brdrb\\brdrs\\brdrw10\\brsp20\\sa120\\par}}\n");
                    return;
                case "blockquote":
                case "dd":
                    Blocks(element, context.Quote());
                    return;
                case "ul":
                case "ol":
                    List(element, context);
                    return;
                case "table":
                    Table(element, context);
                    return;
                default:
                    Blocks(element, context);
                    return;
            }
        }

        private void Paragraph(IReadOnlyList<INode> nodes, Context context, string format, bool pre = false, string listPrefix = "")
        {
            var text = new StringBuilder();
            foreach (INode node in nodes)
            {
                text.Append(Inline(node, code: pre, pre));
            }

            string value = pre ? TrailingLines().Replace(text.ToString(), string.Empty) : text.ToString().TrimStart(' ');
            _body.Append(CultureInfo.InvariantCulture, $"{{\\pard\\plain{(listPrefix.Length == 0 ? context.Indent() : listPrefix)}\\sa120{format} {value}\\par}}\n");
        }

        private void List(IElement list, Context context)
        {
            ListDefinition definition = context.List ?? NewList(list);
            int level = context.List is null ? 0 : context.Level + 1;
            int listLevel = Math.Min(level, 8);
            // A level's kind is fixed by the first list at that depth (the list table has one kind per level).
            bool ordered = definition.Ordered.TryGetValue(listLevel, out bool known) ? known : list.LocalName == "ol";
            definition.Ordered[listLevel] = ordered;
            int number = level == 0 ? definition.Start : 1;
            foreach (IElement item in list.Children)
            {
                if (item.LocalName != "li")
                {
                    continue;
                }

                string marker = ordered ? number.ToString(CultureInfo.InvariantCulture) + "." : "\\u8226 ?";
                number++;
                int indent = (ListIndent * (listLevel + 2)) + context.QuoteIndentTwips;
                string prefix = string.Create(CultureInfo.InvariantCulture,
                    $"\\ls{definition.Id}\\ilvl{listLevel}\\fi-{ListIndent}\\li{indent}{{\\listtext {marker}\\tab}}");
                Context nested = context.InList(definition, level);
                bool first = true;
                var inline = new List<INode>();
                void Flush()
                {
                    if (!first && inline.All(n => n.TextContent.Trim().Length == 0))
                    {
                        inline.Clear();
                        return;
                    }

                    Paragraph(inline, nested, $"\\fs{Body}", pre: false, first ? prefix : $"\\li{indent.ToString(CultureInfo.InvariantCulture)}");
                    first = false;
                    inline.Clear();
                }

                foreach (INode child in item.ChildNodes)
                {
                    if (child is IElement e && e.LocalName is "ul" or "ol")
                    {
                        Flush();
                        List(e, nested);
                    }
                    else if (child is IElement p && p.LocalName == "p")
                    {
                        inline.AddRange(p.ChildNodes);
                        Flush();
                    }
                    else if (child is IElement block && IsBlock(block))
                    {
                        Flush();
                        Block(block, nested.Quote());
                    }
                    else
                    {
                        inline.Add(child);
                    }
                }

                if (inline.Count > 0 || first)
                {
                    Flush();
                }
            }
        }

        private ListDefinition NewList(IElement list)
        {
            int start = int.TryParse(list.GetAttribute("start") ?? "1", NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value) && value >= 0
                ? Math.Min(value, 32767)
                : 1;
            var definition = new ListDefinition(_lists.Count + 1, start);
            _lists.Add(definition);
            return definition;
        }

        private void Table(IElement table, Context context)
        {
            IElement[] rows = [.. table.QuerySelectorAll("tr").Where(r => r.Closest("table") == table)];
            int columns = Math.Max(1, rows.Select(r => r.Children.Count(c => c.LocalName is "td" or "th")).DefaultIfEmpty(0).Max());
            int width = (TableWidth - context.QuoteIndentTwips) / columns;
            const string border = "\\brdrs\\brdrw10\\brdrcf3";
            foreach (IElement row in rows)
            {
                IElement[] cells = [.. row.Children.Where(c => c.LocalName is "td" or "th")];
                var line = new StringBuilder();
                line.Append(CultureInfo.InvariantCulture, $"\\trowd\\trgaph108\\trleft{context.QuoteIndentTwips}");
                for (int i = 0; i < columns; i++)
                {
                    line.Append(CultureInfo.InvariantCulture,
                        $"\\clbrdrt{border}\\clbrdrl{border}\\clbrdrb{border}\\clbrdrr{border}\\cellx{context.QuoteIndentTwips + (width * (i + 1))}");
                }

                line.Append('\n');
                for (int i = 0; i < columns; i++)
                {
                    IElement? cell = i < cells.Length ? cells[i] : null;
                    bool header = cell?.LocalName == "th";
                    var text = new StringBuilder();
                    if (cell is not null)
                    {
                        foreach (INode node in cell.ChildNodes)
                        {
                            text.Append(Inline(node, code: false, pre: false));
                        }
                    }

                    string? align = Align().Match(cell?.GetAttribute("style") ?? string.Empty) is { Success: true } m ? m.Groups[1].Value : null;
                    string alignWord = align == "right" ? "\\qr" : align == "center" ? "\\qc" : "\\ql";
                    line.Append(CultureInfo.InvariantCulture, $"\\pard\\plain\\intbl{alignWord}\\fs{Body}{(header ? "\\b" : string.Empty)} {text.ToString().Trim()}\\cell\n");
                }

                _body.Append(line).Append("\\row\n");
            }

            _body.Append("{\\pard\\plain\\sa120\\fs8 \\par}\n");
        }

        // ---- inline ----

        private static string Inline(INode node, bool code, bool pre)
        {
            if (node.NodeType == NodeType.Text)
            {
                string value = node.TextContent;
                return Escape(pre ? value : Whitespace().Replace(value, " "));
            }

            if (node is not IElement element)
            {
                return string.Empty;
            }

            string Children(bool inner = false)
            {
                var builder = new StringBuilder();
                foreach (INode child in element.ChildNodes)
                {
                    builder.Append(Inline(child, code || inner, pre));
                }

                return builder.ToString();
            }

            switch (element.LocalName)
            {
                case "br":
                    return "\\line ";
                case "img":
                {
                    string src = element.GetAttribute("src") ?? string.Empty;
                    string alt = element.GetAttribute("alt") ?? string.Empty;
                    if (ImageToken().IsMatch(src))
                    {
                        return $"{{\\*\\folioimage {src}}}";
                    }

                    return alt.Length == 0 ? string.Empty : Escape($"[{alt}]");
                }

                case "strong":
                case "b":
                    return $"{{\\b {Children()}}}";
                case "em":
                case "i":
                case "cite":
                case "dfn":
                case "var":
                    return $"{{\\i {Children()}}}";
                case "u":
                case "ins":
                    return $"{{\\ul {Children()}}}";
                case "del":
                case "s":
                case "strike":
                    return $"{{\\strike {Children()}}}";
                case "sup":
                    return $"{{\\super {Children()}}}";
                case "sub":
                    return $"{{\\sub {Children()}}}";
                case "mark":
                    return $"{{\\highlight7 {Children()}}}";
                case "code":
                case "kbd":
                case "samp":
                    return code ? Children() : $"{{\\f1 {Children(inner: true)}}}";
                case "a":
                {
                    string href = element.GetAttribute("href") ?? string.Empty;
                    string inner = Children();
                    if (HtmlSelectionCleaner.SafeLink(href) is null)
                    {
                        return inner;
                    }

                    // Inside the field instruction the URL is a quoted string: escape it like text and drop quotes.
                    string target = Escape(href.Replace("\"", "%22", StringComparison.Ordinal));
                    return $"{{\\field{{\\*\\fldinst{{HYPERLINK \"{target}\"}}}}{{\\fldrslt{{\\ul\\cf1 {inner}}}}}}}";
                }

                default:
                    return Children();
            }
        }
    }
}
