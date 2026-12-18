using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.History;
using Folio.Core.Settings;

namespace Folio.ViewModels.Settings;

/// <summary>
/// The editable "Your own excluded names" list of the Local history group (<c>history.exclude</c>, ADR 0833 user patterns
/// addendum): add, edit and remove file-name patterns local history never records, besides the built-in list. An invalid entry
/// shows why and is not saved; the stored list only ever holds valid patterns.
/// </summary>
public sealed partial class SettingsViewModel
{
    private readonly ObservableCollection<HistoryExclusionRowViewModel> _historyExclusions = [];
    private RelayCommand _addHistoryExclusionCommand = null!;
    private string _newHistoryExclusionText = string.Empty;
    private string? _newHistoryExclusionError;

    /// <summary>The user's patterns, in the order they are stored. Each row edits and removes itself.</summary>
    public ReadOnlyObservableCollection<HistoryExclusionRowViewModel> UserHistoryExclusions { get; private set; } = null!;

    /// <summary>True when the user has added at least one pattern.</summary>
    public bool HasHistoryExclusions => _historyExclusions.Count > 0;

    /// <summary>"No names added yet." or "2 names added." (announced context for the list).</summary>
    public string HistoryExclusionsSummary => _historyExclusions.Count == 0
        ? "No names added yet."
        : SettingsCatalog.Quantity(_historyExclusions.Count, "name", "names") + " added.";

