using System.Text;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Logging;
using Folio.Core.Settings;
using Folio.Core.Watching;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.ViewModels.ExternalChanges;

/// <summary>Whether the app's change monitor watches (<see cref="ExternalChangeService.WatchingStopped"/>).</summary>
public enum MonitorState
{
    /// <summary>It watches.</summary>
    Watching = 0,

    /// <summary>It failed several times in a row and keeps trying to start again.</summary>
    Restarting,

    /// <summary>It cannot go on until Folio is started again.</summary>
    Ended,
}

/// <summary>
/// Connects open tabs to the app's one <see cref="IFileChangeSource"/> (the <see cref="FileChangeMonitor"/> owned by the
/// composition root, ADR 0348). Each tracked tab with a file is watched with the hash it was loaded from; its saves announce
/// themselves to the monitor; confirmed changes are decoded off the UI thread and handed to the tab's
/// <see cref="ExternalChangeViewModel"/>, which runs its <see cref="DocumentChangeStateMachine"/>.
/// </summary>
/// <remarks>
/// <see cref="AppViewModel"/> tracks a tab when it enters a window and untracks it when it leaves one (closed, moved, window
/// closed); a tab moving between windows keeps its state. Track, Untrack and the per-tab work run on the UI thread; the
/// event reader runs on the thread pool and posts through <see cref="IUiDispatcher"/>.
/// </remarks>
public sealed class ExternalChangeService : IDisposable
{
    private readonly Dictionary<string, ExternalChangeViewModel> _byPath = new(PathPolicy.Comparer);
    private readonly HashSet<DocumentTabViewModel> _tracked = [];
    private readonly Func<DocumentTabViewModel, Task<bool>> _closeTab;
    private readonly SettingsStore? _settings;
    private readonly CancellationTokenSource _stop = new();
    private readonly CancellationToken _stopToken;
    private readonly Task _reader;
    private WatchMode _defaultWatchMode;
    private bool _disposed;

    /// <summary>Starts reading <paramref name="source"/>'s events.</summary>
    /// <param name="source">The app's change monitor.</param>
    /// <param name="dispatcher">The UI thread.</param>
    /// <param name="dialogs">For "Reload" over unsaved edits and errors.</param>
    /// <param name="closeTab">Closes a tab through its window (the notice's Close action); returns false when cancelled.</param>
    /// <param name="settings">For the watch mode new tabs start in (<c>watchMode.default</c>, ADR 0838); null means <see cref="WatchMode.Live"/>.</param>
    /// <param name="log">Diagnostics; null for none.</param>
    /// <param name="time">The clock for rate limits and grace periods; null for the system clock.</param>
    /// <param name="options">Timing; null for the defaults.</param>
    public ExternalChangeService(
        IFileChangeSource source,
        IUiDispatcher dispatcher,
        IDialogService dialogs,
        Func<DocumentTabViewModel, Task<bool>> closeTab,
        SettingsStore? settings = null,
        ILogger? log = null,
        TimeProvider? time = null,
        DocumentChangeOptions? options = null)
        : this(source, dispatcher, dialogs, closeTab, settings, log, time, options, startReader: true)
    {
    }

    /// <summary>Test constructor: without the reader, events are delivered with <see cref="DeliverAsync"/>.</summary>
    internal ExternalChangeService(
        IFileChangeSource source,
        IUiDispatcher dispatcher,
        IDialogService dialogs,
        Func<DocumentTabViewModel, Task<bool>> closeTab,
        SettingsStore? settings,
        ILogger? log,
        TimeProvider? time,
        DocumentChangeOptions? options,
        bool startReader)
    {
        Source = source ?? throw new ArgumentNullException(nameof(source));
        Dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        Dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _closeTab = closeTab ?? throw new ArgumentNullException(nameof(closeTab));
        _settings = settings;
        Log = log ?? NullLogger.Instance;
        Time = time ?? TimeProvider.System;
        Options = options ?? new DocumentChangeOptions();
        Options.Validate();
        _stopToken = _stop.Token; // readable after Dispose
        _defaultWatchMode = settings?.Current.WatchModeDefault ?? WatchMode.Live;
        if (settings is not null)
        {
            settings.Changed += OnSettingsChanged;
        }

        _reader = startReader ? Task.Run(ReadAsync) : Task.CompletedTask;
    }

