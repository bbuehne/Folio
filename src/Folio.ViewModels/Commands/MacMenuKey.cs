namespace Folio.ViewModels.Commands;

/// <summary>A key a Mac menu names by a constant instead of a character.</summary>
public enum MacSpecialKey
{
    None,
    Left,
    Right,
    Up,
    Down,
    F1,
    F2,
    F3,
    F4,
    F5,
    F6,
    F7,
    F8,
    F9,
    F10,
    F11,
    F12,
}

/// <summary>
/// A shortcut as a Mac menu item takes it: the character without its modifiers, and the four modifier keys. In a gesture of the Mac
/// list "Ctrl" is the Command key and "Win" is the Control key (<see cref="ShortcutPlatform.Mac"/>).
/// </summary>
public sealed record MacMenuKey(string Character, MacSpecialKey Special, bool Command, bool Shift, bool Option, bool Control)
{
    private static readonly Dictionary<string, string> Characters = new(StringComparer.Ordinal)
    {
        ["Plus"] = "+",
        ["Minus"] = "-",
        ["Slash"] = "/",
        ["Backslash"] = "\\",
        ["Comma"] = ",",
        ["Period"] = ".",
        ["OpenBracket"] = "[",
        ["CloseBracket"] = "]",
        ["Tab"] = "\t",
        ["Enter"] = "\r",
        ["Backspace"] = "\b",
    };

    /// <summary>
    /// The menu key of <paramref name="gesture"/>, or null when there is none or a menu cannot show it. The command then has no key
    /// in the menu; the page still answers to it.
    /// </summary>
    public static MacMenuKey? FromGesture(string? gesture)
    {
        if (!Gesture.IsValid(gesture)) return null;
        string[] parts = gesture!.Split('+');
        string key = parts[^1];
        string[] modifiers = parts[..^1];
        var special = MacSpecialKey.None;
        string character = string.Empty;
        if (key.Length == 1) character = key.ToLowerInvariant();
        else if (Characters.TryGetValue(key, out string? named)) character = named;
        else if (!Enum.TryParse(key, out special) || !Enum.IsDefined(special) || special == MacSpecialKey.None) return null;
        return new MacMenuKey(
            character, special, modifiers.Contains("Ctrl"), modifiers.Contains("Shift"), modifiers.Contains("Alt"), modifiers.Contains("Win"));
    }
}
