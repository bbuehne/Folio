using Folio.Core.Updates;

namespace Folio.ViewModels.Updates;

/// <summary>An update the feed offers. <see cref="Handle"/> is the shell's own object (Velopack's update info); opaque here.</summary>
/// <param name="Version">The offered version, for example "1.2.0".</param>
/// <param name="SizeBytes">Download size of the full package, or 0 when unknown.</param>
/// <param name="Handle">Passed back to <see cref="IUpdateService"/> unchanged.</param>
public sealed record UpdateOffer(string Version, long SizeBytes, object Handle)
{
    /// <summary>
    /// The release notes the feed carries for this update (<see cref="ReleaseNotes.Select"/>): the target version's, and those of
    /// versions in between when the update information has them. Empty when the release has no notes.
    /// </summary>
    public IReadOnlyList<VersionNotes> Notes { get; init; } = [];
}

/// <summary>
/// The shell's updater (ADR 0700, 0703): Velopack in the WPF shell, a fake in tests. The view models decide when to call it;
/// the service never shows UI, never exits the process and never restarts anything by itself.
/// </summary>
public interface IUpdateService
{
    /// <summary>Whether this process may contact the feed at all (<see cref="UpdatePolicy.Evaluate"/>), fixed at startup.</summary>
    UpdateAvailability Availability { get; }

    /// <summary>The running version, for messages.</summary>
    string CurrentVersion { get; }

    /// <summary>Asks the feed for a newer release; null when there is none. Only called when <see cref="Availability"/> is
    /// <see cref="UpdateAvailability.Allowed"/>.</summary>
    Task<UpdateOffer?> CheckAsync(CancellationToken cancellationToken);

    /// <summary>Downloads (and verifies) <paramref name="offer"/> into the install's package folder. Installs nothing.</summary>
    Task DownloadAsync(UpdateOffer offer, Action<int>? progress, CancellationToken cancellationToken);

    /// <summary>
    /// Records that the downloaded <paramref name="offer"/> is to be applied after this process has exited, and whether
    /// Folio should be started again afterwards. Nothing happens now: the shell hands it to the updater only at the very
    /// end of <c>Main</c>, after the exit flow and every store has been flushed. A later call replaces an earlier one.
    /// </summary>
    void ApplyAfterExit(UpdateOffer offer, bool restart);
}
