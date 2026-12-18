namespace Folio.Core.Changes;

/// <summary>
/// How one open tab follows its file on disk (ADR 0838). Owned per tab; the default for new tabs is the
/// <c>watchMode.default</c> setting. <see cref="Live"/> is the zero value so an uninitialised mode keeps watching.
/// </summary>
public enum WatchMode
{
    /// <summary>The file is watched and a clean buffer reloads by itself (with change marks); a dirty one gets the Diverged notice.</summary>
    Live = 0,

    /// <summary>The file is watched and a change shows the "Changed on disk" notice; it is loaded on the user's command.</summary>
    Monitored = 1,

    /// <summary>
    /// The file is not watched: nothing is read or reported. Save first compares the file on disk with the last version Folio
    /// read or wrote and asks before overwriting a different one; autosave never overwrites it.
    /// </summary>
    Static = 2,
}
