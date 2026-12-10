using System.ComponentModel;
using Folio.Core.Settings;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Autosave;

/// <summary>
/// Optional autosave (SPEC 5.3, ADR 0160). Off by default. When <c>autosave.enabled</c> is on, a dirty file-backed tab is
/// saved after <c>autosave.delayMs</c> of quiet: the timer restarts on every edit, so typing never gets a save in the
/// middle of a burst. The save is <see cref="DocumentTabViewModel.AutosaveAsync"/>, the same path as Save (editor
/// <c>doc.flush</c> and hash check, then the atomic write), with these rules:
/// <list type="bullet">
/// <item>never untitled tabs (they have no file; autosave never opens Save As) and never read-only tabs;</item>
/// <item>never over a file that changed on disk (<see cref="DocumentTabViewModel.IsExternallyChanged"/>), and never for a
/// restored buffer whose disk baseline is unknown: the tab is skipped and <see cref="DocumentTabViewModel.AutosaveBlock"/> says why;</item>
/// <item>a failed save is shown once by the Save path and then autosave leaves that tab alone until a manual save or revert
/// works (no retry loop, no repeated dialog);</item>
/// <item>nothing is written while <see cref="Pause"/> is in effect (the exit prompt), and a save already in flight is awaited, not raced.</item>
/// </list>
/// Hot exit is unaffected: it snapshots dirty buffers on exit and a save only makes a tab clean, which is what it expects.
/// </summary>
/// <remarks>All members run on the UI thread. Settings changes (any thread) and timer callbacks (thread pool) are posted through <see cref="IUiDispatcher"/>.</remarks>
public sealed class AutosaveService : IDisposable
{
    private readonly SettingsStore _settings;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly Dictionary<DocumentTabViewModel, Watch> _watches = [];
    private bool _enabled;
    private TimeSpan _delay;
    private int _pauseCount;
    private bool _disposed;

    /// <summary>Starts with the current settings; <paramref name="time"/> is the clock (tests pass a fake).</summary>
    public AutosaveService(SettingsStore settings, IUiDispatcher dispatcher, TimeProvider? time = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _time = time ?? TimeProvider.System;
        ReadSettings();
        settings.Changed += OnSettingsChanged;
    }

    /// <summary>True while autosave is on in the settings.</summary>
    public bool IsEnabled => _enabled;

    /// <summary>Raised on the UI thread when <see cref="IsEnabled"/> changes (the status bar follows it).</summary>
    public event EventHandler? EnabledChanged;

    /// <summary>The quiet time before a save.</summary>
    public TimeSpan Delay => _delay;

    /// <summary>Starts watching <paramref name="tab"/>. Tracking a tab twice does nothing.</summary>
    public void Track(DocumentTabViewModel tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        if (_disposed || _watches.ContainsKey(tab))
        {
            return;
        }

        var watch = new Watch(tab);
        _watches[tab] = watch;
        tab.DocumentChanged += OnDocumentChanged;
        tab.PropertyChanged += OnTabPropertyChanged;
        Reconsider(watch);
    }

    /// <summary>Stops watching <paramref name="tab"/> and drops its pending save. Unknown tabs are ignored.</summary>
    public void Untrack(DocumentTabViewModel tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        if (!_watches.Remove(tab, out Watch? watch))
        {
            return;
        }

        tab.DocumentChanged -= OnDocumentChanged;
        tab.PropertyChanged -= OnTabPropertyChanged;
        Cancel(watch);
    }

    /// <summary>
    /// Holds autosave back until the returned scope is disposed (the exit prompt is deciding what to do with dirty tabs).
    /// A save that came due meanwhile runs when the last scope ends.
    /// </summary>
    public IDisposable Pause()
    {
        _pauseCount++;
        return new PauseScope(this);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _settings.Changed -= OnSettingsChanged;
        foreach (Watch watch in _watches.Values)
        {
            watch.Tab.DocumentChanged -= OnDocumentChanged;
            watch.Tab.PropertyChanged -= OnTabPropertyChanged;
            Cancel(watch);
        }

        _watches.Clear();
    }

