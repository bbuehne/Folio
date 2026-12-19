using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace Folio.Core.Export;

/// <summary>
/// The plain-text form of a cleaned clipboard selection of an HTML document (folio-u6y.8, ADR 0623): the host's port of the
/// Markdown page's writer (<c>src/Folio.Web/src/clipboard/plainText.ts</c>, ADR 0620). Blocks on their own lines with a blank
/// line between paragraphs, list items as <c>- </c> or <c>1. </c> with their text indented under the marker, quotes as
/// <c>&gt; </c>, table cells separated by a tab, code exactly as written, an image as its alt text in brackets. Lines end
/// with <c>\n</c> (the host writes CRLF). Pure.
/// </summary>
public static partial class HtmlClipboardText
{
    /// <summary>Blocks with a blank line before and after (the rest get a line break).</summary>
    private static readonly HashSet<string> Spaced = new(StringComparer.Ordinal)
    {
        "p", "h1", "h2", "h3", "h4", "h5", "h6", "pre", "blockquote", "table", "hr", "dl", "figure", "details", "ul", "ol",
    };

    /// <summary>Elements whose whitespace-only text children are source formatting, not content.</summary>
    private static readonly HashSet<string> Structural = new(StringComparer.Ordinal)
    {
        "ul", "ol", "table", "thead", "tbody", "tfoot", "tr", "blockquote", "dl", "div", "details", "figure", "section", "article",
        "header", "footer", "aside", "nav", "main",
    };

    [GeneratedRegex("[\\t\\n\\r ]+", RegexOptions.CultureInvariant)]
    private static partial Regex Whitespace();

    /// <summary>The text of <paramref name="root"/>, the cleaned selection.</summary>
    public static string Write(IElement root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var output = new Builder();
        foreach (INode child in root.ChildNodes)
        {
            Walk(child, output, inPre: false);
        }

        return output.Text;
    }

    private static string ListMarker(IElement item)
    {
        IElement? list = item.ParentElement;
        if (list?.LocalName != "ol")
        {
            return "- ";
        }

        int start = int.TryParse(list.GetAttribute("start") ?? "1", NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value) ? value : 1;
        int index = list.Children.Where(c => c.LocalName == "li").ToList().IndexOf(item);
        return (start + Math.Max(0, index)).ToString(CultureInfo.InvariantCulture) + ". ";
    }

    private static void Walk(INode node, Builder output, bool inPre)
    {
        if (node.NodeType == NodeType.Text)
        {
            string value = node.TextContent;
            if (inPre)
            {
                output.Write(value, raw: true);
                return;
            }

            string parent = node.ParentElement?.LocalName ?? string.Empty;
            if (value.Trim().Length == 0 && Structural.Contains(parent))
            {
                return;
            }

            output.Write(Whitespace().Replace(value, " "));
            return;
        }

        if (node is not IElement element)
        {
            return;
        }

        string tag = element.LocalName;
        void Children(bool pre)
        {
            foreach (INode child in element.ChildNodes)
            {
                Walk(child, output, pre);
            }
        }

        switch (tag)
        {
            case "br":
                output.Write("\n", raw: true);
                return;
            case "img":
            {
                string alt = element.GetAttribute("alt") ?? string.Empty;
                if (alt.Length > 0)
                {
                    output.Write($"[{alt}]");
                }

                return;
            }

            case "hr":
                output.BreakLine(2);
                output.Write("---");
                output.BreakLine(2);
                return;
            case "td":
            case "th":
                if (element.PreviousElementSibling is not null)
                {
                    output.Write("\t", raw: true);
                }

                Children(inPre);
                return;
            case "li":
            {
                string marker = ListMarker(element);
                string outer = output.Prefix;
                output.BreakLine(1);
                output.Prefix = outer + new string(' ', marker.Length);
                output.Marker(marker);
                Children(inPre);
                output.Prefix = outer;
                output.BreakLine(1);
                return;
            }

            case "blockquote":
            {
                string outer = output.Prefix;
                output.BreakLine(2);
                output.Prefix = outer + "> ";
                Children(inPre);
                output.Prefix = outer;
                output.BreakLine(2);
                return;
            }
        }

        bool block = HtmlClipboardRtf.BlockTags.Contains(tag);
        // A list inside a list item continues the item: a line break, not a blank line.
        bool nestedList = tag is "ul" or "ol" && element.ParentElement?.LocalName == "li";
        int gap = Spaced.Contains(tag) && !nestedList ? 2 : 1;
        if (block)
        {
            output.BreakLine(gap);
        }

        Children(inPre || tag == "pre");
        if (block)
        {
            output.BreakLine(gap);
        }
    }

    private sealed class Builder
    {
        private readonly StringBuilder _out = new();
        private int _breaks;
        private bool _lineStart = true;
        private bool _afterMarker;

        /// <summary>Written at the start of every line (list indent, quote markers).</summary>
        public string Prefix { get; set; } = string.Empty;

        public string Text
        {
            get
            {
                string text = _out.ToString().TrimEnd('\n');
                return text.Length == 0 ? string.Empty : text + "\n";
            }
        }

        /// <summary>Asks for a line break (1) or a blank line (2) before the next text.</summary>
        public void BreakLine(int count)
        {
            if (_out.Length > 0 && !_afterMarker)
            {
                _breaks = Math.Max(_breaks, count);
            }
        }

        private void FlushBreaks()
        {
            if (_breaks == 0)
            {
                return;
            }

            while (_out.Length > 0 && _out[^1] == ' ')
            {
                _out.Length--;
            }

            int have = 0;
            for (int i = _out.Length - 1; i >= 0 && _out[i] == '\n'; i--)
            {
                have++;
            }

            _out.Append('\n', Math.Max(0, _breaks - have));
            _breaks = 0;
            _lineStart = true;
        }

        /// <summary>Starts a list item: the marker takes the place of the indent's end on this line.</summary>
        public void Marker(string marker)
        {
            FlushBreaks();
            if (!_lineStart)
            {
                _out.Append('\n');
            }

            _out.Append(Prefix.AsSpan(0, Math.Max(0, Prefix.Length - marker.Length))).Append(marker);
            _lineStart = false;
            _afterMarker = true;
        }

        /// <summary>Writes text. Not <paramref name="raw"/>: whitespace is already collapsed, and leading spaces of a line are dropped.</summary>
        public void Write(string text, bool raw = false)
        {
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                {
                    FlushBreaks();
                    _out.Append('\n');
                    _lineStart = true;
                }

                string value = lines[i];
                if (!raw && (_lineStart || _breaks > 0 || (_out.Length > 0 && _out[^1] == ' ')))
                {
                    value = value.TrimStart(' ');
                }

                if (value.Length == 0)
                {
                    continue;
                }

                FlushBreaks();
                if (_lineStart)
                {
                    _out.Append(Prefix);
                    _lineStart = false;
                }

                _out.Append(value);
                _afterMarker = false;
            }
        }
    }
}
