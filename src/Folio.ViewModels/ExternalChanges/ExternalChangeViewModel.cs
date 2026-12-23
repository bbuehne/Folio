using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Logging;
using Folio.Core.Watching;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;

namespace Folio.ViewModels.ExternalChanges;

/// <summary>
/// One tab's view of its file changing on disk (SPEC 5.4, ADR 0343 to 0348): the notice the banner shows (folio-e33.5), its
/// actions, the background-tab marker, and the glue between the tab, its <see cref="DocumentChangeStateMachine"/>, the
/// change monitor and the editor page. Lives as long as the tab (<see cref="DocumentTabViewModel.ExternalChange"/>); it is
/// active while <see cref="ExternalChangeService"/> tracks the tab.
/// </summary>
/// <remarks>Everything runs on the UI thread.</remarks>
public sealed partial class ExternalChangeViewModel : ObservableObject
{
    private readonly DocumentTabViewModel _tab;
    private readonly AsyncRelayCommand _reloadCommand;
    private readonly AsyncRelayCommand _showChangesCommand;
    private readonly RelayCommand _keepMineCommand;
    private readonly RelayCommand _keepOpenAsUnsavedCommand;
    private readonly AsyncRelayCommand _closeCommand;
    private readonly RelayCommand _dismissCommand;
    private readonly RelayCommand _resumeCommand;
    private ExternalChangeService? _service;
    private DocumentChangeStateMachine? _machine;
    private IDisposable? _watch;
    private string? _watchedPath;
    private ITimer? _watchRetry;
    private bool _placeSilent;  // the drive or share of the file does not answer
    private int _failedWatches; // in a row; 0 while watched or not meant to be
    private ITimer? _timer;
    private int _timerVersion;
    private bool _syncingFlag;
    private ExternalChangeNotice? _notice;
    private TextDocument? _confirmedReloadBase;
    private DateTimeOffset? _lastSyncAt;

    internal ExternalChangeViewModel(DocumentTabViewModel tab)
    {
        _tab = tab;
        _reloadCommand = new AsyncRelayCommand(ReloadAsync, () => Allows(ExternalChangeActions.Reload));
        _showChangesCommand = new AsyncRelayCommand(ShowChangesAsync, () => Allows(ExternalChangeActions.ShowChanges));
        _keepMineCommand = new RelayCommand(KeepMine, () => Allows(ExternalChangeActions.KeepMine));
        _keepOpenAsUnsavedCommand = new RelayCommand(KeepOpenAsUnsaved, () => Allows(ExternalChangeActions.KeepOpenAsUnsaved));
        _closeCommand = new AsyncRelayCommand(CloseAsync, () => Allows(ExternalChangeActions.Close));
        _resumeCommand = new RelayCommand(() => tab.SetHold(false));
        _dismissCommand = new RelayCommand(Dismiss, () => Allows(ExternalChangeActions.Dismiss));
    }

    /// <summary>Raised after <see cref="Notice"/> changed (also announced through <see cref="INotifyPropertyChanged"/>).</summary>
    public event EventHandler? NoticeChanged;

    /// <summary>
    /// Raised when the bar should be read out: a new notice, or the start of a hold. While on hold only a notice of another kind than
    /// the one shown is news, so a file that is written again and again is announced once (ADR 0872).
    /// </summary>
    public event EventHandler? AnnouncementDue;

    /// <summary>The notice to show, or null. A new instance replaces the previous one.</summary>
    public ExternalChangeNotice? Notice => _notice;

    /// <summary>True when a notice is waiting.</summary>
    public bool HasNotice => _notice is not null;

    /// <summary>The tab is on hold (<see cref="DocumentTabViewModel.IsOnHold"/>, ADR 0872).</summary>
    public bool IsOnHold => _tab.IsOnHold;

    /// <summary>The bar is shown: a notice is waiting, or the tab is on hold (then from the start, so no bar appears while reading).</summary>
    public bool ShowsBar => _notice is not null || _tab.IsOnHold;

