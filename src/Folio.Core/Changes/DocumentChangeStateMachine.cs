using Folio.Core.Documents;
using Folio.Core.Watching;

namespace Folio.Core.Changes;

/// <summary>
/// What one open document does when its file changes on disk (SPEC 5.4, ARCHITECTURE 4.4, ADR 0343 to 0347). Pure and
/// deterministic: it reads the time from the injected <see cref="TimeProvider"/> and owns no timers; the host calls
/// <see cref="ProcessDue"/> at <see cref="NextDue"/>.
/// </summary>
/// <remarks>
/// <para>Inputs: monitor events (<see cref="OnFileChange"/>, with the content already decoded), buffer changes
/// (<see cref="OnBufferChanged"/>), the document being written or re-read by Folio itself (<see cref="OnSynced"/>), the
/// result of a reload the machine asked for (<see cref="OnReloadCompleted"/>), the user's answers to the notice
/// (<see cref="Reload"/>, <see cref="KeepMine"/>, <see cref="KeepOpenAsUnsaved"/>, <see cref="Dismiss"/>) and the tab's
/// <see cref="Changes.WatchMode"/> (<see cref="SetWatchMode"/>, ADR 0838). Each returns the effects the host must carry out, in order.</para>
/// <para>Rules:</para>
/// <list type="bullet">
/// <item>Content equal to the buffer (same text, encoding and editability): <see cref="DiskAdopted"/>, no notice, the buffer is clean.</item>
/// <item>Clean buffer, <see cref="WatchMode.Live"/>, content that can be edited (or a buffer that is read-only anyway): <see cref="ReloadRequested"/>,
/// at most one per <see cref="DocumentChangeOptions.MinReloadInterval"/>; content that arrives sooner replaces the waiting
/// content, so intermediate versions are skipped and the last one always lands.</item>
/// <item>Clean buffer otherwise: <see cref="ExternalChangeKind.ChangedOnDisk"/> notice.</item>
/// <item>Dirty or diverged buffer: never reloaded automatically; <see cref="ExternalChangeKind.Diverged"/> notice. A waiting
/// reload is abandoned the moment the buffer becomes dirty, and a reload that finds the buffer dirty when it is applied
/// reports <see cref="ReloadOutcome.BufferDirty"/> and becomes the same notice.</item>
/// <item>Same lines, different line endings or encoding: <see cref="ExternalChangeKind.LineEndingsOnly"/> instead of the two above
/// (a clean buffer in <see cref="WatchMode.Live"/> is simply reloaded).</item>
/// <item>Deleted: nothing for <see cref="DocumentChangeOptions.DeleteGracePeriod"/>; if the file reappears within it, that is a
/// modification. Otherwise a <see cref="ExternalChangeKind.Deleted"/> notice (with the new name if it was renamed away). A file
/// that reappears later is evaluated as a modification too and replaces the notice.</item>
/// <item>Unreadable, binary or too large: <see cref="ExternalChangeKind.Unreadable"/> notice.</item>
/// <item>A file that only grew (<see cref="DiskContent.Append"/>, ADR 0846) follows exactly these rules (a dirty buffer still gets
/// Diverged, Monitored still gets the notice); the append only lets the comparison and the host's reload skip the whole text.</item>
/// <item><see cref="WatchMode.Static"/>: file events are ignored (the host disposes the watch, so none should arrive); a notice
/// that was open when the tab became Static stays until the user answers it, and a deletion grace period already running
/// still ends in its notice.</item>
/// <item>A tab on hold (ADR 0872) runs in <see cref="WatchMode.Monitored"/>: the machine has no rule of its own for it, so a hold cannot
/// weaken one. <see cref="ChangesSeen"/> is what the hold's bar counts.</item>
/// </list>
/// <para>Not thread-safe: the host calls it from one thread (the UI thread in Folio).</para>
/// </remarks>
public sealed class DocumentChangeStateMachine
{
    /// <summary>The notice's extra sentence when an explicit Reload found edits made after the user chose it (ADR 0511).</summary>
    public const string ExplicitReloadOvertakenDetail =
        "Not reloaded: the document changed after you chose Reload. Your latest edits are kept; choose Reload again to discard them.";

