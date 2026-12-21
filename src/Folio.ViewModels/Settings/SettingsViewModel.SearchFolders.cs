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
