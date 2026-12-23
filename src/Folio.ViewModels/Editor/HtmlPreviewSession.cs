using System.ComponentModel;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Logging;
using Folio.Core.Preview;
using Folio.Core.Settings;

using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using TabViewMode = Folio.ViewModels.Documents.ViewMode;

namespace Folio.ViewModels.Editor;

/// <summary>
/// What the isolated HTML view must show and allow right now (SPEC 5.6; folio-7kw.6, ADR 0400 to 0405). Immutable; a new
/// <see cref="Revision"/> means "load the document again".
/// </summary>
/// <param name="Folder">The document's folder as served (normalized), or null when nothing can be served (untitled, odd path).</param>
/// <param name="Host">The folder's <c>&lt;hash&gt;.folio-user.invalid</c> host, or null.</param>
/// <param name="DocumentUri">The URL the view navigates to, or null when there is nothing to show (see <see cref="Notice"/>).</param>
/// <param name="ScriptsEnabled">Scripts run in the page (the per-document toggle, else <c>html.scriptsEnabledByDefault</c>).</param>
/// <param name="RemoteAllowed">Remote http(s) requests pass to the network (the per-document bar, or <c>html.allowRemoteContent</c>).</param>
/// <param name="Revision">Increases whenever the view must reload: content, folder, scripts or remote changed, or a reload was asked for.</param>
/// <param name="Notice">Why nothing is shown, or null.</param>
public sealed record HtmlViewState(
    string? Folder,
    string? Host,
    Uri? DocumentUri,
    bool ScriptsEnabled,
    bool RemoteAllowed,
    long Revision,
    string? Notice)
{
    /// <summary>Before the first update.</summary>
    public static HtmlViewState Empty { get; } = new(null, null, null, true, false, 0, null);

    /// <summary>
    /// True while automatic reloads are paused because the buffer grew above the preview limit (folio-8gx.9): the view keeps
    /// the page of <see cref="Revision"/>, which shows an earlier text, until the text is at or below the limit again or the
    /// user asks for it (Reload, switching to the rendered view, scripts or remote toggles).
    /// </summary>
    public bool LiveReloadPaused { get; init; }
}

/// <summary>What happened to a link the page asked to follow (for the log and tests).</summary>
public enum HtmlLinkOutcome
{
    /// <summary>Handed to the system browser or mail client.</summary>
    OpenedExternally,

    /// <summary>Opened as a Folio tab (a file of the same folder).</summary>
    OpenedInFolio,

    /// <summary>Not opened: no user gesture, too soon after the last one, refused by the shell, or a file Folio would not open.</summary>
    Refused,
}

/// <summary>Settings of <see cref="HtmlPreviewSession"/>.</summary>
public sealed record HtmlPreviewSessionOptions
{
    /// <summary>
    /// How long typing must pause before the rendered view loads the edited text (Split mode, ADR 0402). Longer than the
    /// Markdown preview's debounce: every update reloads the page and re-runs its scripts.
    /// </summary>
    public TimeSpan EditDelay { get; init; } = TimeSpan.FromMilliseconds(700);

    /// <summary>Clock for the edit delay and the link gate; tests use a fake one.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>
    /// How a print waits between two looks at the page (folio-o6j, ADR 0849). Null: <c>Task.Delay</c> on <see cref="TimeProvider"/>.
    /// Tests advance a fake clock here.
    /// </summary>
    public Func<TimeSpan, CancellationToken, Task>? PrintDelayOverride { get; init; }

    /// <summary>The wait between two looks at the page while a print settles.</summary>
    internal Func<TimeSpan, CancellationToken, Task> PrintDelay => PrintDelayOverride ?? ((delay, token) => Task.Delay(delay, TimeProvider, token));

    /// <summary>
    /// How long changes to files the page loaded must pause before a Live view reloads (folio-7kw.9, ADR 0402 addendum). The
    /// monitor already coalesces each file's own burst (75 ms quiet, 400 ms cap); this joins changes to several files.
    /// </summary>
    public TimeSpan ServedFileDelay { get; init; } = TimeSpan.FromMilliseconds(300);

