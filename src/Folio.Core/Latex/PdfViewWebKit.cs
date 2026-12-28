namespace Folio.Core.Latex;

/// <summary>
/// The PDF view in WebKit (ADR 0894). WebKit lets an app answer only a scheme of its own, so <c>folio-pdf</c> stands for the <c>https</c> of
/// <see cref="PdfViewHosting"/>, which keeps every rule. The messages are those of <see cref="PdfViewChannel"/>.
/// </summary>
public static class PdfViewWebKit
{
    public const string Scheme = "folio-pdf";

    /// <summary>The page's address.</summary>
    public const string PageUrl = Scheme + "://" + PdfViewHosting.Host + "/pdf-viewer.html";

    /// <summary>The script message handler the page posts to (<c>src/pdfview/host.ts</c>).</summary>
    public const string Handler = "folioPdf";

    /// <summary>The body of an asynchronous call in the page that hands it a message, the argument <see cref="Argument"/>.</summary>
    public const string Receive = "window.folioPdfReceive(" + Argument + ")";

    public const string Argument = "json";

    private const string Start = Scheme + "://";

    /// <summary>What <paramref name="address"/> is to <see cref="PdfViewHosting.Classify"/>; null for an address of any other scheme.</summary>
    public static string? ToLogical(string? address) =>
        address is not null && address.StartsWith(Start, StringComparison.OrdinalIgnoreCase) ? string.Concat("https://", address.AsSpan(Start.Length)) : null;

    /// <summary>Whether a message comes from Folio's page: its scheme and host, no port, in the main frame.</summary>
    public static bool IsPage(string? scheme, string? host, long port, bool mainFrame) =>
        mainFrame && port == 0 && string.Equals(scheme, Scheme, StringComparison.OrdinalIgnoreCase) && string.Equals(host, PdfViewHosting.Host, StringComparison.OrdinalIgnoreCase);
}
