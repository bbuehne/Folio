using Folio.Core.Ipc;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Editor;

namespace Folio.ViewModels;

/// <summary>The render report of a tab, for <c>folio mcp</c>'s <c>render_report</c> (folio-8mi, ADR 0713).</summary>
public sealed partial class DocumentTabViewModel
{
    /// <summary>
    /// What the tab's rendered view shows and the problems in it. Markdown and CSV/TSV ask the editor page (read only); an
    /// HTML document says <c>isolated</c> (its view is never inspected, ADR 0400), and so does LaTeX (its PDF view, ADR 0203);
    /// other formats say <c>none</c>. Never
    /// throws for a page that is gone. A tab that shows an older version than the file (Monitored, or updates on hold) says so in
    /// the note, so an agent does not take the report for one about what it just wrote (ADR 0872). Call on the UI thread.
    /// </summary>
    public async Task<RenderReport> RenderReportAsync(CancellationToken cancellationToken = default)
    {
        RenderReport report = await ViewReportAsync(cancellationToken).ConfigureAwait(true);
        if (!ExternalChange.HasNewerVersionOnDisk)
        {
            return report;
        }

        string older = IsOnHold
            ? "The user put updates on hold: the tab shows an older version than the file on disk, and this report is about that older version."
            : "The tab shows an older version than the file on disk, and this report is about that older version. The user loads the newer one with Reload.";
        return report with { Note = report.Note is null ? older : report.Note + " " + older };
    }

    private Task<RenderReport> ViewReportAsync(CancellationToken cancellationToken) => _format.Kind switch
    {
        FormatKind.Html => Task.FromResult(RenderReports.Isolated()),
        FormatKind.LaTeX => Task.FromResult(RenderReports.IsolatedLatex()),
        FormatKind.Markdown or FormatKind.DelimitedText or FormatKind.Log or FormatKind.Notebook or FormatKind.Image or FormatKind.Svg => PageLink is { } page
            ? page.RenderReportAsync(cancellationToken)
            : Task.FromResult(RenderReports.Unavailable("The editor page is not loaded yet.")),
        _ => Task.FromResult(RenderReports.None($"{_format.DisplayName} files have no rendered view in Folio.")),
    };
}