    /// <summary>
    /// The marker for a background tab (SPEC 5.4 "background tabs get a marker"): a notice is waiting. The banner shows the
    /// notice on the active tab; the tab strip shows this marker on the others.
    /// </summary>
    public bool IsMarked => _notice is not null;

    /// <summary>
    /// The user's version is kept over a file that changed on disk and no notice says so any more (after Keep mine): the tab's
    /// "Differs from disk" marker. Also after an undo past another program's change (q68, ADR 0853): autosave waits then, and this says why. While a notice is pending its own marker (<see cref="IsMarked"/>) already says it (folio-ojg).
    /// </summary>
    public bool ShowsDiffersFromDisk => (_tab.IsExternallyChanged || _tab.UndidOutsideChange) && _notice is null;

    /// <summary>The notice's kind, or null.</summary>
    public ExternalChangeKind? Kind => _notice?.Kind;

    /// <summary>The banner's sentence for the notice or the hold, or null.</summary>
    public string? Message => _notice is not null ? MessageFor(_notice) : _tab.IsOnHold ? HoldMessage : null;

    /// <summary>The banner's second sentence (what differs, why it cannot be read), or null.</summary>
    public string? Detail => _notice?.Kind == ExternalChangeKind.Deleted ? null : _notice?.Detail;

    /// <summary>The user kept their version over a changed file: the next save asks before it overwrites (SPEC 5.4).</summary>
    public bool IsDiverged => _machine?.IsDiverged ?? false;

    /// <summary>True while the tab's file is watched (never in <see cref="WatchMode.Static"/>).</summary>
    public bool IsWatching => _watch is not null;

    /// <summary>
    /// Why changes of the tab's file cannot be watched although its mode asks for it, as a sentence, or null (folio-yzu.4). The tab
    /// then does not claim to be Live or Monitored (<see cref="DocumentTabViewModel.WatchModeLabel"/>). Null in
    /// <see cref="WatchMode.Static"/>, which does not watch on purpose.
    /// </summary>
    public string? WatchProblem
    {
        get
        {
            if (_service is not { } service || _tab.FilePath is null || _tab.WatchMode == WatchMode.Static)
            {
                return null;
            }

            return service.WatchingStopped switch
            {
                MonitorState.Restarting => "Folio cannot watch files for changes right now. It keeps trying.",
                MonitorState.Ended => "Folio cannot watch files for changes any more. Restart Folio to watch them again.",
                _ when _placeSilent => "Folio cannot watch this file for changes right now: the drive or network share it is on does not answer. It keeps trying.",
                _ => _failedWatches > 0 ? "Folio cannot watch this file for changes right now. It keeps trying." : null,
            };
        }
    }

    /// <summary>
    /// The tab's "newer version on disk" dot (ADR 0838, owner decision q48): true while the tab is <see cref="WatchMode.Monitored"/>
    /// and its notice that the file changed on disk is unanswered. Cleared by Reload, Keep mine, or the file returning to what the
    /// tab shows; false in the other modes.
    /// </summary>
    public bool HasNewerVersionOnDisk => _machine?.HasNewerVersionOnDisk ?? false;

    /// <summary>
    /// The tab's info glyph ("Changed on disk"): a notice is waiting (<see cref="IsMarked"/>) and the Monitored dot
    /// (<see cref="HasNewerVersionOnDisk"/>) does not already say it. A Monitored tab with a newer version shows only the dot (owner,
    /// 2026-12-18); deleted or unreadable files, and every notice in the other modes, keep the glyph.
    /// </summary>
    public bool ShowsChangedOnDiskMarker => IsMarked && !HasNewerVersionOnDisk;

    /// <summary>True while the tab's <see cref="DocumentTabViewModel.WatchMode"/> differs from the default for new tabs (the tab's small mode icon, q49).</summary>
    public bool WatchModeDiffersFromDefault => _service is { } service && _tab.WatchMode != service.DefaultWatchMode;

