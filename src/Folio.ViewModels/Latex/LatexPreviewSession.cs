using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Latex;
using Folio.Core.Logging;
using Folio.Core.Paths;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Search;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using TabViewMode = Folio.ViewModels.Documents.ViewMode;

namespace Folio.ViewModels.Latex;

/// <summary>The LaTeX engine and builds the shell gives the PDF views (folio-7kw.4, ADR 0203).</summary>
/// <param name="Engine">The Tectonic engine of this process: installed or not, the user's consent, the download.</param>
/// <param name="Builds">Compiles open documents (Folio.Core, ADR 0202).</param>
public sealed record LatexServices(LatexEngineViewModel Engine, ILatexBuildService Builds);

/// <summary>Where a <c>.tex</c> tab's PDF view stands (folio-7kw.4, ADR 0203).</summary>
public enum LatexViewStatus
{
    /// <summary>The document has no file yet: nothing to compile.</summary>
    NotSaved = 0,

    /// <summary>The engine is not installed: the view asks before anything is downloaded.</summary>
    NeedsConsent,

    /// <summary>The user said "Not now".</summary>
    Declined,

    /// <summary>The engine is downloading.</summary>
    DownloadingEngine,

    /// <summary>The engine download failed; the view offers to try again.</summary>
    EngineFailed,

    /// <summary>A build was asked for and has not started reporting yet.</summary>
    Waiting,

    /// <summary>Tectonic is running (with packages downloading, the format being built, or TeX itself).</summary>
    Compiling,

    /// <summary>The newest compile produced the PDF shown.</summary>
    Succeeded,

    /// <summary>The newest compile failed; the last good PDF, if any, is still shown (<see cref="LatexPreviewSession.IsStale"/>).</summary>
    Failed,

    /// <summary>The shell has no LaTeX services (tests, a broken install).</summary>
    Unavailable,
}

/// <summary>What the PDF view must show: revision <paramref name="Revision"/> of the PDF (0: none) at <paramref name="Restore"/>.</summary>
public sealed record LatexPdfState(long Revision, PdfPosition? Restore);

/// <summary>
/// Show in PDF (SyncTeX forward search, folio-7kw.5, ADR 0848): scroll the PDF view showing revision <paramref name="Revision"/> to
/// <paramref name="Page"/> and highlight <paramref name="Boxes"/> briefly (PDF points from the page's top-left corner).
/// </summary>
public sealed record LatexPdfReveal(long Revision, int Page, IReadOnlyList<SyncTexRect> Boxes);

/// <summary>
/// The PDF that File &gt; Export to PDF writes and File &gt; Print prints for a <c>.tex</c> tab (SPEC 5.8; folio-06s.2, ADR 0830):
/// the newest compile's PDF when that compile succeeded, or why there is none to give.
/// </summary>
/// <param name="Pdf">The compiled PDF, byte for byte as Tectonic wrote it; null when <paramref name="Unavailable"/> says why.</param>
/// <param name="PageCount">Its page count as the PDF view counted it, or null when the view has not reported it.</param>
/// <param name="Unavailable">Why there is no PDF to export or print, in words for the user; null when <paramref name="Pdf"/> is set.</param>
public sealed record LatexCompiledPdf(byte[]? Pdf, int? PageCount, string? Unavailable)
{
    /// <summary>No PDF, because <paramref name="reason"/>.</summary>
    public static LatexCompiledPdf None(string reason) => new(null, null, reason);
}

/// <summary>Settings of <see cref="LatexPreviewSession"/>.</summary>
public sealed record LatexPreviewSessionOptions
{
    /// <summary>The largest PDF the view loads (read whole into memory, ADR 0203).</summary>
    public long MaxPdfBytes { get; init; } = 256L * 1024 * 1024;

    /// <summary>Clock of the link gate; tests use a fake one.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>Reads the PDF a successful compile wrote (tests replace it). Runs on the thread pool.</summary>
    public Func<string, CancellationToken, Task<byte[]>> ReadPdf { get; init; } = ReadSharedAsync;

    /// <summary>
    /// Runs the opening of a document's build, which finds its root document and hashes the files it reads: on the thread pool, so a
    /// large project or a slow disk never holds the window (folio-yzu.5). Tests run it inline.
    /// </summary>
    public Func<Func<ILatexBuild>, Task<ILatexBuild>> OpenBuild { get; init; } = static open => Task.Run(open);

    /// <summary>Reads the SyncTeX file a successful compile wrote (folio-7kw.5; tests replace it). Runs on the thread pool.</summary>
    public Func<string, SyncTexReadOptions, SyncTexReadResult> ReadSyncTex { get; init; } = SyncTexReader.ReadFile;

    /// <summary>Reads a source file's last write time and length, to tell whether it changed since the compile (tests replace it).</summary>
    public Func<string, (DateTime LastWriteUtc, long Length)?> StampFile { get; init; } = StampOf;

