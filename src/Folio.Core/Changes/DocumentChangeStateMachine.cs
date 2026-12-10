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
/// (<see cref="Reload"/>, <see cref="KeepMine"/>, <see cref="KeepOpenAsUnsaved"/>, <see cref="Dismiss"/>) and the
/// "Auto-reload when clean" setting (<see cref="SetAutoReload"/>). Each returns the effects the host must carry out, in order.</para>
/// <para>Rules:</para>
/// <list type="bullet">
/// <item>Content equal to the buffer (same text, encoding and editability): <see cref="DiskAdopted"/>, no notice, the buffer is clean.</item>
/// <item>Clean buffer, auto-reload on, content that can be edited (or a buffer that is read-only anyway): <see cref="ReloadRequested"/>,
/// at most one per <see cref="DocumentChangeOptions.MinReloadInterval"/>; content that arrives sooner replaces the waiting
/// content, so intermediate versions are skipped and the last one always lands.</item>
/// <item>Clean buffer otherwise: <see cref="ExternalChangeKind.ChangedOnDisk"/> notice.</item>
/// <item>Dirty or diverged buffer: never reloaded automatically; <see cref="ExternalChangeKind.Diverged"/> notice. A waiting
/// reload is abandoned the moment the buffer becomes dirty, and a reload that finds the buffer dirty when it is applied
/// reports <see cref="ReloadOutcome.BufferDirty"/> and becomes the same notice.</item>
/// <item>Same lines, different line endings or encoding: <see cref="ExternalChangeKind.LineEndingsOnly"/> instead of the two above
/// (a clean buffer with auto-reload on is simply reloaded).</item>
/// <item>Deleted: nothing for <see cref="DocumentChangeOptions.DeleteGracePeriod"/>; if the file reappears within it, that is a
/// modification. Otherwise a <see cref="ExternalChangeKind.Deleted"/> notice (with the new name if it was renamed away). A file
/// that reappears later is evaluated as a modification too and replaces the notice.</item>
/// <item>Unreadable, binary or too large: <see cref="ExternalChangeKind.Unreadable"/> notice.</item>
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
    private bool _autoReload;
    private bool _diverged;
    private bool _detached;
    private DiskContent? _pending;
    private DiskContent? _inFlight;
    private bool _inFlightExplicit;
    private DateTimeOffset? _lastReloadAt;
    private DateTimeOffset? _reloadDueAt;
    private DateTimeOffset? _graceDueAt;
    private string? _renamedTo;
    private int _retries;

    /// <summary>Creates the machine for one document.</summary>
    /// <param name="path">The watched path (for messages and diagnostics).</param>
    /// <param name="knownSha256">The hash of the content the buffer was loaded from, if known.</param>
    /// <param name="autoReload">The "Auto-reload when clean" setting.</param>
    /// <param name="diverged">Start diverged: the buffer is known to differ from the file (a restored tab whose file changed while Folio was closed, ADR 0100).</param>
    /// <param name="time">The clock; null for <see cref="TimeProvider.System"/>.</param>
    /// <param name="options">Timing; null for the defaults.</param>
    public DocumentChangeStateMachine(
        string path,
        string? knownSha256,
        bool autoReload,
        bool diverged = false,
        TimeProvider? time = null,
        DocumentChangeOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _options = options ?? new DocumentChangeOptions();
        _options.Validate();
        _time = time ?? TimeProvider.System;
        Path = path;
        LastSeenSha256 = knownSha256;
        _autoReload = autoReload;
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
    /// notice is waiting, or a deletion is inside its grace period (an autosave would otherwise recreate the file).
    /// </summary>
    public bool RequiresOverwriteConfirmation =>
        _diverged
        || _graceDueAt is not null
        || Notice?.Kind is ExternalChangeKind.ChangedOnDisk or ExternalChangeKind.Diverged or ExternalChangeKind.LineEndingsOnly or ExternalChangeKind.Deleted
        || (Notice?.Kind == ExternalChangeKind.Unreadable && Notice.Disk is not null);

    /// <summary>
    /// The host learned that the buffer differs from the file in a way the machine did not see (a restored tab whose file
    /// changed while Folio was closed, ADR 0100): from now on it is treated like Keep mine.
    /// </summary>
    public void MarkDiverged() => _diverged = true;

    /// <summary>True while a reload the machine asked for has not been reported back.</summary>
    public bool IsReloadInFlight => _inFlight is not null;

    /// <summary>The hash of the newest content the machine has seen (or was created with): re-watch the file with it.</summary>
    public string? LastSeenSha256 { get; private set; }

    /// <summary>How many reloads the machine has asked for (diagnostics and tests).</summary>
    public int ReloadsRequested { get; private set; }

    /// <summary>The "Auto-reload when clean" setting.</summary>
    public bool AutoReload => _autoReload;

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
        DateTimeOffset now = _time.GetUtcNow();
        switch (outcome)
        {
            case ReloadOutcome.Applied:
                _retries = 0;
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
                    ExternalChangeActions.KeepOpenAsUnsaved | ExternalChangeActions.Close,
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

            SetNotice(null, effects);
        }

        return effects;
    }

    /// <summary>The "Auto-reload when clean" setting changed. Turning it on reloads a clean buffer that has a "changed on disk" notice.</summary>
    public IReadOnlyList<DocumentChangeEffect> SetAutoReload(bool autoReload, BufferState buffer)
    {
        var effects = new List<DocumentChangeEffect>();
        if (_autoReload == autoReload)
        {
            return effects;
        }

        _autoReload = autoReload;
        if (_inFlight is null)
        {
            DateTimeOffset now = _time.GetUtcNow();
            if (_pending is { } pending)
            {
                Evaluate(pending, buffer, effects, now);
            }
            else if (autoReload && Notice is { Disk: { } disk, Kind: ExternalChangeKind.ChangedOnDisk or ExternalChangeKind.LineEndingsOnly })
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

        DiskComparisonResult comparison = DiskComparison.Compare(buffer.Document, disk);
        if (comparison == DiskComparisonResult.Same)
        {
            _pending = null;
            _reloadDueAt = null;
            _diverged = false;
            _detached = false;
            _retries = 0;
            SetNotice(null, effects);
            effects.Add(new DiskAdopted(content));
            return;
        }

        bool clean = !buffer.IsDirty && !_diverged && !_detached;
        bool editable = !disk.IsReadOnly || buffer.Document.IsReadOnly;
        if (clean && _autoReload && editable)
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
        string? detail = noticeDetail ?? (clean && _autoReload && !editable
            ? "The new content contains bytes Folio cannot keep, so reloading would open it read-only."
            : null);
        SetNotice(NoticeFor(content, buffer, now, clean, detail), effects);
    }

    private static ExternalChangeNotice NoticeFor(DiskContent content, BufferState buffer, DateTimeOffset now, bool clean, string? detail)
    {
        TextDocument disk = content.Document!;
        if (DiskComparison.Compare(buffer.Document, disk) == DiskComparisonResult.LineEndingsOrEncodingOnly)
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
            ExternalChangeActions.Reload | ExternalChangeActions.ShowChanges | ExternalChangeActions.KeepMine,
            content,
            detail,
            null,
            now);
    }

    private void StartReload(DiskContent content, bool explicitReload, DateTimeOffset now, List<DocumentChangeEffect> effects)
    {
        _inFlight = content;
        _inFlightExplicit = explicitReload;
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
