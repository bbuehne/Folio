using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.Settings;

namespace Folio.ViewModels.Settings;

/// <summary>
/// The wording and limits of one <see cref="StringListEditorViewModel"/>: what an entry is called, the texts a screen reader hears
/// and how long and how many entries are allowed. Everything that differs between list settings is here, so both lists
/// (<c>history.exclude</c> and <c>search.excludedFolders</c>) share one editor and one template.
/// </summary>
/// <param name="MaxCount">Most entries the list holds.</param>
/// <param name="MaxLength">Most characters of one entry the box accepts.</param>
/// <param name="Singular">What one entry is called ("folder").</param>
/// <param name="Plural">What several are called ("folders").</param>
/// <param name="EmptySummary">What the summary says for an empty list.</param>
/// <param name="SummarySuffix">Text between the count and the closing full stop of a non-empty summary (" added"), or empty.</param>
/// <param name="EditNamePrefix">Accessible name of an entry's box, before the entry ("Excluded folder ").</param>
/// <param name="RemoveNameSuffix">Accessible name of a Remove button, after the entry (" from the excluded folders").</param>
/// <param name="ListName">Accessible name of the list.</param>
/// <param name="EntryHelp">Help text of an entry's box.</param>
/// <param name="NewName">Accessible name of the add box.</param>
/// <param name="NewHelp">Help text of the add box.</param>
/// <param name="AddName">Accessible name of the Add button.</param>
public sealed record StringListEditorSpec(
    int MaxCount,
    int MaxLength,
    string Singular,
    string Plural,
    string EmptySummary,
    string SummarySuffix,
    string EditNamePrefix,
    string RemoveNameSuffix,
    string ListName,
    string EntryHelp,
    string NewName,
    string NewHelp,
    string AddName);

/// <summary>
/// The editable list of a string-list setting: add, edit (saved when the box loses focus) and remove, written once for every list
/// setting (<c>history.exclude</c>, folio-a0n.4; <c>search.excludedFolders</c>, folio-y2u.12; one editor for both, folio-d5g).
/// An invalid entry shows why and is not saved; the stored list only ever holds valid entries.
/// </summary>
public sealed partial class StringListEditorViewModel : ObservableObject
{
    private readonly Func<StringListSetting> _stored;
    private readonly Func<IReadOnlyList<string>, bool> _commit;
    private readonly Func<string, string?> _validate;
    private readonly Func<bool> _canEdit;
    private readonly StringListEditorSpec _spec;
    private readonly ObservableCollection<StringListRowViewModel> _rows = [];
    private readonly RelayCommand _addCommand;
    private string _newText = string.Empty;
    private string? _newError;

    /// <param name="stored">The list now in the store.</param>
    /// <param name="commit">Stores a new list; false when the store refused it (the owner shows why and reloads).</param>
    /// <param name="validate">The problem with an entry (a lower-case phrase), or null when it is acceptable.</param>
    /// <param name="canEdit">False while the settings file cannot be written.</param>
    /// <param name="spec">The wording and limits of this list.</param>
    internal StringListEditorViewModel(
        Func<StringListSetting> stored,
        Func<IReadOnlyList<string>, bool> commit,
        Func<string, string?> validate,
        Func<bool> canEdit,
        StringListEditorSpec spec)
    {
        _stored = stored;
        _commit = commit;
        _validate = validate;
        _canEdit = canEdit;
        _spec = spec;
        Rows = new ReadOnlyObservableCollection<StringListRowViewModel>(_rows);
        _addCommand = new RelayCommand(Add, () => _canEdit() && _newText.Length > 0);
        Sync();
    }

    /// <summary>Accessible name of the list.</summary>
    public string ListName => _spec.ListName;

    /// <summary>Most characters of one entry the boxes accept.</summary>
    public int MaxLength => _spec.MaxLength;

    /// <summary>Help text of an entry's box.</summary>
    public string EntryHelp => _spec.EntryHelp;

    /// <summary>Accessible name of the add box.</summary>
    public string NewName => _spec.NewName;

    /// <summary>Help text of the add box.</summary>
    public string NewHelp => _spec.NewHelp;

    /// <summary>Accessible name of the Add button.</summary>
    public string AddName => _spec.AddName;

    /// <summary>The entries, in the order they are stored. Each row edits and removes itself.</summary>
    public ReadOnlyObservableCollection<StringListRowViewModel> Rows { get; }

    /// <summary>True when the list has at least one entry.</summary>
    public bool HasItems => _rows.Count > 0;

    /// <summary>What the list holds, e.g. "No names added yet." or "4 folders." (announced context for the list).</summary>
    public string Summary => _rows.Count == 0
        ? _spec.EmptySummary
        : SettingsCatalog.Quantity(_rows.Count, _spec.Singular, _spec.Plural) + _spec.SummarySuffix + ".";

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

    internal string EditName(string entry) => _spec.EditNamePrefix + entry;

    internal string RemoveName(string entry) => "Remove " + entry + _spec.RemoveNameSuffix;

    /// <summary>Null when <paramref name="text"/> can be added or can replace the entry of <paramref name="except"/>; otherwise why not (a sentence).</summary>
    private string? Check(string text, StringListRowViewModel? except)
    {
        if (_validate(text) is { } problem)
        {
            return char.ToUpperInvariant(problem[0]) + problem[1..] + ".";
        }

        if (_rows.Any(r => r != except && string.Equals(r.CommittedText, text, StringComparison.OrdinalIgnoreCase)))
        {
            return "That " + _spec.Singular + " is already in the list.";
        }

        if (except is null && _rows.Count >= _spec.MaxCount)
        {
            return $"The list can hold at most {_spec.MaxCount} {_spec.Plural}.";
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

    /// <summary>Help text of the text box.</summary>
    public string HelpText => _owner.EntryHelp;

    /// <summary>Most characters the text box accepts.</summary>
    public int MaxLength => _owner.MaxLength;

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
