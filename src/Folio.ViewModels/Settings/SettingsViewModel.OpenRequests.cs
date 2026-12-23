using Folio.Core.OpenRequests;
using Folio.Core.Settings;

namespace Folio.ViewModels.Settings;

/// <summary>The "Open requests" part of the Connections page (ADR 0881): the switch and the list of project folders that are not asked about.</summary>
public sealed partial class SettingsViewModel
{
    /// <summary>Programs may ask to open a project file (<c>connections.openRequests</c>, off by default).</summary>
    public bool OpenRequests
    {
        get => _shown.Connections.OpenRequests;
        set => Commit(_shown.Connections.OpenRequests == value, s => s with { Connections = s.Connections with { OpenRequests = value } }, nameof(OpenRequests));
    }

    /// <summary>The editable list of allowed folders.</summary>
    public StringListEditorViewModel OpenRequestFolderList { get; private set; } = null!;

    private void InitializeOpenRequests() =>
        OpenRequestFolderList = new StringListEditorViewModel(
            () => _shown.Connections.OpenRequestFolders,
            CommitOpenRequestFolders,
            OpenRequestFolders.Validate,
            () => !_disposed && IsEditable,
            new StringListEditorSpec(
                MaxCount: OpenRequestFolders.MaxCount,
                MaxLength: OpenFileRequestFormat.MaxPathLength,
                Singular: "folder",
                Plural: "folders",
                EmptySummary: "No folders: Folio asks the first time a program wants to open a file of a project.",
                SummarySuffix: string.Empty,
                EditNamePrefix: "Allowed folder ",
                RemoveNameSuffix: " from the allowed folders",
                ListName: "Allowed folders",
                EntryHelp: "The full path of a project's folder. Saved when you leave the box.",
                NewName: "New folder to allow",
                NewHelp: "The full path of a project's folder, such as C:\\Projects\\Site. Press Enter to add it.",
                AddName: "Add folder to the allowed folders"));

    private bool CommitOpenRequestFolders(IReadOnlyList<string> folders)
    {
        StringListSetting list = StringListSetting.From(folders.Select(OpenRequestFolders.Normalize).Distinct(OpenRequestFolders.Comparer));
        SettingsUpdateResult result = _store.Update(s => s with { Connections = s.Connections with { OpenRequestFolders = list } });
        SaveError = result.Success ? null : result.Error;
        Reload();
        return result.Success;
    }
}