    /// <summary>The longest a Live view waits after the first such change while changes keep coming.</summary>
    public TimeSpan ServedFileMaxDelay { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Files of one page load that are watched (<see cref="Core.Preview.ServedFileWatch.MaxFiles"/>).</summary>
    public int MaxServedFiles { get; init; } = Core.Preview.ServedFileWatch.DefaultMaxFiles;

    /// <summary>Distinct folders of one page load that are watched (<see cref="Core.Preview.ServedFileWatch.MaxFolders"/>).</summary>
    public int MaxServedFolders { get; init; } = Core.Preview.ServedFileWatch.DefaultMaxFolders;
}

/// <summary>
/// The view model behind one tab's isolated HTML view (SPEC 5.6; folio-7kw.6). Owns no WebView2: the WPF view
/// (<c>HtmlPreviewView</c>) reads <see cref="State"/>, serves <see cref="GetDocumentContent"/> for the document URL, reports
/// blocked remote requests and link clicks back, and reloads when <see cref="StateChanged"/> says so.
/// </summary>
/// <remarks>
/// <para>The view shows Core's buffer, not the file (ADR 0402): what an agent wrote arrives through the change monitor and the
/// state machine (SPEC 5.4) as a reload of the buffer, so the banner rules (a dirty buffer is never replaced) hold for the
/// rendered view too, and Folio never reads the document again for the view (ADR 0375). Non-typing changes (open, external
/// reload, revert, Save As) reload at once; typing reloads after <see cref="HtmlPreviewSessionOptions.EditDelay"/> of quiet.</para>
/// <para>UI thread, except the members marked "any thread".</para>
/// </remarks>
public sealed partial class HtmlPreviewSession : ObservableObject, IDisposable
{
    private readonly DocumentTabViewModel _tab;
    private readonly EditorHostContext _context;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILogger _log;
    private readonly HtmlPreviewSessionOptions _options;
    private readonly ExternalLinkFollower _links;
    private readonly Lock _contentGate = new();
    private HtmlViewState _state = HtmlViewState.Empty;
    private TextDocument _served;
    private byte[]? _servedBytes;
    private long _servedRevision;
    private ITimer? _editTimer;
    private int _blockedRemote;
    private double _zoom;
    private TabViewMode _lastViewMode;
    private bool _disposed;

    public HtmlPreviewSession(
        DocumentTabViewModel tab,
        EditorHostContext context,
        IUiDispatcher dispatcher,
        ILogger log,
        HtmlPreviewSessionOptions? options = null)
    {
        _tab = tab ?? throw new ArgumentNullException(nameof(tab));
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _options = options ?? new HtmlPreviewSessionOptions();
        _links = new ExternalLinkFollower(
            "HTML view", () => _tab.Title, _context, _dispatcher, _options.TimeProvider, _log, () => OnPropertyChanged(nameof(Notice)));
        _served = tab.Document;
        _zoom = tab.EffectiveZoom;
        _lastViewMode = tab.ViewMode;
        ToggleScriptsCommand = new RelayCommand(() => ScriptsDisabled = !ScriptsDisabled);
        LoadRemoteCommand = new RelayCommand(AllowRemoteForDocument);
        ReloadCommand = new RelayCommand(Reload);
        _tab.PropertyChanged += OnTabPropertyChanged;
        _tab.DocumentChanged += OnDocumentChanged;
        _tab.PreviewHeadingRevealRequested += OnPreviewHeadingRevealRequested;
        _tab.HtmlFindRequested += OnHtmlFindRequested;
        _tab.HtmlView = this; // Copy as Rich Text of the rendered view (folio-u6y.8)
        _context.HtmlSettingsChanged += OnHtmlSettingsChanged;
        _context.SettingsChanged += OnHtmlSettingsChanged; // largeFile.previewThresholdBytes (folio-8gx.9)
        CreateServedWatch(); // files the page loads (folio-7kw.9)
        Recompute(reload: true, why: "opened");
    }

    /// <summary>The tab this view shows.</summary>
    public DocumentTabViewModel Tab => _tab;

    /// <summary>
    /// The tab's content zoom (ADR 0734): the view's WebView2 zoom factor. The editor page of the same tab shows the same zoom, so
    /// both panes of Split match. Any thread.
    /// </summary>
    public double Zoom => Volatile.Read(ref _zoom);

    /// <summary>The tab's zoom changed (UI thread); the view applies it as its zoom factor.</summary>
    public event EventHandler<double>? ZoomChanged;