    /// <summary>Loads the content on disk. With unsaved edits it asks first (they are discarded).</summary>
    public IAsyncRelayCommand ReloadCommand => _reloadCommand;

    /// <summary>Opens the diff view: the content on disk against the buffer (ADR 0350).</summary>
    public IAsyncRelayCommand ShowChangesCommand => _showChangesCommand;

    /// <summary>Keeps the buffer; the next save asks before it overwrites the file.</summary>
    public IRelayCommand KeepMineCommand => _keepMineCommand;

    /// <summary>Keeps a deleted file's tab open; its text becomes unsaved changes.</summary>
    public IRelayCommand KeepOpenAsUnsavedCommand => _keepOpenAsUnsavedCommand;

    /// <summary>Closes the tab of a deleted file (asks first when it has unsaved edits).</summary>
    public IAsyncRelayCommand CloseCommand => _closeCommand;

    /// <summary>"Resume updates": ends the hold (ADR 0872); without unsaved edits the newest version is loaded.</summary>
    public IRelayCommand ResumeCommand => _resumeCommand;

    /// <summary>Hides an "unreadable" notice.</summary>
    public IRelayCommand DismissCommand => _dismissCommand;

    /// <summary>The state machine while the file is (or was) watched; tests read it.</summary>
    internal DocumentChangeStateMachine? Machine => _machine;

    private string HoldMessage => "Updates are on hold. " + (
        WatchProblem ?? (IsDiverged || (_machine?.IsDetached ?? false) || _tab.IsExternallyChanged
            ? $"Your text differs from \"{_tab.Title}\" on disk."
            : $"No newer version of \"{_tab.Title}\" is waiting."));

    private BufferState Buffer => new(_tab.Document, _tab.IsDirty);

    /// <summary>
    /// The document a change of the file may be an append to (ADR 0846), for decoding only the added bytes: the tab's text while it
    /// is <see cref="WatchMode.Live"/> (not on hold), unedited, not diverged or detached, editable and read from a file. Null otherwise, and the
    /// whole file is decoded as before. Read on the UI thread; the snapshot itself is immutable.
    /// </summary>
    internal TextDocument? AppendBase =>
        _machine is { IsDiverged: false, IsDetached: false }
        && _tab.EffectiveWatchMode == WatchMode.Live // on hold many writes start with the same shown text without containing each other: history must keep each (ADR 0872)
        && !_tab.IsDirty
        && _tab.Document is { IsReadOnly: false, Disk: not null } document
            ? document
            : null;

    /// <summary>Starts following the tab: watches its file (if it has one) and listens to its changes.</summary>
    internal void Attach(ExternalChangeService service)
    {
        if (_service is not null)
        {
            return;
        }

        _service = service;
        _tab.ApplyDefaultWatchMode(service.DefaultWatchMode); // a new tab starts with the setting; a restored or chosen mode stays
        _tab.DocumentChanged += OnDocumentChanged;
        _tab.PropertyChanged += OnTabPropertyChanged;
        StartWatching();
        Sync();
        OnPropertyChanged(nameof(WatchModeDiffersFromDefault));
        if (WatchProblem is not null)
        {
            _tab.OnWatchProblemChanged(); // opened while nothing is watched
        }
    }

    /// <summary>Stops following the tab (closed, or leaving its window). The state machine and notice are kept for a re-attach.</summary>
    internal void Detach()
    {
        if (_service is not { } service)
        {
            return;
        }

        _tab.DocumentChanged -= OnDocumentChanged;
        _tab.PropertyChanged -= OnTabPropertyChanged;
        StopWatching(service);
        _service = null;
        OnPropertyChanged(nameof(WatchModeDiffersFromDefault));
    }

    /// <summary>The default for new tabs changed (the setting): only whether this tab differs from it changes.</summary>
    internal void OnDefaultWatchModeChanged() => OnPropertyChanged(nameof(WatchModeDiffersFromDefault));