    private static (DateTime, long)? StampOf(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? (info.LastWriteTimeUtc, info.Length) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static Task<byte[]> ReadSharedAsync(string path, CancellationToken cancellationToken) =>
        Task.Run(() => ReadShared(path), cancellationToken);

    private static byte[] ReadShared(string path)
    {
        // Shared read (FileShare.ReadWrite | Delete, as SharedFile in Core), closed at once (ADR 0814): the next compile moves a
        // new PDF over this one, and that move fails while any handle is open. Synchronous, so the file is open for the read only:
        // an awaited read kept it open until a pool thread was free to run the completion (folio-jj3, ADR 0832). The token is
        // checked before the open; a read once started runs to its end.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 0);
        var buffer = new byte[stream.Length];
        stream.ReadExactly(buffer);
        return buffer;
    }
}

/// <summary>
/// The view model behind one <c>.tex</c> tab's PDF view (SPEC 5.5; folio-7kw.4, ADR 0203). Owns no WebView2: the WPF view
/// (<c>PdfPreviewView</c>) shows the consent bar, the download and build status, the error panel and the page, sends the page
/// <see cref="PdfState"/>, serves <see cref="GetPdfBytes"/> for the document URL, and reports the page's messages back.
/// </summary>
/// <remarks>
/// <para>Nothing is downloaded and nothing compiles until the engine is installed with the user's yes (<see cref="DownloadCommand"/>).
/// Then the tab's root document is compiled when the view opens and whenever it is saved or a file it reads changes on disk (an
/// agent's edit; Folio.Core watches them, ADR 0202). A failed compile keeps the last good PDF on screen, marked stale; a new PDF
/// opens at the reader's last position (<see cref="LastPosition"/>), never at page 1.</para>
/// <para>UI thread, except the members marked "any thread".</para>
/// </remarks>
public sealed partial class LatexPreviewSession : ObservableObject, IDisposable
{
    private readonly DocumentTabViewModel _tab;
    private readonly EditorHostContext _context;
    private readonly LatexServices? _latex;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILogger _log;
    private readonly LatexPreviewSessionOptions _options;
    private readonly Lock _pdfGate = new();
    private readonly ExternalLinkFollower _links;
    private ILatexBuild? _build;
    private string? _buildPath;     // set as soon as its build is being opened
    private int _buildOpening;      // the newest opening; an older one that finishes is dropped
    private bool _savedWhileOpening;
    private CancellationTokenSource? _read;
    private byte[]? _pdfBytes;
    private long _pdfRevision;
    private long _shownRevision;
    private long _pageCountRevision;
    private int _pageCount;
    private bool _saveBuildPending;
    private bool _newerCompile;     // a compile started after the newest result: that result is not current any more
    private bool _userBuild;        // the user asked for the compile under way (saved, Build, Reload): shown on hold too
    private bool _heldCompile;      // on hold: a compile for a change by another program runs, or its result waits (ADR 0872)
    private LatexCompileResult? _heldResult; // on hold: the newest result that is not shown yet
    private double _zoom;
    private bool _dark;
    private string _emptyNote = NoteFor(default); // NoPdfNote for the web thread (written on the UI thread)
    private bool _disposed;
    private SyncTexDocument? _sync; // the SyncTeX data of _pdfRevision (UI thread)
    private string? _syncProblem;
    private Dictionary<string, (DateTime, long)?> _syncStamps = new(PathIdentity.Comparer);
    private (string Path, int Line)? _pendingForward;

    public LatexPreviewSession(
        DocumentTabViewModel tab,
        EditorHostContext context,
        IUiDispatcher dispatcher,
        ILogger log,
        LatexPreviewSessionOptions? options = null)
    {
        _tab = tab ?? throw new ArgumentNullException(nameof(tab));
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _options = options ?? new LatexPreviewSessionOptions();
        _links = new ExternalLinkFollower("PDF view", () => _tab.Title, _context, _dispatcher, _options.TimeProvider, _log, () =>
        {
            OnPropertyChanged(nameof(LinkNotice));
            OnPropertyChanged(nameof(HasLinkNotice));
        });
        _latex = context.Latex;
        _zoom = tab.EffectiveZoom;
        _dark = IsDarkMode(context.Theme.Mode);
        DownloadCommand = new AsyncRelayCommand(DownloadAsync);
        NotNowCommand = new RelayCommand(NotNow);
        CancelDownloadCommand = new RelayCommand(() => _latex?.Engine.Cancel());
        BuildCommand = new RelayCommand(Build);
        JumpCommand = new AsyncRelayCommand<LatexDiagnosticItem?>(item => item is null ? Task.CompletedTask : JumpAsync(item));
        _tab.PropertyChanged += OnTabPropertyChanged;
        _tab.DocumentChanged += OnDocumentChanged;
        _tab.HtmlFindRequested += OnFindRequested;
        _context.ThemeChanged += OnThemeChanged;
        if (_latex is not null)
        {
            _latex.Engine.StateChanged += OnEngineStateChanged;
            _latex.Engine.PropertyChanged += OnEnginePropertyChanged;
        }

        _tab.AttachLatexSession(this);
        if (_tab.TakePendingShowInPdf() is { } pending)
        {
            _pendingForward = pending; // Show in PDF was asked before this view existed: done once the PDF and its SyncTeX are in
        }

        Evaluate("opened");
    }

    /// <summary>The tab this view shows.</summary>
    public DocumentTabViewModel Tab => _tab;

    /// <summary>The engine (for the consent and download bars), or null when there are no LaTeX services.</summary>
    public LatexEngineViewModel? Engine => _latex?.Engine;

    /// <summary>Where the view stands.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConsentBarVisible), nameof(IsDownloadBarVisible), nameof(IsEngineFailed), nameof(IsDeclined), nameof(IsBuilding), nameof(IsStatusBarVisible))]
    public partial LatexViewStatus Status { get; private set; }

    /// <summary>One line about the build: "Compiled", "Compiling: downloading TeX packages (12 so far)", "Compile failed: ...".</summary>
    [ObservableProperty]
    public partial string StatusText { get; private set; } = string.Empty;

    /// <summary>True when the PDF shown is from an earlier compile than the newest (which failed).</summary>
    [ObservableProperty]
    public partial bool IsStale { get; private set; }

    /// <summary>True once a PDF has been shown.</summary>
    [ObservableProperty]
    public partial bool HasPdf { get; private set; }

    /// <summary>TeX support files Tectonic downloaded in the running compile (a running count; Tectonic gives no total).</summary>
    [ObservableProperty]
    public partial int PackagesDownloaded { get; private set; }

    /// <summary>The panel's rows: errors first, then warnings.</summary>
    public ObservableCollection<LatexDiagnosticItem> Diagnostics { get; } = [];

    /// <summary>
    /// The selected problem. It stays selected from compile to compile; when the problem is gone, the row that took its place is
    /// selected (ADR 0861).
    /// </summary>
    [ObservableProperty]
    public partial LatexDiagnosticItem? SelectedDiagnostic { get; set; }

    /// <summary>Errors of the newest compile.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DiagnosticsSummary), nameof(HasDiagnostics))]
    public partial int ErrorCount { get; private set; }

    /// <summary>Warnings of the newest compile.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DiagnosticsSummary), nameof(HasDiagnostics))]
    public partial int WarningCount { get; private set; }

    /// <summary>True when the panel has rows.</summary>
    public bool HasDiagnostics => ErrorCount + WarningCount > 0;

    /// <summary>"2 errors, 1 warning", "No problems": the panel's heading, announced politely when it changes.</summary>
    public string DiagnosticsSummary => (ErrorCount, WarningCount) switch
    {
        (0, 0) => "No problems",
        _ => $"{Count(ErrorCount, "error")}, {Count(WarningCount, "warning")}",
    };

