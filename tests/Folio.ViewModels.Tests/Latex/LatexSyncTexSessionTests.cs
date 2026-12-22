using System.Text;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Latex;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Latex;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using TextEdit = Folio.Core.Documents.TextEdit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;
using ViewMode = Folio.ViewModels.Documents.ViewMode;

namespace Folio.ViewModels.Tests.Latex;

/// <summary>
/// SyncTeX in the LaTeX tab's PDF view (folio-7kw.5, ADR 0848), without a WebView or Tectonic: Jump to PDF (forward search) from the
/// tab and the command, before and after the PDF view exists; a double-click in the PDF (inverse search) to this file and to an
/// included file; and data that is out of date, missing or for another revision (mapped with a note, or refused with a reason).
/// </summary>
public sealed class LatexSyncTexSessionTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeDispatcher _dispatcher = new();
    private readonly FakeTectonic _tectonic = new() { Installed = true };
    private readonly FakeBuilds _builds = new();
    private readonly TabOpener _opener = new();
    private readonly List<LatexPdfState> _pdfChanges = [];
    private readonly List<LatexPdfReveal> _reveals = [];
    private readonly Lock _recorded = new(); // PdfChanged and RevealRequested come from the thread pool thread that read the PDF (no sync context here)
    private readonly SemaphoreSlim _revealed = new(0);
    private readonly List<LatexPreviewSession> _sessions = [];
    private readonly Dictionary<string, (DateTime, long)?> _stamps = new(StringComparer.OrdinalIgnoreCase);
    private LatexEngineViewModel? _engine;
    private EditorHostContext? _context;
    private int _compiles;

    public void Dispose()
    {
        foreach (LatexPreviewSession session in _sessions) session.Dispose();
        _engine?.Dispose();
        _revealed.Dispose();
        _dir.Dispose();
    }

    private string Root => Path.Combine(_dir.Path, "paper");

    private string MainPath => Path.Combine(Root, "main.tex");

    private string ChapterPath => Path.Combine(Root, "chapter.tex");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<DocumentTabViewModel> OpenTabAsync(string path, ViewMode mode)
    {
        Directory.CreateDirectory(Root);
        if (!File.Exists(MainPath)) await File.WriteAllTextAsync(MainPath, "\\documentclass{article}\n\\begin{document}\nHello\n\\input{chapter}\n\\end{document}\n", Ct);
        if (!File.Exists(ChapterPath)) await File.WriteAllTextAsync(ChapterPath, "line 1\nline 2\nline 3\n", Ct);
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: Ct);
        return new DocumentTabViewModel(load.Document!, _dialogs) { ViewMode = mode };
    }

    private LatexPreviewSession Start(DocumentTabViewModel tab)
    {
        _engine ??= new LatexEngineViewModel(_tectonic, _dispatcher, NullLogger.Instance);
        _context ??= new EditorHostContext(
            new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, new CommandRegistry(), "en-US")
        {
            LinkOpener = _opener,
            Latex = new LatexServices(_engine, _builds),
        };
        var session = new LatexPreviewSession(tab, _context, _dispatcher, NullLogger.Instance, new LatexPreviewSessionOptions
        {
            ReadPdf = (_, _) => Task.FromResult(new byte[] { 0x25, 0x50, 0x44, 0x46 }),
            OpenBuild = open => Task.FromResult(open()),
            StampFile = path => _stamps.TryGetValue(path, out (DateTime, long)? stamp) ? stamp : (new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), 10),
        });
        session.PdfChanged += (_, state) =>
        {
            lock (_recorded) _pdfChanges.Add(state);
        };
        session.RevealRequested += (_, reveal) =>
        {
            lock (_recorded) _reveals.Add(reveal);
            _revealed.Release();
        };
        _sessions.Add(session);
        return session;
    }

    /// <summary>
    /// Waits for the next <see cref="LatexPreviewSession.RevealRequested"/>. A Jump to PDF asked before the PDF was in is raised by
    /// the PDF load after <see cref="LatexPreviewSession.PdfChanged"/>, which is all <see cref="CompileAsync"/> waits for (folio-5bo).
    /// </summary>
    private async Task WaitForRevealAsync() =>
        Assert.True(await _revealed.WaitAsync(TimeSpan.FromSeconds(30), Ct), "Jump to PDF was not raised");

    /// <summary>
    /// SyncTeX data for main.tex (a line box from line 3 on page 1, with glue from line 3) and chapter.tex (line 2, a box below it on
    /// page 1), and a class file that is not part of the project. 4736286 sp = 72 bp.
    /// </summary>
    private string SyncTex() =>
        "SyncTeX Version:1\nInput:1:main.tex\nInput:2:./chapter.tex\nInput:3:/bundle/article.cls\nOutput:pdf\n"
        + "Magnification:1000\nUnit:1\nX Offset:0\nY Offset:0\nContent:\n"
        + "{1\n[1,2:0,0:40000000,50000000,0\n"
        + "(1,3:4736286,5000000:20000000,700000,200000\ng1,3:4736286,5000000\n)\n"
        + "(2,2:4736286,7000000:20000000,700000,200000\ng2,2:4736286,7000000\n)\n"
        + "]\n}1\nPostamble:\nCount:6\n";

    /// <summary>Completes the open build with a success whose SyncTeX file is <paramref name="syncTex"/> (none when null), and waits for the PDF.</summary>
    private async Task CompileAsync(string? syncTex = "default")
    {
        string out_ = Path.Combine(_dir.Path, "out");
        Directory.CreateDirectory(out_);
        int n = ++_compiles;
        string pdf = Path.Combine(out_, $"main-{n}.pdf");
        await File.WriteAllBytesAsync(pdf, [0x25, 0x50, 0x44, 0x46], Ct);
        string? sync = null;
        if (syncTex is not null)
        {
            sync = Path.Combine(out_, $"main-{n}.synctex");
            await File.WriteAllTextAsync(sync, syncTex == "default" ? SyncTex() : syncTex, Ct);
        }

        _builds.Opened[^1].Complete(Result(LatexCompileStatus.Succeeded, pdf, sync));
        for (int i = 0; i < 400 && PdfChangeCount() < n; i++)
        {
            await Task.Delay(5, Ct);
        }

        Assert.Equal(n, PdfChangeCount());

        int PdfChangeCount()
        {
            lock (_recorded) return _pdfChanges.Count;
        }
    }

    private LatexCompileResult Result(LatexCompileStatus status, string? pdf, string? sync) =>
        new(status, MainPath, Path.Combine(_dir.Path, "out"), pdf, sync, status == LatexCompileStatus.Succeeded ? "Compiled." : "error", [], null, [], [MainPath, ChapterPath], 0, 0,
            new LatexCompileTimings(TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)));

    private static void SetCaret(DocumentTabViewModel tab, int line) =>
        tab.ViewState = new Folio.Core.Session.TabViewState { CaretLine = line, CaretColumn = 1, FirstVisibleLine = 1, Blobs = new Dictionary<string, string>() };

    // ---- Forward search: Jump to PDF ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Jump_to_pdf_reveals_the_caret_line_on_its_page_and_says_nothing_when_up_to_date()
    {
        DocumentTabViewModel tab = await OpenTabAsync(MainPath, ViewMode.Split);
        LatexPreviewSession session = Start(tab);
        await CompileAsync();
        SetCaret(tab, 3);

        Assert.True(tab.ShowInPdf());

        LatexPdfReveal reveal = Assert.Single(_reveals);
        Assert.Equal((1L, 1), (reveal.Revision, reveal.Page));
        SyncTexRect box = Assert.Single(reveal.Boxes);
        Assert.InRange(box.Left, 71.99, 72.01);
        Assert.Equal(string.Empty, session.SyncStatusText);
        Assert.True(session.HasSyncTex);
        Assert.Equal(reveal, session.LastReveal);
        Assert.Equal(ViewMode.Split, tab.ViewMode);
    }

    [Fact]
    public async Task Jump_to_pdf_from_raw_switches_to_split_and_runs_once_the_new_view_has_its_pdf()
    {
        DocumentTabViewModel tab = await OpenTabAsync(MainPath, ViewMode.Raw);
        SetCaret(tab, 3);

        Assert.True(tab.ShowInPdf()); // no PDF view yet: the shell creates one for Split
        Assert.Equal(ViewMode.Split, tab.ViewMode);
        Assert.Empty(_reveals);

        Start(tab);
        await CompileAsync();
        await WaitForRevealAsync(); // raised after PdfChanged, on the thread that read the PDF: CompileAsync returning does not mean it ran

        Assert.Equal(1, Assert.Single(_reveals).Page);
    }

    [Fact]
    public async Task A_jump_asked_before_the_view_existed_is_raised_after_its_pdf_and_names_that_revision()
    {
        DocumentTabViewModel tab = await OpenTabAsync(MainPath, ViewMode.Raw);
        SetCaret(tab, 3);
        Assert.True(tab.ShowInPdf());
        LatexPreviewSession session = Start(tab);
        using var listenerDone = new ManualResetEventSlim();
        session.PdfChanged += (_, _) => listenerDone.Wait(TimeSpan.FromSeconds(30)); // a slow PdfChanged listener, held open by the test

        await CompileAsync(); // PdfChanged is in; the listener still holds the thread that raised it

        Assert.Empty(_reveals); // the page must have the new PDF before it is asked to show a place in it
        listenerDone.Set();
        await WaitForRevealAsync();
        LatexPdfReveal reveal = Assert.Single(_reveals);
        Assert.Equal((Assert.Single(_pdfChanges).Revision, 1), (reveal.Revision, reveal.Page));
        Assert.Equal(reveal, session.LastReveal);
    }

    [Fact]
    public async Task Jump_to_pdf_from_an_included_file_maps_into_that_file()
    {
        DocumentTabViewModel chapter = await OpenTabAsync(ChapterPath, ViewMode.Split);
        LatexPreviewSession session = Start(chapter);
        await CompileAsync();

        Assert.True(session.ShowInPdf(ChapterPath, 2));

        SyncTexRect box = Assert.Single(Assert.Single(_reveals).Boxes);
        Assert.InRange(box.Top, 95, 96); // (7000000 - 700000) sp ≈ 95.77 bp
    }

    [Fact]
    public async Task Edits_since_the_compile_still_map_but_say_the_pdf_is_out_of_date()
    {
        DocumentTabViewModel tab = await OpenTabAsync(MainPath, ViewMode.Split);
        LatexPreviewSession session = Start(tab);
        await CompileAsync();
        tab.ApplyEdits([new TextEdit(1, 1, 1, 1, "% edited\n")]);

        Assert.True(session.ShowInPdf(MainPath, 3));

        Assert.Single(_reveals);
        Assert.StartsWith("SyncTeX is out of date", session.SyncStatusText);
    }

    [Fact]
    public async Task A_file_changed_on_disk_since_the_compile_still_maps_but_is_out_of_date()
    {
        DocumentTabViewModel tab = await OpenTabAsync(MainPath, ViewMode.Split);
        LatexPreviewSession session = Start(tab);
        await CompileAsync();
        Assert.True(session.ShowInPdf(ChapterPath, 2));
        Assert.Equal(string.Empty, session.SyncStatusText);

        _stamps[ChapterPath] = (new DateTime(2026, 12, 18, 0, 0, 0, DateTimeKind.Utc), 99); // an agent rewrote the chapter

        Assert.True(session.ShowInPdf(ChapterPath, 2));
        Assert.Equal(2, _reveals.Count);
        Assert.StartsWith("SyncTeX is out of date", session.SyncStatusText);
    }

    [Fact]
    public async Task After_a_failed_compile_the_last_pdf_still_maps_marked_out_of_date()
    {
        DocumentTabViewModel tab = await OpenTabAsync(MainPath, ViewMode.Split);
        LatexPreviewSession session = Start(tab);
        await CompileAsync();
        _builds.Opened[0].Complete(Result(LatexCompileStatus.Failed, null, null));
        Assert.True(session.IsStale);

        Assert.True(session.ShowInPdf(MainPath, 3));

        Assert.Equal(1L, Assert.Single(_reveals).Revision);
        Assert.StartsWith("SyncTeX is out of date", session.SyncStatusText);
    }

    [Fact]
    public async Task Without_synctex_data_jump_to_pdf_says_why()
    {
        DocumentTabViewModel tab = await OpenTabAsync(MainPath, ViewMode.Split);
        LatexPreviewSession session = Start(tab);
        await CompileAsync(syncTex: null);

        Assert.False(session.ShowInPdf(MainPath, 3));

        Assert.Empty(_reveals);
        Assert.False(session.HasSyncTex);
        Assert.Equal("Jump to PDF: the compile wrote no SyncTeX data.", session.SyncStatusText);
        Assert.True(session.HasSyncStatus);
    }

    [Fact]
    public async Task Damaged_synctex_data_does_not_break_the_pdf_and_jump_to_pdf_says_why()
    {
        DocumentTabViewModel tab = await OpenTabAsync(MainPath, ViewMode.Split);
        LatexPreviewSession session = Start(tab);
        await CompileAsync(syncTex: "not synctex at all");

        Assert.Equal(LatexViewStatus.Succeeded, session.Status);
        Assert.False(session.ShowInPdf(MainPath, 3));
        Assert.Equal("Jump to PDF: The file is not SyncTeX data.", session.SyncStatusText);
    }

    [Fact]
    public async Task A_file_outside_the_document_or_a_line_with_nothing_near_says_so()
    {
        DocumentTabViewModel tab = await OpenTabAsync(MainPath, ViewMode.Split);
        LatexPreviewSession session = Start(tab);
        await CompileAsync();

        Assert.False(session.ShowInPdf(Path.Combine(Root, "notes.tex"), 1));
        Assert.Equal("Jump to PDF: notes.tex is not part of the compiled PDF.", session.SyncStatusText);
        Assert.False(session.ShowInPdf(MainPath, 900));
        Assert.Equal("Jump to PDF: nothing from line 900 of main.tex is in the PDF.", session.SyncStatusText);
        Assert.Empty(_reveals);
    }

    // ---- Inverse search: a double-click in the PDF ------------------------------------------------------------------------------

    [Fact]
    public async Task A_double_click_in_the_pdf_moves_the_editor_to_the_line_of_this_file()
    {
        DocumentTabViewModel tab = await OpenTabAsync(MainPath, ViewMode.Rendered);
        LatexPreviewSession session = Start(tab);
        await CompileAsync();
        int focus = 0;
        session.EditorFocusRequested += (_, _) => focus++;

        session.OnPageMessage(new PdfPagePointer(1, 1, 100, 74));
        for (int i = 0; i < 100 && tab.PendingRevealLine is null; i++) await Task.Delay(5, Ct);

        Assert.Equal(3, tab.PendingRevealLine);
        Assert.Equal(ViewMode.Split, tab.ViewMode); // Rendered showed no editor
        Assert.Equal(1, focus);
        Assert.Empty(_opener.Opened);
        Assert.Equal(string.Empty, session.SyncStatusText);
    }

    [Fact]
    public async Task A_double_click_on_an_included_files_text_opens_it_at_the_line()
    {
        DocumentTabViewModel tab = await OpenTabAsync(MainPath, ViewMode.Split);
        LatexPreviewSession session = Start(tab);
        await CompileAsync();
        DocumentTabViewModel chapter = await OpenTabAsync(ChapterPath, ViewMode.Raw);
        _opener.Tab = chapter;

        session.OnPageMessage(new PdfPagePointer(1, 1, 100, 105));
        for (int i = 0; i < 100 && chapter.PendingRevealLine is null; i++) await Task.Delay(5, Ct);

        Assert.Equal((tab, ChapterPath), Assert.Single(_opener.Opened));
        Assert.Equal(2, chapter.PendingRevealLine);
        Assert.Null(tab.PendingRevealLine);
    }

    [Fact]
    public async Task A_double_click_on_an_older_revision_than_the_synctex_data_does_not_jump()
    {
        DocumentTabViewModel tab = await OpenTabAsync(MainPath, ViewMode.Split);
        LatexPreviewSession session = Start(tab);
        await CompileAsync();
        await CompileAsync(); // revision 2 is in; the page still shows revision 1

        session.OnPageMessage(new PdfPagePointer(1, 1, 100, 74));

        Assert.Null(tab.PendingRevealLine);
        Assert.Equal("Go to source: the PDF is being updated. Try again in a moment.", session.SyncStatusText);
    }

    // ---- The command ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_command_has_its_own_key_and_applies_only_to_saved_latex_tabs()
    {
        using var t = new TestApp();
        FolioCommand command = Assert.Single(t.App.Commands.Commands, c => c.Id == CommandIds.ViewShowInPdf);
        Assert.Equal(("Jump to PDF", "Ctrl+Shift+J"), (command.DisplayName, command.DefaultGesture));
        Assert.Equal(1, t.App.Commands.Commands.Count(c => c.DefaultGesture == "Ctrl+Shift+J" || c.ScopedGesture == "Ctrl+Shift+J"));
        Assert.False(command.IsEnabled);

        string markdown = t.Temp.File("a.md");
        await File.WriteAllTextAsync(markdown, "# a\n", Ct);
        await t.App.OpenPathsAsync([markdown], newWindow: false, Ct);
        Assert.False(command.IsEnabled);

        string tex = t.Temp.File("b.tex");
        await File.WriteAllTextAsync(tex, "\\documentclass{article}\n", Ct);
        await t.App.OpenPathsAsync([tex], newWindow: false, Ct);
        Assert.True(command.IsEnabled);
        DocumentTabViewModel active = t.App.MostRecentWindow!.ActiveTab!;
        active.ViewMode = ViewMode.Raw;

        await t.App.Commands.ExecuteAsync(CommandIds.ViewShowInPdf, cancellationToken: Ct);

        Assert.Equal(ViewMode.Split, active.ViewMode);
        Assert.NotNull(active.TakePendingShowInPdf()); // waits for the PDF view the shell creates for Split
    }

    // ---- Fakes ---------------------------------------------------------------------------------------------------------------------

    private sealed class FakeTectonic : ITectonicProvider
    {
        public TectonicRelease Release => TectonicRelease.Pinned;

        public bool Installed { get; set; }

        public bool IsInstalled => Installed;

        public Task<string> EnsureInstalledAsync(IProgress<TectonicInstallProgress>? progress, CancellationToken cancellationToken) =>
            Task.FromResult(@"C:\fake\tectonic.exe");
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

        public void Complete(LatexCompileResult result)
        {
            IsBuilding = false;
            LastResult = result;
            Progress?.Invoke(this, new LatexCompileProgress(LatexCompilePhase.Compiling, "done"));
            Completed?.Invoke(this, result);
        }

        public void Dispose()
        {
        }
    }

    private sealed class TabOpener : IDocumentLinkOpener
    {
        public List<(DocumentTabViewModel From, string Path)> Opened { get; } = [];

        public DocumentTabViewModel? Tab { get; set; }

        public Task<LinkOpenOutcome> OpenLinkedDocumentAsync(DocumentTabViewModel from, string path) => Task.FromResult(LinkOpenOutcome.Refused);

        public Task<DocumentTabViewModel?> OpenDocumentTabAsync(DocumentTabViewModel from, string path)
        {
            Opened.Add((from, path));
            return Task.FromResult(Tab);
        }
    }
}