    /// <summary>
    /// An event this close after a save or re-read is checked against the disk: covers a coarse clock. Too wide only costs a read.
    /// </summary>
    private static readonly TimeSpan SyncOrderTolerance = TimeSpan.FromSeconds(2);

    /// <summary>Counts Folio's own saves and re-reads of the file, so the service can tell that one happened while it checked the disk.</summary>
    internal int SyncCount { get; private set; }

    /// <summary>
    /// True when the monitor may have read <paramref name="change"/> before Folio last saved or re-read the file (ADR 0853): events
    /// queue behind the UI thread, so one can arrive after the save that replaced what it reports. The service then compares it with
    /// the disk before it is handled.
    /// </summary>
    internal bool MayPredateSync(FileChange change) => _lastSyncAt is { } at && change.ObservedAtUtc <= at + SyncOrderTolerance;

    /// <summary>A confirmed change of the watched file, with its content decoded off the UI thread.</summary>
    internal void OnFileChange(FileChange change, DiskContent? content)
    {
        if (_machine is not { } machine || _service is null)
        {
            return;
        }

        if (change.Kind is FileChangeKind.Changed or FileChangeKind.Reappeared && content is null)
        {
            // Only possible when the monitor sends a change without a snapshot; treat as unreadable rather than guess.
            change = change with { Kind = FileChangeKind.Unreadable, Error = change.Error ?? "Its content was not available." };
        }

        Execute(machine.OnFileChange(change, content, Buffer));
    }

    /// <summary>
    /// The tab's watch mode changed (ADR 0838): the state machine follows first (a change seen but not applied becomes the notice
    /// when leaving Live), then the watch: Static disposes it, leaving Static watches again with the last hash seen, so a change
    /// made meanwhile is reported at once and handled by the new mode.
    /// </summary>
    private void ApplyWatchMode()
    {
        OnPropertyChanged(nameof(WatchModeDiffersFromDefault));
        if (_service is not { } service)
        {
            return;
        }

        if (_machine is { } machine)
        {
            Execute(machine.SetWatchMode(_tab.EffectiveWatchMode, Buffer));
        }

        if (_tab.EffectiveWatchMode == WatchMode.Static)
        {
            SuspendWatch(service);
        }
        else
        {
            StartWatching();
        }

        OnPropertyChanged(nameof(HasNewerVersionOnDisk));
        OnPropertyChanged(nameof(ShowsChangedOnDiskMarker));
        service.OnWatchModeChanged(_tab);
    }

    private bool Allows(ExternalChangeActions action) => _notice?.Allows(action) ?? false;

    private string MessageFor(ExternalChangeNotice notice)
    {
        string title = _tab.Title;
        int seen = _machine?.ChangesSeen ?? 0;

        // The monitor joins writes that follow each other quickly, so the number is a lower bound and says so (ADR 0872).
        string hold = _tab.IsOnHold ? "Updates are on hold. " : string.Empty;
        string times = !_tab.IsOnHold || seen == 0 ? string.Empty : seen == 1 ? " at least once" : $" at least {seen} times";
        return notice.Kind switch
        {
            ExternalChangeKind.ChangedOnDisk => $"{hold}\"{title}\" changed on disk{times}.",
            ExternalChangeKind.Diverged => $"{hold}\"{title}\" changed on disk{times}, and you have changes that are not saved.",
            ExternalChangeKind.LineEndingsOnly => $"{hold}\"{title}\" changed on disk{times}, but only its line endings or encoding differ, so the diff shows no differences.",
            ExternalChangeKind.Deleted => (notice.Detail ?? $"\"{title}\" was deleted.")
                + (seen > 0 ? " The text here is older than the last version that was on disk; local history may have that version." : string.Empty),
            _ => $"\"{title}\" changed on disk but could not be loaded.",
        };
    }

