using Folio.Core.Documents;
using Folio.Core.Watching;
using Folio.ViewModels.Editor;
using Folio.ViewModels.ExternalChanges;

namespace Folio.ViewModels;

/// <summary>The tab's side of external change detection (SPEC 5.4, ADR 0347, 0348).</summary>
public sealed partial class DocumentTabViewModel
{
    /// <summary>
    /// The "changed on disk" notice of this tab and its actions, for the banner and the tab marker (folio-e33.5). Always
    /// present; it shows nothing until the change service (<see cref="ExternalChangeService"/>) tracks the tab and the file changes.
    /// </summary>
    public ExternalChangeViewModel ExternalChange { get; }

    /// <summary>
    /// The change monitor, set by <see cref="ExternalChangeService"/> while it tracks the tab: Save and Save As announce their
    /// writes to it before the first byte (ADR 0341), so Folio's own saves never raise a notice. Null: saves announce nothing.
    /// </summary>
    internal ISelfSaveRegistry? SelfSaveRegistry { get; set; }

    /// <summary>The editor page showing this tab, set by its <see cref="BridgeSession"/> while attached; null when no page exists.</summary>
    internal IEditorPageLink? PageLink { get; set; }

    /// <summary>
    /// Replaces the buffer with <paramref name="reloaded"/>, the file as decoded from disk, which becomes the baseline (the tab
    /// is clean). Raises <see cref="DocumentChanged"/> with <see cref="DocumentChangeCause.ExternalReload"/>. The caller
    /// decides whether this may discard edits (only an explicit, confirmed Reload may; ADR 0347).
    /// </summary>
    internal void ApplyReload(TextDocument reloaded)
    {
        ArgumentNullException.ThrowIfNull(reloaded);
        if (reloaded.Disk is null)
        {
            throw new ArgumentException("A reloaded document comes from a file.", nameof(reloaded));
        }

        _baseline = reloaded;
        SetBaselineKnown();
        ReplaceForExternalReload(reloaded); // the page highlights what changed (ADR 0352)
        _ = RefreshFileAttributesAsync();
    }

    /// <summary>
    /// The file on disk holds exactly the buffer's content (<paramref name="disk"/> compares <c>Same</c>): its disk state and
    /// document become the baseline, so the tab is clean, without touching the text the editor shows.
    /// </summary>
    internal void AdoptDisk(TextDocument disk)
    {
        ArgumentNullException.ThrowIfNull(disk);
        DiskState state = disk.Disk ?? throw new ArgumentException("The adopted document comes from a file.", nameof(disk));
        _baseline = disk;
        SetBaselineKnown();
        ReplaceForExternalReload(_document.WithDisk(state)); // same text: the page gets no edit
    }

    /// <summary>
    /// "Keep open as unsaved" for a deleted file: the text stays, and the tab is dirty until it is saved (which recreates the
    /// file) because nothing on disk matches it any more.
    /// </summary>
    internal void KeepAsUnsaved()
    {
        MarkBaselineUnknown();
        RefreshDerived();
    }
}
