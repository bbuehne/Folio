using System.Globalization;

namespace Folio.Core.Export;

/// <summary>Reads the theme an exported HTML document was written in (folio-u6y.1, ADR 0610).</summary>
public static class ExportedTheme
{
    private const string LightRoot = "<html data-folio-theme=\"light\"";

    /// <summary>
    /// True when the document's root element declares the light theme (<c>buildExportDocument</c> writes it as the first
    /// element). Anything else (dark, high contrast, a document without the marker) is not light, so it is printed with its
    /// backgrounds.
    /// </summary>
    public static bool IsLight(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        // The root element is the second line of the file; a short prefix is enough and keeps a megabyte of data: URLs out of it.
        ReadOnlySpan<char> head = html.AsSpan(0, Math.Min(html.Length, 256));
        return head.Contains(LightRoot, StringComparison.Ordinal);
    }

    private const string ThemedRoot = "<html data-folio-theme=\"";
    private const string SheetRule = "@page { background: #";

    /// <summary>
    /// The colour of the whole sheet that an exported document in a dark theme states (<c>@page { background }</c>, <c>pageStyle</c> in
    /// document.ts, ADR 0811); null for a light one and for a document Folio did not write. For an engine that does not paint that rule.
    /// </summary>
    public static SheetColor? SheetColor(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        if (!html.AsSpan(0, Math.Min(html.Length, 256)).Contains(ThemedRoot, StringComparison.Ordinal)) return null;
        // The rule stands alone right before the end of the head. The same words in the text of the document come after it.
        int end = html.IndexOf("</head>", StringComparison.Ordinal);
        int rule = end < 0 ? -1 : html.LastIndexOf(SheetRule, end, StringComparison.Ordinal);
        if (rule < 0 || rule + SheetRule.Length + 7 > end) return null;
        ReadOnlySpan<char> hex = html.AsSpan(rule + SheetRule.Length, 7);
        return hex[6] == ';' && int.TryParse(hex[..6], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int value)
            ? new SheetColor((value >> 16) / 255.0, ((value >> 8) & 255) / 255.0, (value & 255) / 255.0)
            : null;
    }
}
