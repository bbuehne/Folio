using System.Text;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using TextEdit = Folio.Core.Documents.TextEdit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// Print and Export to PDF of a scripted HTML page as the isolated view shows it (folio-o6j, ADR 0849), from the tab down to the
/// printer seam, with a fake view (<see cref="IHtmlViewPrinting"/>) answering the probe and a fake clock: the live view is printed
/// once it settles, with the light scheme set before and removed after; a never-settling page prints at the cap and a PDF says so;
/// typing inside the edit delay is loaded first; every case where the view cannot be used falls back to the scripts-off export
/// with the reason; pages without scripts or with scripts off never touch the view.
/// </summary>
public sealed class HtmlLivePrintTests : IDisposable
{
    private const string Quiet = """{"ready":"complete","images":0,"fonts":"loaded","elements":40,"width":800,"height":2400,"text":5000}""";
    private const string ScriptedPage = "<!DOCTYPE html><html><head><title>P</title></head><body><h1>Page</h1>"
        + "<noscript><p>shown without scripts</p></noscript><script>document.body.append('drawn');</script></body></html>\n";

    private static readonly byte[] Pdf = [.. "%PDF-1.7\n%%EOF\n"u8];

    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeDispatcher _dispatcher = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakePrinter _printer = new();
    private readonly FakeView _view = new();
    private HtmlPreviewSession? _session;

    public void Dispose()
    {
        _session?.Dispose();
        _dir.Dispose();
    }

