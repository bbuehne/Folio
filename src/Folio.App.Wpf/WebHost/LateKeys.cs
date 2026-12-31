using System.Diagnostics;
using System.Windows.Interop;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// Collects keys that reach the shell's window after its text box lost the keyboard to a page (ADR 0910, folio-6220). The browser takes the
/// keyboard on a thread of its own, at any moment: also when a key pressed in the box is still in the queue, or when it was read and its
/// character is on the way. Nothing in the window has the keyboard by then, and WPF would drop them.
/// <para>
/// Ends when something of the shell has the keyboard again (such keys are its own), and after <see cref="Limit"/> in any case. UI thread only.
/// </para>
/// </summary>
internal sealed class LateKeys : IDisposable
{
    private const int KeyDown = 0x0100;
    private const int Char = 0x0102;
    private const int Backspace = 0x08, Tab = 0x09, Enter = 0x0D;

    /// <summary>What was in the queue is read at the latest when the UI thread comes back from what it does.</summary>
    internal static readonly TimeSpan Limit = TimeSpan.FromSeconds(1);

    private readonly nint _window;
    private readonly Func<bool> _shellHasKeyboard;
    private readonly Action<string> _enter;
    private readonly long _since = Stopwatch.GetTimestamp();
    private bool _disposed;

    /// <param name="window">The window the box is in.</param>
    /// <param name="shellHasKeyboard">Whether an element of the shell has the keyboard.</param>
    /// <param name="enter">Takes the text of a key: a character, '\n' for Enter, '\b' for Backspace, '\t' for Tab.</param>
    public LateKeys(nint window, Func<bool> shellHasKeyboard, Action<string> enter)
    {
        _window = window;
        _shellHasKeyboard = shellHasKeyboard;
        _enter = enter;
        ComponentDispatcher.ThreadFilterMessage += OnMessage;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ComponentDispatcher.ThreadFilterMessage -= OnMessage;
    }

    private void OnMessage(ref MSG message, ref bool handled)
    {
        if (message.message is not (KeyDown or Char) || message.hwnd != _window) return;
        if (_shellHasKeyboard() || Stopwatch.GetElapsedTime(_since) > Limit)
        {
            Dispose();
            return;
        }

        string? text;
        if (message.message == Char)
        {
            // The box acts on Enter, Backspace and Tab when they are pressed: their characters would do it a second time.
            var c = (char)message.wParam;
            text = char.IsControl(c) ? null : c.ToString();
        }
        else
        {
            // A key taken here is not translated any more, so its character does not come as well.
            text = DroppedKeys.TextOf(message) ?? (int)message.wParam switch
            {
                Enter => "\n",
                Backspace => "\b",
                Tab => "\t",
                _ => null,
            };
        }

        if (string.IsNullOrEmpty(text)) return;
        handled = true;
        _enter(text);
    }
}
