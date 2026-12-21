using Folio.Core.Documents;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels;

/// <summary>
/// What keeps a save from destroying a newer version another program wrote (folio-yzu.1, ADR 0853): the look at the file right
/// before every write, and what happens to a version that arrives between that look and the write.
/// </summary>
public sealed partial class DocumentTabViewModel
{
    /// <summary>Where a version a save displaced is copied (<see cref="AppViewModel.AttachKeptVersions"/>); null for a lone tab in tests.</summary>
    internal KeptVersionStore? KeptVersions { get; set; }

    /// <summary>
    /// Test seam: replaces the read of the file's hash for the check before a save (default:
    /// <see cref="DocumentFile.ReadDiskVersionAsync"/>). Production code never sets it.
    /// </summary>
    internal Func<string, CancellationToken, Task<string>>? DiskHashReader { get; set; }

    /// <summary>What the file holds now. Reads off the UI thread; one read of the whole file.</summary>
    private async Task<DiskVersion> ReadDiskVersionAsync(string path, CancellationToken cancellationToken)
    {
        if (DiskHashReader is not { } reader)
        {
            return await DocumentFile.ReadDiskVersionAsync(path, cancellationToken).ConfigureAwait(true);
        }

        try
        {
            return new DiskVersion(DiskVersionStatus.Present, await reader(path, cancellationToken).ConfigureAwait(true));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new DiskVersion(DiskVersionStatus.Unreadable, Error: e.Message);
        }
    }

    /// <summary>
    /// Whether saving over what <paramref name="disk"/> found needs the user's consent. The same bytes Folio last read or wrote do
    /// not; anything else does, also a file that cannot be read. A missing file holds nothing to lose: a manual save recreates it as
    /// it always did, except in a Static tab, where nothing would have reported the deletion (ADR 0838); autosave never brings back a
    /// file someone deleted.
    /// </summary>
    private bool ConflictsWith(DiskVersion disk, bool autosave) => disk.Status switch
    {
        DiskVersionStatus.Present => !disk.Is(_document.Disk?.Sha256),
        DiskVersionStatus.Missing => autosave || _watchMode == Core.Changes.WatchMode.Static,
        _ => true,
    };

    /// <summary>Asks before a save replaces a version on disk that Folio did not load or write.</summary>
    private Task<bool> ConfirmOverwriteAsync(DiskVersion disk) => _dialogs.ConfirmAsync(disk.Status == DiskVersionStatus.Unreadable
        ? new ConfirmRequest(
            "Cannot check the file on disk",
            $"\"{_title}\" could not be read, so Folio cannot tell whether another program changed it ({disk.Error}). Saving replaces whatever is there with the content in Folio.",
            "Overwrite")
        : new ConfirmRequest(
            "File changed on disk",
            $"\"{_title}\" was changed on disk after it was loaded. Saving replaces those changes with the content in Folio.",
            "Overwrite"));

    /// <summary>What the write may replace: the version the buffer is based on and the one the check just saw (the same, or confirmed).</summary>
    private SaveGuard GuardFor(DiskVersion disk) =>
        new([.. new[] { _document.Disk?.Sha256, disk.Sha256 }.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)], KeptVersions);

    /// <summary>
    /// After a write: queues for local history, in this order, the version the user agreed to replace if the monitor had not reported
    /// it, the version the write displaced unseen, and the saved version. Returns the task that says whether history holds the
    /// displaced one; null when nothing was displaced.
    /// </summary>
    private Task<bool>? RecordSaveAndReplaced(SaveResult result, TextDocument snapshot, DiskVersion? replaced)
    {
        string? known = snapshot.Disk?.Sha256;
        if (replaced is { Status: DiskVersionStatus.Present, Bytes: { } bytes, Sha256: { } sha }
            && !replaced.Is(known)
            && !string.Equals(ExternalChange.Machine?.LastSeenSha256, sha, StringComparison.OrdinalIgnoreCase))
        {
            _ = History?.KeepReplacedAsync(result.Disk.Path, bytes, sha, known);
        }

        Task<bool>? kept = null;
        if (result.Displaced is { } displaced)
        {
            kept = displaced is { Bytes: { } other, Sha256: { } otherSha } && History is { } history
                ? history.KeepReplacedAsync(result.Disk.Path, other, otherSha, replaced?.Sha256 ?? known)
                : Task.FromResult(false);
        }

        RecordSave(result, snapshot); // the exact bytes written (ADR 0833); only queues, never fails the save
        return kept;
    }

    /// <summary>Tells the user that another program wrote during the save, and where its version is.</summary>
    private async Task ReportDisplacedAsync(DisplacedVersion displaced, Task<bool> inHistory)
    {
        string where;
        if (await inHistory.ConfigureAwait(true))
        {
            KeptVersions?.Release(displaced.Path); // history holds it now; one copy is enough
            where = "Its version was kept: open View > Local History to see it or put it back.";
        }
        else
        {
            where = $"Its version was kept in this file:\n{displaced.Path}";
        }

        await _dialogs.ShowErrorAsync(
            $"\"{_title}\" was also changed by another program",
            (displaced.Sha256 is null
                ? "Another program may have written this file at the moment Folio saved it (Folio could not check). "
                : "Another program wrote this file at the moment Folio saved it. ")
            + $"Your version is on disk now. {where}").ConfigureAwait(true);
    }
}
