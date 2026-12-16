using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Folio.Core.Latex;

/// <summary>A reading position in the PDF view: the page at the top of the view and how far into it, as fractions (ADR 0203).</summary>
/// <param name="Page">1-based page number.</param>
/// <param name="Top">How far the view's top edge is into the page, as a fraction of its height (0 to 1).</param>
/// <param name="Left">How far the view's left edge is into the page width (0 to 1).</param>
public sealed record PdfPosition(int Page, double Top, double Left)
{
    /// <summary>The top of the document.</summary>
    public static PdfPosition Start { get; } = new(1, 0, 0);
}

/// <summary>What the find bar asks the PDF view for.</summary>
public enum PdfFindOperation
{
    Start = 0,
    Next,
    Previous,
    Stop,
}

/// <summary>Why the PDF view could not show a PDF (a fixed set: the page never sends text taken from the PDF).</summary>
public enum PdfViewFailure
{
    Invalid = 0,
    Missing,
    Password,
    Unexpected,
}

/// <summary>A message from the PDF view page, after validation (<see cref="PdfViewChannel.ParsePageMessage"/>).</summary>
public abstract record PdfPageMessage;

/// <summary>The page has loaded and listens.</summary>
public sealed record PdfPageReady : PdfPageMessage;

/// <summary>Revision <paramref name="Revision"/> is shown (its first visible page is drawn).</summary>
public sealed record PdfPageOpened(long Revision, int PageCount) : PdfPageMessage;

/// <summary>Revision <paramref name="Revision"/> could not be shown; the previous one, if any, is still shown.</summary>
public sealed record PdfPageFailed(long Revision, PdfViewFailure Reason) : PdfPageMessage;

/// <summary>The reader scrolled.</summary>
public sealed record PdfPagePosition(long Revision, PdfPosition Position) : PdfPageMessage;

/// <summary>Ctrl+wheel in the page: the reader wants this content zoom.</summary>
public sealed record PdfPageZoomRequest(double Zoom) : PdfPageMessage;

/// <summary>A double-click on a page, in PDF points (for SyncTeX inverse search).</summary>
public sealed record PdfPagePointer(long Revision, int Page, double X, double Y) : PdfPageMessage;

/// <summary>Find counts: the 1-based current match (0: none) and the total.</summary>
public sealed record PdfPageFindResult(int Current, int Total) : PdfPageMessage;

/// <summary>
/// The message channel between the host and the PDF view page (folio-7kw.4, ADR 0203). The page runs pdf.js on user content in the
/// user-content WebView2 environment and has no Folio bridge; WebView2's plain web messages carry only the messages here. This is
/// the host's half: it refuses anything from the page that is not exactly one of these messages (the same rules as the page's
/// <c>src/pdfview/protocol.ts</c>), and writes the host's messages. A page subverted by a malicious PDF can therefore say nothing
/// beyond a scroll position, a zoom wish, a double-click point and find counts, all range-checked.
/// </summary>
public static class PdfViewChannel
{
    /// <summary>The channel version both sides speak.</summary>
    public const int Version = 1;

    /// <summary>Longest message the host reads from the page; every valid one is far shorter.</summary>
    public const int MaxMessageLength = 1024;

    /// <summary>Most pages a position can name (a bound for validation, far beyond any real document).</summary>
    public const int MaxPage = 100_000;

    /// <summary>Content zoom range (ADR 0734's levels lie inside it).</summary>
    public const double MinZoom = 0.25;

    /// <inheritdoc cref="MinZoom"/>
    public const double MaxZoom = 5;

    /// <summary>Largest PDF coordinate in a pointer message (points; the PDF format caps pages at 14 400 pt).</summary>
    public const double MaxCoordinate = 14_400;

    /// <summary>Most matches a find count can name.</summary>
    public const int MaxMatches = 10_000_000;

    /// <summary>Longest find query sent to the page.</summary>
    public const int MaxQueryLength = 1_000;

