using System.Text;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Latex;
using Folio.Core.Settings;
using Folio.Core.Tests;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Latex;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;
using static Folio.ViewModels.Tests.WindowViewModelTests;
using TextEdit = Folio.Core.Documents.TextEdit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;
using ViewMode = Folio.ViewModels.Documents.ViewMode;

namespace Folio.ViewModels.Tests.Latex;

/// <summary>
/// File &gt; Export to PDF and File &gt; Print of a <c>.tex</c> document (SPEC 5.8; folio-06s.2, ADR 0830), without a WebView or
/// Tectonic: the export is the newest compile's PDF byte for byte, through the atomic writer; Print hands the printer those bytes
/// and the page count; no PDF, a stale PDF, a compile running or asked for, and no engine are each refused with the reason
/// (nothing written or printed); unsaved edits are asked about first; a locked target fails cleanly.
/// </summary>
public sealed class LatexPrintExportTests : IDisposable
{
    private static readonly byte[] CompiledPdf = [.. "%PDF-1.5\n%\u00e2\u00e3\n1 0 obj\n"u8, 0x00, 0xFF, 0x80, 0x0D, 0x0A, .. "%%EOF\n"u8];
    private static readonly byte[] NewerPdf = [.. "%PDF-1.5\nnewer\n%%EOF\n"u8];

    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeDispatcher _dispatcher = new();
    private readonly FakeTectonic _tectonic = new();
    private readonly FakeBuilds _builds = new();
    private readonly Printer _printer = new();
    private readonly Dictionary<string, byte[]> _pdfs = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<LatexPreviewSession> _sessions = [];
    private LatexEngineViewModel? _engine;

    public void Dispose()
    {
        foreach (LatexPreviewSession session in _sessions) session.Dispose();
        _engine?.Dispose();
        _dir.Dispose();
    }

    private string MainPath => _dir.File("main.tex");

    private async Task<DocumentTabViewModel> OpenTabAsync()
    {
        if (!File.Exists(MainPath))
        {
            await File.WriteAllBytesAsync(MainPath, Encoding.UTF8.GetBytes("\\documentclass{article}\n\\begin{document}\nHi\n\\end{document}\n"), Ct);
        }

        DocumentLoadResult load = await DocumentFile.LoadAsync(MainPath, cancellationToken: Ct);
        var tab = new DocumentTabViewModel(load.Document!, _dialogs) { ViewMode = ViewMode.Rendered };
        tab.PrintServicesLocator = () => new PrintServices(_printer, new PrintSettings());
        return tab;
    }

    private LatexPreviewSession Start(DocumentTabViewModel tab)
    {
        _engine ??= new LatexEngineViewModel(_tectonic, _dispatcher, NullLogger.Instance);
        var context = new EditorHostContext(
            new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, new CommandRegistry(), "en-US")
        {
            Latex = new LatexServices(_engine, _builds),
        };
        var session = new LatexPreviewSession(tab, context, _dispatcher, NullLogger.Instance, new LatexPreviewSessionOptions
        {
            ReadPdf = (path, _) => Task.FromResult(_pdfs[path]),
            OpenBuild = open => Task.FromResult(open()),
        });
        _sessions.Add(session);
        return session;
    }

    /// <summary>An installed engine, a tab showing its PDF view, and a successful compile of <paramref name="pdf"/> loaded.</summary>
    private async Task<(DocumentTabViewModel Tab, LatexPreviewSession Session)> CompiledAsync(byte[]? pdf = null)
    {
        _tectonic.Installed = true;
        DocumentTabViewModel tab = await OpenTabAsync();
        LatexPreviewSession session = Start(tab);
        await CompleteAsync(session, Success(pdf ?? CompiledPdf));
        return (tab, session);
    }

    private async Task CompleteAsync(LatexPreviewSession session, LatexCompileResult result)
    {
        long before = session.PdfState.Revision;
        _builds.Opened[^1].Complete(result);
        if (result.Status != LatexCompileStatus.Succeeded)
        {
            return;
        }

        for (int i = 0; i < 400 && session.PdfState.Revision == before; i++)
        {
            await Task.Delay(5, Ct);
        }

        Assert.Equal(before + 1, session.PdfState.Revision);
    }

    private LatexCompileResult Success(byte[] bytes)
    {
        string pdf = _dir.File($"out-{_pdfs.Count}.pdf");
        File.WriteAllBytes(pdf, bytes);
        _pdfs[pdf] = bytes;
        return Result(LatexCompileStatus.Succeeded, pdf, "Compiled.");
    }