    private void StartWatching()
    {
        if (_service is not { } service || _tab.FilePath is not { } filePath || _watch is not null)
        {
            return;
        }

        string path = PathPolicy.Normalize(filePath);
        if (_machine is null || !PathPolicy.Comparer.Equals(_machine.Path, path))
        {
            _machine = new DocumentChangeStateMachine(
                path,
                _tab.Document.Disk?.Sha256,
                _tab.EffectiveWatchMode,
                diverged: _tab.IsExternallyChanged,
                service.Time,
                service.Options);
        }
        else if (_machine.WatchMode != _tab.EffectiveWatchMode)
        {
            // The mode changed while the tab was not tracked (between windows).
            Execute(_machine.SetWatchMode(_tab.EffectiveWatchMode, Buffer));
        }

        // Folio's own saves are announced in every mode, so the folder watch and a later re-watch never take them for outside writes.
        _tab.SelfSaveRegistry = service.Source;
        if (_tab.WatchMode == WatchMode.Static)
        {
            return; // Static: nothing is watched, read or reported (ADR 0838); Save checks the file itself.
        }

        try
        {
            _watch = service.Source.WatchFile(path, _machine.LastSeenSha256);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _failedWatches++;
            TimeSpan pause = WatchRetryDelay(_failedWatches);
            if (_failedWatches == 1)
            {
                service.Log.LogWarning(e, "Could not watch {Path} for changes; trying again in {Pause}", LogPrivacy.HashPath(path), pause); // once per episode
                OnWatchProblemChanged();
            }

            _watchRetry?.Dispose();
            _watchRetry = service.Time.CreateTimer(_ => service.Dispatcher.Post(RetryWatching), null, pause, Timeout.InfiniteTimeSpan);
            return;
        }

        _watchedPath = path;
        service.Register(path, this);
        OnPropertyChanged(nameof(IsWatching));
        if (_failedWatches > 0)
        {
            service.Log.LogInformation("Watching {Path} for changes works now", LogPrivacy.HashPath(path));
            EndWatchRetry();
        }
    }

    /// <summary>1 s after the first failure to watch the file, doubling to a minute (folio-yzu.4).</summary>
    private static TimeSpan WatchRetryDelay(int failures) => TimeSpan.FromSeconds(Math.Min(Math.Pow(2, Math.Min(failures - 1, 10)), 60));

    // The hash passed is the last one seen, so a change made while the file was not watched is reported at once.
    private void RetryWatching()
    {
        if (_failedWatches > 0)
        {
            StartWatching(); // does nothing when the tab is gone, Static or watched by now
        }
    }

    private void EndWatchRetry()
    {
        _watchRetry?.Dispose();
        _watchRetry = null;
        if (_failedWatches > 0)
        {
            _failedWatches = 0;
            OnWatchProblemChanged();
        }
    }

    /// <summary>The monitor cannot look at the file for now, because its drive or share does not answer, or can again (ADR 0858).</summary>
    internal void OnPlaceSilentChanged(bool silent)
    {
        if (_placeSilent != silent)
        {
            _placeSilent = silent;
            OnWatchProblemChanged();
        }
    }

    private void OnWatchProblemChanged()
    {
        OnPropertyChanged(nameof(WatchProblem));
        OnPropertyChanged(nameof(Message)); // the hold's bar says it
        _tab.OnWatchProblemChanged();
    }

    /// <summary>Stops following the file entirely (the tab leaves its window, or belongs to another file now).</summary>
    private void StopWatching(ExternalChangeService service)
    {
        CancelTimer();
        SuspendWatch(service);
        if (ReferenceEquals(_tab.SelfSaveRegistry, service.Source))
        {
            _tab.SelfSaveRegistry = null;
        }
    }