    /// <summary>
    /// A change under a folder watched through <see cref="IFolderChangeSource.WatchFolder"/> (the workspace tree, ADR 0523).
    /// Raised on the UI thread.
    /// </summary>
    public event EventHandler<FolderEntryChange>? FolderChanged;

    /// <summary>
    /// A file an open tab watches changed outside Folio (as the monitor reported it), raised on the UI thread after the tab
    /// handled it. The windows' activity feeds count it (ADR 0835); Folio's own saves are never reported.
    /// </summary>
    public event EventHandler<FileChange>? WatchedFileChanged;

    /// <summary>
    /// A tracked tab's <see cref="DocumentTabViewModel.WatchMode"/> changed and its watch follows it (ADR 0838); raised on the UI
    /// thread. The activity feeds show the mode of the tab of a row.
    /// </summary>
    public event EventHandler<DocumentTabViewModel>? WatchModeChanged;

    /// <summary>
    /// The change monitor stopped watching, or watches again (<see cref="WatchingStopped"/>); raised on the UI thread
    /// (folio-yzu.4). The app shows a notice; every tracked tab already says it.
    /// </summary>
    public event EventHandler? WatchingStoppedChanged;

    /// <summary>
    /// Whether the change monitor stopped watching: <see cref="MonitorState.Restarting"/> while it keeps trying by itself,
    /// <see cref="MonitorState.Ended"/> when it cannot go on. Changed on the UI thread.
    /// </summary>
    public MonitorState WatchingStopped { get; private set; }

    /// <summary>The watch mode new tabs start in (<c>watchMode.default</c>) as last read. Changing it does not change open tabs.</summary>
    public WatchMode DefaultWatchMode => _defaultWatchMode;

    /// <summary>Reads what a file holds now; tests replace it.</summary>
    internal Func<string, CancellationToken, Task<DiskVersion>> ReadDisk { get; set; } = (path, cancellation) => DocumentFile.ReadDiskVersionAsync(path, cancellation);

    /// <summary>The event reader (completes after <see cref="Dispose"/>).</summary>
    internal Task Reader => _reader;

    internal IFileChangeSource Source { get; }

    internal IUiDispatcher Dispatcher { get; }

    internal IDialogService Dialogs { get; }

    internal ILogger Log { get; }

    internal TimeProvider Time { get; }

    internal DocumentChangeOptions Options { get; }

    /// <summary>Local history capture (ADR 0833), set by <see cref="AppViewModel.AttachHistory"/>; null records nothing. UI thread.</summary>
    internal History.HistoryCapture? History { get; set; }

    /// <summary>Starts following <paramref name="tab"/>. Tracking a tab twice does nothing.</summary>
    public void Track(DocumentTabViewModel tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        if (_disposed || !_tracked.Add(tab))
        {
            return;
        }

        tab.ExternalChange.Attach(this);
    }