    /// <summary>
    /// The view's own zoom changed (Ctrl+wheel in the page, which WebView2 handles itself). It becomes the tab's zoom, so the
    /// editor page, the status bar and the session follow. UI thread.
    /// </summary>
    public void ReportViewZoom(double factor)
    {
        if (_disposed || !double.IsFinite(factor) || factor <= 0)
        {
            return;
        }

        double zoom = ZoomLevels.Normalize(factor);
        if (!ZoomLevels.Same(zoom, _tab.EffectiveZoom))
        {
            _log.LogDebug("HTML view zoomed to {Zoom}", zoom);
            _tab.SetContentZoom(zoom);
        }
    }

    /// <summary>The current state. Any thread.</summary>
    public HtmlViewState State => Volatile.Read(ref _state);

    /// <summary>The state changed (UI thread). A higher <see cref="HtmlViewState.Revision"/> means reload.</summary>
    public event EventHandler<HtmlViewState>? StateChanged;
    /// <summary>
    /// The outline asked to scroll the view to a heading (folio-y2u.7, ADR 0533): the 0-based position of the heading among the
    /// page's <c>h1</c>-<c>h6</c> elements in document order. Raised on the UI thread, only while the tab shows the rendered view
    /// (Split or Rendered) and the view has a document to show. The view runs the scroll in the page; nothing else is passed.
    /// </summary>
    public event EventHandler<int>? HeadingRevealRequested;

    /// <summary>The find bar of the view (folio-6ov, ADR 0824): the find commands reach it while the view is the target.</summary>
    public Search.HtmlFindViewModel Find { get; } = new();


    /// <summary>
    /// The "Disable scripts" toggle of this document (SPEC 5.6, ADR 0405): true when scripts do not run. Setting it stores a
    /// per-document choice on the tab (<see cref="DocumentTabViewModel.HtmlScriptsOverride"/>) and reloads the view.
    /// </summary>
    public bool ScriptsDisabled
    {
        get => !State.ScriptsEnabled;
        set
        {
            if (value == ScriptsDisabled)
            {
                return;
            }

            // A choice equal to the default is stored as "follow the default", so a later settings change applies again.
            bool enable = !value;
            UserRequests++;
            _tab.HtmlScriptsOverride = enable == _context.Html.ScriptsEnabledByDefault ? null : enable;
        }
    }

    /// <summary>Flips <see cref="ScriptsDisabled"/>.</summary>
    public IRelayCommand ToggleScriptsCommand { get; }

    /// <summary>"Load remote content for this document" (ADR 0404).</summary>
    public IRelayCommand LoadRemoteCommand { get; }

    /// <summary>Loads the document again (F5 in the view).</summary>
    public IRelayCommand ReloadCommand { get; }

    /// <summary>Remote requests the filter refused since the last load (UI thread).</summary>
    public int BlockedRemoteCount => _blockedRemote;

    /// <summary>True while the remote-content bar should show: something remote was refused and remote content is off.</summary>
    public bool IsRemoteBarVisible => _blockedRemote > 0 && !State.RemoteAllowed;

    /// <summary>The bar's text.</summary>
    public string RemoteBarText => _blockedRemote == 1
        ? "Remote content is blocked (1 request)."
        : $"Remote content is blocked ({_blockedRemote} requests).";

    /// <summary>
    /// Why the view shows nothing (untitled document, folder that cannot be served), why it shows an earlier text (live reload
    /// paused above the preview limit, folio-8gx.9), or null.
    /// </summary>
    public string? Notice
    {
        get
        {
            HtmlViewState state = State;
            return state.Notice ?? (state.LiveReloadPaused ? PausedNotice(PreviewThresholdBytes) : null) ?? _staleNotice ?? _links.Notice;
        }
    }

    /// <summary>
    /// The notice while live reload is paused. Worded like the Markdown preview's large-file notice (preview.ts), with the
    /// limit formatted the same way, so both views name the same setting and size.
    /// </summary>
    internal static string PausedNotice(long thresholdBytes) =>
        $"Live reload is paused: this document is larger than {FormatLimit(thresholdBytes)} (setting largeFile.previewThresholdBytes). "
        + "The view shows an earlier version; Reload shows the current text.";

