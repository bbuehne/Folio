using System.Text;
using Folio.Core.Settings;

namespace Folio.ViewModels.Documents;

/// <summary>
/// The view a file opened from disk starts in (folio-4x5.15, ADR 0733): the <c>view.defaultMode</c> setting when the file's
/// format offers it, else the nearest view that shows something.
/// </summary>
public static class OpenViewMode
{
    /// <summary>The tab view mode for a setting value.</summary>
    public static ViewMode From(DefaultViewMode mode) => mode switch
    {
        DefaultViewMode.Rendered => ViewMode.Rendered,
        DefaultViewMode.Split => ViewMode.Split,
        _ => ViewMode.Raw,
    };

    /// <summary>
    /// The view for a newly opened file:
    /// <list type="bullet">
    /// <item>a format without a rendered view (plain text, code, LaTeX) is raw, whatever the setting says;</item>
    /// <item>a raster image is rendered: it has no other view (ADR 0875);</item>
    /// <item>a Markdown, CSV/TSV, log, notebook or SVG document larger than the preview limit (<c>largeFile.previewThresholdBytes</c>, SPEC 5.10) is raw:
    /// its preview pane would only say the preview is off, so Rendered would show nothing and Split half a notice;</item>
    /// <item>an HTML page larger than the same limit is raw too (folio-8gx.1, ADR 0804): its isolated view has no limit of
    /// its own, but a 50 MB page took 21 s and about 4 GB in the WebView2 processes to draw. Choosing Rendered still
    /// draws it;</item>
    /// <item>otherwise the setting.</item>
    /// </list>
    /// </summary>
    /// <param name="format">The file's format.</param>
    /// <param name="preferred">The <c>view.defaultMode</c> setting.</param>
    /// <param name="text">The document text (only measured when the preview limit could matter).</param>
    /// <param name="previewThresholdBytes">The preview limit, in UTF-8 bytes of the text (as the page measures it).</param>
    public static ViewMode ForOpenedFile(FormatInfo format, DefaultViewMode preferred, string text, long previewThresholdBytes)
    {
        ArgumentNullException.ThrowIfNull(format);
        ArgumentNullException.ThrowIfNull(text);
        ViewMode mode = From(preferred);
        if (mode != ViewMode.Raw && ExceedsPreviewLimit(text, previewThresholdBytes))
        {
            mode = ViewMode.Raw;
        }

        return format.NearestViewMode(mode);
    }

    /// <summary>True when the UTF-8 size of <paramref name="text"/> is above <paramref name="thresholdBytes"/> (the page's rule, ADR 0215).</summary>
    internal static bool ExceedsPreviewLimit(string text, long thresholdBytes)
    {
        // A UTF-16 code unit is 1 to 3 UTF-8 bytes, so only the band in between needs counting.
        if (text.Length > thresholdBytes)
        {
            return true;
        }

        if ((long)text.Length * 3 <= thresholdBytes)
        {
            return false;
        }

        return Encoding.UTF8.GetByteCount(text) > thresholdBytes;
    }
}
