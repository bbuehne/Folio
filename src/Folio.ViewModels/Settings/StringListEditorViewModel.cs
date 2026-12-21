using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.Settings;

namespace Folio.ViewModels.Settings;

/// <summary>
/// The editable list of a string-list setting, the same add, edit (saved when the box loses focus) and remove behaviour as the
/// "Your own excluded names" list of Local history (<c>history.exclude</c>, folio-a0n.4), written once so a further list setting
/// does not copy it (first user: <c>search.excludedFolders</c>, folio-y2u.12). An invalid entry shows why and is not saved; the
/// stored list only ever holds valid entries. The history list keeps its own copy for now (folio-y2u.12 follow-up).
/// </summary>
public sealed partial class StringListEditorViewModel : ObservableObject
{
    private readonly Func<StringListSetting> _stored;
    private readonly Func<IReadOnlyList<string>, bool> _commit;
    private readonly Func<string, string?> _validate;
    private readonly Func<bool> _canEdit;
    private readonly int _maxCount;
    private readonly string _singular;
    private readonly string _plural;
    private readonly string _emptySummary;
    private readonly string _editNamePrefix;
    private readonly string _removeNameSuffix;
    private readonly ObservableCollection<StringListRowViewModel> _rows = [];
    private readonly RelayCommand _addCommand;
    private string _newText = string.Empty;
    private string? _newError;

    /// <param name="stored">The list now in the store.</param>
    /// <param name="commit">Stores a new list; false when the store refused it (the owner shows why and reloads).</param>
    /// <param name="validate">The problem with an entry (a lower-case phrase), or null when it is acceptable.</param>
    /// <param name="canEdit">False while the settings file cannot be written.</param>
    /// <param name="maxCount">Most entries the list holds.</param>
    /// <param name="singular">What one entry is called ("folder").</param>
    /// <param name="plural">What several are called ("folders").</param>
    /// <param name="emptySummary">What the summary says for an empty list.</param>
    /// <param name="editNamePrefix">Accessible name of an entry's box, before the entry ("Excluded folder ").</param>
    /// <param name="removeNameSuffix">Accessible name of a Remove button, after the entry (" from the excluded folders").</param>
    internal StringListEditorViewModel(
        Func<StringListSetting> stored,
        Func<IReadOnlyList<string>, bool> commit,
        Func<string, string?> validate,
        Func<bool> canEdit,
        int maxCount,
        string singular,
        string plural,
        string emptySummary,
        string editNamePrefix,
        string removeNameSuffix)
    {
        _stored = stored;
        _commit = commit;
        _validate = validate;
        _canEdit = canEdit;
        _maxCount = maxCount;
        _singular = singular;
        _plural = plural;
        _emptySummary = emptySummary;
        _editNamePrefix = editNamePrefix;
        _removeNameSuffix = removeNameSuffix;
        Rows = new ReadOnlyObservableCollection<StringListRowViewModel>(_rows);
        _addCommand = new RelayCommand(Add, () => _canEdit() && _newText.Length > 0);
        Sync();
    }

    /// <summary>The entries, in the order they are stored. Each row edits and removes itself.</summary>
    public ReadOnlyObservableCollection<StringListRowViewModel> Rows { get; }

    /// <summary>True when the list has at least one entry.</summary>
    public bool HasItems => _rows.Count > 0;

    /// <summary>"No folders are skipped." or "4 folders skipped." (announced context for the list).</summary>
    public string Summary => _rows.Count == 0 ? _emptySummary : SettingsCatalog.Quantity(_rows.Count, _singular, _plural) + ".";