    /// <summary>The question bar: shown before anything is downloaded.</summary>
    public bool IsConsentBarVisible => Status == LatexViewStatus.NeedsConsent;

    /// <summary>The download bar (progress and Cancel).</summary>
    public bool IsDownloadBarVisible => Status == LatexViewStatus.DownloadingEngine;

    /// <summary>The engine download failed: the bar says why and offers Download again.</summary>
    public bool IsEngineFailed => Status == LatexViewStatus.EngineFailed;

    /// <summary>The user said "Not now"; the view says LaTeX is off and offers Download.</summary>
    public bool IsDeclined => Status == LatexViewStatus.Declined;

    /// <summary>True while Tectonic runs.</summary>
    public bool IsBuilding => Status is LatexViewStatus.Compiling or LatexViewStatus.Waiting;

    /// <summary>The build status line is shown once there is something to build.</summary>
    public bool IsStatusBarVisible => Status is LatexViewStatus.Waiting or LatexViewStatus.Compiling or LatexViewStatus.Succeeded
        or LatexViewStatus.Failed or LatexViewStatus.NotSaved or LatexViewStatus.Unavailable;

    /// <summary>The engine's failure, for the bar.</summary>
    public string? EngineFailureMessage => _latex?.Engine.FailureMessage;

    /// <summary>"Download" in the question bar (and after "Not now" or a failure).</summary>
    public IAsyncRelayCommand DownloadCommand { get; }

    /// <summary>"Not now": no download; the tab goes to the Raw view, and the status bar says why there is no PDF.</summary>
    public IRelayCommand NotNowCommand { get; }

    /// <summary>"Cancel" in the download bar.</summary>
    public IRelayCommand CancelDownloadCommand { get; }

    /// <summary>"Build": compile now.</summary>
    public IRelayCommand BuildCommand { get; }

    /// <summary>Open the file of a diagnostic at its line (Enter or a click in the panel).</summary>
    public IAsyncRelayCommand<LatexDiagnosticItem?> JumpCommand { get; }

    /// <summary>The find bar of the PDF view (folio-6ov, ADR 0824): the same bar as the HTML view's, searching through pdf.js.</summary>
    public HtmlFindViewModel Find { get; } = new();

    /// <summary>The reader's position in the shown PDF as the page last reported it; a new PDF opens there.</summary>
    public PdfPosition? LastPosition { get; private set; }

    /// <summary>The last double-click in the PDF (page and point), for SyncTeX inverse search (folio-7kw.5). Null until one.</summary>
    public PdfPagePointer? LastPointer { get; private set; }

    /// <summary>
    /// The outcome of the last Show in PDF or double-click in the PDF (SyncTeX, folio-7kw.5): empty when it simply worked, else why
    /// nothing happened, or that the PDF is out of date with the source (the mapping is still made, from the last compile).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSyncStatus))]
    public partial string SyncStatusText { get; private set; } = string.Empty;

    /// <summary>True when <see cref="SyncStatusText"/> has something to say.</summary>
    public bool HasSyncStatus => SyncStatusText.Length > 0;

    /// <summary>True when the PDF shown has SyncTeX data (Show in PDF and double-click can map).</summary>
    public bool HasSyncTex => _sync is not null;

    /// <summary>Show in PDF found its place: the view sends <see cref="PdfViewChannel.Reveal"/> (UI thread).</summary>
    public event EventHandler<LatexPdfReveal>? RevealRequested;

    /// <summary>The last reveal asked for, so a page that becomes ready later still gets it (UI thread).</summary>
    public LatexPdfReveal? LastReveal { get; private set; }

    /// <summary>What the page must show now. Any thread.</summary>
    public LatexPdfState PdfState
    {
        get
        {
            lock (_pdfGate)
            {
                return new LatexPdfState(_pdfRevision, LastPosition);
            }
        }
    }

    /// <summary>A new PDF is ready (UI thread): the view sends <see cref="PdfChannelOpen"/> for it.</summary>
    public event EventHandler<LatexPdfState>? PdfChanged;

    /// <summary>The tab's content zoom (ADR 0734): the PDF's scale. Any thread.</summary>
    public double Zoom => Volatile.Read(ref _zoom);

    /// <summary>The tab's zoom changed (UI thread).</summary>
    public event EventHandler<double>? ZoomChanged;

    /// <summary>True when the app theme is dark (the chrome around the pages follows it). Any thread.</summary>
    public bool IsDark => Volatile.Read(ref _dark);

    /// <summary>The app theme changed (UI thread).</summary>
    public event EventHandler<bool>? ThemeChanged;

    /// <summary>A jump to a line in this tab happened: the shell gives the editor the keyboard (UI thread).</summary>
    public event EventHandler? EditorFocusRequested;

    /// <summary>
    /// The message that shows the current PDF, or, when there is none, <see cref="PdfViewChannel.Clear"/> with <see cref="NoPdfNote"/>
    /// in the app theme. Any thread.
    /// </summary>
    public string PdfChannelOpen()
    {
        LatexPdfState state = PdfState;
        return state.Revision == 0
            ? PdfViewChannel.Clear(IsDark, Volatile.Read(ref _emptyNote))
            : PdfViewChannel.Open(state.Revision, state.Restore, Zoom, IsDark);
    }

    /// <summary>
    /// What the page area says while there is no PDF to show (folio-06s.5); the page draws it. Follows <see cref="Status"/>.
    /// </summary>
    public string NoPdfNote => NoteFor(Status);

    private static string NoteFor(LatexViewStatus status) => status switch
    {
        LatexViewStatus.NeedsConsent or LatexViewStatus.Declined or LatexViewStatus.EngineFailed => "The PDF appears here once LaTeX can compile this document.",
        LatexViewStatus.DownloadingEngine => "The PDF appears here after the download.",
        LatexViewStatus.Waiting or LatexViewStatus.Compiling => "Compiling…",
        LatexViewStatus.Failed => "No PDF: the compile failed. The problems are listed below.",
        LatexViewStatus.NotSaved => "Save this document to compile it.",
        LatexViewStatus.Unavailable => "LaTeX is not available in this copy of Folio.",
        _ => string.Empty,
    };