    /// <summary>Stops following <paramref name="tab"/> and disposes its watch. Unknown tabs are ignored.</summary>
    public void Untrack(DocumentTabViewModel tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        if (_tracked.Remove(tab))
        {
            tab.ExternalChange.Detach();
            if (tab.FilePath is { } path)
            {
                History?.FlushAppends(path); // a growing log's newest version waits for its interval (ADR 0846)
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_settings is not null)
        {
            _settings.Changed -= OnSettingsChanged;
        }

        foreach (DocumentTabViewModel tab in _tracked.ToArray())
        {
            tab.ExternalChange.Detach();
        }

        _tracked.Clear();
        _byPath.Clear();
        _stop.Cancel();
        _stop.Dispose();
    }

    internal Task<bool> CloseTabAsync(DocumentTabViewModel tab) => _closeTab(tab);

    internal void OnWatchModeChanged(DocumentTabViewModel tab) => WatchModeChanged?.Invoke(this, tab);

    internal void Register(string path, ExternalChangeViewModel model) => _byPath[path] = model;

    internal void Unregister(string path, ExternalChangeViewModel model)
    {
        if (_byPath.TryGetValue(path, out ExternalChangeViewModel? current) && ReferenceEquals(current, model))
        {
            _byPath.Remove(path);
        }
    }

    /// <summary>
    /// Decodes <paramref name="change"/> on the calling thread and hands it to the tab watching its path on the UI thread;
    /// completes when the tab has handled it. Used by the reader, and directly by tests.
    /// </summary>
    /// <param name="change">The event.</param>
    /// <param name="readsDisk">Called before the file is read again, which can take long on a share that does not answer.</param>
    internal async Task DeliverAsync(ChangeEvent change, Action? readsDisk = null)
    {
        if (change is FolderEntryChange folder)
        {
            // Folder events belong to the workspace tree (folio-y2u.1, ADR 0523): handed over on the UI thread.
            await Dispatcher.InvokeAsync(() =>
            {
                if (!_disposed)
                {
                    FolderChanged?.Invoke(this, folder);
                }
            }).ConfigureAwait(false);
            return;
        }

        if (change is WatchingStateChanged state)
        {
            await SetWatchingStoppedAsync(state.IsWatching ? MonitorState.Watching : MonitorState.Restarting).ConfigureAwait(false);
            return;
        }

        if (change is FilesWatchingChanged files)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                foreach (string path in files.Files)
                {
                    if (!_disposed && _byPath.TryGetValue(PathPolicy.Normalize(path), out ExternalChangeViewModel? model))
                    {
                        model.OnPlaceSilentChanged(!files.IsWatching);
                    }
                }
            }).ConfigureAwait(false);
            return;
        }

        if (change is not FileChange file)
        {
            return;
        }

        FileChange observed = file; // as the monitor reported it: history keeps the bytes even when they do not decode
        DiskContent? content = null;
        if (file.Content is { } snapshot && file.Kind is FileChangeKind.Changed or FileChangeKind.Reappeared)
        {
            // A tab that shows the file unedited in Live mode lends its text as the append base (ADR 0846): a file that only grew
            // is then decoded from the added bytes. The text is read on the UI thread; the snapshot is immutable.
            TextDocument? appendBase = null;
            if (snapshot.Bytes is not null)
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    if (!_disposed && _byPath.TryGetValue(PathPolicy.Normalize(file.Path), out ExternalChangeViewModel? watcher))
                    {
                        appendBase = watcher.AppendBase;
                    }
                }).ConfigureAwait(false);
            }

            try
            {
                content = DiskContent.Decode(file.Path, snapshot, appendBase);
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or DecoderFallbackException)
            {
                Log.LogWarning("Could not decode the new content of {Path}: {Type}", LogPrivacy.HashPath(file.Path), e.GetType().Name);
                file = file with { Kind = FileChangeKind.Unreadable, Error = e.Message };
            }
        }

        bool appendOnly = content?.Append is not null;
        FileChange? handled = file; // null once the disk showed that the event is out of date
        int? checkedAtSync = null;
        while (true)
        {
            int? mustCheck = null;
            await Dispatcher.InvokeAsync(() => mustCheck = Hand()).ConfigureAwait(false);
            if (mustCheck is null)
            {
                return;
            }

            // The monitor may have read this before Folio's last save, and only the disk can tell (ADR 0853). Read off the UI thread.
            readsDisk?.Invoke();
            handled = StillTrue(file, await ReadDisk(file.Path, _stopToken).ConfigureAwait(false));
            checkedAtSync = mustCheck;
        }

        // UI thread. Returns the tab's sync count when the disk must be checked first; null when the event was handled.
        int? Hand()
        {
            if (!_disposed && _byPath.TryGetValue(PathPolicy.Normalize(file.Path), out ExternalChangeViewModel? model))
            {
                if (model.MayPredateSync(file) && checkedAtSync != model.SyncCount)
                {
                    return model.SyncCount; // also when the tab was saved again while the disk was read
                }

                // Local history (ADR 0833): only for a path an open tab watches, from the event's own bytes (no read); queues,
                // never throws, so the reload below is never affected.
                History?.External(observed, appendOnly);
                if (handled is not null)
                {
                    model.OnFileChange(handled, content);
                }

                WatchedFileChanged?.Invoke(this, observed);
            }

            return null;
        }
    }

    /// <summary>
    /// <paramref name="change"/> as it holds for what is on disk now, or null when the disk has moved on: Folio's own save replaced
    /// it, or something newer did, which the monitor reports by itself. New content that cannot be compared becomes
    /// <see cref="FileChangeKind.Unreadable"/>: a notice, never a reload to text that may be gone.
    /// </summary>
    private static FileChange? StillTrue(FileChange change, DiskVersion disk) => change.Kind switch
    {
        FileChangeKind.Deleted => disk.Status == DiskVersionStatus.Missing ? change : null,
        FileChangeKind.Unreadable => disk.Status == DiskVersionStatus.Unreadable ? change : null,
        _ when disk.Status == DiskVersionStatus.Unreadable => change with { Kind = FileChangeKind.Unreadable, Error = disk.Error },
        _ => disk.Is(change.Content?.Sha256) ? change : null,
    };

    /// <summary>
    /// Delivers one event, and waits for it unless the file must be read again first: then the reader goes on, so a share that does
    /// not answer holds up only its own file (folio-5xd.3). Later events of that file wait for it in <paramref name="reading"/>.
    /// </summary>
    private async Task DeliverInOrderAsync(ChangeEvent change, Dictionary<string, Task> reading)
    {
        foreach (string done in reading.Where(r => r.Value.IsCompleted).Select(r => r.Key).ToList())
        {
            reading.Remove(done);
        }

        if (change is not FileChange file)
        {
            await DeliverLoggedAsync(change, null, null).ConfigureAwait(false);
            return;
        }

        string key = PathPolicy.Normalize(file.Path);
        if (reading.TryGetValue(key, out Task? earlier))
        {
            reading[key] = DeliverLoggedAsync(change, earlier, null);
            return;
        }

        var readsDisk = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task delivery = DeliverLoggedAsync(change, null, () => readsDisk.TrySetResult());
        await Task.WhenAny(delivery, readsDisk.Task).ConfigureAwait(false);
        if (!delivery.IsCompleted)
        {
            reading[key] = delivery;
        }
    }

    // Never fails: nobody may be waiting for it.
    private async Task DeliverLoggedAsync(ChangeEvent change, Task? after, Action? readsDisk)
    {
        try
        {
            if (after is not null)
            {
                await after.ConfigureAwait(false);
            }

            await DeliverAsync(change, readsDisk).ConfigureAwait(false);
        }
        catch (Exception) when (_stopToken.IsCancellationRequested)
        {
            // Disposed.
        }
        catch (Exception e)
        {
            Log.LogError(e, "Handling a change of {Path} failed", LogPrivacy.HashPath((change as FileChange)?.Path));
        }
    }

    private async Task ReadAsync()
    {
        var reading = new Dictionary<string, Task>(PathPolicy.Comparer);
        try
        {
            await foreach (ChangeEvent change in Source.Events.ReadAllAsync(_stopToken).ConfigureAwait(false))
            {
                await DeliverInOrderAsync(change, reading).ConfigureAwait(false);
            }
        }
        catch (Exception) when (_stopToken.IsCancellationRequested)
        {
            // Disposed.
        }
        catch (Exception e)
        {
            // The monitor ended with an exception: it restarts by itself, so this is the case where even that failed.
            Log.LogCritical(e, "Changes made by other programs are not seen any more");
            try
            {
                await SetWatchingStoppedAsync(MonitorState.Ended).ConfigureAwait(false);
            }
            catch (Exception ui)
            {
                Log.LogError(ui, "Could not say that changes are not watched"); // the UI thread is gone: the app is closing
            }
        }
    }

    private Task SetWatchingStoppedAsync(MonitorState state) => Dispatcher.InvokeAsync(() =>
    {
        if (_disposed || WatchingStopped == state)
        {
            return;
        }

        WatchingStopped = state;
        foreach (DocumentTabViewModel tab in _tracked.ToArray())
        {
            tab.OnWatchProblemChanged();
        }

        WatchingStoppedChanged?.Invoke(this, EventArgs.Empty);
    });

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.OldSettings.WatchModeDefault == e.NewSettings.WatchModeDefault)
        {
            return;
        }

        WatchMode value = e.NewSettings.WatchModeDefault;
        Dispatcher.Post(() =>
        {
            if (_disposed)
            {
                return;
            }

            // The default is for new tabs (ADR 0838): open tabs keep their own mode; only their "differs from default" flag moves.
            _defaultWatchMode = value;
            foreach (DocumentTabViewModel tab in _tracked.ToArray())
            {
                tab.ExternalChange.OnDefaultWatchModeChanged();
            }
        });
    }
}
