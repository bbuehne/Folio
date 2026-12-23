using System.Text;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Latex;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Latex;
using Folio.ViewModels.Search;
using Folio.ViewModels.Shell;
using Folio.ViewModels.Tests.Editor;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;
using ViewMode = Folio.ViewModels.Documents.ViewMode;
using TextEdit = Folio.Core.Documents.TextEdit;

namespace Folio.ViewModels.Tests.Latex;

/// <summary>
/// The LaTeX tab's PDF view state machine (SPEC 5.5; folio-7kw.4, ADR 0203), without a WebView or Tectonic: consent before any
/// download, download progress, cancel and failure, compile states, the stale PDF kept on failure, the reading position kept across
/// rebuilds, the error list and its jumps (same file and included file), find and zoom.
/// </summary>
public sealed class LatexPreviewSessionTests : IDisposable
{
    /// <summary>The real pin with a fixed size: the pinned download is a different one on macOS, and the texts below show its size.</summary>
    private static readonly TectonicRelease TestRelease = TectonicRelease.Pinned with { Size = 21_060_223 };

    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeDispatcher _dispatcher = new();
    private readonly FakeTectonic _tectonic = new();
    private readonly FakeBuilds _builds = new();
    private readonly TabOpener _opener = new();
    private readonly FakeLinkPrompt _prompt = new();
    private readonly RecordingLauncher _launcher = new();
    private readonly List<string> _remembered = [];
    private readonly FakeTimeProvider _time = new();
    private readonly Dictionary<string, byte[]> _pdfs = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<LatexPdfState> _pdfChanges = [];
    private readonly List<LatexPreviewSession> _sessions = [];
    private LatexEngineViewModel? _engine;
    private EditorHostContext? _context;

    public void Dispose()
    {
        foreach (LatexPreviewSession session in _sessions) session.Dispose();
        _engine?.Dispose();
        _dir.Dispose();
    }

    private LatexEngineViewModel Engine => _engine!;

    private string MainPath => Path.Combine(_dir.Path, "paper", "main.tex");

    private string ChapterPath => Path.Combine(_dir.Path, "paper", "chapter.tex");