    partial void OnStatusChanged(LatexViewStatus value)
    {
        Volatile.Write(ref _emptyNote, NoPdfNote);
        OnPropertyChanged(nameof(NoPdfNote));
    }

    /// <summary>
    /// The PDF bytes for <c>document/&lt;revision&gt;.pdf</c>: the newest PDF when <paramref name="revision"/> is the newest revision,
    /// else null (an old revision is never served: the page asks only for what it was told). Any thread.
    /// </summary>
    public byte[]? GetPdfBytes(long revision)
    {
        lock (_pdfGate)
        {
            return revision == _pdfRevision ? _pdfBytes : null;
        }
    }

    /// <summary>
    /// The PDF for File &gt; Export to PDF and Print (SPEC 5.8; folio-06s.2, ADR 0830): the newest compile's PDF, only when that
    /// compile succeeded and no newer one is running or asked for. A stale PDF (the newest compile failed), a compile in progress,
    /// no engine, or no PDF at all is refused with the reason, so an old PDF is never exported or printed as if it were current.
    /// The bytes are the session's in-memory copy (ADR 0203), not the build folder, which a prune may remove (ADR 0829). UI thread.
    /// </summary>
    public LatexCompiledPdf GetCompiledPdf()
    {
        if (_disposed)
        {
            return LatexCompiledPdf.None("The PDF view of this document was closed.");
        }

        switch (Status)
        {
            case LatexViewStatus.Unavailable:
                return LatexCompiledPdf.None("LaTeX is not available in this copy of Folio, so there is no compiled PDF.");
            case LatexViewStatus.NotSaved:
                return LatexCompiledPdf.None("Save this document as a .tex file so it can be compiled; there is no compiled PDF yet.");
            case LatexViewStatus.NeedsConsent:
            case LatexViewStatus.Declined:
                return LatexCompiledPdf.None("LaTeX is off: the Tectonic engine has not been downloaded, so there is no compiled PDF. Show the document in the Rendered or Split view and choose Download to compile it.");
            case LatexViewStatus.DownloadingEngine:
                return LatexCompiledPdf.None("The Tectonic engine is still downloading. Try again once the document has compiled.");
            case LatexViewStatus.EngineFailed:
                return LatexCompiledPdf.None($"The Tectonic engine could not be downloaded ({EngineFailureMessage ?? "no reason given"}), so there is no compiled PDF.");
            case LatexViewStatus.Waiting:
            case LatexViewStatus.Compiling:
                return LatexCompiledPdf.None("The document is compiling. Try again when the compile has finished.");
            case LatexViewStatus.Failed:
                return LatexCompiledPdf.None(HasPdf
                    ? "The newest compile failed, so the PDF shown is from an earlier version of the document. Fix the problems listed below the PDF and try again once it compiles."
                    : "The compile failed, so there is no PDF. The problems are listed below the PDF view.");
        }

        if (_heldCompile)
        {
            return LatexCompiledPdf.None("Updates are on hold and the files changed since this PDF was compiled. Choose Resume updates, or Build, and try again.");
        }

        if (_saveBuildPending)
        {
            return LatexCompiledPdf.None("The document was saved and is about to compile. Try again when the compile has finished.");
        }

        lock (_pdfGate)
        {
            if (_pdfBytes is not { } bytes || _pdfRevision == 0 || IsStale)
            {
                return LatexCompiledPdf.None("There is no compiled PDF yet.");
            }

            return new LatexCompiledPdf(bytes, _pageCountRevision == _pdfRevision ? _pageCount : null, null);
        }
    }

    // ---- What the page reports (the view validated each message with PdfViewChannel) --------------------------------------------

    /// <summary>The page reported a message (UI thread).</summary>
    public void OnPageMessage(PdfPageMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (_disposed)
        {
            return;
        }

        switch (message)
        {
            case PdfPagePosition position when position.Revision == _shownRevision || position.Revision == _pdfRevision:
                lock (_pdfGate)
                {
                    LastPosition = position.Position;
                }

                break;
            case PdfPageOpened opened:
                _shownRevision = Math.Max(_shownRevision, opened.Revision);
                lock (_pdfGate)
                {
                    if (opened.Revision == _pdfRevision)
                    {
                        _pageCountRevision = opened.Revision;
                        _pageCount = opened.PageCount;
                    }
                }

                _log.LogDebug("PDF view of {Title}: revision {Revision} shown ({Pages} pages)", _tab.Title, opened.Revision, opened.PageCount);
                Find.OnDocumentReloaded();
                break;
            case PdfPageFailed failed:
                _log.LogWarning("PDF view of {Title}: revision {Revision} could not be shown ({Reason})", _tab.Title, failed.Revision, failed.Reason);
                if (failed.Revision == _pdfRevision)
                {
                    SetStatus(LatexViewStatus.Failed, failed.Reason switch
                    {
                        PdfViewFailure.Invalid => "The compiled PDF could not be read.",
                        PdfViewFailure.Password => "The compiled PDF is password-protected.",
                        _ => "The compiled PDF could not be shown.",
                    });
                    IsStale = _shownRevision > 0;
                }

                break;
            case PdfPageZoomRequest zoom:
                ReportViewZoom(zoom.Zoom);
                break;
            case PdfPagePointer pointer:
                LastPointer = pointer;
                _ = ShowSourceAsync(pointer);
                break;
            case PdfPageFindResult find:
                Find.ReportMatches(find.Total, find.Current);
                break;
        }
    }

    /// <summary>Ctrl+wheel in the page: the tab's zoom follows (ADR 0734), and so does the page.</summary>
    public void ReportViewZoom(double factor)
    {
        if (_disposed || !double.IsFinite(factor) || factor <= 0)
        {
            return;
        }

        double zoom = Folio.Core.Settings.ZoomLevels.Normalize(factor);
        if (!Folio.Core.Settings.ZoomLevels.Same(zoom, _tab.EffectiveZoom))
        {
            _tab.SetContentZoom(zoom);
        }
    }

    /// <summary>
    /// A link in the PDF the reader clicked (the view cancelled the page's navigation): web and mail links go to the system browser
    /// or mail client by the same rules as the HTML view (a user gesture, at most one a second, ADR 0407; the link prompt and its
    /// sites that always open, ADR 0857). Every other link (files, other schemes) is refused: a PDF is not a way to open things on
    /// this computer. True when it was handed on. UI thread.
    /// </summary>
    public async Task<bool> FollowLinkAsync(Uri target, bool isUserInitiated)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (_disposed || !target.IsAbsoluteUri || target.Scheme is not ("http" or "https" or "mailto"))
        {
            _log.LogInformation("PDF view of {Title}: link with scheme {Scheme} not followed", _tab.Title, target.IsAbsoluteUri ? target.Scheme : "relative");
            return false;
        }