    /// <summary>
    /// Static (ADR 0838): disposes the file watch and stops taking its events (so local history and the activity feed get none
    /// from this tab either). The state machine, its notice and its timer (a deletion grace period already running) are kept.
    /// </summary>
    private void SuspendWatch(ExternalChangeService service)
    {
        EndWatchRetry();
        OnPlaceSilentChanged(false); // a new watch is told again
        if (_watchedPath is { } path)
        {
            service.Unregister(path, this);
            _watchedPath = null;
        }

        if (_watch is { } watch)
        {
            _watch = null;
            watch.Dispose();
            OnPropertyChanged(nameof(IsWatching));
        }
    }

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        if (_service is not { } service)
        {
            return;
        }

        if (e.Cause is DocumentChangeCause.Saved or DocumentChangeCause.SavedAs or DocumentChangeCause.Moved or DocumentChangeCause.Reverted or DocumentChangeCause.Reopened)
        {
            _lastSyncAt = service.Time.GetUtcNow();
            SyncCount++;
        }

        switch (e.Cause)
        {
            case DocumentChangeCause.ExternalReload:
                return; // Our own doing.

            case DocumentChangeCause.SavedAs or DocumentChangeCause.Moved:
                // The tab belongs to another file now: watch that one with a fresh machine (Folio wrote it, or moved it with the
                // tree's Rename, ADR 0524: in sync with the hash the tab knows; a buffer that differed from disk still does).
                StopWatching(service);
                _machine = null;
                SetNotice(null);
                StartWatching();
                Sync();
                return;

            case DocumentChangeCause.Saved or DocumentChangeCause.Reverted or DocumentChangeCause.Reopened when e.Current.Disk is { } disk && _machine is { } synced:
                Execute(synced.OnSynced(disk));
                return;

            default:
                if (_machine is { } machine)
                {
                    Execute(machine.OnBufferChanged(Buffer));
                }

                return;
        }
    }

    private void OnTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DocumentTabViewModel.EffectiveWatchMode))
        {
            ApplyWatchMode();
            return;
        }

        if (e.PropertyName == nameof(DocumentTabViewModel.IsOnHold))
        {
            OnPropertyChanged(nameof(IsOnHold));
            OnPropertyChanged(nameof(ShowsBar));
            OnPropertyChanged(nameof(Message));
            if (_tab.IsOnHold)
            {
                AnnouncementDue?.Invoke(this, EventArgs.Empty);
            }

            return;
        }

        if (e.PropertyName is nameof(DocumentTabViewModel.IsExternallyChanged) or nameof(DocumentTabViewModel.UndidOutsideChange))
        {
            OnPropertyChanged(nameof(ShowsDiffersFromDisk));
            OnPropertyChanged(nameof(Message)); // the hold's bar says it too
        }

        if (e.PropertyName == nameof(DocumentTabViewModel.IsExternallyChanged)
            && !_syncingFlag
            && _tab.IsExternallyChanged
            && _machine is { RequiresOverwriteConfirmation: false } machine)
        {
            machine.MarkDiverged(); // Set from outside (session restore): keep the save-asks rule in force.
            OnPropertyChanged(nameof(IsDiverged));
        }
        else if (e.PropertyName == nameof(DocumentTabViewModel.Title) && ShowsBar)
        {
            OnPropertyChanged(nameof(Message));
        }
    }

    private void Execute(IReadOnlyList<DocumentChangeEffect> effects)
    {
        foreach (DocumentChangeEffect effect in effects)
        {
            switch (effect)
            {
                case NoticeChanged changed:
                    SetNotice(changed.Notice);
                    break;
                case DiskAdopted adopted when adopted.Content.Document is { } disk:
                    _tab.AdoptDisk(disk);
                    break;
                case ReloadRequested reload:
                    _ = RunReloadAsync(reload);
                    break;
            }
        }

        Sync();
    }

    /// <summary>Carries the machine's state to the tab (save asks, autosave blocked) and arms the timer for <see cref="DocumentChangeStateMachine.NextDue"/>.</summary>
    private void Sync()
    {
        if (_machine is not { } machine)
        {
            CancelTimer();
            return;
        }

        bool block = machine.RequiresOverwriteConfirmation;
        if (_tab.IsExternallyChanged != block)
        {
            _syncingFlag = true;
            try
            {
                _tab.IsExternallyChanged = block;
            }
            finally
            {
                _syncingFlag = false;
            }
        }

        OnPropertyChanged(nameof(IsDiverged));
        ScheduleDue(machine);
    }

    private void ScheduleDue(DocumentChangeStateMachine machine)
    {
        CancelTimer();
        if (_service is not { } service || machine.NextDue is not { } due)
        {
            return;
        }

        TimeSpan delay = due - service.Time.GetUtcNow();
        if (delay < TimeSpan.Zero)
        {
            delay = TimeSpan.Zero;
        }

        int version = _timerVersion;
        _timer = service.Time.CreateTimer(_ => service.Dispatcher.Post(() => OnDue(machine, version)), null, delay, Timeout.InfiniteTimeSpan);
    }

    private void CancelTimer()
    {
        _timerVersion++;
        _timer?.Dispose();
        _timer = null;
    }

    private void OnDue(DocumentChangeStateMachine machine, int version)
    {
        if (version != _timerVersion || !ReferenceEquals(machine, _machine) || _service is null)
        {
            return;
        }

        _timer?.Dispose();
        _timer = null;
        Execute(machine.ProcessDue(Buffer));
    }

    private async Task RunReloadAsync(ReloadRequested request)
    {
        DocumentChangeStateMachine? machine = _machine;
        ReloadOutcome outcome;
        try
        {
            outcome = await ApplyAsync(request).ConfigureAwait(true);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _service?.Log.LogWarning(e, "Reloading {Title} from disk failed", _tab.Title);
            outcome = ReloadOutcome.Failed;
        }

        if (machine is not null && ReferenceEquals(machine, _machine))
        {
            Execute(machine.OnReloadCompleted(outcome, Buffer));
        }
    }

    private async Task<ReloadOutcome> ApplyAsync(ReloadRequested request)
    {
        TextDocument reloaded = request.Content.Document
            ?? throw new InvalidOperationException("Only text content is reloaded.");
        if (_tab.IsBusy)
        {
            return ReloadOutcome.Busy; // A save, revert or reopen is running; the machine retries.
        }

        if (request.IsExplicit)
        {
            // The user chose Reload and agreed to discard the text they had then (ADR 0511). Page first, like an automatic
            // reload (ADR 0347): an edit made after that point cancels the reload and is kept (the notice comes back).
            TextDocument confirmed = _confirmedReloadBase ?? _tab.Document;
            _confirmedReloadBase = null;
            if (_tab.PageLink is { } link)
            {
                PageEditOutcome outcome = await link.ReplaceThroughPageAsync(
                    new PageReplacement(confirmed, reloaded, ApplyEditsReason.Reload, BridgeSession.HighlightsReloadOf(reloaded), () => _tab.ApplyReload(reloaded), WaitWhileBusy: true, FollowEnd: _tab.FollowEnd),
                    CancellationToken.None).ConfigureAwait(true);
                return outcome switch
                {
                    PageEditOutcome.Applied => ReloadOutcome.Applied,
                    PageEditOutcome.Overtaken => ReloadOutcome.BufferDirty,
                    PageEditOutcome.Busy => ReloadOutcome.Busy,
                    _ => ReloadOutcome.Failed,
                };
            }

            if (!ReferenceEquals(_tab.Document, confirmed))
            {
                return ReloadOutcome.BufferDirty;
            }

            _tab.ApplyReload(reloaded);
            return ReloadOutcome.Applied;
        }

        if (_tab.PageLink is { } page)
        {
            // A file that only grew past the text the tab holds goes as an insertion at the end (ADR 0846).
            return request.Content.Append is { } append && ReferenceEquals(append.Base, _tab.Document)
                ? await page.ApplyAppendAsync(reloaded, append, CancellationToken.None).ConfigureAwait(true)
                : await page.ApplyReloadAsync(reloaded, CancellationToken.None).ConfigureAwait(true);
        }

        if (_tab.IsDirty)
        {
            return ReloadOutcome.BufferDirty;
        }

        _tab.ApplyReload(reloaded); // No editor page: Core is all there is.
        return ReloadOutcome.Applied;
    }

    private async Task ReloadAsync()
    {
        if (_machine is not { } machine || _service is not { } service || _notice is not { } notice)
        {
            return;
        }

        if ((_tab.IsDirty || machine.IsDiverged)
            && !await service.Dialogs.ConfirmAsync(new ConfirmRequest(
                "Reload from disk",
                $"Discard your changes to \"{_tab.Title}\" and load the version on disk?",
                "Reload")).ConfigureAwait(true))
        {
            return;
        }

        if (ReferenceEquals(notice, _notice) || _notice?.Allows(ExternalChangeActions.Reload) == true)
        {
            // The question is modal: the text Core holds now is what the user agreed to discard (ADR 0511).
            _confirmedReloadBase = _tab.Document;
            Execute(machine.Reload());
            _confirmedReloadBase = null; // consumed synchronously by ApplyAsync when the machine started the reload
        }
    }

    private async Task ShowChangesAsync()
    {
        if (_notice is not { Disk.Document: { } disk } notice || _service is not { } service)
        {
            return;
        }

        string label = $"On disk, changed {notice.ObservedAt.ToLocalTime():HH:mm}";
        if (_tab.PageLink is not { } page || !await page.OpenDiffAsync(disk.Text, label, CancellationToken.None).ConfigureAwait(true))
        {
            await service.Dialogs.ShowErrorAsync("Cannot show changes", $"The editor of \"{_tab.Title}\" could not open the diff view.").ConfigureAwait(true);
        }
    }

    private void KeepMine()
    {
        if (_machine is { } machine)
        {
            Execute(machine.KeepMine());
        }
    }

    private void KeepOpenAsUnsaved()
    {
        if (_machine is { } machine && Allows(ExternalChangeActions.KeepOpenAsUnsaved))
        {
            Execute(machine.KeepOpenAsUnsaved());
            _tab.KeepAsUnsaved();
        }
    }

    private async Task CloseAsync()
    {
        if (_service is { } service)
        {
            await service.CloseTabAsync(_tab).ConfigureAwait(true);
        }
    }

    private void Dismiss()
    {
        if (_machine is { } machine)
        {
            Execute(machine.Dismiss());
        }
    }

    private void SetNotice(ExternalChangeNotice? notice)
    {
        if (ReferenceEquals(_notice, notice))
        {
            return;
        }

        bool news = notice is not null && !(_tab.IsOnHold && notice.Kind == _notice?.Kind);
        _notice = notice;
        OnPropertyChanged(nameof(Notice));
        OnPropertyChanged(nameof(ShowsBar));
        OnPropertyChanged(nameof(HasNotice));
        OnPropertyChanged(nameof(IsMarked));
        OnPropertyChanged(nameof(HasNewerVersionOnDisk));
        OnPropertyChanged(nameof(ShowsChangedOnDiskMarker));
        OnPropertyChanged(nameof(ShowsDiffersFromDisk));
        OnPropertyChanged(nameof(Kind));
        OnPropertyChanged(nameof(Message));
        OnPropertyChanged(nameof(Detail));
        _reloadCommand.NotifyCanExecuteChanged();
        _showChangesCommand.NotifyCanExecuteChanged();
        _keepMineCommand.NotifyCanExecuteChanged();
        _keepOpenAsUnsavedCommand.NotifyCanExecuteChanged();
        _closeCommand.NotifyCanExecuteChanged();
        _dismissCommand.NotifyCanExecuteChanged();
        NoticeChanged?.Invoke(this, EventArgs.Empty);
        if (news)
        {
            AnnouncementDue?.Invoke(this, EventArgs.Empty);
        }
    }
}
