using System.Collections.Frozen;
using System.Windows.Input;
using Folio.ViewModels.Commands;

namespace Folio.App.Wpf.Input;

/// <summary>Translates the framework-neutral gesture strings of the command registry (ADR 0064) to WPF <see cref="KeyGesture"/>s.</summary>
internal static class KeyGestures
{
    private static readonly FrozenDictionary<string, Key> NamedKeys = new Dictionary<string, Key>(StringComparer.Ordinal)
    {
        ["Tab"] = Key.Tab,
        ["Enter"] = Key.Return,
        ["Escape"] = Key.Escape,
        ["Space"] = Key.Space,
        ["Backspace"] = Key.Back,
        ["Delete"] = Key.Delete,
        ["Insert"] = Key.Insert,
        ["Home"] = Key.Home,
        ["End"] = Key.End,
        ["PageUp"] = Key.PageUp,
        ["PageDown"] = Key.PageDown,
        ["Up"] = Key.Up,
        ["Down"] = Key.Down,
        ["Left"] = Key.Left,
        ["Right"] = Key.Right,
        ["Plus"] = Key.OemPlus,
        ["Minus"] = Key.OemMinus,
        ["Comma"] = Key.OemComma,
        ["Period"] = Key.OemPeriod,
        ["Slash"] = Key.OemQuestion,
        ["Backslash"] = Key.OemPipe, // VK_OEM_5, the key the page calls Backslash; OemBackslash is the extra key of ISO keyboards
        ["Semicolon"] = Key.OemSemicolon,
        ["Quote"] = Key.OemQuotes,
        ["Backquote"] = Key.OemTilde,
        ["OpenBracket"] = Key.OemOpenBrackets,
        ["CloseBracket"] = Key.OemCloseBrackets,
        ["Equals"] = Key.OemPlus,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>The name of each key above; the key that is both Plus and Equals is Plus, as in the default of Zoom In.</summary>
    private static readonly FrozenDictionary<Key, string> KeyNames =
        NamedKeys.Where(k => k.Key != "Equals").ToFrozenDictionary(k => k.Value, k => k.Key);

    /// <summary>
    /// Converts a canonical gesture (<c>Ctrl+Shift+S</c>) to a <see cref="KeyGesture"/>. Returns null for gestures WPF
    /// cannot express as a key binding (a letter or digit without a modifier); those still work from the page later.
    /// </summary>
    /// <exception cref="ArgumentException">The gesture is not in canonical form.</exception>
    public static KeyGesture? TryCreate(string gesture)
    {
        Gesture.Validate(gesture);
        string[] parts = gesture.Split('+');
        ModifierKeys modifiers = ModifierKeys.None;
        foreach (string modifier in parts[..^1])
        {
            modifiers |= modifier switch
            {
                "Ctrl" => ModifierKeys.Control,
                "Alt" => ModifierKeys.Alt,
                "Shift" => ModifierKeys.Shift,
                _ => ModifierKeys.Windows,
            };
        }

        Key key = ToKey(parts[^1]);
        try
        {
            return new KeyGesture(key, modifiers, gesture);
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// The canonical gesture of a key press (the reverse of <see cref="TryCreate"/>), for recording a shortcut (ADR 0866). Null for a key
    /// that has no name in the gesture format: a modifier by itself, the number pad, media keys.
    /// </summary>
    public static string? FromKey(Key key, ModifierKeys modifiers)
    {
        string? name = key switch
        {
            >= Key.A and <= Key.Z => ((char)('A' + (key - Key.A))).ToString(),
            >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
            >= Key.F1 and <= Key.F24 => "F" + (key - Key.F1 + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
            _ => KeyNames.GetValueOrDefault(key),
        };
        if (name is null)
        {
            return null;
        }

        string prefix = (modifiers.HasFlag(ModifierKeys.Control) ? "Ctrl+" : string.Empty)
            + (modifiers.HasFlag(ModifierKeys.Alt) ? "Alt+" : string.Empty)
            + (modifiers.HasFlag(ModifierKeys.Shift) ? "Shift+" : string.Empty)
            + (modifiers.HasFlag(ModifierKeys.Windows) ? "Win+" : string.Empty);
        return prefix + name;
    }

    /// <summary>
    /// One <see cref="KeyBinding"/> per command with a shortcut (ADR 0025, 0064, 0866). Gestures WPF cannot bind are
    /// reported through <paramref name="unsupported"/> and skipped.
    /// </summary>
    public static IReadOnlyList<KeyBinding> CreateKeyBindings(IEnumerable<FolioCommand> commands, Action<FolioCommand> unsupported)
    {
        var bindings = new List<KeyBinding>();
        foreach (FolioCommand command in commands)
        {
            if (command.Shortcut is not { } text)
            {
                continue;
            }

            if (TryCreate(text) is { } gesture)
            {
                bindings.Add(new KeyBinding(command, gesture));
            }
            else
            {
                unsupported(command);
            }
        }

        return bindings;
    }

    private static Key ToKey(string name)
    {
        if (name.Length == 1)
        {
            char c = name[0];
            return char.IsAsciiDigit(c) ? Key.D0 + (c - '0') : Key.A + (c - 'A');
        }

        if (name[0] == 'F' && int.TryParse(name.AsSpan(1), out int f))
        {
            return Key.F1 + (f - 1);
        }

        return NamedKeys[name];
    }
}
