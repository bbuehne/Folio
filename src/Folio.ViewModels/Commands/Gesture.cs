namespace Folio.ViewModels.Commands;

/// <summary>
/// The framework-neutral key gesture format used by command defaults and the user's shortcuts in settings.json
/// (ADR 0025, 0866): modifiers in the fixed order <c>Ctrl</c>, <c>Alt</c>, <c>Shift</c>, <c>Win</c>, then the
/// key, joined with <c>+</c>, for example <c>Ctrl+Shift+S</c>, <c>Ctrl+Tab</c>, <c>Alt+F4</c>. Key names are
/// a letter or digit, <c>F1</c> to <c>F24</c>, or one of the names in <see cref="NamedKeys"/>. The shells and
/// the web page translate to their own key types. On a Mac the same names stand for its own keys: <c>Ctrl</c> is Command, <c>Alt</c> is
/// Option and <c>Win</c> is Control (ADR 0871), so one settings.json works on both.
/// </summary>
public static class Gesture
{
    private static readonly string[] Modifiers = ["Ctrl", "Alt", "Shift", "Win"];

    /// <summary>Non-alphanumeric key names allowed in a gesture.</summary>
    public static IReadOnlyList<string> NamedKeys { get; } =
    [
        "Tab", "Enter", "Escape", "Space", "Backspace", "Delete", "Insert", "Home", "End", "PageUp", "PageDown",
        "Up", "Down", "Left", "Right", "Plus", "Minus", "Comma", "Period", "Slash", "Backslash", "Semicolon",
        "Quote", "Backquote", "OpenBracket", "CloseBracket", "Equals",
    ];

    /// <summary>True when <paramref name="gesture"/> is in canonical form.</summary>
    public static bool IsValid(string? gesture) => Validate(gesture, throwOnError: false);

    /// <summary>Throws unless <paramref name="gesture"/> is in canonical form.</summary>
    /// <exception cref="ArgumentException">The gesture is malformed.</exception>
    public static void Validate(string gesture) => Validate(gesture, throwOnError: true);

    /// <summary>
    /// Reads a gesture a person may have typed into settings.json: letter case, spaces around the parts, the order of the modifiers and
    /// "Control" do not matter. Null when it is not a gesture. The result is canonical. On a Mac "Cmd", "Command", "Opt" and "Option" are
    /// read too; "Control" stays another word for "Ctrl", because the same file means the same on both.
    /// </summary>
    public static string? Normalize(string? text, ShortcutPlatform platform = ShortcutPlatform.Windows)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        string[] parts = text.Split('+', StringSplitOptions.TrimEntries);
        var modifiers = new HashSet<string>(StringComparer.Ordinal);
        foreach (string part in parts[..^1])
        {
            string name = (part.ToUpperInvariant(), platform) switch
            {
                ("CONTROL", _) or ("CMD" or "COMMAND", ShortcutPlatform.Mac) => "Ctrl",
                ("OPT" or "OPTION", ShortcutPlatform.Mac) => "Alt",
                _ => part,
            };
            if (Array.Find(Modifiers, m => m.Equals(name, StringComparison.OrdinalIgnoreCase)) is not { } modifier || !modifiers.Add(modifier))
            {
                return null;
            }
        }

        string key = parts[^1];
        key = NamedKeys.FirstOrDefault(k => k.Equals(key, StringComparison.OrdinalIgnoreCase)) ?? key.ToUpperInvariant();
        string gesture = string.Join('+', [.. Modifiers.Where(modifiers.Contains), key]);
        return IsValid(gesture) ? gesture : null;
    }

    /// <summary>
    /// True when both are the same key press. <c>Plus</c> and <c>Equals</c> are two names of one key, so <c>Ctrl+Plus</c> and
    /// <c>Ctrl+Equals</c> are the same.
    /// </summary>
    public static bool Same(string? a, string? b) => a is not null && b is not null && string.Equals(Identity(a), Identity(b), StringComparison.Ordinal);

    /// <summary>The form in which two gestures for one key press are equal (for tables).</summary>
    public static string Identity(string gesture)
    {
        ArgumentNullException.ThrowIfNull(gesture);
        return gesture.EndsWith("Equals", StringComparison.Ordinal) ? string.Concat(gesture.AsSpan(0, gesture.Length - "Equals".Length), "Plus") : gesture;
    }

    /// <summary>
    /// The gesture as it is printed on keys: "Ctrl+," for <c>Ctrl+Comma</c>. On a Mac the symbols of its menus in their order: "⇧⌘S"
    /// for <c>Ctrl+Shift+S</c>.
    /// </summary>
    public static string ToDisplayText(string gesture, ShortcutPlatform platform = ShortcutPlatform.Windows)
    {
        ArgumentNullException.ThrowIfNull(gesture);
        string[] parts = gesture.Split('+');
        if (platform == ShortcutPlatform.Mac)
        {
            return ToMacText(parts);
        }

        parts[^1] = KeyText(parts[^1]);
        return string.Join('+', parts);
    }

    private static string ToMacText(string[] parts)
    {
        string[] modifiers = parts[..^1];
        bool question = parts[^1] == "Slash" && modifiers.Contains("Shift"); // menus say "⌘?"
        string key = parts[^1] switch
        {
            "Slash" when question => "?",
            "Enter" => "Return",
            "Backspace" => "Delete", // what is printed on the key
            "Delete" => "Forward Delete",
            "PageUp" => "Page Up",
            "PageDown" => "Page Down",
            "Up" => "↑",
            "Down" => "↓",
            "Left" => "←",
            "Right" => "→",
            var other => KeyText(other),
        };
        return (modifiers.Contains("Win") ? "⌃" : string.Empty)
            + (modifiers.Contains("Alt") ? "⌥" : string.Empty)
            + (modifiers.Contains("Shift") && !question ? "⇧" : string.Empty)
            + (modifiers.Contains("Ctrl") ? "⌘" : string.Empty)
            + key;
    }

    private static string KeyText(string key) =>
        key switch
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
            _ => key,
        };

    private static bool Validate(string? gesture, bool throwOnError)
    {
        if (string.IsNullOrWhiteSpace(gesture))
        {
            return Fail(throwOnError, "A key gesture cannot be empty.");
        }

        string[] parts = gesture.Split('+');
        string key = parts[^1];
        int lastModifierIndex = -1;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            int index = Array.IndexOf(Modifiers, parts[i]);
            if (index < 0)
            {
                return Fail(throwOnError, $"'{parts[i]}' in gesture '{gesture}' is not a modifier (Ctrl, Alt, Shift, Win).");
            }

            if (index <= lastModifierIndex)
            {
                return Fail(throwOnError, $"Modifiers in gesture '{gesture}' must appear once each in the order Ctrl, Alt, Shift, Win.");
            }

            lastModifierIndex = index;
        }

        return IsKeyName(key) ? true : Fail(throwOnError, $"'{key}' in gesture '{gesture}' is not a known key name.");
    }

    private static bool IsKeyName(string key)
    {
        if (key.Length == 1)
        {
            return char.IsAsciiLetterUpper(key[0]) || char.IsAsciiDigit(key[0]);
        }

        if (key.Length is 2 or 3 && key[0] == 'F' && int.TryParse(key.AsSpan(1), out int f) && f is >= 1 and <= 24)
        {
            return true;
        }

        return NamedKeys.Contains(key, StringComparer.Ordinal);
    }

    private static bool Fail(bool throwOnError, string message) =>
        throwOnError ? throw new ArgumentException(message, "gesture") : false;
}
