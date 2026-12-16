using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core.Latex;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;

namespace Folio.ViewModels.Latex;

/// <summary>Where the Tectonic engine stands for this Folio process (folio-7kw.4, ADR 0203).</summary>
public enum LatexEngineState
{
    /// <summary>Not installed. Nothing is downloaded until the user says yes.</summary>
    NotInstalled = 0,

    /// <summary>The user said yes; the pinned release is downloading (or another window is installing it).</summary>
    Downloading,

    /// <summary>Installed and verified.</summary>
    Installed,

    /// <summary>The last download failed (network, size or checksum); <see cref="LatexEngineViewModel.FailureMessage"/> says why.</summary>
    Failed,
}

/// <summary>
/// The Tectonic engine for every LaTeX tab of this process (folio-7kw.4, ADR 0203): installed or not, the user's answer to "download
/// it?", and the download's progress. One instance, shared, so a download started in one tab is the download of all of them and the
/// question is asked once. Nothing is downloaded without the user's yes (<see cref="Download"/>); "Not now" (<see cref="Decline"/>)
/// lasts for this run of Folio. UI thread, except where noted.
/// </summary>
public sealed partial class LatexEngineViewModel : ObservableObject, IDisposable
{
    private readonly ITectonicProvider _provider;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILogger _log;
    private CancellationTokenSource? _download;
    private bool _disposed;