    /// <summary>The pattern being typed in the add box.</summary>
    public string NewHistoryExclusionText
    {
        get => _newHistoryExclusionText;
        set
        {
            if (SetProperty(ref _newHistoryExclusionText, value ?? string.Empty))
            {
                NewHistoryExclusionError = null;
                _addHistoryExclusionCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>Why <see cref="NewHistoryExclusionText"/> was not added (shown after "Add"), or null.</summary>
    public string? NewHistoryExclusionError
    {
        get => _newHistoryExclusionError;
        private set => SetProperty(ref _newHistoryExclusionError, value);
    }

    /// <summary>"Add": adds <see cref="NewHistoryExclusionText"/> when it is a valid, new pattern, otherwise shows <see cref="NewHistoryExclusionError"/>.</summary>
    public IRelayCommand AddHistoryExclusionCommand => _addHistoryExclusionCommand;

    private void InitializeHistoryExclusions()
    {
        UserHistoryExclusions = new ReadOnlyObservableCollection<HistoryExclusionRowViewModel>(_historyExclusions);
        _addHistoryExclusionCommand = new RelayCommand(AddHistoryExclusion, () => !_disposed && IsEditable && _newHistoryExclusionText.Length > 0);
        SyncHistoryExclusionRows();
    }

    private void AddHistoryExclusion()
    {
        string text = _newHistoryExclusionText.Trim();
        string? problem = ValidateExclusion(text, except: null);
        if (problem is not null)
        {
            NewHistoryExclusionError = problem;
            return;
        }

        if (CommitExclusions([.. _historyExclusions.Select(r => r.CommittedText), text]))
        {
            _newHistoryExclusionText = string.Empty;
            NewHistoryExclusionError = null;
            OnPropertyChanged(nameof(NewHistoryExclusionText));
            _addHistoryExclusionCommand.NotifyCanExecuteChanged();
        }
    }

    internal void RemoveHistoryExclusion(HistoryExclusionRowViewModel row) =>
        CommitExclusions([.. _historyExclusions.Where(r => r != row).Select(r => r.CommittedText)]);

    internal void EditHistoryExclusion(HistoryExclusionRowViewModel row, string text)
    {
        string trimmed = text.Trim();
        row.Error = ValidateExclusion(trimmed, except: row);
        if (row.Error is not null || trimmed == row.CommittedText)
        {
            return;
        }

        // Set before the commit: the store's change reloads the rows, and a row that already holds the stored list is kept as it is.
        string[] list = [.. _historyExclusions.Select(r => r == row ? trimmed : r.CommittedText)];
        row.CommittedText = trimmed;
        row.SetTextFromModel(trimmed);
        CommitExclusions(list); // A refused write reloads the rows from the store (SaveError says why).
    }

    /// <summary>Null when <paramref name="text"/> can be added or can replace the pattern of <paramref name="except"/>; otherwise why not.</summary>
    private string? ValidateExclusion(string text, HistoryExclusionRowViewModel? except)
    {
        if (Folio.Core.History.HistoryExclusions.ValidatePattern(text) is { } problem)
        {
            return char.ToUpperInvariant(problem[0]) + problem[1..] + ".";
        }

        if (_historyExclusions.Any(r => r != except && string.Equals(r.CommittedText, text, StringComparison.OrdinalIgnoreCase)))
        {
            return "That name is already in the list.";
        }

        if (except is null && _historyExclusions.Count >= HistorySettings.MaxExcludePatterns)
        {
            return $"The list can hold at most {HistorySettings.MaxExcludePatterns} names.";
        }

        return null;
    }

    /// <summary>Stores <paramref name="patterns"/> as <c>history.exclude</c>; false when the store refused it (<see cref="SaveError"/> says why).</summary>
    private bool CommitExclusions(string[] patterns)
    {
        StringListSetting list = StringListSetting.From(patterns);
        SettingsUpdateResult result = _store.Update(s => s with { History = s.History with { Exclude = list } });
        SaveError = result.Success ? null : result.Error;
        Reload();
        return result.Success;
    }

    /// <summary>Makes the rows show the stored list, unless they already hold it (then a row's half-typed invalid text stays; a changed list rebuilds the rows).</summary>
    private void SyncHistoryExclusionRows()
    {
        StringListSetting stored = _shown.History.Exclude;
        if (_historyExclusions.Select(r => r.CommittedText).SequenceEqual(stored))
        {
            return;
        }

        _historyExclusions.Clear();
        foreach (string pattern in stored)
        {
            _historyExclusions.Add(new HistoryExclusionRowViewModel(this, pattern));
        }

        OnPropertyChanged(nameof(HasHistoryExclusions));
        OnPropertyChanged(nameof(HistoryExclusionsSummary));
    }
}

/// <summary>One user exclusion pattern of the Settings list: an editable name with its error and a Remove command.</summary>
public sealed partial class HistoryExclusionRowViewModel : ObservableObject
{
    private readonly SettingsViewModel _owner;
    private string _text;
    private string? _error;

    internal HistoryExclusionRowViewModel(SettingsViewModel owner, string pattern)
    {
        _owner = owner;
        _text = pattern;
        CommittedText = pattern;
        RemoveCommand = new RelayCommand(() => _owner.RemoveHistoryExclusion(this));
    }

    /// <summary>The pattern as typed. Setting it validates and, when valid and changed, saves it; otherwise <see cref="Error"/> says why and nothing is saved.</summary>
    public string Text
    {
        get => _text;
        set
        {
            if (SetProperty(ref _text, value ?? string.Empty))
            {
                _owner.EditHistoryExclusion(this, _text);
            }
        }
    }

    /// <summary>The last valid pattern, the one stored.</summary>
    public string CommittedText { get; internal set; }

    /// <summary>Why <see cref="Text"/> is not saved, or null.</summary>
    public string? Error
    {
        get => _error;
        internal set
        {
            if (SetProperty(ref _error, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => _error is not null;

    /// <summary>The accessible name of the text box.</summary>
    public string EditName => "Excluded name " + CommittedText;

    /// <summary>The accessible name of the Remove button.</summary>
    public string RemoveName => "Remove " + CommittedText + " from the excluded names";

    /// <summary>Removes the pattern from the list.</summary>
    public IRelayCommand RemoveCommand { get; }

    internal void SetTextFromModel(string text)
    {
        _text = text;
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(EditName));
        OnPropertyChanged(nameof(RemoveName));
    }
}