    /// <summary>
    /// The page's message, or null when <paramref name="json"/> is not exactly one message of protocol v1: another version, an
    /// unknown type, a missing or extra field, a value of the wrong kind or out of range, or too long.
    /// </summary>
    public static PdfPageMessage? ParsePageMessage(string? json)
    {
        if (string.IsNullOrEmpty(json) || json.Length > MaxMessageLength)
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 4 });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("v", out JsonElement v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out int version) || version != Version
                || !root.TryGetProperty("type", out JsonElement typeElement) || typeElement.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            return typeElement.GetString() switch
            {
                "ready" when HasExactly(root) => new PdfPageReady(),
                "opened" when HasExactly(root, "revision", "pageCount")
                    && Revision(root, out long revision) && Int(root, "pageCount", 0, MaxPage, out int count) => new PdfPageOpened(revision, count),
                "failed" when HasExactly(root, "revision", "reason")
                    && Revision(root, out long revision) && Failure(root, out PdfViewFailure reason) => new PdfPageFailed(revision, reason),
                "position" when HasExactly(root, "revision", "page", "top", "left")
                    && Revision(root, out long revision) && Int(root, "page", 1, MaxPage, out int page)
                    && Number(root, "top", 0, 1, out double top) && Number(root, "left", 0, 1, out double left) =>
                    new PdfPagePosition(revision, new PdfPosition(page, top, left)),
                "zoomRequest" when HasExactly(root, "zoom") && Number(root, "zoom", MinZoom, MaxZoom, out double zoom) => new PdfPageZoomRequest(zoom),
                "pointer" when HasExactly(root, "revision", "page", "x", "y")
                    && Revision(root, out long revision) && Int(root, "page", 1, MaxPage, out int page)
                    && Number(root, "x", 0, MaxCoordinate, out double x) && Number(root, "y", 0, MaxCoordinate, out double y) =>
                    new PdfPagePointer(revision, page, x, y),
                "findResult" when HasExactly(root, "current", "total")
                    && Int(root, "current", 0, MaxMatches, out int current) && Int(root, "total", 0, MaxMatches, out int total) && current <= total =>
                    new PdfPageFindResult(current, total),
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Show revision <paramref name="revision"/> (the page loads <c>document/&lt;revision&gt;.pdf</c>), at <paramref name="restore"/> or the top.</summary>
    public static string Open(long revision, PdfPosition? restore, double zoom, bool dark)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(revision, 1);
        var b = new StringBuilder(160);
        b.Append("{\"v\":1,\"type\":\"open\",\"revision\":").Append(revision.ToString(CultureInfo.InvariantCulture)).Append(",\"restore\":");
        if (restore is null)
        {
            b.Append("null");
        }
        else
        {
            b.Append("{\"page\":").Append(Math.Clamp(restore.Page, 1, MaxPage).ToString(CultureInfo.InvariantCulture))
                .Append(",\"top\":").Append(Format(Math.Clamp(restore.Top, 0, 1)))
                .Append(",\"left\":").Append(Format(Math.Clamp(restore.Left, 0, 1))).Append('}');
        }

        b.Append(",\"zoom\":").Append(Format(ClampZoom(zoom))).Append(",\"theme\":\"").Append(dark ? "dark" : "light").Append("\"}");
        return b.ToString();
    }

    /// <summary>The longest note <see cref="Clear"/> carries; a longer one is cut.</summary>
    public const int MaxNoteLength = 300;

    /// <summary>
    /// Show no PDF, only <paramref name="note"/> (why there is none yet), in the app theme. The page draws the note itself: nothing
    /// WPF draws where the page's window is can be seen (airspace), so the note cannot be an overlay (folio-06s.5).
    /// </summary>
    public static string Clear(bool dark, string note)
    {
        ArgumentNullException.ThrowIfNull(note);
        string text = note.Length > MaxNoteLength ? note[..MaxNoteLength] : note;
        return "{\"v\":1,\"type\":\"clear\",\"theme\":\"" + (dark ? "dark" : "light") + "\",\"note\":" + JsonSerializer.Serialize(text) + "}";
    }

    /// <summary>The tab's content zoom changed.</summary>
    public static string Zoom(double zoom) => "{\"v\":1,\"type\":\"zoom\",\"zoom\":" + Format(ClampZoom(zoom)) + "}";

    /// <summary>The app theme changed: the chrome around the pages follows it.</summary>
    public static string Theme(bool dark) => "{\"v\":1,\"type\":\"theme\",\"theme\":\"" + (dark ? "dark" : "light") + "\"}";

    /// <summary>A find request. The query is cut to <see cref="MaxQueryLength"/> characters.</summary>
    public static string Find(PdfFindOperation operation, string query, bool matchCase, bool wholeWord)
    {
        ArgumentNullException.ThrowIfNull(query);
        string op = operation switch
        {
            PdfFindOperation.Next => "next",
            PdfFindOperation.Previous => "previous",
            PdfFindOperation.Stop => "stop",
            _ => "start",
        };
        string text = query.Length > MaxQueryLength ? query[..MaxQueryLength] : query;
        return "{\"v\":1,\"type\":\"find\",\"op\":\"" + op + "\",\"query\":" + JsonSerializer.Serialize(text)
            + ",\"matchCase\":" + (matchCase ? "true" : "false") + ",\"wholeWord\":" + (wholeWord ? "true" : "false") + "}";
    }

    /// <summary>The path of the PDF of <paramref name="revision"/> on the PDF view's host (what the request filter answers).</summary>
    public static string DocumentPath(long revision) => "/document/" + revision.ToString(CultureInfo.InvariantCulture) + ".pdf";

    /// <summary>The revision a request path names (<c>/document/&lt;n&gt;.pdf</c>, digits only), or null.</summary>
    public static long? ParseDocumentPath(string? absolutePath)
    {
        const string Prefix = "/document/";
        const string Suffix = ".pdf";
        if (absolutePath is null || !absolutePath.StartsWith(Prefix, StringComparison.Ordinal) || !absolutePath.EndsWith(Suffix, StringComparison.Ordinal))
        {
            return null;
        }

        ReadOnlySpan<char> digits = absolutePath.AsSpan(Prefix.Length, absolutePath.Length - Prefix.Length - Suffix.Length);
        if (digits.Length is 0 or > 18)
        {
            return null;
        }

        foreach (char c in digits)
        {
            if (!char.IsAsciiDigit(c)) return null;
        }

        long value = long.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);
        return value >= 1 ? value : null;
    }

    private static double ClampZoom(double zoom) => double.IsFinite(zoom) ? Math.Clamp(zoom, MinZoom, MaxZoom) : 1;

    private static string Format(double value) => Math.Round(value, 6).ToString("0.######", CultureInfo.InvariantCulture);

    private static bool HasExactly(JsonElement root, params string[] fields)
    {
        int count = 0;
        foreach (JsonProperty property in root.EnumerateObject())
        {
            count++;
            if (property.Name is not ("v" or "type") && Array.IndexOf(fields, property.Name) < 0)
            {
                return false;
            }
        }

        return count == fields.Length + 2;
    }

    private static bool Revision(JsonElement root, out long revision)
    {
        revision = 0;
        return root.TryGetProperty("revision", out JsonElement e) && e.ValueKind == JsonValueKind.Number && e.TryGetInt64(out revision) && revision >= 1;
    }

    private static bool Int(JsonElement root, string name, int min, int max, out int value)
    {
        value = 0;
        return root.TryGetProperty(name, out JsonElement e) && e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out value) && value >= min && value <= max;
    }

    private static bool Number(JsonElement root, string name, double min, double max, out double value)
    {
        value = 0;
        return root.TryGetProperty(name, out JsonElement e) && e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out value)
            && double.IsFinite(value) && value >= min && value <= max;
    }

    private static bool Failure(JsonElement root, out PdfViewFailure reason)
    {
        reason = PdfViewFailure.Unexpected;
        if (!root.TryGetProperty("reason", out JsonElement e) || e.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        switch (e.GetString())
        {
            case "invalid": reason = PdfViewFailure.Invalid; return true;
            case "missing": reason = PdfViewFailure.Missing; return true;
            case "password": reason = PdfViewFailure.Password; return true;
            case "unexpected": reason = PdfViewFailure.Unexpected; return true;
            default: return false;
        }
    }
}
