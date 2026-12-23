namespace Folio.ViewModels.Commands;

/// <summary>What <see cref="ShortcutPolicy.Check"/> says about a gesture.</summary>
/// <param name="IsRefused">The gesture cannot be a command's shortcut.</param>
/// <param name="Message">The reason it is refused, or what it would change; null when there is nothing to say.</param>
public readonly record struct ShortcutCheck(bool IsRefused, string? Message)
{
    /// <summary>Nothing against it.</summary>
    public static readonly ShortcutCheck Fine = new(false, null);
}

/// <summary>
/// Which key presses may become a command's shortcut (ADR 0866). Refused are those that would break typing, that Windows owns, that
/// neither the shell nor a page could bind, and the fixed keys of the registry (<see cref="FolioCommand.ScopedGesture"/>) and of the
/// editor page. Allowed with a warning are keys the editor or the menu bar uses for something a user may miss.
/// </summary>
public static partial class ShortcutPolicy
{
    /// <summary>The access keys of the main menu's top level (Alt+F opens File). A shell test compares them with the menu.</summary>
    public const string MenuAccessKeys = "FEVCTWH";

    private static readonly HashSet<string> TextKeys = new(StringComparer.Ordinal)
    {
        "Up", "Down", "Left", "Right", "Home", "End", "Backspace", "Delete", "Insert",
    };

    private static readonly Dictionary<string, string> Windows = new(StringComparer.Ordinal)
    {
        ["Alt+F4"] = "Windows uses Alt+F4 to close the window.",
        ["Alt+Space"] = "Windows uses Alt+Space for the window menu.",
        ["Ctrl+Alt+Delete"] = "Windows uses Ctrl+Alt+Delete.",
        ["Ctrl+Alt+Tab"] = "Windows uses Ctrl+Alt+Tab to switch windows.",
        ["Ctrl+Alt+Shift+Tab"] = "Windows uses Ctrl+Alt+Shift+Tab to switch windows.",
        ["Alt+Tab"] = "Windows uses Alt+Tab to switch windows.",
        ["Alt+Shift+Tab"] = "Windows uses Alt+Shift+Tab to switch windows.",
        ["F10"] = "F10 goes to the menu bar.",
        ["Shift+F10"] = "Shift+F10 opens the menu of the selected item.",
    };

    /// <summary>Keys of the editor page and the panels that have no command, and that their buttons name (Alt+Shift+O and the rest).</summary>
    private static readonly Dictionary<string, string> Fixed = new(StringComparer.Ordinal)
    {
        ["Alt+Shift+O"] = "Alt+Shift+O shows and hides the outline.",
        ["Alt+Enter"] = "Alt+Enter accepts a change in the comparison view.",
        ["Alt+Shift+Enter"] = "Alt+Shift+Enter accepts all changes in the comparison view.",
        ["Ctrl+Enter"] = "Ctrl+Enter shows the changes of a file in the Activity panel and saves a comment in the Comments panel.",
    };