    /// <summary>The page's <c>formatBytes</c> (preview.ts): MB with one decimal at or above 1 MiB, else whole KB.</summary>
    internal static string FormatLimit(long bytes)
    {
        const double Mib = 1024 * 1024;
        return bytes >= Mib
            ? (Math.Round(bytes / Mib * 10, MidpointRounding.AwayFromZero) / 10).ToString(System.Globalization.CultureInfo.InvariantCulture) + " MB"
            : Math.Round(bytes / 1024.0, MidpointRounding.AwayFromZero).ToString(System.Globalization.CultureInfo.InvariantCulture) + " KB";
    }

    /// <summary><c>largeFile.previewThresholdBytes</c> as the editor pages get it (Core's default until settings arrive).</summary>
    private long PreviewThresholdBytes =>
        _context.Settings.PreviewThresholdBytes ?? FolioSettings.Defaults.LargeFile.PreviewThresholdBytes;

    /// <summary>
    /// The bytes served for the document URL of <paramref name="revision"/> (ADR 0402): the buffer as UTF-8 (the response says
    /// <c>charset=utf-8</c>, which overrides a <c>&lt;meta charset&gt;</c> in the text, so the text is shown exactly as Folio decoded
    /// it). A request for an older revision gets the newest content. Any thread.
    /// </summary>
    public byte[] GetDocumentContent()
    {
        lock (_contentGate)
        {
            return _servedBytes ??= Encoding.UTF8.GetBytes(_served.Text);
        }
    }

    /// <summary>The page asked for something remote while remote content is off. Any thread.</summary>
    public void NoteBlockedRemote(string uri) => _dispatcher.Post(() =>
    {
        if (_disposed || State.RemoteAllowed)
        {
            return;
        }

        _blockedRemote++;
        if (_blockedRemote == 1)
        {
            _log.LogInformation("HTML view of {Title}: remote content blocked ({Uri})", _tab.Title, LogPrivacy.SiteOf(uri));
        }

        OnPropertyChanged(nameof(BlockedRemoteCount));
        OnPropertyChanged(nameof(IsRemoteBarVisible));
        OnPropertyChanged(nameof(RemoteBarText));
    });

    /// <summary>
    /// A navigation the view cancelled that may be a link to follow (<see cref="UserNavigationAction.OpenExternal"/> or
    /// <see cref="UserNavigationAction.OpenInFolio"/>). Follows it only for a user gesture, and at most once per second
    /// (<see cref="ExternalLinkGate"/>), so a page can never open things on its own or in a loop. A web or mail link opens only when
    /// the user says so in the link prompt, or always opens links to that exact site (ADR 0857). UI thread.
    /// </summary>
    public async Task<HtmlLinkOutcome> FollowLinkAsync(Uri target, UserNavigationAction action, bool isUserInitiated)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (_disposed || action is not (UserNavigationAction.OpenExternal or UserNavigationAction.OpenInFolio))
        {
            return HtmlLinkOutcome.Refused;
        }

        if (!_links.Admit(target, isUserInitiated))
        {
            return HtmlLinkOutcome.Refused;
        }

        if (action == UserNavigationAction.OpenExternal)
        {
            return await _links.OpenAsync(target).ConfigureAwait(true) ? HtmlLinkOutcome.OpenedExternally : HtmlLinkOutcome.Refused;
        }

        HtmlViewState state = State;
        if (state.Folder is not { } folder || state.Host is not { } host || _context.LinkOpener is not { } opener)
        {
            return HtmlLinkOutcome.Refused;
        }

        DocumentFileResult file = UserContentFiles.Resolve(folder, host, target.GetLeftPart(UriPartial.Path));
        if (!file.IsServed)
        {
            _log.LogInformation("HTML view of {Title}: local link refused: {Reason}", _tab.Title, file.Problem);
            return HtmlLinkOutcome.Refused;
        }

        LinkOpenOutcome outcome = await opener.OpenLinkedDocumentAsync(_tab, file.Path!).ConfigureAwait(true);
        return outcome == LinkOpenOutcome.Document ? HtmlLinkOutcome.OpenedInFolio : HtmlLinkOutcome.Refused;
    }

    /// <summary>Counts what the user did to load the page anew (Reload, the scripts switch), as against a change of the text: only
    /// that starts a view again that stopped after repeated crashes (ADR 0865). UI thread.</summary>
    public long UserRequests { get; private set; }

