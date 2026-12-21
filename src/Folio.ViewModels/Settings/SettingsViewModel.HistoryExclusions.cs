using Folio.Core.History;
using Folio.Core.Settings;

namespace Folio.ViewModels.Settings;

/// <summary>
/// The "Your own excluded names" list of the Local history group (<c>history.exclude</c>, ADR 0833 user patterns addendum): file-name
/// patterns local history never records, besides the built-in list. Backed by the shared <see cref="StringListEditorViewModel"/>
/// (folio-d5g); an invalid pattern shows why and is not saved.
/// </summary>
public sealed partial class SettingsViewModel
{
    /// <summary>The editable list of the user's excluded name patterns.</summary>
    public StringListEditorViewModel UserHistoryExclusions { get; private set; } = null!;

    private void InitializeHistoryExclusions() =>
        UserHistoryExclusions = new StringListEditorViewModel(
            () => _shown.History.Exclude,
            CommitHistoryExclusions,
            Folio.Core.History.HistoryExclusions.ValidatePattern,
            () => !_disposed && IsEditable,
            new StringListEditorSpec(
                MaxCount: HistorySettings.MaxExcludePatterns,
                MaxLength: 260,
                Singular: "name",
                Plural: "names",
                EmptySummary: "No names added yet.",
                SummarySuffix: " added",
                EditNamePrefix: "Excluded name ",
                RemoveNameSuffix: " from the excluded names",
                ListName: "Your own excluded names",
                EntryHelp: "A file name; * matches any characters and ? one character. Saved when you leave the box.",
                NewName: "New name for history to never keep",
                NewHelp: "A file name such as *.secret or private-notes.md. Press Enter to add it.",
                AddName: "Add name to the excluded names"));

    /// <summary>Stores <paramref name="patterns"/> as <c>history.exclude</c>; false when the store refused it (<see cref="SaveError"/> says why).</summary>
    private bool CommitHistoryExclusions(IReadOnlyList<string> patterns)
    {
        StringListSetting list = StringListSetting.From(patterns);
        SettingsUpdateResult result = _store.Update(s => s with { History = s.History with { Exclude = list } });
        SaveError = result.Success ? null : result.Error;
        Reload();
        return result.Success;
    }
}