    public LatexEngineViewModel(ITectonicProvider provider, IUiDispatcher dispatcher, ILogger log)
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        State = _provider.IsInstalled ? LatexEngineState.Installed : LatexEngineState.NotInstalled;
        TotalBytes = _provider.Release.Size;
    }

    /// <summary>Raised on the UI thread when <see cref="State"/> or <see cref="IsDeclined"/> changed.</summary>
    public event EventHandler? StateChanged;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressText), nameof(IsDownloading))]
    public partial LatexEngineState State { get; private set; }

    /// <summary>True after "Not now", for the rest of this run (not saved).</summary>
    [ObservableProperty]
    public partial bool IsDeclined { get; private set; }

    /// <summary>The step of the running install.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressText))]
    public partial TectonicInstallPhase Phase { get; private set; }

    /// <summary>Bytes downloaded so far.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressText), nameof(ProgressFraction))]
    public partial long BytesReceived { get; private set; }

    /// <summary>The pinned size of the download.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressText), nameof(ProgressFraction))]
    public partial long TotalBytes { get; private set; }

    /// <summary>Why the last download failed, for the user; null otherwise.</summary>
    [ObservableProperty]
    public partial string? FailureMessage { get; private set; }

    /// <summary>True while downloading.</summary>
    public bool IsDownloading => State == LatexEngineState.Downloading;

    /// <summary>The version that would be downloaded.</summary>
    public string Version => _provider.Release.Version;

    /// <summary>The download size as the question states it ("21 MB").</summary>
    public string DownloadSizeText => FormatMegabytes(_provider.Release.Size, decimals: 0);

    /// <summary>The question (SPEC 5.5, ADR 0013): what is downloaded, how big, from where, and that it happens once.</summary>
    public string ConsentText => $"LaTeX needs the Tectonic engine ({DownloadSizeText}, downloaded once from GitHub).";

    /// <summary>Download progress, 0 to 1.</summary>
    public double ProgressFraction => TotalBytes > 0 ? Math.Clamp((double)BytesReceived / TotalBytes, 0, 1) : 0;

    /// <summary>One line for the progress bar.</summary>
    public string ProgressText => State != LatexEngineState.Downloading ? string.Empty : Phase switch
    {
        TectonicInstallPhase.WaitingForOtherInstall => "Waiting for another Folio window that is downloading Tectonic…",
        TectonicInstallPhase.Verifying => "Checking the download…",
        TectonicInstallPhase.Extracting => "Unpacking Tectonic…",
        TectonicInstallPhase.Completed => "Tectonic is ready.",
        _ => $"Downloading Tectonic: {FormatMegabytes(BytesReceived, 1)} of {FormatMegabytes(TotalBytes, 1)}",
    };

    /// <summary>"Download": installs the pinned release. Returns true when it is installed. Starting while a download runs joins it.</summary>
    public async Task<bool> Download()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (State == LatexEngineState.Installed)
        {
            return true;
        }

        if (State == LatexEngineState.Downloading)
        {
            return await WaitForEndAsync().ConfigureAwait(true);
        }

        IsDeclined = false;
        FailureMessage = null;
        BytesReceived = 0;
        Phase = TectonicInstallPhase.Downloading;
        using var cts = new CancellationTokenSource();
        _download = cts;
        SetState(LatexEngineState.Downloading);
        _log.LogInformation("Downloading Tectonic {Version} ({Bytes} bytes), as the user asked", Version, TotalBytes);
        var progress = new Progress(this);
        try
        {
            await Task.Run(() => _provider.EnsureInstalledAsync(progress, cts.Token), cts.Token).ConfigureAwait(true);
            _log.LogInformation("Tectonic {Version} installed", Version);
            SetState(LatexEngineState.Installed);
            return true;
        }
        catch (OperationCanceledException)
        {
            _log.LogInformation("Tectonic download cancelled by the user");
            SetState(LatexEngineState.NotInstalled);
            return false;
        }
        catch (TectonicInstallException ex)
        {
            _log.LogWarning(ex, "Tectonic download failed");
            FailureMessage = ex.Message;
            SetState(LatexEngineState.Failed);
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException)
        {
            _log.LogWarning(ex, "Tectonic download failed");
            FailureMessage = "Tectonic could not be downloaded: " + ex.Message;
            SetState(LatexEngineState.Failed);
            return false;
        }
        finally
        {
            _download = null;
        }
    }

    /// <summary>"Cancel" during the download: stops it; nothing stays installed.</summary>
    public void Cancel() => _download?.Cancel();

    /// <summary>"Not now": no download; LaTeX tabs stay in the Raw view for the rest of this run unless the user asks again.</summary>
    public void Decline()
    {
        if (State is LatexEngineState.Installed or LatexEngineState.Downloading || IsDeclined)
        {
            return;
        }

        _log.LogInformation("Tectonic download declined for now");
        IsDeclined = true;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The user asked for a rendered view again after "Not now": ask again.</summary>
    public void Reconsider()
    {
        if (!IsDeclined)
        {
            return;
        }

        IsDeclined = false;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _download?.Cancel();
    }

    private void SetState(LatexEngineState state)
    {
        if (State == state)
        {
            return;
        }

        State = state;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private Task<bool> WaitForEndAsync()
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnChanged(object? sender, EventArgs e)
        {
            if (State != LatexEngineState.Downloading)
            {
                StateChanged -= OnChanged;
                done.TrySetResult(State == LatexEngineState.Installed);
            }
        }

        StateChanged += OnChanged;
        return done.Task;
    }

    internal static string FormatMegabytes(long bytes, int decimals)
    {
        double mb = bytes / 1_000_000.0;
        return mb.ToString(decimals == 0 ? "0" : "0.0", CultureInfo.InvariantCulture) + " MB";
    }

    /// <summary>Progress reports from the installer's thread, applied on the UI thread.</summary>
    private sealed class Progress(LatexEngineViewModel owner) : IProgress<TectonicInstallProgress>
    {
        public void Report(TectonicInstallProgress value) => owner._dispatcher.Post(() =>
        {
            if (owner._disposed || owner.State != LatexEngineState.Downloading)
            {
                return;
            }

            owner.Phase = value.Phase;
            owner.BytesReceived = value.BytesReceived;
            if (value.TotalBytes > 0)
            {
                owner.TotalBytes = value.TotalBytes;
            }
        });
    }
}
