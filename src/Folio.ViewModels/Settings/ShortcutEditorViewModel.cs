using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Settings;

/// <summary>One command on the Keyboard page.</summary>
public sealed class ShortcutRowViewModel : ObservableObject
{
    private string? _gesture;
    private bool _isChanged;

    internal ShortcutRowViewModel(FolioCommand command)
    {
        Command = command;
        IsEditable = ShortcutResolver.IsEditable(command);
        _gesture = command.ShownShortcut;
    }

    internal FolioCommand Command { get; }

    /// <summary>The command id.</summary>
    public string Id => Command.Id;

    /// <summary>The command's name, as in the menus and the palette.</summary>
    public string Name => Command.DisplayName;

    /// <summary>File, Edit, View and so on.</summary>
    public string Category => Command.Category;

    /// <summary>False for keys that belong to one part of the window or to the editor: they are listed, with <see cref="Note"/>.</summary>
    public bool IsEditable { get; }

    /// <summary>The canonical shortcut in effect, null for none.</summary>
    public string? Gesture
    {
        get => _gesture;
        internal set
        {
            if (SetProperty(ref _gesture, value))
            {
                OnPropertyChanged(nameof(ShortcutText));
                OnPropertyChanged(nameof(AccessibleName));
            }
        }
    }

    /// <summary>The shortcut as printed on the keys, or "None".</summary>
    public string ShortcutText => _gesture is null ? "None" : Commands.Gesture.ToDisplayText(_gesture, Command.Platform);

    /// <summary>True when the user set or removed this command's shortcut.</summary>
    public bool IsChanged
    {
        get => _isChanged;
        internal set
        {
            if (SetProperty(ref _isChanged, value))
            {
                OnPropertyChanged(nameof(Note));
                OnPropertyChanged(nameof(HasNote));
                OnPropertyChanged(nameof(AccessibleName));
            }
        }
    }

    /// <summary>"Changed", or for a fixed key where it works; empty for the rest.</summary>
    public string Note => _isChanged ? "Changed" : IsEditable ? string.Empty : "Fixed" + (Command.GestureScope is { } scope ? ", " + scope : string.Empty);

    /// <summary>True when <see cref="Note"/> says something.</summary>
    public bool HasNote => Note.Length > 0;

    /// <summary>"Save, File, Ctrl+S, Changed".</summary>
    public string AccessibleName => string.Join(", ", new[] { Name, Category, _gesture is null ? "no shortcut" : ShortcutText, Note }.Where(t => t.Length > 0));

