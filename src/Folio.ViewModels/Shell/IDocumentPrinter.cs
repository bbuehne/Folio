using Folio.Core.Export;

namespace Folio.ViewModels.Shell;

/// <summary>A self-contained document to turn into a PDF or paper (folio-u6y.1, ADR 0610).</summary>
/// <param name="Html">The whole file, as the HTML export makes it (images embedded, no script).</param>
/// <param name="Title">The document's name (the header of a printed page).</param>
/// <param name="Layout">Paper, margins and what is printed besides the text.</param>
/// <param name="PreferLightColorScheme">
/// Lay the document out with <c>prefers-color-scheme: light</c> whatever the system prefers (<c>print.theme</c> light, folio-pq3,
/// ADR 0614): an HTML page that has a dark variant prints its light one. False: the system's preference, as the views use.
/// </param>
public sealed record PrintDocumentRequest(string Html, string Title, PdfPageLayout Layout, bool PreferLightColorScheme = false)
{
    /// <summary>
    /// A page the shell shows that is printed as it is now instead of <see cref="Html"/> (folio-o6j, ADR 0849): the isolated HTML
    /// view of a scripted page, settled and with its colour scheme already set. Null: print <see cref="Html"/> in the print view.
    /// </summary>
    public IPrintablePage? LivePage { get; init; }
}

/// <summary>
/// A page on screen that the shell's printer can print as it is (folio-o6j, ADR 0849). Opaque to view models: only the shell's own
/// views implement it, and only the shell's printer uses it.
/// </summary>
public interface IPrintablePage;

/// <summary>A finished PDF to print as it is: the compiled PDF of a LaTeX document (SPEC 5.8; folio-06s.2, ADR 0830).</summary>
/// <param name="Pdf">The whole file. Untrusted content: it was compiled from a <c>.tex</c> file Folio did not write.</param>
/// <param name="Title">The document's name (the print job's name).</param>
/// <param name="PageCount">The page count the PDF view reported, for the dialog's page range; null when unknown.</param>
public sealed record PdfPrintRequest(byte[] Pdf, string Title, int? PageCount);

/// <summary>The answer of <see cref="IDocumentPrinter.RenderPdfAsync"/>: the PDF, or why there is none.</summary>
/// <param name="Pdf">The file's bytes; null when it failed.</param>
/// <param name="Error">What went wrong, in words for the user; null on success.</param>
public sealed record PdfRenderResult(byte[]? Pdf, string? Error);

/// <summary>How a print job ended.</summary>
public enum PrintStatus
{
    /// <summary>The document was handed to the printer.</summary>
    Printed = 0,

    /// <summary>The user closed the print dialog.</summary>
    Cancelled,

    /// <summary>It failed; <see cref="PrintResult.Error"/> says why.</summary>
    Failed,
}

/// <summary>The answer of <see cref="IDocumentPrinter.PrintAsync"/>.</summary>
/// <param name="Status">How the job ended.</param>
/// <param name="Error">What went wrong, in words for the user; null unless <see cref="PrintStatus.Failed"/>.</param>
public sealed record PrintResult(PrintStatus Status, string? Error = null);

/// <summary>
/// The shell service that turns a self-contained HTML document into a PDF or a print job (folio-u6y.1, ADR 0610, 0611). The WPF
/// shell implements it with a hidden, locked-down WebView2 that shows only the document; view models never see WebView2.
/// Both methods are called on the UI thread and never throw for an expected failure (that is a result).
/// </summary>
public interface IDocumentPrinter
{
    /// <summary>Lays the document out on the pages of <see cref="PrintDocumentRequest.Layout"/> and returns the PDF.</summary>
    Task<PdfRenderResult> RenderPdfAsync(PrintDocumentRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Shows the system print dialog and, when the user confirms, prints the document with the choices made there (paper,
    /// printer, copies, page range) and the margins, backgrounds and header and footer of <see cref="PrintDocumentRequest.Layout"/>.
    /// </summary>
    Task<PrintResult> PrintAsync(PrintDocumentRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Shows the system print dialog and, when the user confirms, prints the PDF's own pages with the choices made there
    /// (printer, paper, copies, page range): no margins, header or footer are added (folio-06s.2, ADR 0830).
    /// </summary>
    Task<PrintResult> PrintPdfAsync(PdfPrintRequest request, CancellationToken cancellationToken);
}
