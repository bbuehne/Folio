namespace Folio.ViewModels.Commands;

/// <summary>The rules on a Mac (ADR 0871): <c>Ctrl</c> is Command, <c>Alt</c> is Option and <c>Win</c> is Control (<see cref="ShortcutPlatform"/>).</summary>
public static partial class ShortcutPolicy
{
    /// <summary>Keys macOS takes before an app sees them, and those every Mac app has for its window and itself.</summary>
    private static readonly Dictionary<string, string> MacSystem = new(StringComparer.Ordinal)
    {
        ["Ctrl+Q"] = "quits Folio",
        ["Ctrl+H"] = "hides Folio",
        ["Ctrl+Alt+H"] = "hides the other apps",
        ["Ctrl+M"] = "minimizes the window",
        ["Ctrl+Alt+M"] = "minimizes all windows",
        ["Ctrl+Win+F"] = "is for full screen",
        ["Ctrl+Backquote"] = "goes to the next window",
        ["Ctrl+Shift+Backquote"] = "goes to the previous window",
        ["Ctrl+Period"] = "cancels, like Escape",
        ["Ctrl+Tab"] = "switches apps",
        ["Ctrl+Shift+Tab"] = "switches apps",
        ["Ctrl+Space"] = "opens Spotlight",
        ["Ctrl+Alt+Space"] = "opens a Finder search",
        ["Ctrl+Win+Space"] = "opens the emoji list",
        ["Ctrl+Win+Q"] = "locks the screen",
        ["Ctrl+Win+D"] = "looks a word up",
        ["Ctrl+Shift+Q"] = "logs you out",
        ["Ctrl+Alt+Shift+Q"] = "logs you out",
        ["Ctrl+Alt+D"] = "shows and hides the Dock",
        ["Ctrl+Shift+3"] = "takes a screenshot",
        ["Ctrl+Shift+4"] = "takes a screenshot",
        ["Ctrl+Shift+5"] = "takes a screenshot",
        ["Ctrl+Shift+Win+3"] = "takes a screenshot",
        ["Ctrl+Shift+Win+4"] = "takes a screenshot",
        ["Ctrl+F5"] = "turns VoiceOver on and off",
        ["F11"] = "shows the desktop",
        ["Win+Up"] = "shows all windows",
        ["Win+Down"] = "shows the windows of one app",
        ["Win+Left"] = "goes to another desktop",
        ["Win+Right"] = "goes to another desktop",
        ["Win+Space"] = "changes the input source",
        ["Alt+Win+Space"] = "changes the input source",
    };

    /// <summary>Keys of the editor page and the panels that have no command.</summary>
    private static readonly Dictionary<string, string> MacFixed = new(StringComparer.Ordinal)
    {
        ["Ctrl+Win+O"] = "shows and hides the outline",
        ["Alt+Enter"] = "accepts a change in the comparison view",
        ["Alt+Shift+Enter"] = "accepts all changes in the comparison view",
        ["Ctrl+Enter"] = "shows the changes of a file in the Activity panel and saves a comment in the Comments panel",
    };