        return _links.Admit(target, isUserInitiated) && await _links.OpenAsync(target).ConfigureAwait(true);
    }

    /// <summary>What the view says about a link that did nothing (one was cancelled a moment ago), or null.</summary>
    public string? LinkNotice => _links.Notice;

    /// <summary>True while <see cref="LinkNotice"/> has something to say.</summary>
    public bool HasLinkNotice => LinkNotice is not null;

    // ---- SyncTeX (folio-7kw.5, ADR 0848) ----------------------------------------------------------------------------------------

    /// <summary>
    /// Show in PDF: scrolls the PDF to where line <paramref name="line"/> of <paramref name="path"/> was typeset and highlights it
    /// (<see cref="RevealRequested"/>). With no PDF yet, it is done once one is in. When the source changed since the compile the
    /// place is still shown, from the last compile, and <see cref="SyncStatusText"/> says the PDF is out of date. Returns true when
    /// a place was found. UI thread.
    /// </summary>
    public bool ShowInPdf(string path, int line)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (_disposed)
        {
            return false;
        }

        line = Math.Max(1, line);
        long revision;
        lock (_pdfGate)
        {
            revision = _pdfRevision;
        }

        if (revision == 0)
        {
            _pendingForward = (path, line);
            SyncStatusText = "Jump to PDF: waiting for the PDF.";
            return false;
        }

        if (_sync is not { } sync)
        {
            SyncStatusText = "Jump to PDF: " + (_syncProblem ?? "this PDF has no SyncTeX data.");
            return false;
        }

        SyncTexForwardResult? found;
        try
        {
            found = sync.Forward(path, line);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IndexOutOfRangeException)
        {
            _log.LogWarning(ex, "PDF view of {Title}: forward search failed", _tab.Title);
            found = null;
        }

        if (found is null)
        {
            SyncStatusText = sync.HasInput(path)
                ? $"Jump to PDF: nothing from line {line} of {Path.GetFileName(path)} is in the PDF."
                : $"Jump to PDF: {Path.GetFileName(path)} is not part of the compiled PDF.";
            return false;
        }

