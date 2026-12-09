namespace Folio.ViewModels.Commands;

/// <summary>
/// The framework-neutral key gesture format used by command defaults and (later) the settings keybinding
/// table (ADR 0025): modifiers in the fixed order <c>Ctrl</c>, <c>Alt</c>, <c>Shift</c>, <c>Win</c>, then the
/// key, joined with <c>+</c>, for example <c>Ctrl+Shift+S</c>, <c>Ctrl+Tab</c>, <c>Alt+F4</c>. Key names are
/// a letter or digit, <c>F1</c> to <c>F24</c>, or one of the names in <see cref="NamedKeys"/>. The shells and
/// the web page translate to their own key types.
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
