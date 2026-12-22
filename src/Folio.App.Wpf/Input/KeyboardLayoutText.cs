using System.Runtime.InteropServices;
using System.Windows.Input;

namespace Folio.App.Wpf.Input;

/// <summary>What a key press types on the current keyboard layout (ADR 0866).</summary>
internal static partial class KeyboardLayoutText
{
    private const uint MapVirtualKeyToScanCode = 0;
    private const uint DoNotChangeKeyboardState = 1 << 2;
    private const byte Down = 0x80;

    /// <summary>
    /// The character <paramref name="gesture"/> types when it has Ctrl and Alt, which Windows also reports for AltGr: "@" for Ctrl+Alt+Q
    /// on a German keyboard. Null for other gestures and when it types nothing. UI thread (its layout counts).
    /// </summary>
    public static string? CharacterTypedBy(string gesture)
    {
        if (KeyGestures.TryCreate(gesture) is not { } keys || !keys.Modifiers.HasFlag(ModifierKeys.Control | ModifierKeys.Alt))
        {
            return null;
        }

        int virtualKey = KeyInterop.VirtualKeyFromKey(keys.Key);
        nint layout = GetKeyboardLayout(0);
        var state = new byte[256];
        state[0x11] = state[0x12] = Down; // VK_CONTROL, VK_MENU
        state[0x10] = keys.Modifiers.HasFlag(ModifierKeys.Shift) ? Down : (byte)0;
        var text = new char[8];
        int length = ToUnicodeEx((uint)virtualKey, MapVirtualKeyEx((uint)virtualKey, MapVirtualKeyToScanCode, layout), state, text, text.Length, DoNotChangeKeyboardState, layout);
        // Negative: a dead key, whose accent is in the buffer.
        string typed = length == 0 ? string.Empty : new string(text, 0, Math.Min(Math.Abs(length), text.Length));
        return typed.Length > 0 && !char.IsControl(typed[0]) ? typed : null;
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetKeyboardLayout(uint threadId);

    [LibraryImport("user32.dll", EntryPoint = "MapVirtualKeyExW")]
    private static partial uint MapVirtualKeyEx(uint code, uint mapType, nint layout);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int ToUnicodeEx(uint virtualKey, uint scanCode, [In] byte[] keyState, [Out] char[] buffer, int bufferLength, uint flags, nint layout);
}