    private readonly DocumentChangeOptions _options;
    private readonly TimeProvider _time;
    private WatchMode _mode;
    private bool _diverged;
    private bool _detached;
    private DiskContent? _pending;
    private DiskContent? _inFlight;
    private bool _inFlightExplicit;
    private bool _inFlightSuperseded;
    private DateTimeOffset? _lastReloadAt;
    private DateTimeOffset? _reloadDueAt;
    private DateTimeOffset? _graceDueAt;
    private string? _renamedTo;
    private int _retries;
    private int _seenByInFlight; // the part of ChangesSeen the running reload brings into the buffer

    /// <summary>Creates the machine for one document.</summary>
    /// <param name="path">The watched path (for messages and diagnostics).</param>
    /// <param name="knownSha256">The hash of the content the buffer was loaded from, if known.</param>
    /// <param name="mode">The tab's watch mode (ADR 0838).</param>
    /// <param name="diverged">Start diverged: the buffer is known to differ from the file (a restored tab whose file changed while Folio was closed, ADR 0100).</param>
    /// <param name="time">The clock; null for <see cref="TimeProvider.System"/>.</param>
    /// <param name="options">Timing; null for the defaults.</param>
    public DocumentChangeStateMachine(
        string path,
        string? knownSha256,
        WatchMode mode,
        bool diverged = false,
        TimeProvider? time = null,
        DocumentChangeOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown watch mode.");
        }

