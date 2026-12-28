using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// Brings back the keys Windows throws away while the UI thread waits for a lock (ADR 0904, folio-1eob). Such a wait goes through COM,
/// which removes the keys that arrive meanwhile from the queue and forgets them. WPF takes its dispatcher's lock for every message, and on
/// a busy computer the thread that holds it can be off the processor for 100 ms or more (ADR 0134).
/// <para>
/// A hook sees every key that is taken from the queue. The ones that WPF's message loop does not get right after that were thrown away:
/// they are put into the queue again, in front of the keys that are still in it. For the time an <see cref="EarlyKeysBox"/> has the keyboard, UI thread only.
/// </para>
/// </summary>
internal sealed partial class DroppedKeys : IDisposable
{
    private const int GetMessageHook = 3;
    private const nint Removed = 1;
    private const int Null = 0;
    private const int KeyDown = 0x0100;
    private const int KeyUp = 0x0101;
    private const int Char = 0x0102;
    /// <summary>A key that no keyboard has. WPF ignores characters behind a key that did something (Enter), until the next key.</summary>
    private const int NoKey = 0xE8;
    private const uint DoNotChangeKeyboardState = 1 << 2;
    private const int Shift = 0x10, Control = 0x11, Alt = 0x12, CapsLock = 0x14, NumLock = 0x90, ScrollLock = 0x91, LeftWindows = 0x5B, RightWindows = 0x5C;

    private readonly HookProcedure _procedure; // kept: Windows has only the address
    private readonly Queue<Key> _taken = new();
    private nint _hook;

    public DroppedKeys()
    {
        _procedure = OnTaken;
        _hook = SetWindowsHookEx(GetMessageHook, _procedure, 0, GetCurrentThreadId()); // 0 when refused: then as before
        ComponentDispatcher.ThreadFilterMessage += OnMessage;
    }

    private delegate nint HookProcedure(int code, nint wParam, nint lParam);

    /// <summary>Puts back what was thrown away and stops looking.</summary>
    public void Dispose()
    {
        if (_hook == 0) return;
        UnhookWindowsHookEx(_hook);
        _hook = 0;
        ComponentDispatcher.ThreadFilterMessage -= OnMessage;
        PutBack(_taken);
        _taken.Clear();
    }

    private nint OnTaken(int code, nint wParam, nint lParam)
    {
        if (code == 0 && wParam == Removed)
        {
            MSG message = Marshal.PtrToStructure<MSG>(lParam);
            if (message.message is KeyDown or Char)
            {
                _taken.Enqueue(new Key(message.hwnd, message.message, message.wParam, message.lParam, message.message == KeyDown ? TextOf(message) : null));
            }
            else if (message.message == KeyUp && _taken.Count > 0)
            {
                PostMessage(message.hwnd, Null, 0, 0); // the press was thrown away, and perhaps nothing else comes to notice it by
            }
        }

        return CallNextHookEx(0, code, wParam, lParam);
    }

    private void OnMessage(ref MSG message, ref bool handled)
    {
        if (_taken.Count == 0) return;
        bool isKey = message.message is KeyDown or Char;
        if (isKey && _taken.Count == 1)
        {
            _taken.Clear(); // the usual case: taken by the loop itself
            return;
        }

        // The last one is this message. The character of an earlier key is entered now; a new key has to wait behind the ones before it.
        Key? current = isKey ? _taken.Last() : null;
        Key[] dropped = isKey ? [.. _taken.SkipLast(1)] : [.. _taken];
        _taken.Clear();
        if (current is { Message: KeyDown, Text: not "" })
        {
            dropped = [.. dropped, current];
            handled = true;
        }

        PutBack(dropped);
    }

    /// <summary>
    /// A key that types something comes back as its character, because Shift may be up by now. Enter, Backspace, Tab, the arrow keys and
    /// the like come back as keys. A shortcut does not: without its Ctrl or Alt it would be another key.
    /// </summary>
    private static void PutBack(IEnumerable<Key> keys)
    {
        bool behindAKey = true;
        foreach (Key key in keys)
        {
            string text = key.Message == Char ? ((char)key.WParam).ToString() : key.Text ?? string.Empty;
            if (text.Length > 0 && behindAKey) PostMessage(key.Window, KeyDown, NoKey, 1);
            foreach (char c in text) PostMessage(key.Window, Char, c, key.LParam);
            if (text.Length > 0) behindAKey = false;
            if (key.Text is not null || key.Message == Char) continue;
            PostMessage(key.Window, KeyDown, key.WParam, key.LParam);
            behindAKey = true;
        }
    }

    /// <summary>What the key types, with the keys that are down at this moment; null when it is not a character, empty when it is to be forgotten.</summary>
    private static string? TextOf(in MSG message)
    {
        int key = (int)message.wParam;
        if (key is Shift or Control or Alt or CapsLock or NumLock or ScrollLock or LeftWindows or RightWindows) return string.Empty;
        var state = new byte[256];
        if (!GetKeyboardState(state)) return null;
        bool control = (state[Control] & 0x80) != 0, alt = (state[Alt] & 0x80) != 0;
        if (control != alt) return string.Empty; // both: AltGr
        var text = new char[8];
        int length = ToUnicodeEx((uint)key, (uint)(message.lParam >> 16) & 0xFF, state, text, text.Length, DoNotChangeKeyboardState, GetKeyboardLayout(0));
        return length > 0 && !char.IsControl(text[0]) ? new string(text, 0, length) : null;
    }

    [LibraryImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    private static partial nint SetWindowsHookEx(int hook, HookProcedure procedure, nint module, uint thread);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnhookWindowsHookEx(nint hook);

    [LibraryImport("user32.dll")]
    private static partial nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(nint window, int message, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetKeyboardState([Out] byte[] state);

    [LibraryImport("user32.dll")]
    private static partial nint GetKeyboardLayout(uint threadId);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int ToUnicodeEx(uint virtualKey, uint scanCode, [In] byte[] keyState, [Out] char[] buffer, int bufferLength, uint flags, nint layout);

    private sealed record Key(nint Window, int Message, nint WParam, nint LParam, string? Text);
}
