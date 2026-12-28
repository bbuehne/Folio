namespace Folio.ViewModels.Commands;

/// <summary>
/// Turns a key press of a Mac into a gesture, for recording a shortcut (ADR 0866, 0891). A letter is the one the keyboard layout types,
/// as the menus take it; every other key is known by its place on the keyboard.
/// </summary>
public static class MacKeyPress
{
    /// <summary>The key codes of macOS (<c>kVK_*</c> in Carbon's Events.h). The number pad is left out, as on Windows.</summary>
    private static readonly Dictionary<int, string> Keys = new()
    {
        [0x00] = "A", [0x0B] = "B", [0x08] = "C", [0x02] = "D", [0x0E] = "E", [0x03] = "F", [0x05] = "G", [0x04] = "H", [0x22] = "I",
        [0x26] = "J", [0x28] = "K", [0x25] = "L", [0x2E] = "M", [0x2D] = "N", [0x1F] = "O", [0x23] = "P", [0x0C] = "Q", [0x0F] = "R",
        [0x01] = "S", [0x11] = "T", [0x20] = "U", [0x09] = "V", [0x0D] = "W", [0x07] = "X", [0x10] = "Y", [0x06] = "Z",
        [0x1D] = "0", [0x12] = "1", [0x13] = "2", [0x14] = "3", [0x15] = "4", [0x17] = "5", [0x16] = "6", [0x1A] = "7", [0x1C] = "8", [0x19] = "9",
        [0x7A] = "F1", [0x78] = "F2", [0x63] = "F3", [0x76] = "F4", [0x60] = "F5", [0x61] = "F6", [0x62] = "F7", [0x64] = "F8", [0x65] = "F9",
        [0x6D] = "F10", [0x67] = "F11", [0x6F] = "F12", [0x69] = "F13", [0x6B] = "F14", [0x71] = "F15", [0x6A] = "F16", [0x40] = "F17",
        [0x4F] = "F18", [0x50] = "F19", [0x5A] = "F20",
        [0x30] = "Tab", [0x24] = "Enter", [0x35] = "Escape", [0x31] = "Space", [0x33] = "Backspace", [0x75] = "Delete", [0x73] = "Home",
        [0x77] = "End", [0x74] = "PageUp", [0x79] = "PageDown", [0x7E] = "Up", [0x7D] = "Down", [0x7B] = "Left", [0x7C] = "Right",
        [0x18] = "Plus", [0x1B] = "Minus", [0x2B] = "Comma", [0x2F] = "Period", [0x2C] = "Slash", [0x2A] = "Backslash", [0x29] = "Semicolon",
        [0x27] = "Quote", [0x32] = "Backquote", [0x21] = "OpenBracket", [0x1E] = "CloseBracket",
    };

    /// <summary>The canonical gesture, or null for a key that has no name in the gesture format.</summary>
    /// <param name="keyCode">The key's place.</param>
    /// <param name="typed">What the key types without Command, Option and Control, or null.</param>
    /// <param name="command">Command is down.</param>
    /// <param name="option">Option is down.</param>
    /// <param name="shift">Shift is down.</param>
    /// <param name="control">Control is down.</param>
    public static string? ToGesture(int keyCode, string? typed, bool command, bool option, bool shift, bool control)
    {
        string? key = Keys.GetValueOrDefault(keyCode);
        if (key is null) return null;
        if (typed is [var letter] && char.IsAsciiLetter(letter)) key = char.ToUpperInvariant(letter).ToString();
        return (command ? "Ctrl+" : string.Empty) + (option ? "Alt+" : string.Empty) + (shift ? "Shift+" : string.Empty) + (control ? "Win+" : string.Empty) + key;
    }
}