        _options = options ?? new DocumentChangeOptions();
        _options.Validate();
        _time = time ?? TimeProvider.System;
        Path = path;
        LastSeenSha256 = knownSha256;
        _mode = mode;
        _diverged = diverged;
    }

    /// <summary>The watched path.</summary>
    public string Path { get; }

    /// <summary>The notice to show, or null.</summary>
    public ExternalChangeNotice? Notice { get; private set; }

    /// <summary>True when a notice is waiting: background tabs show a marker (SPEC 5.4).</summary>
    public bool IsMarked => Notice is not null;

    /// <summary>The user chose Keep mine (or the tab was restored over a changed file): the buffer knowingly differs from the file.</summary>
    public bool IsDiverged => _diverged;

    /// <summary>The user kept a deleted file's tab open as unsaved text.</summary>
    public bool IsDetached => _detached;

    /// <summary>
    /// True while saving would write over something on disk the user has not acknowledged, so Save must ask first and
    /// autosave must not write (SPEC 5.4 "saving then asks to overwrite"): the buffer is diverged, a change or deletion
    /// notice is waiting (also one whose content could not be read, ADR 0853), or a deletion is inside its grace period (an autosave would otherwise recreate the file).
    /// </summary>
    public bool RequiresOverwriteConfirmation =>
        _diverged
        || _graceDueAt is not null
        || Notice?.Kind is ExternalChangeKind.ChangedOnDisk or ExternalChangeKind.Diverged or ExternalChangeKind.LineEndingsOnly
            or ExternalChangeKind.Deleted or ExternalChangeKind.Unreadable;

    /// <summary>
    /// The host learned that the buffer differs from the file in a way the machine did not see (a restored tab whose file
    /// changed while Folio was closed, ADR 0100): from now on it is treated like Keep mine.
    /// </summary>
    public void MarkDiverged() => _diverged = true;

    /// <summary>True while a reload the machine asked for has not been reported back.</summary>
    public bool IsReloadInFlight => _inFlight is not null;

    /// <summary>The hash of the newest content the machine has seen (or was created with): re-watch the file with it.</summary>
    public string? LastSeenSha256 { get; private set; }

    /// <summary>
    /// How many times the file was seen with other content than the time before, since the buffer last matched it or the user
    /// answered a notice about it; 0 when nothing newer is known. A lower bound of the writes: the monitor joins writes that follow
    /// each other quickly, so say "at least" when showing it (ADR 0872).
    /// </summary>
    public int ChangesSeen { get; private set; }

    /// <summary>How many reloads the machine has asked for (diagnostics and tests).</summary>
    public int ReloadsRequested { get; private set; }

    /// <summary>The tab's watch mode (ADR 0838).</summary>
    public WatchMode WatchMode => _mode;

    /// <summary>
    /// True while a <see cref="WatchMode.Monitored"/> tab has an unanswered notice that a different version is on disk (changed,
    /// diverged, or line endings only): the tab's "newer version on disk" dot (ADR 0838, owner decision q48). Cleared by Reload,
    /// Keep mine, or the file returning to what the tab shows.
    /// </summary>
    public bool HasNewerVersionOnDisk =>
        _mode == WatchMode.Monitored
        && Notice?.Kind is ExternalChangeKind.ChangedOnDisk or ExternalChangeKind.Diverged or ExternalChangeKind.LineEndingsOnly;

    /// <summary>When <see cref="ProcessDue"/> must next run, or null when nothing is scheduled.</summary>
    public DateTimeOffset? NextDue => (_graceDueAt, _reloadDueAt) switch
    {
        (null, var r) => r,
        (var g, null) => g,
        (var g, var r) => g < r ? g : r,
    };

    /// <summary>
    /// A monitor event for this file. <paramref name="content"/> is the decoded <see cref="FileChange.Content"/>, required for
    /// <see cref="FileChangeKind.Changed"/> and <see cref="FileChangeKind.Reappeared"/>.
    /// </summary>
    public IReadOnlyList<DocumentChangeEffect> OnFileChange(FileChange change, DiskContent? content, BufferState buffer)
    {
        ArgumentNullException.ThrowIfNull(change);
        var effects = new List<DocumentChangeEffect>();
        if (_mode == WatchMode.Static)
        {
            // Static reads and reports nothing (ADR 0838). An event that was already queued when the watch was disposed is
            // dropped without touching LastSeenSha256, so a later Save still compares against what the tab was based on.
            return effects;
        }

        DateTimeOffset now = _time.GetUtcNow();
        switch (change.Kind)
        {
            case FileChangeKind.Changed:
            case FileChangeKind.Reappeared:
                if (content is null)
                {
                    throw new ArgumentException($"A {change.Kind} event needs its decoded content.", nameof(content));
                }

                // Within the grace period a reappearance is a modification (atomic save); later it still replaces the
                // deleted notice with what the file holds now.
                _graceDueAt = null;
                _renamedTo = null;
                _detached = false;
                if (!string.Equals(LastSeenSha256, content.Disk.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    ChangesSeen++; // the same content again (a file that came back unchanged) is no news
                }

                LastSeenSha256 = content.Disk.Sha256;
                if (Notice?.Kind == ExternalChangeKind.Deleted)
                {
                    SetNotice(null, effects);
                }

                if (_inFlight is not null)
                {
                    // Evaluated against the buffer once the running reload has been reported.
                    _pending = content;
                    _reloadDueAt = null;
                    break;
                }

                Evaluate(content, buffer, effects, now);
                break;

            case FileChangeKind.Deleted:
                _pending = null;
                _reloadDueAt = null;
                _renamedTo = change.RenamedTo;
                _graceDueAt ??= now + _options.DeleteGracePeriod;
                break;

            case FileChangeKind.Unreadable:
                if (Notice is null)
                {
                    SetNotice(
                        new ExternalChangeNotice(
                            ExternalChangeKind.Unreadable,
                            ExternalChangeActions.Dismiss,
                            null,
                            change.Error is { Length: > 0 } error ? $"The file changed but could not be read: {error}" : "The file changed but could not be read.",
                            null,
                            change.ObservedAtUtc),
                        effects);
                }

                break;
        }

        return effects;
    }

    /// <summary>The buffer changed (typing, undo, encoding or line-ending commands).</summary>
    public IReadOnlyList<DocumentChangeEffect> OnBufferChanged(BufferState buffer)
    {
        var effects = new List<DocumentChangeEffect>();
        if (_inFlight is not null)
        {
            return effects; // The completion report re-evaluates against the buffer it then sees.
        }

        DateTimeOffset now = _time.GetUtcNow();
        if (_pending is { } pending)
        {
            Evaluate(pending, buffer, effects, now);
        }
        else if (Notice is { Disk: { } disk, Kind: ExternalChangeKind.ChangedOnDisk or ExternalChangeKind.Diverged or ExternalChangeKind.LineEndingsOnly })
        {
            Evaluate(disk, buffer, effects, now);
        }

        return effects;
    }

    /// <summary>
    /// Folio wrote the buffer to the file (save) or re-read the file itself (revert, reopen with encoding): buffer and file
    /// agree at <paramref name="disk"/>. Clears every notice and the diverged state.
    /// </summary>
    public IReadOnlyList<DocumentChangeEffect> OnSynced(DiskState disk)
    {
        ArgumentNullException.ThrowIfNull(disk);
        var effects = new List<DocumentChangeEffect>();
        LastSeenSha256 = disk.Sha256;
        _pending = null;
        _reloadDueAt = null;
        _graceDueAt = null;
        _renamedTo = null;
        _diverged = false;
        _detached = false;
        _retries = 0;
        ChangesSeen = 0;
        _seenByInFlight = 0;
        _inFlightSuperseded = _inFlight is not null; // a reload still running carries content older than this sync
        SetNotice(null, effects);
        return effects;
    }

    /// <summary>Reports how the reload asked for by the last <see cref="ReloadRequested"/> ended.</summary>
    public IReadOnlyList<DocumentChangeEffect> OnReloadCompleted(ReloadOutcome outcome, BufferState buffer)
    {
        var effects = new List<DocumentChangeEffect>();
        if (_inFlight is not { } content)
        {
            return effects;
        }

        bool wasExplicit = _inFlightExplicit;
        _inFlight = null;
        _inFlightExplicit = false;
        bool superseded = _inFlightSuperseded;
        _inFlightSuperseded = false;
        DateTimeOffset now = _time.GetUtcNow();
        if (superseded && outcome != ReloadOutcome.Applied)
        {
            // Folio saved or re-read the file meanwhile: what the reload carried is no longer on disk, so neither retry nor report it.
            _retries = 0;
            if (_pending is { } newer)
            {
                Evaluate(newer, buffer, effects, now);
            }

            return effects;
        }

        switch (outcome)
        {
            case ReloadOutcome.Applied:
                _retries = 0;
                ChangesSeen = Math.Max(0, ChangesSeen - _seenByInFlight); // what arrived while it ran is still waiting
                _diverged = false;
                _detached = false;
                if (Notice?.Kind != ExternalChangeKind.Deleted)
                {
                    SetNotice(null, effects); // A deletion seen while the reload ran stays reported.
                }

                if (_pending is { } next)
                {
                    Evaluate(next, buffer, effects, now);
                }

                break;

            case ReloadOutcome.BufferDirty:
                _retries = 0;
                // An explicit Reload that found edits made after the user confirmed it keeps them and says so (ADR 0511).
                Evaluate(_pending ?? content, buffer, effects, now, wasExplicit ? ExplicitReloadOvertakenDetail : null);
                break;

            default:
                DiskContent retry = _pending ?? content;
                if (wasExplicit)
                {
                    // The user asked; evaluate again (normally the notice comes back) rather than retrying behind their back.
                    _pending = null;
                    Evaluate(retry, buffer, effects, now);
                    break;
                }

                _retries++;
                if (_retries > _options.MaxReloadRetries)
                {
                    _retries = 0;
                    _pending = null;
                    _reloadDueAt = null;
                    SetNotice(NoticeFor(retry, buffer, now, clean: true, detail: "Folio could not reload it automatically."), effects);
                    break;
                }

                _pending = retry;
                _reloadDueAt = now + _options.MinReloadInterval;
                break;
        }

        return effects;
    }

    /// <summary>Runs what is due: the end of a deletion's grace period, a rate-limited reload.</summary>
    public IReadOnlyList<DocumentChangeEffect> ProcessDue(BufferState buffer)
    {
        var effects = new List<DocumentChangeEffect>();
        DateTimeOffset now = _time.GetUtcNow();
        if (_graceDueAt is { } grace && grace <= now)
        {
            _graceDueAt = null;
            string name = System.IO.Path.GetFileName(Path);
            SetNotice(
                new ExternalChangeNotice(
                    ExternalChangeKind.Deleted,
                    (buffer.Document.IsText ? ExternalChangeActions.KeepOpenAsUnsaved : 0) | ExternalChangeActions.Close, // a picture cannot be saved (ADR 0875)
                    null,
                    _renamedTo is { } to ? $"\"{name}\" was renamed to \"{System.IO.Path.GetFileName(to)}\"." : $"\"{name}\" was deleted.",
                    _renamedTo,
                    now),
                effects);
            _renamedTo = null;
        }

        if (_reloadDueAt is { } due && due <= now)
        {
            _reloadDueAt = null;
            if (_pending is { } pending && _inFlight is null)
            {
                Evaluate(pending, buffer, effects, now);
            }
        }

        return effects;
    }

    /// <summary>The user chose Reload on the notice (after confirming, if the buffer had edits). Ignored when the notice offers no reload.</summary>
    public IReadOnlyList<DocumentChangeEffect> Reload()
    {
        var effects = new List<DocumentChangeEffect>();
        if (Notice is not { Disk: { IsText: true } content } notice || !notice.Allows(ExternalChangeActions.Reload) || _inFlight is not null)
        {
            return effects;
        }

        SetNotice(null, effects);
        _pending = null;
        _reloadDueAt = null;
        StartReload(content, explicitReload: true, _time.GetUtcNow(), effects);
        return effects;
    }

    /// <summary>The user chose Keep mine: the notice goes away and the buffer is diverged until it is saved (which asks) or reloaded.</summary>
    public IReadOnlyList<DocumentChangeEffect> KeepMine()
    {
        var effects = new List<DocumentChangeEffect>();
        if (Notice is { } notice && notice.Allows(ExternalChangeActions.KeepMine))
        {
            _diverged = true;
            ChangesSeen = 0;
            _pending = null;
            _reloadDueAt = null;
            SetNotice(null, effects);
        }

        return effects;
    }

    /// <summary>The user chose Keep open as unsaved on a deleted file's notice.</summary>
    public IReadOnlyList<DocumentChangeEffect> KeepOpenAsUnsaved()
    {
        var effects = new List<DocumentChangeEffect>();
        if (Notice is { } notice && notice.Allows(ExternalChangeActions.KeepOpenAsUnsaved))
        {
            _detached = true;
            ChangesSeen = 0;
            SetNotice(null, effects);
        }

        return effects;
    }

    /// <summary>The user dismissed an unreadable-file notice. When the content on disk is known to differ (binary, too large), the buffer becomes diverged.</summary>
    public IReadOnlyList<DocumentChangeEffect> Dismiss()
    {
        var effects = new List<DocumentChangeEffect>();
        if (Notice is { } notice && notice.Allows(ExternalChangeActions.Dismiss))
        {
            if (notice.Disk is not null)
            {
                _diverged = true;
            }

            ChangesSeen = 0;
            SetNotice(null, effects);
        }

        return effects;
    }

    /// <summary>
    /// The tab's watch mode changed (ADR 0838); it takes effect at once:
    /// <list type="bullet">
    /// <item>A change seen but not yet applied (a rate-limited automatic reload) is evaluated under the new mode: leaving
    /// <see cref="WatchMode.Live"/> turns it into the notice instead of reloading.</item>
    /// <item>Becoming <see cref="WatchMode.Live"/> reloads a clean buffer that has a "changed on disk" notice.</item>
    /// <item>Becoming <see cref="WatchMode.Static"/> keeps an open notice; nothing new arrives (the host disposes the watch).</item>
    /// <item>Leaving <see cref="WatchMode.Static"/>: the host watches again with <see cref="LastSeenSha256"/>, so a change made
    /// meanwhile is reported at once and handled by the new mode.</item>
    /// </list>
    /// A reload already running finishes; what arrives after it is evaluated under the new mode.
    /// </summary>
    public IReadOnlyList<DocumentChangeEffect> SetWatchMode(WatchMode mode, BufferState buffer)
    {
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown watch mode.");
        }

        var effects = new List<DocumentChangeEffect>();
        if (_mode == mode)
        {
            return effects;
        }

        _mode = mode;
        if (_inFlight is null)
        {
            DateTimeOffset now = _time.GetUtcNow();
            if (_pending is { } pending)
            {
                Evaluate(pending, buffer, effects, now);
            }
            else if (mode == WatchMode.Live && Notice is { Disk: { } disk, Kind: ExternalChangeKind.ChangedOnDisk or ExternalChangeKind.LineEndingsOnly })
            {
                Evaluate(disk, buffer, effects, now);
            }
        }

        return effects;
    }

    private void Evaluate(DiskContent content, BufferState buffer, List<DocumentChangeEffect> effects, DateTimeOffset now, string? noticeDetail = null)
    {
        if (content.Document is not { } disk)
        {
            _pending = null;
            _reloadDueAt = null;
            string reason = content.Status == DocumentLoadStatus.Binary
                ? "The file on disk no longer looks like text, so it was not reloaded."
                : "The file on disk is too large to load, so it was not reloaded.";
            SetNotice(new ExternalChangeNotice(ExternalChangeKind.Unreadable, ExternalChangeActions.Dismiss, content, reason, null, now), effects);
            return;
        }

        // An append to this very buffer answers without comparing the whole text (ADR 0846).
        DiskComparisonResult comparison = DiskComparison.Compare(buffer.Document, content);
        if (comparison == DiskComparisonResult.Same)
        {
            _pending = null;
            _reloadDueAt = null;
            _diverged = false;
            _detached = false;
            _retries = 0;
            ChangesSeen = 0;
            SetNotice(null, effects);
            effects.Add(new DiskAdopted(content));
            return;
        }

        bool clean = !buffer.IsDirty && !_diverged && !_detached;
        bool editable = !disk.IsReadOnly || buffer.Document.IsReadOnly;
        bool live = _mode == WatchMode.Live;
        if (clean && live && editable)
        {
            SetNotice(null, effects);
            _pending = content;
            if (_lastReloadAt is { } last && now < last + _options.MinReloadInterval)
            {
                _reloadDueAt = last + _options.MinReloadInterval;
                return;
            }

            _pending = null;
            _reloadDueAt = null;
            StartReload(content, explicitReload: false, now, effects);
            return;
        }

        _pending = null;
        _reloadDueAt = null;
        string? detail = noticeDetail ?? (clean && live && !editable
            ? "The new content contains bytes Folio cannot keep, so reloading would open it read-only."
            : null);
        SetNotice(NoticeFor(content, buffer, now, clean, detail), effects);
    }

    private static ExternalChangeNotice NoticeFor(DiskContent content, BufferState buffer, DateTimeOffset now, bool clean, string? detail)
    {
        TextDocument disk = content.Document!;
        if (DiskComparison.Compare(buffer.Document, content) == DiskComparisonResult.LineEndingsOrEncodingOnly)
        {
            return new ExternalChangeNotice(
                ExternalChangeKind.LineEndingsOnly,
                ExternalChangeActions.Reload | ExternalChangeActions.KeepMine,
                content,
                DiskComparison.DescribeSameLines(buffer.Document, disk),
                null,
                now);
        }

        return new ExternalChangeNotice(
            clean ? ExternalChangeKind.ChangedOnDisk : ExternalChangeKind.Diverged,
            ExternalChangeActions.Reload | ExternalChangeActions.KeepMine | (disk.IsText && buffer.Document.IsText ? ExternalChangeActions.ShowChanges : 0),
            content,
            detail,
            null,
            now);
    }

    private void StartReload(DiskContent content, bool explicitReload, DateTimeOffset now, List<DocumentChangeEffect> effects)
    {
        _inFlight = content;
        _inFlightExplicit = explicitReload;
        _seenByInFlight = ChangesSeen;
        _lastReloadAt = now;
        ReloadsRequested++;
        effects.Add(new ReloadRequested(content, explicitReload));
    }

    private void SetNotice(ExternalChangeNotice? notice, List<DocumentChangeEffect> effects)
    {
        if (notice is null ? Notice is null : notice.SameAs(Notice))
        {
            return;
        }

        Notice = notice;
        effects.Add(new NoticeChanged(notice));
    }
}
