using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Updates;

/// <summary>What the update download bar shows (ADR 0826).</summary>
public enum UpdateDownloadState
{
    /// <summary>Nothing: the bar is collapsed.</summary>
    Idle,

    /// <summary>The download runs: a determinate bar, the percent and Cancel.</summary>
    Downloading,

    /// <summary>Cancel was pressed; the bar waits for the updater to stop.</summary>
    Cancelling,

    /// <summary>The user cancelled. Nothing was scheduled; Check for Updates can run again.</summary>
    Cancelled,

    /// <summary>The download failed. Nothing was scheduled; Check for Updates can run again.</summary>
    Failed,

    /// <summary>Downloaded and scheduled to be installed when Folio closes.</summary>
    InstallsOnClose,

    /// <summary>Downloaded; the exit flow for "Restart and Update" is running.</summary>
    Restarting,
}

/// <summary>
/// The non-modal download bar of "Check for Updates" (folio-4x5.7, ADR 0826). <see cref="UpdateCoordinator"/> drives it; the
/// WPF shell shows it under the menu of every main window. Progress arrives from the updater on any thread
/// (<see cref="Report"/>); it is coalesced to at most one queued UI update at a time, and the bar's properties change only on
/// the UI thread. <see cref="Message"/> changes only when the state changes (start, cancel, failure, finish), so the shell
/// announces it through a polite live region without reading out every percent.
/// </summary>
public sealed partial class UpdateDownloadViewModel : ObservableObject
{
    private readonly IUiDispatcher _dispatcher;
    private CancellationTokenSource? _cts;
    private int _latest;     // the last percent the updater reported (any thread)
    private int _queued;     // 1 while a UI update is queued; it reads _latest when it runs
    private int _generation; // bumped at each start and end, so a late callback never touches a later download
    private bool _shutdown;

