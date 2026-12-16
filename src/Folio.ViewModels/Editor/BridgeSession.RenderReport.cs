using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Ipc;
using Microsoft.Extensions.Logging;

namespace Folio.ViewModels.Editor;

/// <summary>The render report of <see cref="BridgeSession"/> (folio-8mi, ADR 0713), for <c>folio mcp</c>'s <c>render_report</c>.</summary>
public sealed partial class BridgeSession
{
    /// <summary>
    /// Asks the page what its preview shows and the problems in it (<c>render.report</c>). Read only: nothing is rendered again
    /// or changed. Never throws for a page that is gone or refused: the report says <c>unavailable</c> with a note. Call on the
    /// UI thread.
    /// </summary>
    public async Task<RenderReport> RenderReportAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed || !_documentOpen || _endpoint is not { IsReady: true } endpoint)
        {
            return RenderReports.Unavailable("The editor page is not loaded yet.");
        }

        RenderReportResult page;
        try
        {
            page = await endpoint.RequestAsync(BridgeMessages.RenderReport, new RenderReportPayload { DocId = DocId }, cancellationToken).ConfigureAwait(true);
        }
        catch (BridgeException e)
        {
            _log.LogInformation("The editor of {Title} gave no render report: {Code} {Message}", _tab.Title, e.Code, e.Message);
            return RenderReports.Unavailable(e.Code == ErrorCode.Timeout ? "The editor page did not answer in time." : $"The editor page refused: {e.Message}");
        }
        catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException)
        {
            return RenderReports.Unavailable("The editor closed or reloaded while it was asked.");
        }

        return RenderReports.FromPage(page);
    }

    /// <inheritdoc cref="RenderReportAsync"/>
    Task<RenderReport> IEditorPageLink.RenderReportAsync(CancellationToken cancellationToken) => RenderReportAsync(cancellationToken);
}

/// <summary>Builds <see cref="RenderReport"/>s (ADR 0713).</summary>
public static class RenderReports
{
    /// <summary>The report for a tab whose page cannot be asked.</summary>
    public static RenderReport Unavailable(string note) => new("unavailable", null, 0, 0, null, [], 0, note);

    /// <summary>The report for a format without a rendered view (plain text, code).</summary>
    public static RenderReport None(string note) => new("none", null, 0, 0, null, [], 0, note);

    /// <summary>The report for an HTML document: its isolated view is not inspected (ADR 0400).</summary>
    public static RenderReport Isolated() => new(
        "isolated", null, 0, 0, null, [], 0,
        "HTML documents render in an isolated view without access to Folio, so Folio does not inspect them for errors.");

    /// <summary>
    /// The report for a LaTeX document (folio-7kw.4, ADR 0203): its compiled PDF is shown by pdf.js in an isolated view that is not
    /// inspected. The compile's own errors are in the PDF view's error panel.
    /// </summary>
    public static RenderReport IsolatedLatex() => new(
        "isolated", null, 0, 0, null, [], 0,
        "LaTeX documents compile to a PDF shown in an isolated view; compile errors are listed in that view's error panel, not here.");

    /// <summary>The page's answer, clamped to the protocol's limits (the page is not trusted to have applied them).</summary>
    public static RenderReport FromPage(RenderReportResult page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var problems = new List<RenderProblem>();
        foreach (RenderReportProblem problem in page.Problems.Take(DisplayProtocol.MaxProblems))
        {
            problems.Add(new RenderProblem(
                Cut(problem.Kind, 24),
                problem.Line is long line && line >= 1 && line <= int.MaxValue ? (int)line : null,
                Cut(problem.Message, DisplayProtocol.MaxProblemText),
                problem.Source is { } source ? Cut(source, DisplayProtocol.MaxProblemText) : null));
        }

        long omitted = Math.Max(0, page.ProblemsOmitted) + Math.Max(0, page.Problems.Count - DisplayProtocol.MaxProblems);
        string state = page.State.ToWire();
        string? note = state switch
        {
            "hidden" => "The tab shows the source only (raw view), so nothing is rendered. Open it with view rendered or split to get a report.",
            "pending" => "The preview was still rendering when it was asked; the list may be incomplete.",
            _ => null,
        };
        return new RenderReport(
            state,
            page.Version,
            Clamp(page.BlockErrors),
            Clamp(page.RemoteBlocked),
            page.Notice is { } notice ? Cut(notice, DisplayProtocol.MaxProblemText) : null,
            problems,
            Clamp(omitted),
            note);
    }

    private static int Clamp(long value) => (int)Math.Clamp(value, 0, int.MaxValue);

    private static string Cut(string text, int max) => text.Length <= max ? text : string.Concat(text.AsSpan(0, max), "…");
}