    /// <summary>Loads the document again (a new revision with the same content).</summary>
    public void Reload()
    {
        if (!_disposed)
        {
            UserRequests++;
            Recompute(reload: true, why: "reload requested");
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _editTimer?.Dispose();
        _editTimer = null;
        DisposeServedFiles();
        _links.Dispose();
        _tab.PropertyChanged -= OnTabPropertyChanged;
        _tab.DocumentChanged -= OnDocumentChanged;
        _tab.PreviewHeadingRevealRequested -= OnPreviewHeadingRevealRequested;
        _tab.HtmlFindRequested -= OnHtmlFindRequested;
        if (ReferenceEquals(_tab.HtmlView, this))
        {
            _tab.HtmlView = null;
        }

        _selection = null;
        _printing = null;
        Find.Close();
        _context.HtmlSettingsChanged -= OnHtmlSettingsChanged;
        _context.SettingsChanged -= OnHtmlSettingsChanged;
    }

    /// <summary>A find command for the rendered view (folio-6ov, ADR 0824): only while the view is on screen.</summary>
    private void OnHtmlFindRequested(object? sender, HtmlFindEventArgs e)
    {
        if (_disposed || _tab.ViewMode == TabViewMode.Raw)
        {
            return;
        }

        Find.Handle(e.Request);
    }

    private void OnPreviewHeadingRevealRequested(object? sender, PreviewHeadingRevealEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        // Raw shows only the editor (ADR 0406): the hidden view is not moved, as the Markdown preview is not in Raw (ADR 0531).
        if (_tab.ViewMode == TabViewMode.Raw || State.DocumentUri is null)
        {
            _log.LogDebug("HTML view of {Title}: heading {Index} (line {Line}) not revealed ({Why})", _tab.Title, e.HeadingIndex, e.Line,
                _tab.ViewMode == TabViewMode.Raw ? "raw view" : "nothing shown");
            return;
        }

        _log.LogDebug("HTML view of {Title}: reveal heading {Index} (line {Line})", _tab.Title, e.HeadingIndex, e.Line);
        HeadingRevealRequested?.Invoke(this, e.HeadingIndex);
    }

    private void AllowRemoteForDocument()
    {
        if (!_disposed)
        {
            _tab.RemoteContentAllowed = true; // Recompute follows from the property change
        }
    }

    private void OnTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(DocumentTabViewModel.FilePath):
            case nameof(DocumentTabViewModel.HtmlScriptsOverride):
            case nameof(DocumentTabViewModel.RemoteContentAllowed):
                Recompute(reload: false, why: e.PropertyName);
                break;
            case nameof(DocumentTabViewModel.ViewMode):
                // Choosing to see the view again (Raw to Rendered or Split) is a request for the current text, as the open path's
                // "choosing Rendered still draws it" (ADR 0804): a paused view loads it (folio-8gx.9).
                TabViewMode mode = _tab.ViewMode;
                bool shown = _lastViewMode == TabViewMode.Raw && mode != TabViewMode.Raw;
                _lastViewMode = mode;
                if (shown && State.LiveReloadPaused)
                {
                    Recompute(reload: true, why: "view shown while live reload was paused");
                }

                break;
            case nameof(DocumentTabViewModel.EffectiveWatchMode):
                OnWatchModeChanged();
                break;
            case nameof(DocumentTabViewModel.EffectiveZoom):
                Volatile.Write(ref _zoom, _tab.EffectiveZoom);
                ZoomChanged?.Invoke(this, _tab.EffectiveZoom);
                break;
        }
    }

    private void OnHtmlSettingsChanged(object? sender, EventArgs e) => _dispatcher.Post(() =>
    {
        if (!_disposed)
        {
            Recompute(reload: false, why: "settings changed");
        }
    });

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        if (e.Cause != DocumentChangeCause.Edited)
        {
            _editTimer?.Dispose();
            _editTimer = null;
            Recompute(reload: false, why: e.Cause.ToString());
            return;
        }

        // Typing: reload once the edits pause, never on every keystroke (each load re-runs the page's scripts).
        _editTimer?.Dispose();
        _editTimer = _options.TimeProvider.CreateTimer(
            _ => _dispatcher.Post(() =>
            {
                if (!_disposed)
                {
                    Recompute(reload: false, why: "edited");
                }
            }),
            null,
            _options.EditDelay,
            Timeout.InfiniteTimeSpan);
    }

    /// <summary>Builds the state from the tab, the settings and the buffer; raises <see cref="StateChanged"/> if anything changed.</summary>
    /// <param name="reload">Load again even if nothing changed; an explicit request, so it loads the current text at any size.</param>
    /// <remarks>
    /// Size gate (folio-8gx.9): when only the text changed (typing, a change from disk, Revert), the rendered view is shown (not
    /// Raw) and the new text is above <c>largeFile.previewThresholdBytes</c>, the view is not reloaded. The state keeps its
    /// revision and served text and sets <see cref="HtmlViewState.LiveReloadPaused"/>, and <see cref="Notice"/> says so. The
    /// Markdown preview's rule (preview.ts) is the model: the limit is checked on every update and the view comes back by itself
    /// once the text is at or below it. A hidden view (Raw) costs nothing to keep current, so it is not gated.
    /// </remarks>
    private void Recompute(bool reload, string why)
    {
        HtmlViewState previous = State;
        string? path = _tab.FilePath;
        string? folder = path is null ? null : DocumentFolderHost.Normalize(Path.GetDirectoryName(path));
        string? host = folder is null ? null : UserContentHost.HostFor(folder);
        Uri? documentUri = host is null ? null : UserContentHost.DocumentUri(path);
        string? notice = path is null
            ? "Save this document to see it rendered: the rendered view loads it from its folder."
            : documentUri is null ? "This document's folder cannot be served to the rendered view." : null;
        bool scripts = _tab.HtmlScriptsEnabled(_context.Html.ScriptsEnabledByDefault);
        bool remote = _tab.HtmlRemoteAllowed(_context.Html.AllowRemoteContent);
        TextDocument current = _tab.Document;
        bool otherChanged = previous == HtmlViewState.Empty
            || !string.Equals(folder, previous.Folder, StringComparison.Ordinal) || documentUri != previous.DocumentUri
            || scripts != previous.ScriptsEnabled || remote != previous.RemoteAllowed || notice != previous.Notice;
        bool contentChanged;
        lock (_contentGate)
        {
            contentChanged = !string.Equals(current.Text, _served.Text, StringComparison.Ordinal);
        }

        if (contentChanged && !reload && !otherChanged && documentUri is not null && _tab.ViewMode != TabViewMode.Raw
            && Folio.ViewModels.Documents.OpenViewMode.ExceedsPreviewLimit(current.Text, PreviewThresholdBytes))
        {
            if (!previous.LiveReloadPaused)
            {
                _log.LogInformation("HTML view of {Title}: live reload paused ({Why}): the text is above the preview limit of {Limit} bytes",
                    _tab.Title, why, PreviewThresholdBytes);
                var paused = previous with { LiveReloadPaused = true };
                Volatile.Write(ref _state, paused);
                OnPropertyChanged(nameof(Notice));
                StateChanged?.Invoke(this, paused); // same revision: the view does not load
            }
            else
            {
                OnPropertyChanged(nameof(Notice)); // the limit may have changed
            }

            return;
        }

        if (contentChanged)
        {
            lock (_contentGate)
            {
                _served = current;
                _servedBytes = null;
            }
        }

        bool changed = reload || contentChanged || otherChanged;
        if (!changed)
        {
            return;
        }

        var next = new HtmlViewState(folder, host, documentUri, scripts, remote, ++_servedRevision, notice);
        Volatile.Write(ref _state, next);
        ResetServedFiles(); // the new page asks for its files again (folio-7kw.9)
        if (_blockedRemote != 0)
        {
            _blockedRemote = 0; // a new load counts its own refusals
            OnPropertyChanged(nameof(BlockedRemoteCount));
            OnPropertyChanged(nameof(RemoteBarText));
        }

        _log.LogDebug("HTML view of {Title}: revision {Revision} ({Why}; scripts {Scripts}, remote {Remote}{Resumed})", _tab.Title, next.Revision, why, scripts, remote,
            previous.LiveReloadPaused ? "; live reload resumed" : "");
        OnPropertyChanged(nameof(ScriptsDisabled));
        OnPropertyChanged(nameof(IsRemoteBarVisible));
        OnPropertyChanged(nameof(Notice));
        StateChanged?.Invoke(this, next);
    }
}
