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
}