    internal bool Matches(string search)
    {
        // "Ctrl+S" is that key, not every shortcut that starts so; "Ctrl+Shift" is not a whole shortcut and is looked for as text.
        if (search.Contains('+', StringComparison.Ordinal) && Commands.Gesture.Normalize(search, Command.Platform) is { } gesture)
        {
            return Commands.Gesture.Same(gesture, _gesture);
        }

        string text = string.Join(' ', Name, Category, ShortcutText, _gesture, Note);
        return search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).All(t => text.Contains(t, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// The Keyboard page of the settings window (ADR 0866): every command with its shortcut, and changing one by pressing the keys. The
/// view feeds key presses to <see cref="Record"/> while <see cref="IsRecording"/>; nothing is stored before the rules and conflicts are
/// clear, and a shortcut another command has moves only after <see cref="AcceptCommand"/>. The rows are resolved from the stored settings
/// with the same <see cref="ShortcutResolver"/> as the running shortcuts.
/// </summary>
public sealed class ShortcutEditorViewModel : ObservableObject
{
    private readonly IReadOnlyList<FolioCommand> _commands;
    private readonly Func<ShortcutOverrides> _stored;
    private readonly Func<Func<ShortcutOverrides, ShortcutOverrides>, bool> _commit;
    private readonly IDialogService _dialogs;
    private readonly Func<bool> _canEdit;
    private readonly Func<string, string?>? _characterTypedBy;
    private readonly ShortcutPlatform _platform;
    private readonly ShortcutRowViewModel[] _all;
    private readonly ShortcutRowViewModel[] _listed;
    private ResolvedShortcuts _resolved = ResolvedShortcuts.Empty;
    private ShortcutRowViewModel? _selected;
    private string _searchText = string.Empty;
    private bool _isRecording;
    private Candidate? _candidate;
    private string _status = string.Empty;
    private string _error = string.Empty;

    /// <param name="commands">All commands, in display order.</param>
    /// <param name="stored">The overrides as stored now.</param>
    /// <param name="commit">Changes the stored overrides; false when that failed (the window shows why).</param>
    /// <param name="dialogs">Asks before Reset all.</param>
    /// <param name="canEdit">False while settings.json cannot be written.</param>
    /// <param name="characterTypedBy">The character a gesture with Ctrl+Alt types on the current keyboard layout (AltGr), or null.</param>
    /// <param name="platform">Whose keyboard the shortcuts are for.</param>
    /// <param name="offers">Whether the shell offers a command; the others keep their keys but are not listed. Null lists all.</param>
    internal ShortcutEditorViewModel(
        IReadOnlyList<FolioCommand> commands,
        Func<ShortcutOverrides> stored,
        Func<Func<ShortcutOverrides, ShortcutOverrides>, bool> commit,
        IDialogService dialogs,
        Func<bool> canEdit,
        Func<string, string?>? characterTypedBy,
        ShortcutPlatform platform = ShortcutPlatform.Windows,
        Func<string, bool>? offers = null)
    {
        _commands = commands;
        _stored = stored;
        _commit = commit;
        _dialogs = dialogs;
        _canEdit = canEdit;
        _characterTypedBy = characterTypedBy;
        _platform = platform;
        _all = [.. commands.Select(c => new ShortcutRowViewModel(c))];
        _listed = [.. _all.Where(r => offers?.Invoke(r.Id) ?? true)];
        ChangeCommand = new RelayCommand(StartRecording, () => CanChange && !IsBusy);
        RemoveCommand = new RelayCommand(Remove, () => CanChange && !IsBusy && _selected!.Gesture is not null);
        ResetCommand = new RelayCommand(Reset, () => CanChange && !IsBusy && _selected!.IsChanged);
        ResetAllCommand = new AsyncRelayCommand(ResetAllAsync, () => _canEdit() && !IsBusy && _all.Any(r => r.IsChanged));
        AcceptCommand = new RelayCommand(Accept, () => _candidate is not null && _canEdit());
        CancelCommand = new RelayCommand(Cancel, () => IsBusy);
        Sync();
    }

    /// <summary>The rows that match <see cref="SearchText"/>; a row that stays keeps its place in the list (ADR 0861).</summary>
    public ObservableCollection<ShortcutRowViewModel> Rows { get; } = [];

    /// <summary>The command the buttons work on.</summary>
    public ShortcutRowViewModel? SelectedRow
    {
        get => _selected;
        set
        {
            if (ReferenceEquals(value, _selected))
            {
                return;
            }

            if (IsBusy)
            {
                End(string.Empty); // the recording was for the other command
            }

            _selected = value;
            Show(string.Empty);
            OnPropertyChanged();
            NotifyState();
        }
    }

    /// <summary>What the user looks for: words of a command's name or category, or keys ("Ctrl+S").</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? string.Empty))
            {
                Filter(keepSelected: false);
            }
        }
    }

    /// <summary>"62 commands, 2 changed" or "3 of 62 commands".</summary>
    public string Summary
    {
        get
        {
            int changed = _listed.Count(r => r.IsChanged);
            string count = Rows.Count == _listed.Length ? $"{_listed.Length} commands" : $"{Rows.Count} of {_listed.Length} commands";
            return changed == 0 ? count : $"{count}, {changed} changed";
        }
    }

    /// <summary>What settings.json asks for and does not get, one sentence per line; empty when all is well.</summary>
    public string ProblemsText => string.Join(Environment.NewLine, _resolved.Problems.Select(p => p.Message));

    /// <summary>True when <see cref="ProblemsText"/> says something.</summary>
    public bool HasProblems => _resolved.Problems.Count > 0;

    /// <summary>True while the next key press is taken as the new shortcut.</summary>
    public bool IsRecording => _isRecording;

    /// <summary>True while a chosen key waits for a yes, because it has a consequence.</summary>
    public bool IsAsking => _candidate is not null;

    /// <summary>Recording or asking: the buttons are Cancel and perhaps Accept.</summary>
    public bool IsBusy => _isRecording || _candidate is not null;

    /// <summary>The accept button: "Move it here" when another command loses the key, else "Use it anyway".</summary>
    public string AcceptText => _candidate is { Owner: not null } ? "Move it here" : "Use it anyway";

    /// <summary>What to do, what is asked, or what happened; announced politely.</summary>
    public string StatusText
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    /// <summary>Why a key was refused; announced at once.</summary>
    public string ErrorText
    {
        get => _error;
        private set => SetProperty(ref _error, value);
    }

    /// <summary>Starts taking the next key press for the selected command.</summary>
    public IRelayCommand ChangeCommand { get; }

    /// <summary>Leaves the selected command without a shortcut.</summary>
    public IRelayCommand RemoveCommand { get; }

    /// <summary>Gives the selected command its default shortcut back.</summary>
    public IRelayCommand ResetCommand { get; }

    /// <summary>Gives every command its default back, after a question.</summary>
    public IAsyncRelayCommand ResetAllCommand { get; }

    /// <summary>Uses the key that was asked about.</summary>
    public IRelayCommand AcceptCommand { get; }

    /// <summary>Ends recording or the question; nothing changes.</summary>
    public IRelayCommand CancelCommand { get; }

    private bool CanChange => _selected is { IsEditable: true } && _canEdit();

    /// <summary>Takes a key press while recording. <paramref name="gesture"/> is canonical, or null for a key that cannot be part of a shortcut. Escape cancels.</summary>
    public void Record(string? gesture)
    {
        if (!_isRecording || _selected is not { } row)
        {
            return;
        }

        if (gesture == "Escape")
        {
            Cancel();
            return;
        }

        if (gesture is null)
        {
            Show(StatusText, "That key cannot be used in a shortcut. Press another, or Escape to cancel.");
            return;
        }

        ShortcutCheck check = ShortcutPolicy.Check(gesture, _commands, _platform);
        if (check.IsRefused)
        {
            Show(StatusText, check.Message + " Press another key, or Escape to cancel.");
            return;
        }

        _isRecording = false;
        if (Gesture.Same(gesture, row.Gesture))
        {
            End($"{row.ShortcutText} is already the shortcut of \"{row.Name}\".");
            return;
        }

        Propose(row, gesture);
    }

    /// <summary>Ends a recording because the keyboard went elsewhere (another control, another window).</summary>
    public void StopRecording()
    {
        if (_isRecording)
        {
            Cancel();
        }
    }

    /// <summary>The stored settings changed, here or elsewhere: the rows show them.</summary>
    internal void Sync()
    {
        ShortcutOverrides stored = _stored();
        _resolved = ShortcutResolver.Resolve(_commands, stored, _platform);
        foreach (ShortcutRowViewModel row in _all)
        {
            row.Gesture = _resolved.Effective[row.Id] ?? row.Command.ScopedGesture;
            row.IsChanged = row.IsEditable && stored.Find(row.Id) is not null;
        }

        Filter(keepSelected: true);
        OnPropertyChanged(nameof(ProblemsText));
        OnPropertyChanged(nameof(HasProblems));
        NotifyState();
    }

    /// <summary>Asks, then gives every command its default. Entries of commands this Folio does not know stay in the file.</summary>
    internal async Task ResetAllAsync()
    {
        End(string.Empty);
        ShortcutRowViewModel[] changed = [.. _all.Where(r => r.IsChanged)];
        if (changed.Length == 0)
        {
            Show("Every command this version of Folio knows has its default shortcut.");
            return;
        }

        string text = $"{(changed.Length == 1 ? "1 shortcut goes" : $"{changed.Length} shortcuts go")} back to the default:"
            + Environment.NewLine + Environment.NewLine
            + string.Join(Environment.NewLine, changed.Take(12).Select(r => $"- {r.Name}: {r.ShortcutText} to {(r.Command.DefaultGesture is { } g ? Gesture.ToDisplayText(g, _platform) : "None")}"))
            + (changed.Length > 12 ? Environment.NewLine + $"- and {changed.Length - 12} more" : string.Empty);
        if (await _dialogs.ConfirmAsync(new ConfirmRequest("Reset all shortcuts", text, "Reset all")).ConfigureAwait(true)
            && _canEdit() && _commit(WithoutKnown))
        {
            End("Every command has its default shortcut.");
        }
    }

    /// <summary><paramref name="overrides"/> without the commands of this Folio.</summary>
    internal ShortcutOverrides WithoutKnown(ShortcutOverrides overrides) => _commands.Aggregate(overrides, (o, c) => o.Without(c.Id));

    private void StartRecording()
    {
        _isRecording = true;
        Show($"Press the new shortcut for \"{_selected!.Name}\". Escape cancels.");
        NotifyState();
    }

    private void Remove()
    {
        ShortcutRowViewModel row = _selected!;
        if (_commit(o => row.Command.DefaultGesture is null ? o.Without(row.Id) : o.With(row.Id, ShortcutOverrides.None)))
        {
            End($"\"{row.Name}\" has no shortcut now.");
        }
    }

    private void Reset()
    {
        ShortcutRowViewModel row = _selected!;
        if (row.Command.DefaultGesture is { } gesture)
        {
            Propose(row, gesture, isReset: true);
        }
        else if (_commit(o => o.Without(row.Id)))
        {
            End($"\"{row.Name}\" has no shortcut, as by default.");
        }
    }

    /// <summary>Stores the key when it has no consequence; asks when another command has it or it takes a key from the editor.</summary>
    private void Propose(ShortcutRowViewModel row, string gesture, bool isReset = false)
    {
        ShortcutRowViewModel? owner = OwnerOf(gesture, row);
        string shown = Gesture.ToDisplayText(gesture, _platform);
        var consequences = new List<string>();
        if (owner is not null)
        {
            consequences.Add($"{shown} is the shortcut of \"{owner.Name}\". If you move it here, \"{owner.Name}\" has no shortcut.");
        }

        if (!isReset)
        {
            if (ShortcutPolicy.Check(gesture, _commands, _platform).Message is { } warning)
            {
                consequences.Add(warning);
            }

            if (_characterTypedBy?.Invoke(gesture) is { Length: > 0 } character)
            {
                consequences.Add($"{shown} (AltGr) types {character} on your keyboard. With this change it no longer does in Folio.");
            }
        }

        if (consequences.Count == 0)
        {
            Store(row, gesture, null);
            return;
        }

        _candidate = new Candidate(row, gesture, owner);
        Show(string.Join(' ', consequences));
        NotifyState();
    }

    private void Accept()
    {
        if (_candidate is not { } candidate)
        {
            return;
        }

        if (!ReferenceEquals(OwnerOf(candidate.Gesture, candidate.Row), candidate.Owner))
        {
            Propose(candidate.Row, candidate.Gesture); // the settings changed since the question: ask about what is true now
            return;
        }

        Store(candidate.Row, candidate.Gesture, candidate.Owner);
    }

    private void Store(ShortcutRowViewModel row, string gesture, ShortcutRowViewModel? owner)
    {
        if (!_commit(o => Assign(o, row.Command, gesture)))
        {
            End(string.Empty);
            return;
        }

        End($"{Gesture.ToDisplayText(gesture, _platform)} is now the shortcut of \"{row.Name}\"." + (owner is null ? string.Empty : $" \"{owner.Name}\" has no shortcut."));
    }

    /// <summary>
    /// <paramref name="overrides"/> with <paramref name="gesture"/> given to <paramref name="target"/>. Every other command that has or
    /// claims the key loses it explicitly, so the result has no conflict on it. A default is stored as no entry.
    /// </summary>
    private ShortcutOverrides Assign(ShortcutOverrides overrides, FolioCommand target, string gesture)
    {
        ResolvedShortcuts now = ShortcutResolver.Resolve(_commands, overrides, _platform);
        foreach (FolioCommand other in _commands)
        {
            if (ReferenceEquals(other, target) || !ShortcutResolver.IsEditable(other))
            {
                continue;
            }

            string? claimed = overrides.Find(other.Id) is { } entry ? entry.IsText ? Gesture.Normalize(entry.Value, _platform) : null : other.DefaultGesture;
            if (Gesture.Same(claimed, gesture) || Gesture.Same(now.Effective[other.Id], gesture))
            {
                overrides = other.DefaultGesture is null ? overrides.Without(other.Id) : overrides.With(other.Id, ShortcutOverrides.None);
            }
        }

        return Gesture.Same(gesture, target.DefaultGesture) ? overrides.Without(target.Id) : overrides.With(target.Id, gesture);
    }

    private ShortcutRowViewModel? OwnerOf(string gesture, ShortcutRowViewModel except) =>
        _all.FirstOrDefault(r => r.IsEditable && !ReferenceEquals(r, except) && Gesture.Same(r.Gesture, gesture));

    private void Cancel() => End("Cancelled. Nothing changed.");

    private void End(string status)
    {
        _isRecording = false;
        _candidate = null;
        Show(status);
        NotifyState();
    }

    private void Show(string status, string error = "")
    {
        ErrorText = error;
        StatusText = status;
    }

    /// <param name="keepSelected">The rows changed, not the search: the command somebody works on stays, also when it no longer matches.</param>
    private void Filter(bool keepSelected)
    {
        int place = 0;
        foreach (ShortcutRowViewModel row in _listed)
        {
            bool shown = row.Matches(_searchText) || (keepSelected && ReferenceEquals(row, _selected));
            bool present = place < Rows.Count && ReferenceEquals(Rows[place], row);
            if (shown && !present)
            {
                Rows.Insert(place, row);
            }
            else if (!shown && present)
            {
                Rows.RemoveAt(place);
            }

            place += shown ? 1 : 0;
        }

        OnPropertyChanged(nameof(Summary));
        if (_selected is null || !Rows.Contains(_selected))
        {
            SelectedRow = Rows.FirstOrDefault();
        }
    }

    private void NotifyState()
    {
        OnPropertyChanged(nameof(IsRecording));
        OnPropertyChanged(nameof(IsAsking));
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(AcceptText));
        ChangeCommand.NotifyCanExecuteChanged();
        RemoveCommand.NotifyCanExecuteChanged();
        ResetCommand.NotifyCanExecuteChanged();
        ResetAllCommand.NotifyCanExecuteChanged();
        AcceptCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
    }

    private sealed record Candidate(ShortcutRowViewModel Row, string Gesture, ShortcutRowViewModel? Owner);
}
