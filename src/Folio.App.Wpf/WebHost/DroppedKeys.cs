using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// Saves the keys Windows throws away while the UI thread waits for a lock (ADR 0904, folio-1eob). Such a wait goes through COM, which
/// removes the keys that arrive meanwhile from the queue and forgets them. WPF takes its dispatcher's lock for every message, and on a busy
/// computer the thread that holds it can be off the processor for 100 ms or more (ADR 0134).
/// <para>
/// COM asks the thread's message filter about each key before it removes it. This filter takes the keys out of the queue itself, and puts
/// them back when WPF's message loop runs again. For the time an <see cref="EarlyKeysBox"/> has the keyboard, UI thread only.
/// </para>
/// </summary>
internal sealed partial class DroppedKeys : IDisposable, DroppedKeys.IMessageFilter
{
    private const int Remove = 1;
    private const int Null = 0;
    private const int KeyDown = 0x0100;
    private const int Char = 0x0102;

    /// <summary>A key that no keyboard has. WPF ignores characters behind a key that did something (Enter), until the next key.</summary>
    private const int NoKey = 0xE8;
    private const int Backspace = 0x08, Tab = 0x09, Enter = 0x0D;
    private const uint DoNotChangeKeyboardState = 1 << 2;
    private const int Shift = 0x10, Control = 0x11, Alt = 0x12, CapsLock = 0x14, NumLock = 0x90, ScrollLock = 0x91, LeftWindows = 0x5B, RightWindows = 0x5C;

    // Answers of a message filter: the ones COM gives itself without one.
    private const int CallIsHandled = 0;
    private const int CancelRejectedCall = -1;
    private const int WaitAsUsual = 2;

    private readonly List<Key> _saved = [];
    private readonly nint _before; // not as an object: it may be anybody's, of any type
    private bool _disposed;

    public DroppedKeys()
    {
        _ = CoRegisterMessageFilter(this, out _before); // refused: then as before
        ComponentDispatcher.ThreadFilterMessage += OnMessage;
    }

    /// <summary>
    /// What was saved and is not on its way back yet, as text ('\n' for Enter, '\b' for Backspace), when the box loses the keyboard: put
    /// back in the queue now, it would go to whatever has the keyboard next. Keys that are no text are forgotten.
    /// </summary>
    public string TakeText()
    {
        string text = string.Concat(_saved.Select(key => key switch
        {
            { Message: Char } => ((char)key.WParam).ToString(),
            { Text: { } typed } => typed,
            { WParam: Enter } => "\n",
            { WParam: Backspace } => "\b",
            { WParam: Tab } => "\t",
            _ => string.Empty,
        }));
        _saved.Clear();
        return text;
    }

    /// <summary>Stops. <see cref="TakeText"/> comes first.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _ = CoRegisterMessageFilter(_before, out nint own);
        if (own != 0) Marshal.Release(own);
        if (_before != 0) Marshal.Release(_before);
        ComponentDispatcher.ThreadFilterMessage -= OnMessage;
        _saved.Clear();
    }

    int IMessageFilter.HandleInComingCall(int callType, nint caller, int tickCount, nint info) => CallIsHandled;

    int IMessageFilter.RetryRejectedCall(nint callee, int tickCount, int rejectType) => CancelRejectedCall;

    int IMessageFilter.MessagePending(nint callee, int tickCount, int pendingType)
    {
        SaveKeys();
        return WaitAsUsual;
    }

    /// <summary>Takes every key out of the queue. Called in the middle of a wait: it must not wait for anything itself.</summary>
    internal void SaveKeys()
    {
        bool none = _saved.Count == 0;
        while (PeekMessage(out MSG message, 0, KeyDown, Char, Remove))
        {
            if (message.message is KeyDown or Char)
            {
                _saved.Add(new Key(message.hwnd, message.message, message.wParam, message.lParam, message.message == KeyDown ? TextOf(message) : null));
            }
        }

        if (none && _saved.Count > 0) PostMessage(_saved[0].Window, Null, 0, 0); // so that the loop gets a message, whatever happens next
    }

    private void OnMessage(ref MSG message, ref bool handled)
    {
        if (_saved.Count == 0) return;
        // The character of an earlier key is entered now. A new key has to wait behind the ones before it.
        if (message.message == KeyDown && TextOf(message) is var text and not "")
        {
            _saved.Add(new Key(message.hwnd, KeyDown, message.wParam, message.lParam, text));
            handled = true;
        }

        PutBack(_saved);
        _saved.Clear();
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
    internal static string? TextOf(in MSG message)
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

    [DllImport("ole32.dll")]
    private static extern int CoRegisterMessageFilter(IMessageFilter? filter, out nint before);

    [LibraryImport("ole32.dll")]
    private static partial int CoRegisterMessageFilter(nint filter, out nint before);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(nint window, int message, nint wParam, nint lParam);

    [DllImport("user32.dll", EntryPoint = "PeekMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PeekMessage(out MSG message, nint window, uint first, uint last, uint remove);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetKeyboardState([Out] byte[] state);

    [LibraryImport("user32.dll")]
    private static partial nint GetKeyboardLayout(uint threadId);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int ToUnicodeEx(uint virtualKey, uint scanCode, [In] byte[] keyState, [Out] char[] buffer, int bufferLength, uint flags, nint layout);

    /// <summary>COM's <c>IMessageFilter</c>.</summary>
    [ComImport, Guid("00000016-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMessageFilter
    {
        [PreserveSig]
        int HandleInComingCall(int callType, nint caller, int tickCount, nint info);

        [PreserveSig]
        int RetryRejectedCall(nint callee, int tickCount, int rejectType);

        [PreserveSig]
        int MessagePending(nint callee, int tickCount, int pendingType);
    }

    private sealed record Key(nint Window, int Message, nint WParam, nint LParam, string? Text);
}
