using Folio.Core.Updates;
using Folio.ViewModels.Updates;
using Microsoft.Extensions.Logging;
using Velopack;
using Velopack.Sources;

namespace Folio.App.Wpf.Updates;

/// <summary>
/// <see cref="IUpdateService"/> over Velopack (ADR 0700): GitHub Releases of the public repository, no token (ADR 0033).
/// Velopack is touched only when <see cref="UpdatePolicy"/> allows updates, so tests, automation and dev builds never
/// create an <see cref="UpdateManager"/> or make a network call.
/// </summary>
internal sealed class VelopackUpdateService : IUpdateService
{
    private readonly UpdateManager? _manager;
    private readonly ILogger _log;
    private readonly Lock _gate = new();
    private VelopackAsset? _scheduled;
    private bool _restart;

    public VelopackUpdateService(UpdateAvailability availability, UpdateFeed feed, string runningVersion, ILogger log)
    {
        ArgumentNullException.ThrowIfNull(feed);
        _log = log;
        Availability = availability;
        CurrentVersion = runningVersion;
        if (availability != UpdateAvailability.Allowed)
        {
            return;
        }

        try
        {
            var source = new GithubSource(feed.RepositoryUrl.AbsoluteUri.TrimEnd('/'), accessToken: null, prerelease: feed.IncludePrereleases);
            // The stable channel is the one every release is packed into, so it stays Velopack's default (null); any other
            // channel is an explicit switch (Velopack "switching channels").
            var options = new UpdateOptions { ExplicitChannel = feed.Channel == UpdateFeed.StableChannel ? null : feed.Channel };
            _manager = new UpdateManager(source, options);
            if (!_manager.IsInstalled)
            {
                // The layout looked installed but Velopack disagrees (a damaged install): treat it as not installed.
                _log.LogWarning("Velopack does not consider this copy installed; updates are off");
                _manager = null;
                Availability = UpdateAvailability.NotInstalled;
                return;
            }

            CurrentVersion = _manager.CurrentVersion?.ToString() ?? runningVersion;
            _log.LogInformation(
                "Updates: feed {Feed}, channel {Channel}, prereleases {Pre}, installed version {Version}",
                feed.RepositoryUrl, feed.Channel, feed.IncludePrereleases, CurrentVersion);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Velopack could not be initialized; updates are off");
            _manager = null;
            Availability = UpdateAvailability.NotInstalled;
        }
    }

    public UpdateAvailability Availability { get; }

    public string CurrentVersion { get; }

    public async Task<UpdateOffer?> CheckAsync(CancellationToken cancellationToken)
    {
        UpdateManager manager = _manager ?? throw new InvalidOperationException("Updates are not available in this process.");
        UpdateInfo? info = await manager.CheckForUpdatesAsync().WaitAsync(cancellationToken).ConfigureAwait(true);
        if (info is null)
        {
            return null;
        }

        return BuildOffer(info, CurrentVersion);
    }

    /// <summary>
    /// The offer for <paramref name="info"/>, with its release notes (ADR 0822). Velopack's feed entry of each asset carries the
    /// notes packed with that release (<see cref="VelopackAsset.NotesMarkdown"/>). <see cref="UpdateInfo"/> exposes only the
    /// target and the delta packages between the installed version and the target, so notes of in-between versions are
    /// available when those deltas are, and only then; otherwise the target's notes and the release page are all there is.
    /// </summary>
    internal static UpdateOffer BuildOffer(UpdateInfo info, string currentVersion)
    {
        VelopackAsset target = info.TargetFullRelease;
        string targetVersion = target.Version.ToString();
        IEnumerable<VersionNotes> candidates = [new VersionNotes(targetVersion, target.NotesMarkdown)];
        if (info.DeltasToTarget is { Length: > 0 } deltas)
        {
            candidates = candidates.Concat(deltas.Select(d => new VersionNotes(d.Version.ToString(), d.NotesMarkdown)));
        }

        return new UpdateOffer(targetVersion, target.Size, info) { Notes = ReleaseNotes.Select(targetVersion, currentVersion, candidates) };
    }

    public Task DownloadAsync(UpdateOffer offer, Action<int>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(offer);
        UpdateManager manager = _manager ?? throw new InvalidOperationException("Updates are not available in this process.");
        return manager.DownloadUpdatesAsync((UpdateInfo)offer.Handle, progress, cancellationToken);
    }

    public void ApplyAfterExit(UpdateOffer offer, bool restart)
    {
        ArgumentNullException.ThrowIfNull(offer);
        if (_manager is null)
        {
            throw new InvalidOperationException("Updates are not available in this process.");
        }

        lock (_gate)
        {
            _scheduled = ((UpdateInfo)offer.Handle).TargetFullRelease;
            _restart = restart;
        }
    }

    /// <summary>
    /// Called by <see cref="Program"/> as the very last step of a normal exit, after the WPF shell returned and every store
    /// (session, hot exit, recents, settings) was flushed and disposed. Starts Velopack's updater, which waits for this
    /// process to exit (60 s at most), applies the update and, only if the user chose "Restart and Update" and the exit
    /// flow succeeded, starts Folio again. Does nothing when no update was scheduled. Never throws.
    /// </summary>
    public void ApplyScheduledUpdate()
    {
        VelopackAsset? asset;
        bool restart;
        lock (_gate)
        {
            asset = _scheduled;
            restart = _restart;
        }

        if (asset is null || _manager is null)
        {
            return;
        }

        try
        {
            _log.LogInformation("Handing update {Version} to the updater (restart {Restart})", asset.Version, restart);
            // Not silent when restarting: the user just asked for it and sees Velopack's progress window until Folio is back.
            _manager.WaitExitThenApplyUpdates(asset, silent: !restart, restart: restart, restartArgs: []);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Starting the updater failed; update {Version} stays downloaded", asset.Version);
        }
    }
}