    /// <summary>What Monaco (0.58.0, its bindings for macOS) and the Markdown helpers do with a key that a command may take from them.</summary>
    private static readonly Dictionary<string, string> MacEditor = new(StringComparer.Ordinal)
    {
        ["Ctrl+B"] = "makes text bold in the Markdown editor",
        ["Ctrl+I"] = "makes text italic in the Markdown editor",
        ["Ctrl+K"] = "inserts a link in the Markdown editor",
        ["Ctrl+D"] = "selects the next match in the editor",
        ["Ctrl+E"] = "searches for the selected text in the editor",
        ["Ctrl+L"] = "selects the line in the editor",
        ["Ctrl+U"] = "undoes the last cursor move in the editor",
        ["Shift+Win+M"] = "lets the Tab key leave the editor, which people who use only the keyboard need",
        ["Win+G"] = "goes to a line in the editor",
        ["Win+J"] = "joins lines in the editor",
        ["Ctrl+Alt+OpenBracket"] = "folds a section in the editor",
        ["Ctrl+Alt+CloseBracket"] = "unfolds a section in the editor",
        ["F7"] = "goes to the next copy of a word in the editor",
        ["Shift+F7"] = "goes to the previous copy of a word in the editor",
        ["Ctrl+Slash"] = "turns lines into comments in the editor",
        ["Ctrl+OpenBracket"] = "moves lines to the left in the editor",
        ["Ctrl+CloseBracket"] = "moves lines to the right in the editor",
        ["Ctrl+Shift+K"] = "deletes the line in the editor",
        ["Ctrl+Shift+L"] = "selects all matches in the editor",
        ["Ctrl+Shift+Enter"] = "inserts a line above in the editor",
        ["Ctrl+Shift+Backslash"] = "goes to the matching bracket in the editor",
        ["Ctrl+Alt+Up"] = "adds a cursor above in the editor",
        ["Ctrl+Alt+Down"] = "adds a cursor below in the editor",
        ["Ctrl+Shift+Win+Left"] = "shrinks the selection in the editor",
        ["Ctrl+Shift+Win+Right"] = "grows the selection in the editor",
        ["Shift+Win+Left"] = "shrinks the selection in the editor",
        ["Shift+Win+Right"] = "grows the selection in the editor",
        ["Ctrl+F2"] = "selects every copy of a word in the editor",
        ["F3"] = "goes to the next match in the editor",
        ["Shift+F3"] = "goes to the previous match in the editor",
        ["Ctrl+Alt+C"] = "matches capitals in the editor's find box",
        ["Ctrl+Alt+W"] = "matches whole words in the editor's find box",
        ["Ctrl+Alt+R"] = "turns regular expressions on in the editor's find box",
        ["Ctrl+Alt+L"] = "searches only the selection in the editor's find box",
        ["Ctrl+Alt+P"] = "keeps capitals in the editor's replace box",
        ["Ctrl+R"] = "reloads the view of an HTML document and builds a LaTeX document",
    };

    /// <summary>Keys of services that come with macOS; they answer while text is selected.</summary>
    private static readonly Dictionary<string, string> MacServices = new(StringComparer.Ordinal)
    {
        ["Ctrl+Shift+A"] = "search the manual pages in Terminal",
        ["Ctrl+Shift+M"] = "open a manual page in Terminal",
        ["Ctrl+Shift+Y"] = "make a note in Stickies",
    };

    /// <summary>With Control alone these letters move, delete or change text in every text box of a Mac.</summary>
    private const string MacTextLetters = "ABDEFHKNOPTVY";

    private static ShortcutCheck CheckMac(string gesture, IEnumerable<FolioCommand> commands)
    {
        string[] parts = gesture.Split('+');
        string key = parts[^1];
        bool command = parts[..^1].Contains("Ctrl"), option = parts[..^1].Contains("Alt"), control = parts[..^1].Contains("Win");
        string shown = Gesture.ToDisplayText(gesture, ShortcutPlatform.Mac);
        if (key == "Escape")
        {
            return Refuse("Escape closes and cancels things, and macOS uses it with Command and Option.");
        }

        if (MacSystem.TryGetValue(gesture, out string? system))
        {
            return Refuse($"{shown} {system} on a Mac.");
        }

        if (FixedOwner(gesture, commands, shown) is { } owned)
        {
            return owned;
        }

        if (MacFixed.TryGetValue(gesture, out string? page))
        {
            return Refuse($"{shown} {page}.");
        }

        // Option with a key types a character on every keyboard layout, so Option alone is typing.
        if (!command && !control && !IsFunctionKey(key))
        {
            return Refuse($"{shown} is needed for typing and moving around. Add Command or Control.");
        }

        if (command != control && !option && TextKeys.Contains(key) && !MacEditor.ContainsKey(gesture))
        {
            return Refuse($"{shown} moves, selects or deletes in text.");
        }

        if (control && !command && !option && MacTextLetters.Contains(key, StringComparison.Ordinal))
        {
            return Refuse($"{shown} moves, deletes or changes text in every text box.");
        }

        if (MacEditor.TryGetValue(gesture, out string? editing))
        {
            return Warn($"{shown} {editing}. With this change it no longer does.");
        }

        if (MacServices.TryGetValue(gesture, out string? service))
        {
            return Warn($"macOS may {service} instead when you press {shown} while text is selected.");
        }

        return control && option && !command
            ? Warn($"{shown} may not reach Folio while VoiceOver is on, because VoiceOver uses Control and Option for its own commands.")
            : ShortcutCheck.Fine;
    }
}
