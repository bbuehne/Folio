using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Folio.ViewModels.Commands;

/// <summary>One row of the command palette: a registry command as the user sees it.</summary>
/// <param name="Command">The registry entry (the single source of truth, ADR 0064).</param>
/// <param name="IsEnabled">Whether the command could run when the row was built.</param>
public sealed record PaletteItem(FolioCommand Command, bool IsEnabled)
{
    /// <summary>Command id, for automation and tests.</summary>
    public string Id => Command.Id;

    /// <summary>Name shown in the row.</summary>
    public string DisplayName => Command.DisplayName;

    /// <summary>Group shown in the row.</summary>
    public string Category => Command.Category;

    /// <summary>The shortcut as people write it ("Ctrl+Shift+S", "Ctrl+,"), or an empty string.</summary>
    public string GestureText => Command switch
    {
        { DefaultGesture: { } g } => FormatGesture(g),
        { ScopedGesture: { } s, GestureScope: { } scope } => $"{FormatGesture(s)} ({scope})",
        { ScopedGesture: { } s } => FormatGesture(s),
        _ => string.Empty,
    };

    /// <summary>The accessible name: category, name, shortcut and availability, so a screen reader needs nothing else.</summary>
    public string AccessibleName =>
        $"{Category}: {DisplayName}" + (GestureText.Length > 0 ? $", {GestureText}" : string.Empty) + (IsEnabled ? string.Empty : ", unavailable");

    /// <summary>Turns the neutral key names of <see cref="Gesture"/> into the characters printed on keys.</summary>
    public static string FormatGesture(string gesture)
    {
        string[] parts = gesture.Split('+');
        parts[^1] = parts[^1] switch
        {
            "Comma" => ",",
            "Period" => ".",
            "Plus" => "+",
            "Minus" => "-",
            "Equals" => "=",
            "Slash" => "/",
            "Backslash" => "\\",
            "Semicolon" => ";",
            "Quote" => "'",
            "Backquote" => "`",
            "OpenBracket" => "[",
            "CloseBracket" => "]",
            var other => other,
        };
        return string.Join('+', parts);
    }
}

/// <summary>
/// The command palette's logic (ADR 0165): lists every registered command with its shortcut, filters and ranks
/// as the query changes, moves the selection and runs the chosen command. It reads the registry each time it
/// refreshes, so commands added later appear without any change here. Disabled commands are listed and marked,
/// and never run. The view only binds to this and calls <see cref="MoveSelection"/> and <see cref="RunSelectedAsync"/>.
/// </summary>
public sealed partial class CommandPaletteViewModel : ObservableObject
{
    private readonly ICommandRegistry _registry;
    private readonly Func<FolioCommand, Exception, Task>? _reportFailure;

    /// <summary>Creates the palette and fills it with every command.</summary>
    /// <param name="registry">The command table.</param>
    /// <param name="reportFailure">Shows a command's failure to the user; the palette has no window of its own for it.</param>
    /// <param name="shortcutsOnly">List only the commands that have a keyboard shortcut (Help > Keyboard Shortcuts, folio-tdo).</param>
    public CommandPaletteViewModel(ICommandRegistry registry, Func<FolioCommand, Exception, Task>? reportFailure = null, bool shortcutsOnly = false)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _reportFailure = reportFailure;
        ShortcutsOnly = shortcutsOnly;
        Items = [];
        StatusText = string.Empty;
        Refresh();
    }

    /// <summary>True when the palette lists only commands with a keyboard shortcut (Help > Keyboard Shortcuts).</summary>
    public bool ShortcutsOnly { get; }

    /// <summary>True when <paramref name="command"/> has a shortcut the palette shows (a window shortcut or one that works in one part of the window).</summary>
    public static bool HasShortcut(FolioCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return command.DefaultGesture is not null || command.ScopedGesture is not null;
    }

    /// <summary>Raised when the palette should go away: after a command was chosen to run.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>The text typed into the filter box.</summary>
    [ObservableProperty]
    public partial string Query { get; set; } = string.Empty;

    /// <summary>The matching commands, best match first (registry order for a blank query).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PaletteItem> Items { get; private set; }

    /// <summary>The highlighted row, or null when nothing matches.</summary>
    [ObservableProperty]
    public partial PaletteItem? SelectedItem { get; set; }

    /// <summary>One line for screen readers and the footer: how many commands match, or why the last Enter did nothing.</summary>
    [ObservableProperty]
    public partial string StatusText { get; private set; }

    /// <summary>Rebuilds <see cref="Items"/> from the registry for the current <see cref="Query"/> and selects the first command that can run.</summary>
    public void Refresh()
    {
        IEnumerable<FolioCommand> listed = ShortcutsOnly ? _registry.Commands.Where(HasShortcut) : _registry.Commands;
        IReadOnlyList<FolioCommand> matches = CommandPaletteFilter.Filter(Query, listed);
        PaletteItem[] items = [.. matches.Select(c => new PaletteItem(c, c.IsEnabled))];
        Items = items;
        SelectedItem = items.FirstOrDefault(i => i.IsEnabled) ?? items.FirstOrDefault();
        StatusText = CountText(items.Length);
    }

    partial void OnQueryChanged(string value) => Refresh();

    private string CountText(int count) => (count, ShortcutsOnly) switch
    {
        (0, false) => "No matching commands",
        (1, false) => "1 command",
        (_, false) => $"{count} commands",
        (0, true) => "No matching keyboard shortcuts",
        (1, true) => "1 command with a keyboard shortcut",
        (_, true) => $"{count} commands with keyboard shortcuts",
    };

    /// <summary>Moves the highlight by <paramref name="delta"/> rows, wrapping at both ends.</summary>
    public void MoveSelection(int delta)
    {
        if (Items.Count == 0)
        {
            return;
        }

        int current = SelectedItem is null ? -1 : IndexOf(SelectedItem);
        int next = current < 0
            ? (delta >= 0 ? 0 : Items.Count - 1)
            : (((current + delta) % Items.Count) + Items.Count) % Items.Count;
        SelectedItem = Items[next];
        StatusText = CountText(Items.Count);
    }

    private int IndexOf(PaletteItem item)
    {
        for (int i = 0; i < Items.Count; i++)
        {
            if (ReferenceEquals(Items[i], item))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Runs the highlighted command. A disabled command does not run and the palette stays open, saying so in
    /// <see cref="StatusText"/>. Otherwise the palette asks to close first (so the command's dialogs and windows
    /// belong to the document window, not to the palette) and then runs it. Returns null when nothing is selected.
    /// A command that throws is reported through the failure reporter, not rethrown.
    /// </summary>
    public async Task<CommandExecutionResult?> RunSelectedAsync(CancellationToken cancellationToken = default)
    {
        if (SelectedItem is not { } item)
        {
            return null;
        }

        // The command is asked, not the snapshot: its state may have changed since the row was built.
        if (!item.Command.IsEnabled)
        {
            StatusText = $"{item.DisplayName} is unavailable right now";
            return CommandExecutionResult.Disabled;
        }

        CloseRequested?.Invoke(this, EventArgs.Empty);
        try
        {
            return await _registry.ExecuteAsync(item.Id, null, cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return CommandExecutionResult.Executed; // cancelled by the user: a normal outcome
        }
        catch (Exception ex) when (_reportFailure is not null)
        {
            try
            {
                await _reportFailure(item.Command, ex).ConfigureAwait(true);
            }
            catch (Exception reporting)
            {
                Trace.TraceError($"Reporting the failure of command '{item.Id}' failed: {reporting}");
            }

            return CommandExecutionResult.Executed;
        }
    }
}