    private async Task<DocumentTabViewModel> OpenTabAsync(string? path = null, ViewMode mode = ViewMode.Rendered)
    {
        path ??= MainPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!File.Exists(path))
        {
            await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes("\\documentclass{article}\n\\begin{document}\nHi\n\\end{document}\n"), TestContext.Current.CancellationToken);
        }

        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: TestContext.Current.CancellationToken);
        var tab = new DocumentTabViewModel(load.Document!, _dialogs);
        tab.ViewMode = mode;
        return tab;
    }

    /// <summary>Inline here; the tests of the opening itself hold it back.</summary>
    private Func<Func<ILatexBuild>, Task<ILatexBuild>> _openBuild = open => Task.FromResult(open());

    /// <summary>Holds back reading the PDF; null reads it at once.</summary>
    private Func<string, Task<byte[]>>? _readPdf;

    private LatexPreviewSession Start(DocumentTabViewModel tab, bool withServices = true)
    {
        _engine ??= new LatexEngineViewModel(_tectonic, _dispatcher, NullLogger.Instance);
        _context ??= new EditorHostContext(
            new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, new CommandRegistry(), "en-US")
        {
            LinkOpener = _opener,
            ExternalLauncher = _launcher,
            LinkConsent = new ExternalLinkConsent(_prompt, site => { _remembered.Add(site); return true; }),
            Latex = withServices ? new LatexServices(_engine, _builds) : null,
        };
        var session = new LatexPreviewSession(tab, _context, _dispatcher, NullLogger.Instance, new LatexPreviewSessionOptions
        {
            ReadPdf = (path, _) => _readPdf?.Invoke(path) ?? Task.FromResult(_pdfs[path]),
            OpenBuild = _openBuild,
            TimeProvider = _time,
        });
        session.PdfChanged += (_, state) => _pdfChanges.Add(state);
        _sessions.Add(session);
        return session;
    }

    [Fact]
    public async Task A_link_in_the_pdf_opens_only_after_the_user_agreed_to_the_address_shown()
    {
        DocumentTabViewModel tab = await OpenTabAsync();
        LatexPreviewSession session = Start(tab);
        _prompt.Answer = ExternalLinkChoice.Open;
        Assert.True(await session.FollowLinkAsync(new Uri("https://example.com/paper?id=1"), isUserInitiated: true));
        ExternalLinkRequest asked = Assert.Single(_prompt.Asked);
        Assert.Equal("https://example.com/paper?id=1", asked.Address);
        Assert.Contains(tab.Title, asked.Message, StringComparison.Ordinal);
        Assert.Equal("https://example.com/paper?id=1", Assert.Single(_launcher.Opened).AbsoluteUri);

        Assert.False(await session.FollowLinkAsync(new Uri("https://example.com/2"), isUserInitiated: true)); // at most one a second
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.False(await session.FollowLinkAsync(new Uri("https://example.com/2"), isUserInitiated: false));
        Assert.False(await session.FollowLinkAsync(new Uri("file:///C:/Windows/notepad.exe"), isUserInitiated: true));
        Assert.Single(_prompt.Asked);
        Assert.Single(_launcher.Opened);
    }

    [Fact]
    public async Task After_a_cancelled_pdf_link_the_view_is_quiet_for_a_while_and_says_so()
    {
        LatexPreviewSession session = Start(await OpenTabAsync());
        var changed = new List<string?>();
        session.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _prompt.Answer = ExternalLinkChoice.Cancel;
        Assert.False(await session.FollowLinkAsync(new Uri("https://example.com/"), isUserInitiated: true));
        Assert.False(session.HasLinkNotice);

        _time.Advance(TimeSpan.FromSeconds(2));
        Assert.False(await session.FollowLinkAsync(new Uri("https://other.example/"), isUserInitiated: true));
        Assert.Single(_prompt.Asked);
        Assert.Empty(_launcher.Opened);
        Assert.True(session.HasLinkNotice);
        Assert.Contains("ignored", session.LinkNotice, StringComparison.Ordinal);
        Assert.Contains(nameof(LatexPreviewSession.HasLinkNotice), changed);

        _time.Advance(Folio.Core.Preview.ExternalLinkGate.QuietAfterCancel);
        Assert.False(session.HasLinkNotice);
        _prompt.Answer = ExternalLinkChoice.Open;
        Assert.True(await session.FollowLinkAsync(new Uri("https://other.example/"), isUserInitiated: true));
    }

    [Fact]
    public async Task Pdf_links_use_the_same_list_of_sites_as_html_documents()
    {
        LatexPreviewSession session = Start(await OpenTabAsync());
        _prompt.Answer = ExternalLinkChoice.AlwaysOpenSite;
        Assert.True(await session.FollowLinkAsync(new Uri("https://example.com/a"), isUserInitiated: true));
        Assert.Equal(["https://example.com"], _remembered);

        _context!.UpdateSettings(FolioSettings.Defaults with { Html = FolioSettings.Defaults.Html with { OpenLinksWithoutAsking = [.. _remembered] } });
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.True(await session.FollowLinkAsync(new Uri("https://example.com/b"), isUserInitiated: true));
        Assert.Single(_prompt.Asked);
        Assert.Equal(2, _launcher.Opened.Count);
    }

    [Fact]
    public async Task A_pdf_link_answered_after_the_view_closed_opens_nothing()
    {
        LatexPreviewSession session = Start(await OpenTabAsync());
        var answer = new TaskCompletionSource<ExternalLinkChoice>();
        _prompt.Pending = answer.Task;
        Task<bool> click = session.FollowLinkAsync(new Uri("https://example.com/"), isUserInitiated: true);
        session.Dispose();
        answer.SetResult(ExternalLinkChoice.Open);
        Assert.False(await click);
        Assert.Empty(_launcher.Opened);
    }

    /// <summary>A successful compile whose PDF is <paramref name="bytes"/>, written where the result says.</summary>
    private LatexCompileResult Success(byte[] bytes, params LatexDiagnostic[] diagnostics)
    {
        string pdf = Path.Combine(_dir.Path, "out", $"main-{_pdfs.Count}.pdf");
        Directory.CreateDirectory(Path.GetDirectoryName(pdf)!);
        File.WriteAllBytes(pdf, bytes);
        _pdfs[pdf] = bytes;
        return Result(LatexCompileStatus.Succeeded, pdf, "Compiled.", diagnostics);
    }

    private LatexCompileResult Result(LatexCompileStatus status, string? pdf, string message, params LatexDiagnostic[] diagnostics) =>
        new(status, MainPath, Path.Combine(_dir.Path, "out"), pdf, null, message, diagnostics, null, [], [MainPath], 0, 0,
            new LatexCompileTimings(TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1.2)));

    private static LatexDiagnostic Error(string? path, int? line, string message) =>
        new(LatexDiagnosticSeverity.Error, LatexDiagnosticKind.Error, path is null ? null : Path.GetFileName(path), path, line, message);

    private static LatexDiagnostic Warning(string? path, int? line, string message) =>
        new(LatexDiagnosticSeverity.Warning, LatexDiagnosticKind.Warning, path is null ? null : Path.GetFileName(path), path, line, message);

    private async Task<LatexPreviewSession> InstalledAndBuildingAsync()
    {
        _tectonic.Installed = true;
        DocumentTabViewModel tab = await OpenTabAsync();
        return Start(tab);
    }

    // ---- Opening the build off the UI thread (folio-yzu.5) ---------------------------------------------------------------------------

    /// <summary>Holds every opening until the returned action lets it finish.</summary>
    private Queue<Action> HoldOpenings()
    {
        var held = new Queue<Action>();
        _openBuild = open =>
        {
            var done = new TaskCompletionSource<ILatexBuild>();
            held.Enqueue(() => done.SetResult(open()));
            return done.Task;
        };
        return held;
    }

    [Fact]
    public async Task The_session_goes_on_while_the_build_is_being_opened_and_a_save_meanwhile_is_not_lost()
    {
        Queue<Action> held = HoldOpenings();
        _tectonic.Installed = true;
        DocumentTabViewModel tab = await OpenTabAsync();
        LatexPreviewSession session = Start(tab);
        Assert.Equal(LatexViewStatus.Waiting, session.Status);
        Assert.Empty(_builds.Opened);

        tab.ApplyEdits([new TextEdit(1, 1, 1, 1, "% edited\n")]);
        Assert.True(await tab.SaveAsync(TestContext.Current.CancellationToken));
        held.Dequeue()();

        Assert.Equal([LatexBuildTrigger.Saved, LatexBuildTrigger.Opened], Assert.Single(_builds.Opened).Requests);
        Assert.Empty(held);
    }

    [Fact]
    public async Task A_build_that_opens_after_the_tab_closed_is_dropped()
    {
        Queue<Action> held = HoldOpenings();
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        session.Dispose();
        held.Dequeue()();
        FakeBuild build = Assert.Single(_builds.Opened);
        Assert.True(build.Disposed);
        Assert.Empty(build.Requests);
    }

    [Fact]
    public async Task A_build_that_cannot_be_opened_is_shown_as_a_failure()
    {
        _openBuild = _ => Task.FromException<ILatexBuild>(new IOException("disk gone"));
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        Assert.Equal(LatexViewStatus.Failed, session.Status);
        Assert.Contains("disk gone", session.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_problem_with_the_root_comment_is_part_of_the_build_message()
    {
        _builds.RootProblem = "The comment names a file on the network.";
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        _builds.Opened[0].Complete(Result(LatexCompileStatus.Failed, null, "No document."));
        Assert.Equal("The comment names a file on the network. No document.", session.StatusText);
        _builds.Opened[0].Complete(Success([1]));
        await WaitForPdfAsync(1);
        Assert.EndsWith("The comment names a file on the network.", session.StatusText, StringComparison.Ordinal);
    }

    // ---- Consent and the engine download ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Nothing_is_downloaded_or_compiled_before_the_user_says_yes()
    {
        DocumentTabViewModel tab = await OpenTabAsync();
        LatexPreviewSession session = Start(tab);

        Assert.Equal(LatexViewStatus.NeedsConsent, session.Status);
        Assert.True(session.IsConsentBarVisible);
        Assert.Equal("LaTeX needs the Tectonic engine (21 MB, downloaded once from GitHub).", session.StatusText);
        Assert.Equal(0, _tectonic.InstallCalls);
        Assert.Empty(_builds.Opened);
        Assert.Equal("LaTeX: not compiled (Tectonic not downloaded)", tab.LatexStatusDisplay);
    }

    [Fact]
    public async Task Download_shows_progress_then_installs_and_compiles()
    {
        DocumentTabViewModel tab = await OpenTabAsync();
        LatexPreviewSession session = Start(tab);

        Task download = session.DownloadCommand.ExecuteAsync(null);
        Assert.Equal(LatexViewStatus.DownloadingEngine, session.Status);
        Assert.True(session.IsDownloadBarVisible);
        await _tectonic.CalledAsync(1);
        Assert.Equal("LaTeX: downloading Tectonic…", tab.LatexStatusDisplay);

        _tectonic.Report(new TectonicInstallProgress(TectonicInstallPhase.Downloading, 10_500_000, TestRelease.Size));
        Assert.Equal("Downloading Tectonic: 10.5 MB of 21.1 MB", Engine.ProgressText);
        Assert.Equal("Downloading Tectonic: 10.5 MB of 21.1 MB", session.StatusText);
        Assert.InRange(Engine.ProgressFraction, 0.49, 0.51);
        _tectonic.Report(new TectonicInstallProgress(TectonicInstallPhase.Verifying, TestRelease.Size, TestRelease.Size));
        Assert.Equal("Checking the download…", session.StatusText);

        _tectonic.Finish();
        await download;
        Assert.Equal(LatexEngineState.Installed, Engine.State);
        FakeBuild build = Assert.Single(_builds.Opened);
        Assert.Equal(MainPath, build.SourcePath);
        Assert.Equal([LatexBuildTrigger.Opened], build.Requests);
        Assert.Equal(LatexViewStatus.Waiting, session.Status);
        Assert.Equal("LaTeX: compiling…", tab.LatexStatusDisplay);
    }

    [Fact]
    public async Task Cancel_stops_the_download_and_asks_again()
    {
        DocumentTabViewModel tab = await OpenTabAsync();
        LatexPreviewSession session = Start(tab);

        Task download = session.DownloadCommand.ExecuteAsync(null);
        await _tectonic.CalledAsync(1);
        session.CancelDownloadCommand.Execute(null);
        await download;

        Assert.True(_tectonic.WasCancelled);
        Assert.Equal(LatexEngineState.NotInstalled, Engine.State);
        Assert.Equal(LatexViewStatus.NeedsConsent, session.Status);
        Assert.Empty(_builds.Opened);
    }

    [Fact]
    public async Task A_failed_download_says_why_and_can_be_tried_again()
    {
        DocumentTabViewModel tab = await OpenTabAsync();
        LatexPreviewSession session = Start(tab);

        Task download = session.DownloadCommand.ExecuteAsync(null);
        await _tectonic.CalledAsync(1);
        _tectonic.Fail("The download of Tectonic was not the expected file (SHA-256 mismatch).");
        await download;

        Assert.Equal(LatexViewStatus.EngineFailed, session.Status);
        Assert.True(session.IsEngineFailed);
        Assert.Equal("The download of Tectonic was not the expected file (SHA-256 mismatch).", session.EngineFailureMessage);
        Assert.Equal("LaTeX: Tectonic download failed", tab.LatexStatusDisplay);
        Assert.Empty(_builds.Opened);

        Task again = session.DownloadCommand.ExecuteAsync(null);
        Assert.Equal(LatexViewStatus.DownloadingEngine, session.Status);
        await _tectonic.CalledAsync(2);
        _tectonic.Finish();
        await again;
        Assert.Single(_builds.Opened);
    }

    [Fact]
    public async Task Not_now_leaves_the_tab_in_raw_with_a_note_and_asking_for_the_pdf_again_asks_again()
    {
        DocumentTabViewModel tab = await OpenTabAsync();
        LatexPreviewSession session = Start(tab);

        session.NotNowCommand.Execute(null);

        Assert.Equal(ViewMode.Raw, tab.ViewMode);
        Assert.Equal(LatexViewStatus.Declined, session.Status);
        Assert.True(Engine.IsDeclined);
        Assert.Equal("LaTeX: not compiled (Tectonic not downloaded)", tab.LatexStatusDisplay);
        Assert.Equal(0, _tectonic.InstallCalls);

        tab.ViewMode = ViewMode.Split;
        Assert.False(Engine.IsDeclined);
        Assert.Equal(LatexViewStatus.NeedsConsent, session.Status);
    }

    [Fact]
    public async Task One_download_serves_every_latex_tab()
    {
        DocumentTabViewModel first = await OpenTabAsync();
        DocumentTabViewModel second = await OpenTabAsync(ChapterPath);
        LatexPreviewSession a = Start(first);
        LatexPreviewSession b = Start(second);

        Task download = a.DownloadCommand.ExecuteAsync(null);
        Assert.Equal(LatexViewStatus.DownloadingEngine, b.Status);
        await _tectonic.CalledAsync(1);
        _tectonic.Finish();
        await download;

        Assert.Equal(1, _tectonic.InstallCalls);
        Assert.Equal(2, _builds.Opened.Count);
        Assert.Equal(LatexViewStatus.Waiting, b.Status);
    }

    [Fact]
    public async Task An_installed_engine_compiles_at_once_and_an_untitled_document_waits_for_a_file()
    {
        _tectonic.Installed = true;
        LatexPreviewSession session = Start(await OpenTabAsync());
        Assert.Equal(LatexViewStatus.Waiting, session.Status);
        Assert.Single(_builds.Opened);

        var untitled = new DocumentTabViewModel(TextDocument.Create("\\documentclass{article}", DocumentEncoding.Utf8, LineEnding.Lf), _dialogs, untitledNumber: 1);
        LatexPreviewSession unsaved = Start(untitled);
        Assert.Equal(LatexViewStatus.NotSaved, unsaved.Status);
        Assert.Single(_builds.Opened);
    }

    [Fact]
    public async Task Without_latex_services_the_view_says_so()
    {
        LatexPreviewSession session = Start(await OpenTabAsync(), withServices: false);
        Assert.Equal(LatexViewStatus.Unavailable, session.Status);
        Assert.Null(session.Engine);
    }

    // ---- Compiles -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Compile_progress_shows_the_phase_and_a_running_package_count()
    {
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        FakeBuild build = _builds.Opened[0];

        build.RaiseProgress(new LatexCompileProgress(LatexCompilePhase.DownloadingPackages, "downloading", FilesDownloaded: 12));
        Assert.Equal(LatexViewStatus.Compiling, session.Status);
        Assert.True(session.IsBuilding);
        Assert.Equal(12, session.PackagesDownloaded);
        Assert.Equal("Compiling: downloading TeX packages (12 so far)…", session.StatusText);

        build.RaiseProgress(new LatexCompileProgress(LatexCompilePhase.GeneratingFormat, "format"));
        Assert.Equal("Compiling: preparing LaTeX (first run, this takes a minute)…", session.StatusText);
    }

    [Fact]
    public async Task A_successful_compile_shows_its_pdf_as_a_new_revision_and_serves_only_that_revision()
    {
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        byte[] bytes = [0x25, 0x50, 0x44, 0x46, 1];

        _builds.Opened[0].Complete(Success(bytes));
        await WaitForPdfAsync(1);

        Assert.Equal(LatexViewStatus.Succeeded, session.Status);
        Assert.Equal("Compiled in 1.2 s.", session.StatusText);
        Assert.True(session.HasPdf);
        Assert.False(session.IsStale);
        Assert.Equal(new LatexPdfState(1, null), Assert.Single(_pdfChanges));
        Assert.Equal(bytes, session.GetPdfBytes(1));
        Assert.Null(session.GetPdfBytes(2));
        Assert.Null(session.GetPdfBytes(0));
        Assert.Equal("{\"v\":1,\"type\":\"open\",\"revision\":1,\"restore\":null,\"zoom\":1,\"theme\":\"light\"}", session.PdfChannelOpen());
        Assert.Equal("LaTeX: compiled", session.Tab.LatexStatusDisplay);
    }

    [Fact]
    public async Task A_problem_that_is_still_there_after_the_next_compile_keeps_its_row_and_the_selection()
    {
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        void Fail(params LatexDiagnostic[] problems) => _builds.Opened[0].Complete(Result(LatexCompileStatus.Failed, null, "LaTeX reported errors.", problems));
        LatexDiagnostic Undefined(int line, string macro) => Error(MainPath, line, "Undefined control sequence") with { Detail = $"l.{line} \\{macro}" };
        LatexDiagnostic Overfull(int line, string width) => Warning(MainPath, line, $@"Overfull \hbox ({width}pt too wide) in paragraph at lines {line}--{line + 1}");
        Fail(Undefined(7, "foo"), Undefined(9, "bar"), Overfull(20, "3.5"));
        LatexDiagnosticItem[] before = [.. session.Diagnostics];
        session.SelectedDiagnostic = before[1];

        Fail(Undefined(3, "new"), Undefined(9, "foo"), Undefined(11, "bar"), Overfull(22, "12.0")); // two lines and an error added above

        Assert.Equal([null, before[0], before[1], before[2]], session.Diagnostics.Select(d => before.Contains(d) ? d : null));
        Assert.Equal(["main.tex:3", "main.tex:9", "main.tex:11", "main.tex:22"], session.Diagnostics.Select(d => d.Location));
        Assert.Equal(@"Error: main.tex:11: Undefined control sequence", before[1].AutomationName);
        Assert.Contains("12.0pt", before[2].Message, StringComparison.Ordinal);
        Assert.Same(before[1], session.SelectedDiagnostic);
        Assert.Equal((3, 1), (session.ErrorCount, session.WarningCount));

        Fail(Undefined(3, "new"), Undefined(9, "foo"), Overfull(22, "12.0")); // the selected one is fixed
        Assert.Same(before[2], session.SelectedDiagnostic);

        _builds.Opened[0].Complete(Success([1]));
        await WaitForPdfAsync(1);
        Assert.Empty(session.Diagnostics);
        Assert.Null(session.SelectedDiagnostic);
    }

    [Fact]
    public async Task A_failed_compile_keeps_the_last_good_pdf_marked_stale_and_lists_errors_first()
    {
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        _builds.Opened[0].Complete(Success([1, 2, 3]));
        await WaitForPdfAsync(1);

        _builds.Opened[0].Complete(Result(LatexCompileStatus.Failed, null, "LaTeX reported 2 errors.",
            Warning(MainPath, 3, "Reference `fig' undefined"),
            Error(MainPath, 7, "Undefined control sequence"),
            Error(null, null, "Emergency stop")));

        Assert.Equal(LatexViewStatus.Failed, session.Status);
        Assert.True(session.IsStale);
        Assert.Equal("LaTeX reported 2 errors. The PDF shown is from the last successful compile.", session.StatusText);
        Assert.Equal(1, session.PdfState.Revision); // still the good one
        Assert.Equal([1, 2, 3], session.GetPdfBytes(1));
        Assert.Single(_pdfChanges);
        Assert.Equal(["Error", "Error", "Warning"], session.Diagnostics.Select(d => d.SeverityText));
        Assert.Equal("main.tex:7", session.Diagnostics[0].Location);
        Assert.Equal("(no file)", session.Diagnostics[1].Location);
        Assert.Equal(2, session.ErrorCount);
        Assert.Equal(1, session.WarningCount);
        Assert.Equal("2 errors, 1 warning", session.DiagnosticsSummary);
        Assert.Equal("LaTeX: 2 errors", session.Tab.LatexStatusDisplay);
        Assert.Equal("Error: (no file): Emergency stop (not in a file Folio can open)", session.Diagnostics[1].AutomationName);

        // The next good compile clears the stale mark and the errors.
        _builds.Opened[0].Complete(Success([4]));
        await WaitForPdfAsync(2);
        Assert.False(session.IsStale);
        Assert.Equal("No problems", session.DiagnosticsSummary);
        Assert.Empty(session.Diagnostics);
    }

    [Fact]
    public async Task A_pdf_whose_files_changed_meanwhile_is_shown_but_not_as_current()
    {
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        FakeBuild build = _builds.Opened[0];
        session.Tab.ApplyEdits([new TextEdit(1, 1, 1, 1, "% edited\n")]);
        Assert.True(await session.Tab.SaveAsync(TestContext.Current.CancellationToken));

        build.Complete(Success([1]) with { SourcesChanged = true });
        await WaitForPdfAsync(1);
        Assert.Equal([1], session.GetPdfBytes(1));
        Assert.Equal(LatexViewStatus.Compiling, session.Status);
        Assert.Equal("The files changed. Compiling again…", session.StatusText);
        Assert.Null(session.GetCompiledPdf().Pdf);

        build.Complete(Success([2]));
        await WaitForPdfAsync(2);
        Assert.Equal(LatexViewStatus.Succeeded, session.Status);
        Assert.Equal([2], session.GetCompiledPdf().Pdf);
    }

    [Fact]
    public async Task A_pdf_that_is_read_after_the_next_compile_started_does_not_say_compiled()
    {
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        FakeBuild build = _builds.Opened[0];
        LatexCompileResult first = Success([1]);
        var read = new TaskCompletionSource<byte[]>();
        _readPdf = _ => read.Task;
        build.Complete(first);
        build.RaiseProgress(new LatexCompileProgress(LatexCompilePhase.Compiling, "Compiling"));
        read.SetResult([1]);
        await WaitForPdfAsync(1);
        Assert.Equal(LatexViewStatus.Compiling, session.Status);
        Assert.Null(session.GetCompiledPdf().Pdf);

        _readPdf = null;
        build.Complete(Success([2]));
        await WaitForPdfAsync(2);
        Assert.Equal(LatexViewStatus.Succeeded, session.Status);
    }

    [Fact]
    public async Task A_failure_with_no_pdf_yet_is_not_stale()
    {
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        _builds.Opened[0].Complete(Result(LatexCompileStatus.TimedOut, null, "The compile took longer than 5 minutes and was stopped."));
        Assert.Equal(LatexViewStatus.Failed, session.Status);
        Assert.False(session.IsStale);
        Assert.Equal("The compile took longer than 5 minutes and was stopped.", session.StatusText);
        Assert.Equal(0, session.PdfState.Revision);
        // No PDF: the page is told to clear and to say why, in the app theme (folio-06s.5).
        Assert.Equal("No PDF: the compile failed. The problems are listed below.", session.NoPdfNote);
        Assert.Equal("{\"v\":1,\"type\":\"clear\",\"theme\":\"light\",\"note\":\"No PDF: the compile failed. The problems are listed below.\"}", session.PdfChannelOpen());
    }

    [Fact]
    public async Task The_reading_position_is_kept_across_rebuilds()
    {
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        _builds.Opened[0].Complete(Success([1]));
        await WaitForPdfAsync(1);
        await WaitForPdfAsync(1);
        session.OnPageMessage(new PdfPageOpened(1, 6));
        session.OnPageMessage(new PdfPagePosition(1, new PdfPosition(4, 0.5, 0)));

        // An agent's edit rebuilt the PDF: the new revision opens where the reader was.
        _builds.Opened[0].Complete(Success([2]));
        await WaitForPdfAsync(2);
        Assert.Equal(new LatexPdfState(2, new PdfPosition(4, 0.5, 0)), _pdfChanges[^1]);
        Assert.Equal(
            "{\"v\":1,\"type\":\"open\",\"revision\":2,\"restore\":{\"page\":4,\"top\":0.5,\"left\":0},\"zoom\":1,\"theme\":\"light\"}",
            session.PdfChannelOpen());

        // A failed rebuild in between does not move the reader either.
        _builds.Opened[0].Complete(Result(LatexCompileStatus.Failed, null, "error"));
        Assert.Equal(new PdfPosition(4, 0.5, 0), session.PdfState.Restore);
    }

    /// <summary>A tab that shows revision 1 and is on hold (ADR 0872).</summary>
    private async Task<(LatexPreviewSession Session, FakeBuild Build)> OnHoldAsync()
    {
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        FakeBuild build = _builds.Opened[0];
        build.Complete(Success([1]));
        await WaitForPdfAsync(1);
        session.Tab.SetHold(true);
        Assert.Equal(LatexViewStatus.Succeeded, session.Status);
        return (session, build);
    }

    private static readonly LatexCompileProgress Running = new(LatexCompilePhase.Compiling, "Compiling");

    [Fact]
    public async Task On_hold_a_compile_for_an_outside_change_leaves_the_pdf_and_resume_shows_the_newest()
    {
        (LatexPreviewSession session, FakeBuild build) = await OnHoldAsync();
        Assert.NotNull(session.GetCompiledPdf().Pdf);
        for (byte i = 2; i <= 4; i++)
        {
            build.RaiseProgress(Running);
            Assert.False(session.IsBuilding);
            build.Complete(Success([i]));
        }

        Assert.Equal(1, session.PdfState.Revision);
        Assert.Equal([1], session.GetPdfBytes(1));
        Assert.Equal("On hold: the files changed since this PDF was compiled.", session.StatusText);
        Assert.Equal("LaTeX: on hold", session.Tab.LatexStatusDisplay);
        Assert.Null(session.GetCompiledPdf().Pdf); // export and print never take an older PDF for the current one
        Assert.Contains("on hold", session.GetCompiledPdf().Unavailable, StringComparison.Ordinal);

        session.Tab.SetHold(false);
        await WaitForPdfAsync(2);
        Assert.Equal([4], session.GetPdfBytes(2));
        Assert.Equal(LatexViewStatus.Succeeded, session.Status);
        Assert.NotNull(session.GetCompiledPdf().Pdf);
    }

    [Fact]
    public async Task On_hold_a_failed_outside_compile_is_told_only_after_resume()
    {
        (LatexPreviewSession session, FakeBuild build) = await OnHoldAsync();
        build.Complete(Result(LatexCompileStatus.Failed, null, "The compile failed.", Error(MainPath, 3, "Undefined control sequence")));
        Assert.Equal(0, session.ErrorCount);
        Assert.False(session.IsStale);
        session.Tab.SetHold(false);
        Assert.Equal(1, session.ErrorCount);
        Assert.Equal(LatexViewStatus.Failed, session.Status);
        Assert.True(session.IsStale);
    }

    [Fact]
    public async Task Ending_the_hold_while_a_compile_runs_waits_for_that_one()
    {
        (LatexPreviewSession session, FakeBuild build) = await OnHoldAsync();
        build.Complete(Success([2]));
        build.RaiseProgress(Running);
        session.Tab.SetHold(false);
        Assert.Equal(LatexViewStatus.Waiting, session.Status);
        Assert.Equal(1, session.PdfState.Revision);
        build.Complete(Success([3]));
        await WaitForPdfAsync(2);
        Assert.Equal([3], session.GetPdfBytes(2));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task On_hold_the_users_own_save_or_build_shows_its_pdf(bool save)
    {
        (LatexPreviewSession session, FakeBuild build) = await OnHoldAsync();
        if (save)
        {
            session.Tab.ApplyEdits([new TextEdit(1, 1, 1, 1, "% mine\n")]);
            Assert.True(await session.Tab.SaveAsync(TestContext.Current.CancellationToken));
        }
        else
        {
            session.BuildCommand.Execute(null);
        }

        build.RaiseProgress(Running);
        Assert.True(session.IsBuilding);
        build.Complete(Success([2]));
        await WaitForPdfAsync(2);
        Assert.Equal(LatexViewStatus.Succeeded, session.Status);
        Assert.True(session.Tab.IsOnHold);

        build.Complete(Success([3])); // the next one is an outside change again
        Assert.Equal(2, session.PdfState.Revision);
        Assert.Equal("On hold: the files changed since this PDF was compiled.", session.StatusText);
    }

    [Fact]
    public async Task On_hold_the_first_pdf_is_still_shown()
    {
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        session.Tab.SetHold(true);
        _builds.Opened[0].Complete(Success([1]));
        await WaitForPdfAsync(1);
        Assert.Equal(LatexViewStatus.Succeeded, session.Status);
    }

    [Fact]
    public async Task A_position_from_an_older_revision_is_ignored()
    {
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        _builds.Opened[0].Complete(Success([1]));
        await WaitForPdfAsync(1);
        await WaitForPdfAsync(1);
        _builds.Opened[0].Complete(Success([2]));
        await WaitForPdfAsync(2);
        session.OnPageMessage(new PdfPageOpened(2, 3));
        session.OnPageMessage(new PdfPagePosition(2, new PdfPosition(2, 0.25, 0)));

        session.OnPageMessage(new PdfPagePosition(1, new PdfPosition(9, 0.9, 0))); // a late scroll report of the old document
        Assert.Equal(new PdfPosition(2, 0.25, 0), session.LastPosition);
    }

    [Fact]
    public async Task Save_asks_for_a_build_and_build_compiles_now()
    {
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        FakeBuild build = _builds.Opened[0];
        session.Tab.ApplyEdits([new TextEdit(1, 1, 1, 1, "% edited\n")]);
        Assert.True(await session.Tab.SaveAsync(TestContext.Current.CancellationToken));
        Assert.Equal([LatexBuildTrigger.Opened, LatexBuildTrigger.Saved], build.Requests);

        session.BuildCommand.Execute(null);
        Assert.Equal(LatexBuildTrigger.Manual, build.Requests[^1]);
        Assert.Equal(LatexViewStatus.Waiting, session.Status);
    }

    [Fact]
    public async Task Another_tab_of_the_same_root_shows_the_last_result_at_once()
    {
        _tectonic.Installed = true;
        _builds.LastResult = Success([7, 7]);
        LatexPreviewSession session = Start(await OpenTabAsync());
        // The PDF may load before a listener subscribes (the view reads PdfState when its page is ready), so poll the state.
        for (int i = 0; i < 200 && session.PdfState.Revision == 0; i++)
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        Assert.Equal(1, session.PdfState.Revision);
        Assert.Equal([7, 7], session.GetPdfBytes(1));
        Assert.Equal([LatexBuildTrigger.Opened], _builds.Opened[0].Requests);
        Assert.Equal((LatexViewStatus.Waiting, "Compiling…"), (session.Status, session.StatusText)); // the build it asked for is not done

        _builds.Opened[0].Complete(Success([8]));
        for (int i = 0; i < 200 && session.PdfState.Revision == 1; i++)
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        Assert.Equal(LatexViewStatus.Succeeded, session.Status);
    }

    // ---- The error panel's jumps ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Jump_to_an_error_in_this_file_reveals_the_line_beside_the_pdf_and_gives_the_editor_the_keyboard()
    {
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        _builds.Opened[0].Complete(Result(LatexCompileStatus.Failed, null, "error", Error(MainPath, 3, "Undefined control sequence")));
        int focus = 0;
        session.EditorFocusRequested += (_, _) => focus++;

        Assert.True(await session.JumpAsync(session.Diagnostics[0]));

        Assert.Equal(3, session.Tab.PendingRevealLine);
        Assert.Equal(ViewMode.Split, session.Tab.ViewMode); // Rendered showed no editor (ADR 0733)
        Assert.Equal(1, focus);
        Assert.Empty(_opener.Opened);
    }

    [Fact]
    public async Task Jump_to_an_error_in_an_included_file_opens_it_in_a_tab_at_the_line()
    {
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        await File.WriteAllTextAsync(ChapterPath, "line 1\nline 2\n\\badcommand\n", TestContext.Current.CancellationToken);
        DocumentTabViewModel chapter = await OpenTabAsync(ChapterPath, ViewMode.Raw);
        _opener.Tab = chapter;
        _builds.Opened[0].Complete(Result(LatexCompileStatus.Failed, null, "error", Error(ChapterPath, 3, "Undefined control sequence")));

        await session.JumpCommand.ExecuteAsync(session.Diagnostics[0]);

        Assert.Equal((session.Tab, ChapterPath), Assert.Single(_opener.Opened));
        Assert.Equal(3, chapter.PendingRevealLine);
        Assert.Equal(ViewMode.Raw, chapter.ViewMode);
        Assert.Null(session.Tab.PendingRevealLine);
    }

    [Fact]
    public async Task An_error_with_no_file_on_disk_is_listed_but_does_not_jump()
    {
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        var bundle = new LatexDiagnostic(LatexDiagnosticSeverity.Error, LatexDiagnosticKind.Error, "amsmath.sty", null, 120, "Bad math environment");
        _builds.Opened[0].Complete(Result(LatexCompileStatus.Failed, null, "error", bundle));

        LatexDiagnosticItem item = Assert.Single(session.Diagnostics);
        Assert.False(item.CanJump);
        Assert.Equal("amsmath.sty:120", item.Location);
        Assert.False(await session.JumpAsync(item));
        Assert.Null(session.Tab.PendingRevealLine);
        Assert.Empty(_opener.Opened);
    }

    // ---- Find, zoom, theme, double-click ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Find_in_the_pdf_view_opens_its_bar_and_page_counts_reach_it()
    {
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        var sent = new List<HtmlFindCommand>();
        session.Find.CommandRequested += (_, c) => sent.Add(c);

        FindRequest? request = session.Tab.RunFind(FindAction.Find, "needle");

        Assert.Equal(FindPane.Preview, request?.Pane);
        Assert.True(session.Find.IsOpen);
        Assert.Contains(sent, c => c.Operation == HtmlFindOperation.Start && c.Query == "needle");
        session.OnPageMessage(new PdfPageFindResult(2, 3));
        Assert.Equal("2 of 3", session.Find.StatusText);

        session.Tab.ViewMode = ViewMode.Raw;
        FindRequest? raw = session.Tab.RunFind(FindAction.FindNext);
        Assert.Equal(FindPane.Editor, raw?.Pane);
    }

    [Fact]
    public async Task Ctrl_wheel_in_the_page_sets_the_tabs_zoom_and_the_page_follows_it()
    {
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        var zooms = new List<double>();
        session.ZoomChanged += (_, z) => zooms.Add(z);

        session.OnPageMessage(new PdfPageZoomRequest(1.25));

        Assert.Equal(1.25, session.Tab.EffectiveZoom, 3);
        Assert.Equal(1.25, Assert.Single(zooms), 3);
        Assert.Equal(1.25, session.Zoom, 3);
    }

    [Fact]
    public async Task The_theme_follows_the_app_and_a_double_click_is_kept_for_synctex()
    {
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        var themes = new List<bool>();
        session.ThemeChanged += (_, dark) => themes.Add(dark);
        _context!.UpdateTheme(new ThemeInfo { Mode = ThemeMode.Dark, Accent = "#0078d4", ReducedMotion = false });
        Assert.True(session.IsDark);
        Assert.Equal([true], themes);
        _context.UpdateTheme(new ThemeInfo { Mode = ThemeMode.HighContrastLight, Accent = "#0078d4", ReducedMotion = false });
        Assert.False(session.IsDark); // a light contrast theme has the viewer's light colours (ADR 0879)
        Assert.Equal([true, false], themes);

        session.OnPageMessage(new PdfPagePointer(1, 2, 100.5, 200));
        Assert.Equal(new PdfPagePointer(1, 2, 100.5, 200), session.LastPointer);
    }

    [Fact]
    public async Task A_page_that_cannot_show_the_new_pdf_keeps_the_old_one_and_says_so()
    {
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        _builds.Opened[0].Complete(Success([1]));
        await WaitForPdfAsync(1);
        await WaitForPdfAsync(1);
        session.OnPageMessage(new PdfPageOpened(1, 1));
        _builds.Opened[0].Complete(Success([2]));
        await WaitForPdfAsync(2);

        session.OnPageMessage(new PdfPageFailed(2, PdfViewFailure.Invalid));

        Assert.Equal(LatexViewStatus.Failed, session.Status);
        Assert.Equal("The compiled PDF could not be read.", session.StatusText);
        Assert.True(session.IsStale);
    }

    [Fact]
    public async Task Disposing_releases_the_build()
    {
        LatexPreviewSession session = await InstalledAndBuildingAsync();
        session.Dispose();
        Assert.True(_builds.Opened[0].Disposed);
    }

    private async Task WaitForPdfAsync(long revision)
    {
        for (int i = 0; i < 200 && !_pdfChanges.Any(p => p.Revision == revision); i++)
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        Assert.Contains(_pdfChanges, p => p.Revision == revision);
    }

    // ---- Fakes ---------------------------------------------------------------------------------------------------------------------

    private sealed class FakeTectonic : ITectonicProvider
    {
        private TaskCompletionSource<string>? _install;
        private IProgress<TectonicInstallProgress>? _progress;

        public TectonicRelease Release => TestRelease;

        public bool Installed { get; set; }

        public bool IsInstalled => Installed;

        public bool WasCancelled { get; private set; }

        private int _calls;

        public int InstallCalls => Volatile.Read(ref _calls);

        /// <summary>The view model calls the installer on the thread pool: tests wait for call <paramref name="n"/> to arrive.</summary>
        public async Task CalledAsync(int n)
        {
            for (int i = 0; i < 400 && InstallCalls < n; i++)
            {
                await Task.Delay(5, TestContext.Current.CancellationToken);
            }

            Assert.True(InstallCalls >= n, $"EnsureInstalledAsync was called {InstallCalls} times, expected {n}");
        }

        public Task<string> EnsureInstalledAsync(IProgress<TectonicInstallProgress>? progress, CancellationToken cancellationToken)
        {
            var install = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            _progress = progress;
            _install = install;
            cancellationToken.Register(() =>
            {
                WasCancelled = true;
                install.TrySetCanceled(cancellationToken);
            });
            Interlocked.Increment(ref _calls);
            return install.Task;
        }

        public void Report(TectonicInstallProgress value) => _progress?.Report(value);

        public void Finish()
        {
            Installed = true;
            _install?.TrySetResult(@"C:\fake\tectonic.exe");
        }

        public void Fail(string message) => _install?.TrySetException(new TectonicInstallException(message));
    }

    private sealed class FakeBuilds : ILatexBuildService
    {
        public List<FakeBuild> Opened { get; } = [];

        public LatexCompileResult? LastResult { get; set; }

        public string? RootProblem { get; set; }

        public ILatexBuild Open(string texPath)
        {
            var build = new FakeBuild(texPath) { LastResult = LastResult };
            if (RootProblem is not null)
            {
                build.Root = build.Root with { Problem = RootProblem };
            }

            Opened.Add(build);
            return build;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeBuild(string sourcePath) : ILatexBuild
    {
        public string SourcePath { get; } = sourcePath;

        public LatexRoot Root { get; set; } = new(sourcePath, LatexRootSource.DocumentClass);

        public LatexCompileResult? LastResult { get; set; }

        public bool IsBuilding { get; private set; }

        public List<LatexBuildTrigger> Requests { get; } = [];

        public bool Disposed { get; private set; }

        public event EventHandler<LatexCompileProgress>? Progress;

        public event EventHandler<LatexCompileResult>? Completed;

        public void RequestBuild(LatexBuildTrigger trigger)
        {
            Requests.Add(trigger);
            IsBuilding = true;
        }

        public void RaiseProgress(LatexCompileProgress progress) => Progress?.Invoke(this, progress);

        public void Complete(LatexCompileResult result)
        {
            IsBuilding = false;
            LastResult = result;
            Completed?.Invoke(this, result);
        }

        public void Dispose() => Disposed = true;
    }

    private sealed class TabOpener : IDocumentLinkOpener
    {
        public List<(DocumentTabViewModel From, string Path)> Opened { get; } = [];

        public DocumentTabViewModel? Tab { get; set; }

        public Task<LinkOpenOutcome> OpenLinkedDocumentAsync(DocumentTabViewModel from, string path) =>
            Task.FromResult(LinkOpenOutcome.Refused);

        public Task<DocumentTabViewModel?> OpenDocumentTabAsync(DocumentTabViewModel from, string path)
        {
            Opened.Add((from, path));
            return Task.FromResult(Tab);
        }
    }
}
