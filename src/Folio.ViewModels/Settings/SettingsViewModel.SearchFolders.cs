using Folio.Core.Settings;

namespace Folio.ViewModels.Settings;

/// <summary>
/// The "Folders Find in Files and Quick Open skip" list of the Files page (<c>search.excludedFolders</c>, ADR 0508 addendum,
/// folio-y2u.12): add, edit and remove folder names, backed by the shared <see cref="StringListEditorViewModel"/>. Reset to default
/// is the row's own Reset button (every row has one), which removes the key from the file.
/// </summary>
public sealed partial class SettingsViewModel
{
    /// <summary>The editable list of skipped folder names.</summary>
    public StringListEditorViewModel ExcludedFolders { get; private set; } = null!;

    private void InitializeExcludedFolders() =>
        ExcludedFolders = new StringListEditorViewModel(
            () => _shown.Search.ExcludedFolders,
            CommitExcludedFolders,
            Folio.Core.Workspace.WorkspaceDefaults.ValidateFolderName,
            () => !_disposed && IsEditable,
            new StringListEditorSpec(
                MaxCount: Folio.Core.Workspace.WorkspaceDefaults.MaxExcludedFolders,
                MaxLength: 255,
                Singular: "folder",
                Plural: "folders",
                EmptySummary: IsMac ? "No folders are skipped: Go to File looks everywhere." : "No folders are skipped: Find in Files and Quick Open look everywhere.",
                SummarySuffix: string.Empty,
                EditNamePrefix: "Skipped folder ",
                RemoveNameSuffix: " from the skipped folders",
                ListName: "Skipped folders",
                EntryHelp: "A folder name such as node_modules, not a path. Saved when you leave the box.",
                NewName: IsMac ? "New folder for Go to File to skip" : "New folder for Find in Files and Quick Open to skip",
                NewHelp: "A folder name such as dist or .venv, not a path. Press Enter to add it.",
                AddName: "Add folder to the skipped folders"));

    /// <summary>Stores <paramref name="names"/> as <c>search.excludedFolders</c>; false when the store refused it (<see cref="SaveError"/> says why).</summary>
    private bool CommitExcludedFolders(IReadOnlyList<string> names)
    {
        StringListSetting list = StringListSetting.From(names);
        SettingsUpdateResult result = _store.Update(s => s with { Search = s.Search with { ExcludedFolders = list } });
        SaveError = result.Success ? null : result.Error;
        Reload();
        return result.Success;
    }
}