        var reveal = new LatexPdfReveal(revision, found.Page, found.Boxes);
        LastReveal = reveal;
        SyncStatusText = OutOfDate(path) ? OutOfDateText : string.Empty;
        _log.LogDebug("PDF view of {Title}: line {Line} shown on page {Page}", _tab.Title, line, found.Page);
        RevealRequested?.Invoke(this, reveal);
        return true;
    }

    private const string OutOfDateText = "SyncTeX is out of date: the source changed since the last compile, so the place may be off.";

    /// <summary>A double-click in the PDF: the editor moves to the source line (inverse search).</summary>
    private async Task ShowSourceAsync(PdfPagePointer pointer)
    {
        long revision;
        lock (_pdfGate)
        {
            revision = _pdfRevision;
        }

        if (pointer.Revision != revision || _sync is not { } sync)
        {
            SyncStatusText = _sync is null
                ? "Go to source: " + (_syncProblem ?? "this PDF has no SyncTeX data.")
                : "Go to source: the PDF is being updated. Try again in a moment.";
            return;
        }

        SyncTexInverseResult? source = sync.Inverse(pointer.Page, pointer.X, pointer.Y);
        if (source is null)
        {
            SyncStatusText = "Go to source: no line of the document's own files is there.";
            return;
        }

        SyncStatusText = OutOfDate(source.Path) ? OutOfDateText : string.Empty;
        bool shown = await RevealSourceAsync(source.Path, source.Line).ConfigureAwait(true);
        if (!shown && !_disposed)
        {
            SyncStatusText = $"Go to source: {Path.GetFileName(source.Path)} could not be opened.";
        }
    }

    /// <summary>True when <paramref name="path"/> may differ from what the PDF was made from: unsaved edits, a change on disk, a failed newer compile.</summary>
    private bool OutOfDate(string path)
    {
        if (IsStale || _saveBuildPending || _heldCompile || Status is LatexViewStatus.Compiling or LatexViewStatus.Waiting)
        {
            return true;
        }

        if (_tab.FilePath is { } own && PathIdentity.Equals(Path.GetFullPath(own), Path.GetFullPath(path)) && _tab.IsDirty)
        {
            return true;
        }

        return _syncStamps.TryGetValue(Path.GetFullPath(path), out (DateTime, long)? stamp) && stamp != _options.StampFile(path);
    }

    /// <summary>Reads the SyncTeX file of a compile and stamps its source files. Thread pool; never throws.</summary>
    private (SyncTexDocument? Document, string? Problem, Dictionary<string, (DateTime, long)?> Stamps) LoadSync(LatexCompileResult result)
    {
        var stamps = new Dictionary<string, (DateTime, long)?>(PathIdentity.Comparer);
        if (result.SyncTexPath is not { } syncPath)
        {
            return (null, "the compile wrote no SyncTeX data.", stamps);
        }

        string? root = Path.GetDirectoryName(result.RootPath);
        if (root is null)
        {
            return (null, "the document's folder is unknown.", stamps);
        }

        SyncTexReadResult read = _options.ReadSyncTex(syncPath, new SyncTexReadOptions { RootDirectory = root, ProjectFiles = result.Dependencies });
        if (read.Document is not { } document)
        {
            return (null, read.Problem ?? "the SyncTeX data could not be read.", stamps);
        }

        foreach (string input in document.Inputs)
        {
            stamps[input] = _options.StampFile(input);
        }

        return (document, null, stamps);
    }

    // ---- Commands --------------------------------------------------------------------------------------------------------------

    private async Task DownloadAsync()
    {
        if (_disposed || _latex is null)
        {
            return;
        }

        // A tab sent to Raw by "Not now" comes back to the view the user is now asking from.
        bool installed = await _latex.Engine.Download().ConfigureAwait(true);
        _log.LogInformation("PDF view of {Title}: Tectonic download {Outcome}", _tab.Title, installed ? "finished" : "did not finish");
    }

    private void NotNow()
    {
        if (_disposed || _latex is null)
        {
            return;
        }

        _latex.Engine.Decline();
        if (_tab.ViewMode != TabViewMode.Raw)
        {
            _tab.ViewMode = TabViewMode.Raw;
        }
    }

    private void Build()
    {
        if (_disposed || _build is null)
        {
            return;
        }

        _newerCompile = true;
        _userBuild = true;
        _heldCompile = false;
        _heldResult = null;
        _build.RequestBuild(LatexBuildTrigger.Manual);
        SetStatus(LatexViewStatus.Waiting, "Compiling…");
    }

    /// <summary>
    /// Opens the diagnostic's file at its line in the Raw view: this tab's editor when it is this file, else the file in a tab of
    /// this window (opened if needed). A tab that shows only the PDF switches to Split, so the line is seen (ADR 0733). Returns
    /// false for a diagnostic with no file on disk.
    /// </summary>
    public async Task<bool> JumpAsync(LatexDiagnosticItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (_disposed || item.FullPath is not { } path)
        {
            return false;
        }

        return await RevealSourceAsync(path, item.Line ?? 1).ConfigureAwait(true);
    }

    /// <summary>
    /// Shows <paramref name="path"/> at <paramref name="line"/> in the Raw view: this tab's editor when it is this file (the editor
    /// gets the keyboard), else the file in a tab of this window, opened if needed. Used by the error panel and by inverse search.
    /// </summary>
    private async Task<bool> RevealSourceAsync(string path, int line)
    {
        if (_disposed)
        {
            return false;
        }

        line = Math.Max(1, line);
        if (_tab.FilePath is { } own && string.Equals(Path.GetFullPath(own), Path.GetFullPath(path), PathIdentity.Comparison))
        {
            _tab.ShowEditorForReveal();
            _tab.RequestReveal(line);
            EditorFocusRequested?.Invoke(this, EventArgs.Empty);
            return true;
        }

        if (_context.LinkOpener is not { } opener)
        {
            return false;
        }

        DocumentTabViewModel? target = await opener.OpenDocumentTabAsync(_tab, path).ConfigureAwait(true);
        if (target is null)
        {
            _log.LogInformation("PDF view of {Title}: could not open {Path} to show a source line", _tab.Title, LogPrivacy.HashPath(path));
            return false;
        }

        target.ShowEditorForReveal();
        target.RequestReveal(line);
        return true;
    }

    // ---- State ------------------------------------------------------------------------------------------------------------------

    /// <summary>Decides what the view shows from the tab and the engine, and opens or drops the build.</summary>
    private void Evaluate(string why)
    {
        if (_disposed)
        {
            return;
        }

        if (_latex is null)
        {
            DropBuild();
            SetStatus(LatexViewStatus.Unavailable, "LaTeX is not available in this Folio.");
            return;
        }

        if (_tab.FilePath is not { } path)
        {
            DropBuild();
            SetStatus(LatexViewStatus.NotSaved, "Save this document as a .tex file to compile it.");
            return;
        }

        LatexEngineViewModel engine = _latex.Engine;
        switch (engine.State)
        {
            case LatexEngineState.Installed:
                EnsureBuild(path, why);
                return;
            case LatexEngineState.Downloading:
                SetStatus(LatexViewStatus.DownloadingEngine, engine.ProgressText);
                return;
            case LatexEngineState.Failed:
                SetStatus(LatexViewStatus.EngineFailed, engine.FailureMessage ?? "Tectonic could not be downloaded.");
                return;
            default:
                if (engine.IsDeclined)
                {
                    SetStatus(LatexViewStatus.Declined, "LaTeX is off: the Tectonic engine was not downloaded.");
                }
                else
                {
                    SetStatus(LatexViewStatus.NeedsConsent, engine.ConsentText);
                }

                return;
        }
    }

    private void EnsureBuild(string path, string why)
    {
        if (string.Equals(_buildPath, path, PathIdentity.Comparison))
        {
            return;
        }

        DropBuild();
        _buildPath = path;
        SetStatus(LatexViewStatus.Waiting, "Compiling…");
        _ = OpenBuildAsync(path, why, _buildOpening);
    }

    /// <summary>Opens the build off the UI thread, then shows its last result and asks for a new one.</summary>
    private async Task OpenBuildAsync(string path, string why, int opening)
    {
        ILatexBuild build;
        try
        {
            build = await _options.OpenBuild(() => _latex!.Builds.Open(path)).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            if (!_disposed && opening == _buildOpening)
            {
                _log.LogWarning("PDF view of {Title}: the build could not be opened ({Error})", _tab.Title, ex.GetType().Name);
                _buildPath = null;
                SetStatus(LatexViewStatus.Failed, "The LaTeX build could not be started: " + ex.Message);
            }

            return;
        }

        if (_disposed || opening != _buildOpening)
        {
            build.Dispose(); // the tab closed or shows another file now
            return;
        }

        _build = build;
        build.Progress += OnBuildProgress;
        build.Completed += OnBuildCompleted;
        _log.LogInformation("PDF view of {Title}: building root {Root} ({Why})", _tab.Title, LogPrivacy.HashPath(build.Root.RootPath), why);
        if (build.Root.Problem is not null)
        {
            _log.LogInformation("PDF view of {Title}: its root comment could not be followed", _tab.Title);
        }

        _newerCompile = true; // the one asked for below: the last result, whose PDF is read meanwhile, is not reported as current
        if (build.LastResult is { } last)
        {
            // Another tab of the same root compiled it already: show that result now, and build again for this view.
            Apply(last);
        }

        if (_savedWhileOpening)
        {
            // The save came while the root was being looked for: look again.
            _savedWhileOpening = false;
            build.RequestBuild(LatexBuildTrigger.Saved);
        }

        build.RequestBuild(LatexBuildTrigger.Opened);
        SetStatus(LatexViewStatus.Waiting, "Compiling…");
    }

    private void DropBuild()
    {
        _saveBuildPending = false;
        _newerCompile = false;
        _userBuild = false;
        _heldCompile = false;
        _heldResult = null;
        _savedWhileOpening = false;
        _buildOpening++;
        _buildPath = null;
        _read?.Cancel();
        _read = null;
        if (_build is { } build)
        {
            build.Progress -= OnBuildProgress;
            build.Completed -= OnBuildCompleted;
            build.Dispose();
            _build = null;
        }
    }

    private void OnBuildProgress(object? sender, LatexCompileProgress progress) => _dispatcher.Post(() =>
    {
        if (_disposed || !ReferenceEquals(sender, _build))
        {
            return;
        }

        _newerCompile = true;
        if (HoldsResults)
        {
            _heldCompile = true;
            ShowHoldStatus();
            return;
        }

        PackagesDownloaded = progress.FilesDownloaded;
        string text = progress.Phase switch
        {
            LatexCompilePhase.DownloadingPackages => $"Compiling: downloading TeX packages ({progress.FilesDownloaded} so far)…",
            LatexCompilePhase.GeneratingFormat => "Compiling: preparing LaTeX (first run, this takes a minute)…",
            LatexCompilePhase.WaitingForBuildFolder => "Compiling: waiting for another compile of this document…",
            LatexCompilePhase.InstallingEngine => "Compiling: getting the Tectonic engine ready…",
            _ => "Compiling…",
        };
        SetStatus(LatexViewStatus.Compiling, text);
    });

    private void OnBuildCompleted(object? sender, LatexCompileResult result) => _dispatcher.Post(() =>
    {
        if (!_disposed && ReferenceEquals(sender, _build))
        {
            _saveBuildPending &= result.SourcesChanged; // then the saved text may not be in it; another compile follows
            _newerCompile = false;
            if (HoldsResults)
            {
                _heldCompile = true;
                _heldResult = result;
                ShowHoldStatus();
                return;
            }

            _userBuild &= result.SourcesChanged; // likewise: the compile that follows still belongs to what the user asked for
            Apply(result);
        }
    });

    /// <summary>
    /// True while the tab is on hold (ADR 0872) and shows a PDF: a compile the user did not ask for must not change it. The first
    /// PDF of a tab is always shown, since there is nothing to keep still yet.
    /// </summary>
    private bool HoldsResults => _tab.IsOnHold && HasPdf && !_userBuild;

    private void ShowHoldStatus() => SetStatus(
        Status == LatexViewStatus.Failed ? LatexViewStatus.Failed : LatexViewStatus.Succeeded,
        "On hold: the files changed since this PDF was compiled.");

    private void OnHoldChanged()
    {
        if (_disposed || _build is null)
        {
            return;
        }

        if (HoldsResults)
        {
            if (IsBuilding)
            {
                _heldCompile = true; // the compile under way is for a change that came before the hold; its PDF would still move the page
                ShowHoldStatus();
            }

            return;
        }

        if (_tab.IsOnHold || !_heldCompile)
        {
            return;
        }

        LatexCompileResult? held = _heldResult;
        _heldCompile = false;
        _heldResult = null;
        if (_newerCompile || held is null)
        {
            SetStatus(LatexViewStatus.Waiting, "Compiling…"); // the compile under way brings the newest version
        }
        else
        {
            Apply(held);
        }
    }

    /// <summary>Shows a finished compile: its diagnostics, its status, and for a success its PDF (read first, off the UI thread).</summary>
    private void Apply(LatexCompileResult result)
    {
        SetDiagnostics(result.Diagnostics);
        PackagesDownloaded = 0;
        if (result.Status == LatexCompileStatus.Succeeded && result.PdfPath is { } pdf)
        {
            _ = LoadPdfAsync(pdf, result);
            return;
        }

        IsStale = HasPdf;
        string message = string.IsNullOrWhiteSpace(result.Message) ? "The compile failed." : result.Message;
        if (_build?.Root.Problem is { } problem)
        {
            message = problem + " " + message; // most likely why it failed
        }

        SetStatus(LatexViewStatus.Failed, HasPdf ? message + " The PDF shown is from the last successful compile." : message);
        _log.LogInformation("PDF view of {Title}: compile {Status}: {Errors} errors, {Warnings} warnings", _tab.Title, result.Status, ErrorCount, WarningCount);
    }

    private async Task LoadPdfAsync(string path, LatexCompileResult result)
    {
        _read?.Cancel();
        using var cts = new CancellationTokenSource();
        _read = cts;
        byte[] bytes;
        (SyncTexDocument? Document, string? Problem, Dictionary<string, (DateTime, long)?> Stamps) sync;
        try
        {
            long length = new FileInfo(path).Length;
            if (length > _options.MaxPdfBytes)
            {
                SetStatus(LatexViewStatus.Failed, $"The compiled PDF is too large to show ({length / (1024 * 1024)} MB).");
                IsStale = HasPdf;
                return;
            }

            bytes = await Task.Run(() => _options.ReadPdf(path, cts.Token), cts.Token).ConfigureAwait(true);
            // The SyncTeX file of the same compile, read now: the next compile replaces it in the build folder (folio-7kw.5).
            sync = await Task.Run(() => LoadSync(result), cts.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return; // a newer result is being read
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning(ex, "PDF view of {Title}: the compiled PDF could not be read", _tab.Title);
            SetStatus(LatexViewStatus.Failed, "The compiled PDF could not be read: " + ex.Message);
            IsStale = HasPdf;
            return;
        }
        finally
        {
            if (ReferenceEquals(_read, cts))
            {
                _read = null;
            }
        }

        if (_disposed)
        {
            return;
        }

        LatexPdfState state;
        lock (_pdfGate)
        {
            _pdfBytes = bytes;
            _pdfRevision++;
            state = new LatexPdfState(_pdfRevision, LastPosition);
        }

        _sync = sync.Document;
        _syncProblem = sync.Problem;
        _syncStamps = sync.Stamps;
        OnPropertyChanged(nameof(HasSyncTex));
        if (sync.Problem is not null)
        {
            _log.LogInformation("PDF view of {Title}: no SyncTeX for revision {Revision}: {Problem}", _tab.Title, state.Revision, sync.Problem);
        }

        HasPdf = true;
        IsStale = false;
        if (result.SourcesChanged)
        {
            // Shown, but not as current: export and print wait for the compile that follows (folio-5xd.1).
            SetStatus(LatexViewStatus.Compiling, "The files changed. Compiling again…");
        }
        else if (_heldCompile)
        {
            ShowHoldStatus(); // this PDF was being read when the next compile was held back
        }
        else if (!_newerCompile) // else the status is already that of the compile now running
        {
            string compiled = WarningCount > 0 ? $"Compiled with {Count(WarningCount, "warning")}" : "Compiled";
            SetStatus(LatexViewStatus.Succeeded, compiled + $" in {result.Timings.Total.TotalSeconds:0.0} s." + (_build?.Root.Problem is { } problem ? " " + problem : string.Empty));
        }

        _log.LogInformation("PDF view of {Title}: revision {Revision} ({Bytes} bytes), {Warnings} warnings", _tab.Title, state.Revision, bytes.Length, WarningCount);
        PdfChanged?.Invoke(this, state);
        if (_pendingForward is { } pending)
        {
            _pendingForward = null;
            ShowInPdf(pending.Path, pending.Line);
        }
    }

    private void SetDiagnostics(IReadOnlyList<LatexDiagnostic> diagnostics)
    {
        SelectedDiagnostic = ListSync.Update(
            Diagnostics,
            LatexDiagnosticItem.Order(diagnostics),
            LatexDiagnosticItem.Keys,
            samePlace: (row, diagnostic) => row.Line == diagnostic.Line,
            create: diagnostic => new LatexDiagnosticItem(diagnostic),
            update: (row, diagnostic) => row.Update(diagnostic),
            selected: SelectedDiagnostic);
        ErrorCount = Diagnostics.Count(d => d.IsError);
        WarningCount = Diagnostics.Count - ErrorCount;
    }

    private void SetStatus(LatexViewStatus status, string text)
    {
        Status = status;
        StatusText = text;
        _tab.SetLatexStatus(TabStatus(status));
    }

    /// <summary>The status bar's text for the tab (seen in every view mode, also Raw).</summary>
    private string TabStatus(LatexViewStatus status) => status switch
    {
        LatexViewStatus.NeedsConsent or LatexViewStatus.Declined => "LaTeX: not compiled (Tectonic not downloaded)",
        LatexViewStatus.DownloadingEngine => "LaTeX: downloading Tectonic…",
        LatexViewStatus.EngineFailed => "LaTeX: Tectonic download failed",
        LatexViewStatus.Waiting or LatexViewStatus.Compiling => "LaTeX: compiling…",
        LatexViewStatus.Succeeded when _heldCompile => "LaTeX: on hold",
        LatexViewStatus.Succeeded => WarningCount > 0 ? $"LaTeX: compiled, {Count(WarningCount, "warning")}" : "LaTeX: compiled",
        LatexViewStatus.Failed => ErrorCount > 0 ? $"LaTeX: {Count(ErrorCount, "error")}" : "LaTeX: compile failed",
        _ => string.Empty,
    };

    private static string Count(int n, string noun) => n == 1 ? "1 " + noun : $"{n} {noun}s";

    // ---- Events -----------------------------------------------------------------------------------------------------------------

    private void OnEngineStateChanged(object? sender, EventArgs e) => Evaluate("engine " + _latex?.Engine.State);

    private void OnEnginePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        if (e.PropertyName == nameof(LatexEngineViewModel.ProgressText) && Status == LatexViewStatus.DownloadingEngine && _latex is { } latex)
        {
            StatusText = latex.Engine.ProgressText;
        }
        else if (e.PropertyName == nameof(LatexEngineViewModel.FailureMessage))
        {
            OnPropertyChanged(nameof(EngineFailureMessage));
        }
    }

    private void OnTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(DocumentTabViewModel.FilePath):
                Evaluate("file path changed");
                break;
            case nameof(DocumentTabViewModel.ViewMode):
                // Asking for the PDF again after "Not now" is asking for the question again.
                if (_tab.ViewMode != TabViewMode.Raw && _latex is { Engine.IsDeclined: true } latex)
                {
                    latex.Engine.Reconsider();
                }

                break;
            case nameof(DocumentTabViewModel.IsOnHold):
                OnHoldChanged();
                break;
            case nameof(DocumentTabViewModel.EffectiveZoom):
                Volatile.Write(ref _zoom, _tab.EffectiveZoom);
                ZoomChanged?.Invoke(this, _tab.EffectiveZoom);
                break;
        }
    }

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        switch (e.Cause)
        {
            case Folio.ViewModels.DocumentChangeCause.Saved:
                if (_build is { } build)
                {
                    // Until that compile reports, the PDF in memory may not match the saved file: export and print wait (ADR 0830).
                    _saveBuildPending = true;
                    _userBuild = true;
                    _heldCompile = false;
                    _heldResult = null;
                    build.RequestBuild(LatexBuildTrigger.Saved);
                }
                else if (_buildPath is not null)
                {
                    _saveBuildPending = true;
                    _savedWhileOpening = true;
                }

                break;
            case Folio.ViewModels.DocumentChangeCause.ExternalReload when _tab.IsOnHold:
                Build(); // Reload in the bar: the user wants the newest version, so its PDF too (ADR 0872)
                break;
            case Folio.ViewModels.DocumentChangeCause.SavedAs:
                Evaluate("saved as");
                break;
        }
    }

    private void OnFindRequested(object? sender, HtmlFindEventArgs e)
    {
        if (!_disposed && _tab.ViewMode != TabViewMode.Raw)
        {
            Find.Handle(e.Request);
        }
    }

    private static bool IsDarkMode(ThemeMode mode) => mode is ThemeMode.Dark or ThemeMode.HighContrast;

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        bool dark = IsDarkMode(_context.Theme.Mode);
        Volatile.Write(ref _dark, dark);
        _dispatcher.Post(() =>
        {
            if (!_disposed) ThemeChanged?.Invoke(this, dark);
        });
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _links.Dispose();
        DropBuild();
        _tab.DetachLatexSession(this);
        _tab.PropertyChanged -= OnTabPropertyChanged;
        _tab.DocumentChanged -= OnDocumentChanged;
        _tab.HtmlFindRequested -= OnFindRequested;
        _context.ThemeChanged -= OnThemeChanged;
        if (_latex is not null)
        {
            _latex.Engine.StateChanged -= OnEngineStateChanged;
            _latex.Engine.PropertyChanged -= OnEnginePropertyChanged;
        }

        Find.Close();
        _sync = null;
        _pendingForward = null;
        lock (_pdfGate)
        {
            _pdfBytes = null;
        }
    }
}