    /// <summary>The entry being typed in the add box.</summary>
    public string NewText
    {
        get => _newText;
        set
        {
            if (SetProperty(ref _newText, value ?? string.Empty))
            {
                NewError = null;
                _addCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>Why <see cref="NewText"/> was not added (shown after "Add"), or null.</summary>
    public string? NewError
    {
        get => _newError;
        private set => SetProperty(ref _newError, value);
    }

    /// <summary>"Add": adds <see cref="NewText"/> when it is a valid, new entry, otherwise shows <see cref="NewError"/>.</summary>
    public IRelayCommand AddCommand => _addCommand;

    /// <summary>Re-evaluates whether Add can run (the owner calls it when editing is enabled or disabled).</summary>
    internal void NotifyCanEditChanged() => _addCommand.NotifyCanExecuteChanged();

    /// <summary>Makes the rows show the stored list, unless they already hold it (then a row's half-typed invalid text stays; a changed list rebuilds the rows).</summary>
    internal void Sync()
    {
        StringListSetting stored = _stored();
        if (_rows.Select(r => r.CommittedText).SequenceEqual(stored))
        {
            return;
        }

        _rows.Clear();
        foreach (string entry in stored)
        {
            _rows.Add(new StringListRowViewModel(this, entry));
        }

        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(Summary));
    }

    private void Add()
    {
        string text = _newText.Trim();
        string? problem = Check(text, except: null);
        if (problem is not null)
        {
            NewError = problem;
            return;
        }

        if (_commit([.. _rows.Select(r => r.CommittedText), text]))
        {
            _newText = string.Empty;
            NewError = null;
            OnPropertyChanged(nameof(NewText));
            _addCommand.NotifyCanExecuteChanged();
        }
    }

    internal void Remove(StringListRowViewModel row) =>
        _commit([.. _rows.Where(r => r != row).Select(r => r.CommittedText)]);

    internal void Edit(StringListRowViewModel row, string text)
    {
        string trimmed = text.Trim();
        row.Error = Check(trimmed, except: row);
        if (row.Error is not null || trimmed == row.CommittedText)
        {
            return;
        }

        // Set before the commit: the store's change reloads the rows, and a row that already holds the stored list is kept as it is.
        string[] list = [.. _rows.Select(r => r == row ? trimmed : r.CommittedText)];
        row.CommittedText = trimmed;
        row.SetTextFromModel(trimmed);
        _commit(list); // A refused write reloads the rows from the store.
    }

    internal string EditName(string entry) => _editNamePrefix + entry;

    internal string RemoveName(string entry) => "Remove " + entry + _removeNameSuffix;

    /// <summary>Null when <paramref name="text"/> can be added or can replace the entry of <paramref name="except"/>; otherwise why not (a sentence).</summary>
    private string? Check(string text, StringListRowViewModel? except)
    {
        if (_validate(text) is { } problem)
        {
            return char.ToUpperInvariant(problem[0]) + problem[1..] + ".";
        }

        if (_rows.Any(r => r != except && string.Equals(r.CommittedText, text, StringComparison.OrdinalIgnoreCase)))
        {
            return "That " + _singular + " is already in the list.";
        }

        if (except is null && _rows.Count >= _maxCount)
        {
            return $"The list can hold at most {_maxCount} {_plural}.";
        }

        return null;
    }
}

/// <summary>One entry of a <see cref="StringListEditorViewModel"/>: an editable text with its error and a Remove command.</summary>
public sealed partial class StringListRowViewModel : ObservableObject
{
    private readonly StringListEditorViewModel _owner;
    private string _text;
    private string? _error;

    internal StringListRowViewModel(StringListEditorViewModel owner, string entry)
    {
        _owner = owner;
        _text = entry;
        CommittedText = entry;
        RemoveCommand = new RelayCommand(() => _owner.Remove(this));
    }

    /// <summary>The entry as typed. Setting it validates and, when valid and changed, saves it; otherwise <see cref="Error"/> says why and nothing is saved.</summary>
    public string Text
    {
        get => _text;
        set
        {
            if (SetProperty(ref _text, value ?? string.Empty))
            {
                _owner.Edit(this, _text);
            }
        }
    }

    /// <summary>The last valid entry, the one stored.</summary>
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
    public string EditName => _owner.EditName(CommittedText);

    /// <summary>The accessible name of the Remove button.</summary>
    public string RemoveName => _owner.RemoveName(CommittedText);

    /// <summary>Removes the entry from the list.</summary>
    public IRelayCommand RemoveCommand { get; }

    internal void SetTextFromModel(string text)
    {
        _text = text;
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(EditName));
        OnPropertyChanged(nameof(RemoveName));
    }
}