    public UpdateDownloadViewModel(IUiDispatcher dispatcher)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        CancelCommand = new RelayCommand(Cancel, () => State == UpdateDownloadState.Downloading);
        DismissCommand = new RelayCommand(Dismiss, () => IsFinished);
    }

    /// <summary>The bar's state; the shell's visibility, buttons and live region follow it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible), nameof(IsDownloading), nameof(IsFinished), nameof(ShowsProgress))]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand), nameof(DismissCommand))]
    public partial UpdateDownloadState State { get; private set; }

    /// <summary>Download progress, 0 to 100, as the updater reported it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PercentText))]
    public partial int Percent { get; private set; }

    /// <summary>The bar's sentence, for example "Downloading Folio 1.2.0 (74 MB)". Changes only with <see cref="State"/>.</summary>
    [ObservableProperty]
    public partial string Message { get; private set; } = string.Empty;

    /// <summary>The offered version while the bar is shown, else empty.</summary>
    [ObservableProperty]
    public partial string Version { get; private set; } = string.Empty;

    /// <summary>"42%".</summary>
    public string PercentText => $"{Percent}%";

    /// <summary>True unless <see cref="State"/> is <see cref="UpdateDownloadState.Idle"/>.</summary>
    public bool IsVisible => State != UpdateDownloadState.Idle;

    /// <summary>True while the Cancel button is offered.</summary>
    public bool IsDownloading => State == UpdateDownloadState.Downloading;

    /// <summary>True while the progress bar is shown (downloading or waiting for a cancel to finish).</summary>
    public bool ShowsProgress => State is UpdateDownloadState.Downloading or UpdateDownloadState.Cancelling;

    /// <summary>True in an outcome state, which the user dismisses.</summary>
    public bool IsFinished => State is UpdateDownloadState.Cancelled or UpdateDownloadState.Failed or UpdateDownloadState.InstallsOnClose;

    /// <summary>Stops the download. Nothing is installed or scheduled; Folio keeps running.</summary>
    public IRelayCommand CancelCommand { get; }

    /// <summary>Hides an outcome (cancelled, failed, installs on close).</summary>
    public IRelayCommand DismissCommand { get; }

    /// <summary>True when the running download was stopped because Folio is closing, not by Cancel.</summary>
    internal bool StoppedForShutdown => _shutdown;

    /// <summary>
    /// Shows the bar at 0% and returns the token the download must observe: it is cancelled by Cancel, by Folio closing
    /// (<see cref="StopForShutdown"/>) and by <paramref name="outer"/>. UI thread.
    /// </summary>
    public CancellationToken Begin(string version, long sizeBytes, CancellationToken outer)
    {
        _cts?.Dispose();
        _cts = CancellationTokenSource.CreateLinkedTokenSource(outer);
        _shutdown = false;
        Interlocked.Increment(ref _generation);
        Volatile.Write(ref _latest, 0);
        Volatile.Write(ref _queued, 0);
        Version = version;
        Percent = 0;
        Message = $"Downloading Folio {version}{SizeText(sizeBytes)}";
        State = UpdateDownloadState.Downloading;
        return _cts.Token;
    }

    /// <summary>
    /// The updater's progress callback (0 to 100), on any thread. Queues one UI update when none is queued; the queued update
    /// shows the newest value when it runs, so a burst of callbacks costs one UI update, and a repeated value none.
    /// </summary>
    public void Report(int percent)
    {
        int generation = Volatile.Read(ref _generation);
        Volatile.Write(ref _latest, Math.Clamp(percent, 0, 100));
        if (Interlocked.Exchange(ref _queued, 1) == 1)
        {
            return;
        }

        _dispatcher.Post(() => ShowProgress(generation));
    }

    private void ShowProgress(int generation)
    {
        Volatile.Write(ref _queued, 0);
        if (generation != Volatile.Read(ref _generation) || !ShowsProgress)
        {
            return; // a late callback of a download that has ended
        }

        Percent = Volatile.Read(ref _latest);
    }

    /// <summary>True when Cancel was pressed during the current download.</summary>
    internal bool CancelRequested => State == UpdateDownloadState.Cancelling;

    private void Cancel()
    {
        if (State != UpdateDownloadState.Downloading)
        {
            return;
        }

        // Message first: the shell announces the message when the state changes.
        Message = $"Cancelling the download of Folio {Version}";
        State = UpdateDownloadState.Cancelling;
        _cts?.Cancel();
    }

    /// <summary>Folio is closing: stop a running download quietly (nothing is scheduled).</summary>
    internal void StopForShutdown()
    {
        if (State is UpdateDownloadState.Downloading or UpdateDownloadState.Cancelling && _cts is { } cts)
        {
            _shutdown = true;
            cts.Cancel();
        }
    }

    /// <summary>The download stopped after Cancel: "nothing was installed".</summary>
    public void ShowCancelled() =>
        End(UpdateDownloadState.Cancelled, $"Update download cancelled. Nothing was installed; Folio {Version} can be downloaded again with Check for Updates.");

    /// <summary>The download failed.</summary>
    public void ShowFailed(string reason) =>
        End(UpdateDownloadState.Failed, $"The update to Folio {Version} could not be downloaded: {reason}");

    /// <summary>Downloaded and scheduled for when Folio closes.</summary>
    public void ShowInstallsOnClose(string version)
    {
        Version = version;
        End(UpdateDownloadState.InstallsOnClose, $"Folio {version} is downloaded and will be installed when Folio closes.");
    }

    /// <summary>Downloaded; the exit flow runs next.</summary>
    public void ShowRestarting() =>
        End(UpdateDownloadState.Restarting, $"Folio {Version} is downloaded. Closing Folio to install it.");

    /// <summary>Hides the bar without an announcement (the download was stopped because Folio is closing, or by the caller).</summary>
    public void Reset() => End(UpdateDownloadState.Idle, string.Empty);

    private void Dismiss()
    {
        if (IsFinished)
        {
            Reset();
        }
    }

    private void End(UpdateDownloadState state, string message)
    {
        Interlocked.Increment(ref _generation);
        _cts?.Dispose();
        _cts = null;
        if (state == UpdateDownloadState.Idle)
        {
            Version = string.Empty;
            Percent = 0;
        }
        else if (state is UpdateDownloadState.InstallsOnClose or UpdateDownloadState.Restarting)
        {
            Percent = 100;
        }

        Message = message;
        State = state;
    }

    private static string SizeText(long bytes) =>
        bytes > 0 ? $" ({bytes / (1024.0 * 1024.0):0.#} MB)" : string.Empty;
}