    private LatexCompileResult Result(LatexCompileStatus status, string? pdf, string message) =>
        new(status, MainPath, _dir.Path, pdf, null, message, [], null, [], [MainPath], 0, 0,
            new LatexCompileTimings(TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1.2)));

    private string[] FilesIn(string folder) => [.. Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal)!];

    // ---- A current PDF -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Export_writes_the_compiled_pdf_byte_for_byte_atomically_and_never_writes_the_document()
    {
        (DocumentTabViewModel tab, _) = await CompiledAsync();
        string folder = Directory.CreateDirectory(_dir.File("export")).FullName;
        string target = Path.Combine(folder, "main.pdf");
        _dialogs.SaveAsAnswers.Enqueue(target);
        byte[] source = await File.ReadAllBytesAsync(MainPath, Ct);

        Assert.True(tab.CanExportPdf);
        Assert.True(await tab.ExportPdfAsync(Ct));

        SaveFileRequest request = Assert.Single(_dialogs.SaveRequests);
        Assert.Equal("Export to PDF", request.Title);
        Assert.Equal("main.pdf", request.SuggestedFileName);
        Assert.Equal(_dir.Path, request.InitialDirectory);
        Assert.Equal(["pdf"], Assert.Single(request.Filters).Extensions);
        Assert.Equal(CompiledPdf, await File.ReadAllBytesAsync(target, Ct));
        Assert.Equal(["main.pdf"], FilesIn(folder)); // no temp file left
        Assert.Equal(source, await File.ReadAllBytesAsync(MainPath, Ct));
        Assert.Empty(_dialogs.Errors);
        Assert.Empty(_dialogs.Confirms);
    }

    [Fact]
    public async Task Export_replaces_an_existing_file_whole()
    {
        (DocumentTabViewModel tab, _) = await CompiledAsync();
        string target = _dir.Write("old.pdf", new string('x', 100_000));
        _dialogs.SaveAsAnswers.Enqueue(target);

        Assert.True(await tab.ExportPdfAsync(Ct));

        Assert.Equal(CompiledPdf, await File.ReadAllBytesAsync(target, Ct));
    }

    [Fact]
    public async Task A_locked_target_fails_with_the_reason_keeps_the_file_and_leaves_no_temp_file()
    {
        (DocumentTabViewModel tab, _) = await CompiledAsync();
        string folder = Directory.CreateDirectory(_dir.File("locked")).FullName;
        string target = Path.Combine(folder, "main.pdf");
        await File.WriteAllTextAsync(target, "kept", Ct);
        _dialogs.SaveAsAnswers.Enqueue(target);

        bool exported;
        using (HeldFile.AgainstReplacing(target))
        {
            exported = await tab.ExportPdfAsync(Ct);
        }

        Assert.False(exported);
        (string title, string message) = Assert.Single(_dialogs.Errors);
        Assert.Equal("Could not export \"main.tex\" to PDF", title);
        Assert.StartsWith(target + " could not be written: ", message, StringComparison.Ordinal);
        Assert.EndsWith("An existing file there is unchanged.", message, StringComparison.Ordinal);
        Assert.Equal("kept", await File.ReadAllTextAsync(target, Ct));
        Assert.Equal(["main.pdf"], FilesIn(folder));
    }

    [Fact]
    public async Task Export_refuses_to_replace_the_document_itself()
    {
        (DocumentTabViewModel tab, _) = await CompiledAsync();
        _dialogs.SaveAsAnswers.Enqueue(MainPath);
        byte[] source = await File.ReadAllBytesAsync(MainPath, Ct);

        Assert.False(await tab.ExportPdfAsync(Ct));

        Assert.Contains("would replace the document itself", Assert.Single(_dialogs.Errors).Message, StringComparison.Ordinal);
        Assert.Equal(source, await File.ReadAllBytesAsync(MainPath, Ct));
    }

    [Fact]
    public async Task Print_hands_the_printer_the_compiled_bytes_the_title_and_the_page_count_the_view_reported()
    {
        (DocumentTabViewModel tab, LatexPreviewSession session) = await CompiledAsync();
        Assert.True(await tab.PrintAsync(Ct));
        PdfPrintRequest first = Assert.Single(_printer.Pdfs);
        Assert.Equal(CompiledPdf, first.Pdf);
        Assert.Equal("main.tex", first.Title);
        Assert.Null(first.PageCount); // the page has not said how many pages yet: the dialog allows any range

        session.OnPageMessage(new PdfPageOpened(session.PdfState.Revision, 12));
        Assert.True(await tab.PrintAsync(Ct));
        Assert.Equal(12, _printer.Pdfs[1].PageCount);

        // A newer PDF: the count of the older one no longer applies.
        await CompleteAsync(session, Success(NewerPdf));
        Assert.True(await tab.PrintAsync(Ct));
        Assert.Equal(NewerPdf, _printer.Pdfs[2].Pdf);
        Assert.Null(_printer.Pdfs[2].PageCount);
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task A_cancelled_print_dialog_is_quiet_and_a_failed_print_says_why()
    {
        (DocumentTabViewModel tab, _) = await CompiledAsync();
        _printer.Answer = new PrintResult(PrintStatus.Cancelled);
        Assert.False(await tab.PrintAsync(Ct));
        Assert.Empty(_dialogs.Errors);

        _printer.Answer = new PrintResult(PrintStatus.Failed, "The printer \"P\" is not available.");
        Assert.False(await tab.PrintAsync(Ct));
        Assert.Equal(("Could not print \"main.tex\"", "The printer \"P\" is not available. Nothing was printed."), Assert.Single(_dialogs.Errors));
    }

    [Fact]
    public async Task Print_without_a_print_service_says_printing_is_not_available()
    {
        (DocumentTabViewModel tab, _) = await CompiledAsync();
        tab.PrintServicesLocator = null;

        Assert.False(await tab.PrintAsync(Ct));

        Assert.Equal("Printing is not available in this window. Nothing was printed.", Assert.Single(_dialogs.Errors).Message);
    }

    // ---- No current PDF: refused with the reason -------------------------------------------------------------------------------

    private async Task AssertRefusedAsync(DocumentTabViewModel tab, string reason)
    {
        _dialogs.Errors.Clear();
        Assert.True(tab.CanExportPdf); // the command stays available so it can say why
        Assert.True(tab.CanPrint);

        Assert.False(await tab.ExportPdfAsync(Ct));
        Assert.Equal(("Could not export \"main.tex\" to PDF", reason + " Nothing was written."), Assert.Single(_dialogs.Errors));
        Assert.False(await tab.PrintAsync(Ct));
        Assert.Equal(("Could not print \"main.tex\"", reason + " Nothing was printed."), _dialogs.Errors[1]);

        Assert.Empty(_dialogs.SaveRequests);
        Assert.Empty(_printer.Pdfs);
    }

    [Fact]
    public async Task Before_the_pdf_view_was_ever_shown_there_is_no_pdf_and_the_user_is_told_how_to_get_one()
    {
        _tectonic.Installed = true;
        DocumentTabViewModel tab = await OpenTabAsync();

        await AssertRefusedAsync(tab, "There is no compiled PDF yet. Show the document in the Rendered or Split view to compile it, then try again.");
    }

    [Fact]
    public async Task A_shell_that_cannot_compile_latex_says_so_and_names_no_view_to_compile_it_in()
    {
        DocumentTabViewModel tab = await OpenTabAsync();
        tab.PrintServicesLocator = () => new PrintServices(_printer, new PrintSettings(), CompilesLatex: false);

        await AssertRefusedAsync(tab, "This version of Folio cannot compile LaTeX yet, so there is no PDF.");
    }

    [Fact]
    public async Task Without_the_engine_the_command_says_latex_is_off()
    {
        DocumentTabViewModel tab = await OpenTabAsync();
        LatexPreviewSession session = Start(tab);
        Assert.Equal(LatexViewStatus.NeedsConsent, session.Status);
        const string Off = "LaTeX is off: the Tectonic engine has not been downloaded, so there is no compiled PDF. Show the document in the Rendered or Split view and choose Download to compile it.";
        await AssertRefusedAsync(tab, Off);

        session.NotNowCommand.Execute(null);
        Assert.Equal(LatexViewStatus.Declined, session.Status);
        await AssertRefusedAsync(tab, Off);
    }

    [Fact]
    public async Task While_the_first_compile_runs_there_is_nothing_to_export()
    {
        _tectonic.Installed = true;
        DocumentTabViewModel tab = await OpenTabAsync();
        LatexPreviewSession session = Start(tab);
        Assert.True(session.IsBuilding);

        await AssertRefusedAsync(tab, "The document is compiling. Try again when the compile has finished.");
    }

    [Fact]
    public async Task While_a_rebuild_runs_the_older_pdf_is_not_exported()
    {
        (DocumentTabViewModel tab, LatexPreviewSession session) = await CompiledAsync();
        _builds.Opened[0].RaiseProgress(new LatexCompileProgress(LatexCompilePhase.Starting, "compiling"));
        Assert.Equal(LatexViewStatus.Compiling, session.Status);

        await AssertRefusedAsync(tab, "The document is compiling. Try again when the compile has finished.");
    }

    [Fact]
    public async Task After_a_save_the_older_pdf_is_not_exported_until_the_new_compile_reports()
    {
        (DocumentTabViewModel tab, LatexPreviewSession session) = await CompiledAsync();
        tab.ApplyEdits([new TextEdit(1, 1, 1, 1, "% edited\n")]);
        Assert.True(await tab.SaveAsync(Ct));
        Assert.Equal(LatexViewStatus.Succeeded, session.Status); // the status line does not change until the build starts

        await AssertRefusedAsync(tab, "The document was saved and is about to compile. Try again when the compile has finished.");

        await CompleteAsync(session, Success(NewerPdf));
        _dialogs.SaveAsAnswers.Enqueue(_dir.File("after-save.pdf"));
        Assert.True(await tab.ExportPdfAsync(Ct));
        Assert.Equal(NewerPdf, await File.ReadAllBytesAsync(_dir.File("after-save.pdf"), Ct));
    }

    [Fact]
    public async Task A_failed_newest_compile_makes_the_shown_pdf_stale_and_it_is_not_exported()
    {
        (DocumentTabViewModel tab, LatexPreviewSession session) = await CompiledAsync();
        await CompleteAsync(session, Result(LatexCompileStatus.Failed, null, "LaTeX reported 1 error."));
        Assert.True(session.IsStale);

        await AssertRefusedAsync(tab, "The newest compile failed, so the PDF shown is from an earlier version of the document. Fix the problems listed below the PDF and try again once it compiles.");
    }

    [Fact]
    public async Task A_failed_compile_with_no_pdf_says_so()
    {
        _tectonic.Installed = true;
        DocumentTabViewModel tab = await OpenTabAsync();
        LatexPreviewSession session = Start(tab);
        await CompleteAsync(session, Result(LatexCompileStatus.Failed, null, "LaTeX reported 1 error."));

        await AssertRefusedAsync(tab, "The compile failed, so there is no PDF. The problems are listed below the PDF view.");
    }

    [Fact]
    public async Task A_compile_that_fails_while_the_save_dialog_is_open_is_caught_before_writing()
    {
        (DocumentTabViewModel tab, LatexPreviewSession session) = await CompiledAsync();
        string target = _dir.File("late.pdf");
        _dialogs.OnSaveAs = () => _builds.Opened[0].Complete(Result(LatexCompileStatus.Failed, null, "LaTeX reported 1 error."));
        _dialogs.SaveAsAnswers.Enqueue(target);

        Assert.False(await tab.ExportPdfAsync(Ct));

        Assert.True(session.IsStale);
        Assert.StartsWith("The newest compile failed", Assert.Single(_dialogs.Errors).Message, StringComparison.Ordinal);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task Once_the_pdf_view_is_closed_its_pdf_is_no_longer_offered()
    {
        (DocumentTabViewModel tab, LatexPreviewSession session) = await CompiledAsync();
        session.Dispose();

        await AssertRefusedAsync(tab, "There is no compiled PDF yet. Show the document in the Rendered or Split view to compile it, then try again.");
    }

    // ---- Unsaved edits: asked first --------------------------------------------------------------------------------------------

    [Fact]
    public async Task With_unsaved_edits_the_user_is_asked_and_no_stops_before_anything_happens()
    {
        (DocumentTabViewModel tab, _) = await CompiledAsync();
        tab.ApplyEdits([new TextEdit(1, 1, 1, 1, "% not saved\n")]);
        _dialogs.ConfirmAnswers.Enqueue(false);
        _dialogs.ConfirmAnswers.Enqueue(false);

        Assert.False(await tab.ExportPdfAsync(Ct));
        Assert.False(await tab.PrintAsync(Ct));

        Assert.Equal(["Export the compiled PDF?", "Print the compiled PDF?"], _dialogs.Confirms.Select(c => c.Title));
        Assert.Equal(
            "\"main.tex\" has changes that are not saved. The PDF is compiled from the saved file, so it does not have them. Save the document and let it compile to include them, or export the compiled PDF as it is.",
            _dialogs.Confirms[0].Message);
        Assert.Equal("Export PDF", _dialogs.Confirms[0].ConfirmText);
        Assert.Equal("Print", _dialogs.Confirms[1].ConfirmText);
        Assert.Empty(_dialogs.SaveRequests);
        Assert.Empty(_printer.Pdfs);
        Assert.Empty(_dialogs.Errors);
        Assert.True(tab.IsDirty);
    }

    [Fact]
    public async Task With_unsaved_edits_yes_exports_and_prints_the_last_compiled_pdf_without_saving()
    {
        (DocumentTabViewModel tab, _) = await CompiledAsync();
        byte[] source = await File.ReadAllBytesAsync(MainPath, Ct);
        tab.ApplyEdits([new TextEdit(1, 1, 1, 1, "% not saved\n")]);
        _dialogs.ConfirmAnswers.Enqueue(true);
        _dialogs.ConfirmAnswers.Enqueue(true);
        _dialogs.SaveAsAnswers.Enqueue(_dir.File("dirty.pdf"));

        Assert.True(await tab.ExportPdfAsync(Ct));
        Assert.True(await tab.PrintAsync(Ct));

        Assert.Equal(CompiledPdf, await File.ReadAllBytesAsync(_dir.File("dirty.pdf"), Ct));
        Assert.Equal(CompiledPdf, Assert.Single(_printer.Pdfs).Pdf);
        Assert.True(tab.IsDirty);
        Assert.Equal(source, await File.ReadAllBytesAsync(MainPath, Ct)); // nothing was saved for the user
    }

    // ---- Commands ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_file_menu_and_palette_commands_are_enabled_for_a_latex_document()
    {
        using var t = new TestApp();
        Assert.True(t.App.Commands.TryGet(CommandIds.FileExportPdf, out FolioCommand? exportPdf));
        Assert.True(t.App.Commands.TryGet(CommandIds.FilePrint, out FolioCommand? print));
        WindowViewModel window = t.App.NewWindow();

        await OpenAsync(window, t.Temp.Write("paper.tex", "\\documentclass{article}\n"));

        Assert.True(exportPdf!.IsEnabled);
        Assert.True(print!.IsEnabled);
        Assert.Equal("Ctrl+Alt+P", print.DefaultGesture);
    }

    // ---- Fakes ---------------------------------------------------------------------------------------------------------------------

    private sealed class Printer : IDocumentPrinter
    {
        public List<PdfPrintRequest> Pdfs { get; } = [];

        public PrintResult Answer { get; set; } = new(PrintStatus.Printed);

        public Task<PdfRenderResult> RenderPdfAsync(PrintDocumentRequest request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("A LaTeX document is never laid out again: its PDF is the compiled one.");

        public Task<PrintResult> PrintAsync(PrintDocumentRequest request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("A LaTeX document prints its compiled PDF.");

        public Task<PrintResult> PrintPdfAsync(PdfPrintRequest request, CancellationToken cancellationToken)
        {
            Pdfs.Add(request);
            return Task.FromResult(Answer);
        }
    }

    private sealed class FakeTectonic : ITectonicProvider
    {
        public TectonicRelease Release => TectonicRelease.Pinned;

        public bool Installed { get; set; }

        public bool IsInstalled => Installed;

        public Task<string> EnsureInstalledAsync(IProgress<TectonicInstallProgress>? progress, CancellationToken cancellationToken) =>
            new TaskCompletionSource<string>().Task; // never finishes: these tests do not download
    }

    private sealed class FakeBuilds : ILatexBuildService
    {
        public List<FakeBuild> Opened { get; } = [];

        public ILatexBuild Open(string texPath)
        {
            var build = new FakeBuild(texPath);
            Opened.Add(build);
            return build;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeBuild(string sourcePath) : ILatexBuild
    {
        public string SourcePath { get; } = sourcePath;

        public LatexRoot Root { get; } = new(sourcePath, LatexRootSource.DocumentClass);

        public LatexCompileResult? LastResult { get; private set; }

        public bool IsBuilding { get; private set; }

        public event EventHandler<LatexCompileProgress>? Progress;

        public event EventHandler<LatexCompileResult>? Completed;

        public void RequestBuild(LatexBuildTrigger trigger) => IsBuilding = true;

        public void RaiseProgress(LatexCompileProgress progress) => Progress?.Invoke(this, progress);

        public void Complete(LatexCompileResult result)
        {
            IsBuilding = false;
            LastResult = result;
            Completed?.Invoke(this, result);
        }

        public void Dispose()
        {
        }
    }
}