    private void ReadSettings()
    {
        AutosaveSettings autosave = _settings.Current.Autosave;
        _enabled = autosave.Enabled;
        _delay = TimeSpan.FromMilliseconds(autosave.DelayMs);
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.OldSettings.Autosave == e.NewSettings.Autosave)
        {
            return;
        }

        _dispatcher.Post(() =>
        {
            if (_disposed)
            {
                return;
            }

            bool wasEnabled = _enabled;
            ReadSettings();
            foreach (Watch watch in _watches.Values.ToArray())
            {
                Cancel(watch);
                Reconsider(watch);
            }

            if (wasEnabled != _enabled)
            {
                EnabledChanged?.Invoke(this, EventArgs.Empty);
            }
        });
    }

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        if (sender is DocumentTabViewModel tab && _watches.TryGetValue(tab, out Watch? watch))
        {
            // Every edit restarts the quiet period; a save, save as or revert leaves nothing to do.
            Cancel(watch);
            Reconsider(watch);
        }
    }

    private void OnTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is DocumentTabViewModel tab
            && _watches.TryGetValue(tab, out Watch? watch)
            && e.PropertyName is nameof(DocumentTabViewModel.IsDirty) or nameof(DocumentTabViewModel.IsReadOnly)
                or nameof(DocumentTabViewModel.AutosaveBlock) or nameof(DocumentTabViewModel.IsUntitled))
        {
            Reconsider(watch);
        }
    }

    private bool IsEligible(DocumentTabViewModel tab) =>
        _enabled
        && tab.IsDirty
        && !tab.IsUntitled
        && !tab.IsReadOnly
        && tab.AutosaveBlock == AutosaveBlock.None;

    /// <summary>Starts the quiet timer if the tab should be saved and none is running; stops it if the tab no longer qualifies.</summary>
    private void Reconsider(Watch watch)
    {
        if (!IsEligible(watch.Tab))
        {
            Cancel(watch);
            return;
        }

        if (watch.Timer is null)
        {
            Schedule(watch);
        }
    }

    private void Schedule(Watch watch)
    {
        Cancel(watch);
        int version = watch.Version;
        watch.Timer = _time.CreateTimer(_ => _dispatcher.Post(() => _ = FireAsync(watch, version)), null, _delay, Timeout.InfiniteTimeSpan);
    }

    private static void Cancel(Watch watch)
    {
        watch.Version++;
        watch.Timer?.Dispose();
        watch.Timer = null;
        watch.WaitingForResume = false;
    }

    private async Task FireAsync(Watch watch, int version)
    {
        if (_disposed || version != watch.Version)
        {
            return; // A newer edit, a cancel or a settings change replaced this timer.
        }

        watch.Timer?.Dispose();
        watch.Timer = null;
        DocumentTabViewModel tab = watch.Tab;
        if (!IsEligible(tab))
        {
            return;
        }

        if (_pauseCount > 0)
        {
            watch.WaitingForResume = true;
            return;
        }

        if (tab.IsBusy)
        {
            Schedule(watch); // A manual save is running; look again after another quiet period.
            return;
        }

        await tab.AutosaveAsync().ConfigureAwait(true);
        if (!_disposed && _watches.ContainsKey(tab))
        {
            Reconsider(watch); // Edits made during the save leave the tab dirty; a failed save blocks it, so no loop.
        }
    }

    private void EndPause()
    {
        if (--_pauseCount > 0 || _disposed)
        {
            return;
        }

        foreach (Watch watch in _watches.Values.ToArray())
        {
            if (watch.WaitingForResume)
            {
                watch.WaitingForResume = false;
                Reconsider(watch);
            }
        }
    }

    private sealed class Watch(DocumentTabViewModel tab)
    {
        public DocumentTabViewModel Tab { get; } = tab;

        public ITimer? Timer { get; set; }

        public int Version { get; set; }

        public bool WaitingForResume { get; set; }
    }

    private sealed class PauseScope(AutosaveService owner) : IDisposable
    {
        private AutosaveService? _owner = owner;

        public void Dispose()
        {
            AutosaveService? service = Interlocked.Exchange(ref _owner, null);
            service?.EndPause();
        }
    }
}
