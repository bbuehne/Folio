using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Ipc;
using Folio.ViewModels.Editor;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;
using static Folio.ViewModels.Tests.WindowViewModelTests;
using RenderReport = Folio.Core.Ipc.RenderReport;

namespace Folio.ViewModels.Tests;

/// <summary>
/// The render report of a tab for folio mcp's render_report (folio-8mi, ADR 0713): which formats ask the page, what an HTML,
/// text or page-less tab says, and that the page's answer is clamped to the protocol's limits (the page is not trusted).
/// </summary>
public sealed class RenderReportTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakePage _page = new();

    public void Dispose() => _dir.Dispose();

    private async Task<DocumentTabViewModel> OpenTabAsync(string name, string text, bool page = true)
    {
        string path = _dir.Write(name, text);
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: Ct);
        var tab = new DocumentTabViewModel(load.Document!, _dialogs);
        if (page)
        {
            tab.PageLink = _page;
        }

        return tab;
    }

    [Theory]
    [InlineData("notes.md")]
    [InlineData("table.csv")]
    [InlineData("table.tsv")]
    [InlineData("run.log")]
    [InlineData("run.jsonl")]
    [InlineData("a.ipynb")]
    public async Task Markdown_tables_and_logs_ask_the_page(string name)
    {
        DocumentTabViewModel tab = await OpenTabAsync(name, "a,b\n");

        RenderReport report = await tab.RenderReportAsync(Ct);

        Assert.Equal(1, _page.Asked);
        Assert.Same(_page.Answer, report);
    }

    [Fact]
    public async Task Html_is_isolated_and_never_inspected()
    {
        DocumentTabViewModel tab = await OpenTabAsync("page.html", "<p>x</p>\n");

        RenderReport report = await tab.RenderReportAsync(Ct);

        Assert.Equal("isolated", report.State);
        Assert.Empty(report.Problems);
        Assert.NotNull(report.Note);
        Assert.Equal(0, _page.Asked);
    }

    [Fact]
    public async Task Latex_is_isolated_too_its_pdf_view_is_never_inspected()
    {
        // folio-7kw.4, ADR 0203: the PDF is drawn by pdf.js in the user-content environment; compile errors are in its panel.
        DocumentTabViewModel tab = await OpenTabAsync("paper.tex", "x\n");

        RenderReport report = await tab.RenderReportAsync(Ct);

        Assert.Equal("isolated", report.State);
        Assert.Empty(report.Problems);
        Assert.Contains("error panel", report.Note);
        Assert.Equal(0, _page.Asked);
    }

    [Theory]
    [InlineData("notes.txt")]
    [InlineData("code.cs")]
    public async Task Formats_without_a_rendered_view_say_none(string name)
    {
        DocumentTabViewModel tab = await OpenTabAsync(name, "x\n");

        RenderReport report = await tab.RenderReportAsync(Ct);

        Assert.Equal("none", report.State);
        Assert.Equal(0, _page.Asked);
    }

    [Fact]
    public async Task A_tab_whose_page_is_not_loaded_is_unavailable()
    {
        DocumentTabViewModel tab = await OpenTabAsync("notes.md", "# x\n", page: false);

        RenderReport report = await tab.RenderReportAsync(Ct);

        Assert.Equal("unavailable", report.State);
        Assert.NotNull(report.Note);
    }

    [Fact]
    public void The_page_answer_is_mapped_and_clamped()
    {
        string longText = new('m', DisplayProtocol.MaxProblemText + 5);
        var page = new RenderReportResult
        {
            State = RenderReportState.Pending,
            Version = 9,
            BlockErrors = -3,
            RemoteBlocked = long.MaxValue,
            Notice = longText,
            Problems =
            [
                .. Enumerable.Range(0, DisplayProtocol.MaxProblems + 2).Select(i => new RenderReportProblem
                {
                    Kind = i == 0 ? new string('k', 40) : "math",
                    Line = i == 1 ? 0 : i == 2 ? long.MaxValue : i + 1,
                    Message = longText,
                    Source = i == 0 ? null : "x^",
                }),
            ],
            ProblemsOmitted = 4,
        };

        RenderReport report = RenderReports.FromPage(page);

        Assert.Equal("pending", report.State);
        Assert.Equal(9, report.Version);
        Assert.Equal(0, report.BlockErrors);
        Assert.Equal(int.MaxValue, report.RemoteImagesBlocked);
        Assert.Equal(DisplayProtocol.MaxProblemText + 1, report.Notice!.Length);
        Assert.Equal(DisplayProtocol.MaxProblems, report.Problems.Count);
        Assert.Equal(6, report.ProblemsOmitted);
        Assert.Equal(25, report.Problems[0].Kind.Length);
        Assert.Null(report.Problems[0].Source);
        Assert.Null(report.Problems[1].Line);
        Assert.Null(report.Problems[2].Line);
        Assert.Equal(4, report.Problems[3].Line);
        Assert.Equal(DisplayProtocol.MaxProblemText + 1, report.Problems[3].Message.Length);
        Assert.NotNull(report.Note); // pending says the list may be incomplete
    }

    [Fact]
    public void A_hidden_preview_says_how_to_get_a_report()
    {
        RenderReport report = RenderReports.FromPage(new RenderReportResult
        {
            State = RenderReportState.Hidden, BlockErrors = 0, RemoteBlocked = 0, Problems = [], ProblemsOmitted = 0,
        });

        Assert.Equal("hidden", report.State);
        Assert.Contains("rendered", report.Note, StringComparison.Ordinal);
    }

    private sealed class FakePage : IEditorPageLink
    {
        public RenderReport Answer { get; } = new("complete", 1, 0, 0, null, [], 0, null);

        public int Asked { get; private set; }

        public Task<RenderReport> RenderReportAsync(CancellationToken cancellationToken)
        {
            Asked++;
            return Task.FromResult(Answer);
        }

        public Task<HtmlExportAttempt> ExportHtmlAsync(ThemeMode? theme, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Folio.Core.Changes.ReloadOutcome> ApplyReloadAsync(TextDocument reloaded, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PageEditOutcome> ReplaceThroughPageAsync(PageReplacement replacement, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> OpenDiffAsync(string diskText, string? diskLabel, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RichCopyAttempt> CopyRichSelectionAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