    private HtmlPreviewSession Session => _session!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<DocumentTabViewModel> StartAsync(
        string text = ScriptedPage, PrintSettings? print = null, FolioSettings? settings = null, bool attach = true, bool session = true)
    {
        string folder = Path.Combine(_dir.Path, "site");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "page.html");
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes(text), Ct);
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: Ct);
        var tab = new DocumentTabViewModel(load.Document!, _dialogs)
        {
            ViewMode = Documents.ViewMode.Rendered,
        };
        tab.PrintServicesLocator = () => new PrintServices(_printer, print ?? new PrintSettings());
        if (session)
        {
            var context = new EditorHostContext(
                new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, settings ?? FolioSettings.Defaults, new CommandRegistry(), "en-US");
            _session = new HtmlPreviewSession(tab, context, _dispatcher, NullLogger.Instance, new HtmlPreviewSessionOptions
            {
                TimeProvider = _time,
                PrintDelayOverride = (delay, _) =>
                {
                    _time.Advance(delay);
                    return Task.CompletedTask;
                },
            });
            _view.Revision = () => Session.State.Revision; // the view shows the current text unless a test says otherwise
            if (attach) Session.AttachPrintView(_view);
        }

        return tab;
    }

    private string Target => Path.Combine(_dir.Path, "page.pdf");

    private async Task<(string Title, string Message)?> ExportAsync(DocumentTabViewModel tab)
    {
        _printer.PdfAnswer = Pdf;
        _dialogs.SaveAsAnswers.Enqueue(Target);
        Assert.True(await tab.ExportPdfAsync(Ct));
        Assert.Equal(Pdf, await File.ReadAllBytesAsync(Target, Ct));
        return _dialogs.Errors.Count == 0 ? null : Assert.Single(_dialogs.Errors);
    }

    private void AssertExportPrinted(string reason, (string Title, string Message)? report)
    {
        PrintDocumentRequest request = Assert.Single(_printer.Rendered);
        Assert.Null(request.LivePage);
        Assert.DoesNotContain("<script", request.Html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("shown without scripts", request.Html, StringComparison.Ordinal);
        (string title, string message) = Assert.IsType<(string, string)>(report);
        Assert.Equal("Exported \"page.html\" to PDF with omissions", title);
        Assert.Contains($"The page could not be printed as the rendered view shows it, because the view {reason}.", message, StringComparison.Ordinal);
        Assert.Contains("The page's script did not run", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_scripted_page_prints_as_the_view_shows_it_once_settled_with_the_light_scheme_set_and_then_removed()
    {
        DocumentTabViewModel tab = await StartAsync();
        byte[] source = await File.ReadAllBytesAsync(tab.FilePath!, Ct);
        _view.Answer = _ => Quiet;
        DateTimeOffset start = _time.GetUtcNow();

        Assert.Null(await ExportAsync(tab)); // settled: nothing to report

        PrintDocumentRequest request = Assert.Single(_printer.Rendered);
        Assert.Same(_view, request.LivePage);
        Assert.Equal(string.Empty, request.Html);
        Assert.Equal("page.html", request.Title);
        Assert.True(request.PreferLightColorScheme);
        Assert.Equal([true, false], _view.Schemes); // set before the settle, removed after the print
        Assert.Equal(4, _view.Probes); // 0, 200, 400 and 600 ms: quiet for 500 ms
        Assert.Equal(TimeSpan.FromMilliseconds(600), _time.GetUtcNow() - start);
        Assert.Equal(source, await File.ReadAllBytesAsync(tab.FilePath!, Ct)); // never written
    }

    [Fact]
    public async Task With_print_theme_document_the_views_scheme_is_left_alone()
    {
        DocumentTabViewModel tab = await StartAsync(print: new PrintSettings { Theme = PrintTheme.Document });
        _view.Answer = _ => Quiet;

        Assert.Null(await ExportAsync(tab));

        Assert.Same(_view, Assert.Single(_printer.Rendered).LivePage);
        Assert.Empty(_view.Schemes);
    }

    [Fact]
    public async Task A_page_that_never_settles_prints_at_the_cap_and_the_pdf_says_so()
    {
        DocumentTabViewModel tab = await StartAsync();
        _view.Answer = n => Quiet.Replace("\"elements\":40", $"\"elements\":{40 + n}", StringComparison.Ordinal);
        DateTimeOffset start = _time.GetUtcNow();

        (string title, string message) = Assert.IsType<(string, string)>(await ExportAsync(tab));

        Assert.Same(_view, Assert.Single(_printer.Rendered).LivePage);
        Assert.Equal(TimeSpan.FromSeconds(10), _time.GetUtcNow() - start);
        Assert.Equal("Exported \"page.html\" to PDF with omissions", title);
        Assert.Equal($"The file was written to {Target}, but:{Environment.NewLine}The page was still changing after 10 seconds: the PDF shows it as it was then.", message);
        Assert.Equal([true, false], _view.Schemes);
    }

    [Fact]
    public async Task Pending_requests_of_the_view_hold_the_print_until_they_are_answered()
    {
        DocumentTabViewModel tab = await StartAsync();
        _view.Answer = n =>
        {
            _view.RequestsInFlight = n < 6 ? 1 : 0;
            return Quiet;
        };

        Assert.Null(await ExportAsync(tab));

        Assert.Same(_view, Assert.Single(_printer.Rendered).LivePage);
        Assert.Equal(6, _view.Probes); // the shape was quiet all along: it prints as soon as the last request is answered
    }

    [Fact]
    public async Task Typing_inside_the_edit_delay_is_loaded_before_the_page_is_printed()
    {
        DocumentTabViewModel tab = await StartAsync();
        _view.Answer = _ => Quiet;
        tab.ApplyEdits([new TextEdit(1, 1, 1, 1, "<!-- typed -->")]);
        Assert.Equal(1, Session.State.Revision); // still inside the edit delay
        long loadedWhenProbed = 0;
        _view.Answer = _ =>
        {
            loadedWhenProbed = _view.LoadedRevision;
            return Quiet;
        };

        Assert.True(await tab.PrintAsync(Ct));

        Assert.Equal(2, Session.State.Revision);
        Assert.Equal(2, loadedWhenProbed);
        Assert.StartsWith("<!-- typed -->", Encoding.UTF8.GetString(Session.GetDocumentContent()), StringComparison.Ordinal);
        Assert.Same(_view, Assert.Single(_printer.Printed).LivePage);
        Assert.Empty(_dialogs.Errors); // Print reports nothing
        Assert.Equal(0, _time.ActiveTimers); // the edit delay's timer was dropped, not left to reload again
    }

    [Fact]
    public async Task In_the_raw_view_the_scripts_off_export_is_printed_with_the_reason()
    {
        DocumentTabViewModel tab = await StartAsync();
        tab.ViewMode = Documents.ViewMode.Raw;

        AssertExportPrinted("is not shown (the tab shows the Raw view)", await ExportAsync(tab));
        Assert.Equal(0, _view.Probes);
        Assert.Empty(_view.Schemes);
    }

    [Fact]
    public async Task A_view_that_is_not_on_screen_or_not_attached_or_absent_is_not_used()
    {
        DocumentTabViewModel tab = await StartAsync();
        _view.IsShowingPage = false;
        AssertExportPrinted("is not shown", await ExportAsync(tab));

        _printer.Rendered.Clear();
        _dialogs.Errors.Clear();
        _session!.Dispose();
        tab = await StartAsync(attach: false);
        AssertExportPrinted("is not shown", await ExportAsync(tab));

        _printer.Rendered.Clear();
        _dialogs.Errors.Clear();
        _session!.Dispose();
        _session = null;
        tab = await StartAsync(session: false);
        AssertExportPrinted("is not open", await ExportAsync(tab));
        Assert.Equal(0, _view.Probes);
    }

    [Fact]
    public async Task A_view_that_never_loads_the_current_text_falls_back_after_the_cap_and_its_scheme_is_restored()
    {
        DocumentTabViewModel tab = await StartAsync();
        _view.Revision = () => 0;
        _view.Answer = _ => Quiet;

        AssertExportPrinted("did not finish loading the current text within 10 seconds", await ExportAsync(tab));
        Assert.Equal(0, _view.Probes); // not loaded: never asked
        Assert.Equal([true, false], _view.Schemes);
    }

    [Fact]
    public async Task A_view_that_never_answers_falls_back_after_the_cap()
    {
        DocumentTabViewModel tab = await StartAsync();
        _view.Answer = _ => null;

        AssertExportPrinted("did not answer (the page may be busy)", await ExportAsync(tab));
        Assert.Equal([true, false], _view.Schemes);
    }

    [Fact]
    public async Task A_view_paused_above_the_preview_limit_is_not_used()
    {
        const long limit = LargeFileSettings.MinPreviewThresholdBytes;
        DocumentTabViewModel tab = await StartAsync(settings: FolioSettings.Defaults with
        {
            LargeFile = FolioSettings.Defaults.LargeFile with { PreviewThresholdBytes = limit },
        });
        tab.ApplyEdits([new TextEdit(1, 1, 1, 1, "<!--" + new string('x', (int)limit) + "-->")]);
        _time.Advance(TimeSpan.FromMilliseconds(700));
        Assert.True(Session.State.LiveReloadPaused);

        AssertExportPrinted("shows an earlier text (live reload is paused above the preview size limit)", await ExportAsync(tab));
        Assert.Equal(0, _view.Probes);
    }

    [Fact]
    public async Task With_scripts_off_or_no_scripts_the_view_is_never_used()
    {
        DocumentTabViewModel tab = await StartAsync();
        tab.HtmlScriptsOverride = false;
        Assert.Null(await ExportAsync(tab));
        Assert.Null(Assert.Single(_printer.Rendered).LivePage);

        _printer.Rendered.Clear();
        _session!.Dispose();
        tab = await StartAsync("<!DOCTYPE html><p>static</p>\n");
        Assert.Null(await ExportAsync(tab));
        Assert.Null(Assert.Single(_printer.Rendered).LivePage);
        Assert.Equal(0, _view.Probes);
        Assert.Empty(_view.Schemes);
    }

    [Fact]
    public async Task A_printer_failure_still_removes_the_scheme_and_is_reported()
    {
        DocumentTabViewModel tab = await StartAsync();
        _view.Answer = _ => Quiet;
        _printer.PdfError = "The print engine failed: boom.";
        _dialogs.SaveAsAnswers.Enqueue(Target);

        Assert.False(await tab.ExportPdfAsync(Ct));

        Assert.Equal([true, false], _view.Schemes);
        Assert.Contains("boom", Assert.Single(_dialogs.Errors).Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Target));
    }

    [Fact]
    public async Task Cancelling_while_the_page_settles_removes_the_scheme()
    {
        DocumentTabViewModel tab = await StartAsync();
        using var cancel = new CancellationTokenSource();
        _view.Answer = n =>
        {
            if (n == 2) cancel.Cancel();
            return Quiet.Replace("\"elements\":40", $"\"elements\":{n}", StringComparison.Ordinal);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tab.PrintAsync(cancel.Token));

        Assert.Equal([true, false], _view.Schemes);
        Assert.Empty(_printer.Printed);
    }

    // ---- fakes ----

    private sealed class FakeView : IHtmlViewPrinting, IPrintablePage
    {
        public Func<long> Revision { get; set; } = static () => 0;

        public Func<int, string?> Answer { get; set; } = static _ => null;

        public int Probes { get; private set; }

        public List<bool> Schemes { get; } = [];

        public IPrintablePage Page => this;

        public bool IsShowingPage { get; set; } = true;

        public long LoadedRevision => Revision();

        public int RequestsInFlight { get; set; }

        public Task<string?> ReadPrintReadinessJsonAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Probes++;
            return Task.FromResult(Answer(Probes));
        }

        public Task<bool> SetPrintColorSchemeAsync(bool light, CancellationToken cancellationToken)
        {
            Schemes.Add(light);
            return Task.FromResult(true);
        }
    }

    private sealed class FakePrinter : IDocumentPrinter
    {
        public List<PrintDocumentRequest> Rendered { get; } = [];

        public List<PrintDocumentRequest> Printed { get; } = [];

        public byte[]? PdfAnswer { get; set; }

        public string? PdfError { get; set; }

        public Task<PdfRenderResult> RenderPdfAsync(PrintDocumentRequest request, CancellationToken cancellationToken)
        {
            Rendered.Add(request);
            return Task.FromResult(PdfError is null && PdfAnswer is { } pdf ? new PdfRenderResult(pdf, null) : new PdfRenderResult(null, PdfError ?? "no answer scripted"));
        }

        public Task<PrintResult> PrintAsync(PrintDocumentRequest request, CancellationToken cancellationToken)
        {
            Printed.Add(request);
            return Task.FromResult(new PrintResult(PrintStatus.Printed));
        }

        public Task<PrintResult> PrintPdfAsync(PdfPrintRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
