using Folio.Core.Documents;
using Folio.ViewModels.Documents;

namespace Folio.ViewModels;

public sealed partial class DocumentTabViewModel
{
    /// <summary>
    /// The tab's file was renamed or moved by Folio (the workspace tree's Rename, ADR 0524): the tab now belongs to
    /// <paramref name="newPath"/>. Text, encoding, line endings and unsaved changes are kept exactly; only the path (and so the
    /// title and format) changes. Raises <see cref="DocumentChanged"/> with <see cref="DocumentChangeCause.Moved"/>, so the change
    /// watch moves to the new path and the page learns the new language. Does nothing for an untitled tab.
    /// </summary>
    internal void FollowMove(string newPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newPath);
        if (_filePath is null)
        {
            return;
        }

        string full = Path.GetFullPath(newPath);
        if (_baseline.Disk is { } baselineDisk)
        {
            _baseline = _baseline.WithDisk(baselineDisk with { Path = full });
        }

        TextDocument next = _document.Disk is { } disk ? _document.WithDisk(disk with { Path = full }) : _document;
        _filePath = full;
        _format = FormatInfo.FromPath(full);
        if (!_format.AvailableViewModes.Contains(_viewMode))
        {
            _viewMode = ViewMode.Raw; // The new format has no rendered view.
        }

        _title = ComputeTitle();
        OnPropertyChanged(nameof(FilePath));
        OnPropertyChanged(nameof(TabToolTip));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Format));
        OnPropertyChanged(nameof(AvailableViewModes));
        OnPropertyChanged(nameof(ViewMode));
        Replace(next, DocumentChangeCause.Moved);
        History?.Moved(full, next.Disk?.Sha256); // the same content under the new path (ADR 0833); no read
    }
}