    /// <summary>What Monaco (0.58.0, Windows bindings) and the Markdown helpers do with a key that a command may take from them.</summary>
    private static readonly Dictionary<string, string> Editor = new(StringComparer.Ordinal)
    {
        ["Ctrl+B"] = "makes text bold in the Markdown editor",
        ["Ctrl+I"] = "makes text italic in the Markdown editor",
        ["Ctrl+K"] = "inserts a link in the Markdown editor",
        ["Ctrl+D"] = "selects the next match in the editor",
        ["Ctrl+L"] = "selects the line in the editor",
        ["Ctrl+U"] = "undoes the last cursor move in the editor",
        ["Ctrl+M"] = "lets the Tab key leave the editor, which people who use only the keyboard need",
        ["Ctrl+G"] = "goes to a line in the editor",
        ["Ctrl+Shift+OpenBracket"] = "folds a section in the editor",
        ["Ctrl+Shift+CloseBracket"] = "unfolds a section in the editor",
        ["F7"] = "goes to the next copy of a word in the editor",
        ["Shift+F7"] = "goes to the previous copy of a word in the editor",
        ["Ctrl+Slash"] = "turns lines into comments in the editor",
        ["Ctrl+OpenBracket"] = "moves lines to the left in the editor",
        ["Ctrl+CloseBracket"] = "moves lines to the right in the editor",
        ["Ctrl+Shift+K"] = "deletes the line in the editor",
        ["Ctrl+Shift+L"] = "selects all matches in the editor",
        ["Ctrl+Shift+Enter"] = "inserts a line above in the editor",
        ["Ctrl+Shift+Backslash"] = "goes to the matching bracket in the editor",
        ["Ctrl+PageUp"] = "scrolls the editor by a page",
        ["Ctrl+PageDown"] = "scrolls the editor by a page",
        ["Alt+Up"] = "moves the line up in the editor",
        ["Alt+Down"] = "moves the line down in the editor",
        ["Alt+Shift+Up"] = "copies the line up in the editor",
        ["Alt+Shift+Down"] = "copies the line down in the editor",
        ["Alt+Shift+Left"] = "shrinks the selection in the editor",
        ["Alt+Shift+Right"] = "grows the selection in the editor",
        ["Ctrl+Alt+Up"] = "adds a cursor above in the editor",
        ["Ctrl+Alt+Down"] = "adds a cursor below in the editor",
        ["Ctrl+F2"] = "selects every copy of a word in the editor",
        ["Ctrl+Shift+Z"] = "repeats what was undone in the editor",
        ["Alt+Shift+A"] = "turns the selection into a comment in the editor",
        ["Alt+Shift+I"] = "puts a cursor at the end of each selected line in the editor",
        ["Ctrl+R"] = "reloads the view of an HTML document",
        ["F5"] = "reloads the view of an HTML document and builds a LaTeX document",
    };

    /// <summary>Checks <paramref name="gesture"/> (canonical form) against the rules and the fixed keys of <paramref name="commands"/>.</summary>
    public static ShortcutCheck Check(string gesture, IEnumerable<FolioCommand> commands, ShortcutPlatform platform = ShortcutPlatform.Windows)
    {
        ArgumentNullException.ThrowIfNull(commands);
        Gesture.Validate(gesture);
        return platform == ShortcutPlatform.Mac ? CheckMac(gesture, commands) : CheckWindows(gesture, commands);
    }

    private static ShortcutCheck CheckWindows(string gesture, IEnumerable<FolioCommand> commands)
    {
        string[] parts = gesture.Split('+');
        string key = parts[^1];
        bool ctrl = parts[..^1].Contains("Ctrl"), alt = parts[..^1].Contains("Alt"), win = parts[..^1].Contains("Win");
        string shown = Gesture.ToDisplayText(gesture);
        if (win)
        {
            return Refuse("Windows keeps shortcuts with the Windows key for itself.");
        }

        if (key == "Escape")
        {
            return Refuse("Escape closes and cancels things, and Windows uses it with Ctrl and Alt.");
        }

        if (Windows.TryGetValue(gesture, out string? windows))
        {
            return Refuse(windows);
        }

        if (FixedOwner(gesture, commands, shown) is { } owned)
        {
            return owned;
        }

        if (Fixed.TryGetValue(gesture, out string? page))
        {
            return Refuse(page);
        }

        bool function = IsFunctionKey(key);
        if (!ctrl && !alt && !function)
        {
            return Refuse($"{shown} is needed for typing and moving around. Add Ctrl or Alt.");
        }

        if (ctrl && !alt && TextKeys.Contains(key))
        {
            return Refuse($"{shown} moves, selects or deletes in text.");
        }

        if (alt && !ctrl && parts.Length == 2 && MenuAccessKeys.Contains(key, StringComparison.Ordinal))
        {
            return Warn($"{shown} opens a menu now. With this change it no longer does; F10 still reaches the menu bar.");
        }

        return Editor.TryGetValue(gesture, out string? editing) ? Warn($"{shown} {editing}. With this change it no longer does.") : ShortcutCheck.Fine;
    }

    private static ShortcutCheck? FixedOwner(string gesture, IEnumerable<FolioCommand> commands, string shown) =>
        commands.FirstOrDefault(c => Gesture.Same(c.ScopedGesture, gesture)) is { } owner
            ? Refuse($"{shown} is fixed: it is \"{owner.DisplayName}\"{(owner.GestureScope is { } scope ? " " + scope : string.Empty)}.")
            : null;

    private static bool IsFunctionKey(string key) => key.Length > 1 && key[0] == 'F' && char.IsAsciiDigit(key[1]);

    private static ShortcutCheck Refuse(string message) => new(true, message);

    private static ShortcutCheck Warn(string message) => new(false, message);
}
