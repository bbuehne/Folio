using System.Runtime.InteropServices;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// Modifier state for <see cref="EditorKeyRouter"/>, read on the WebView2 thread inside <c>AcceleratorKeyPressed</c>.
/// <c>GetKeyState</c> gives the state of the input queue as of the key message being processed. The browser's windows
/// are children of our UI-thread window, so Windows attaches those threads' input queues and they share key state
/// (ADR 0135 "input-queue attachment"); the WebView2 thread's own window is in the same chain. Not verified with real
/// keys by an automated test (ADR 0136).
/// </summary>
internal static partial class KeyState
{
    public const int VkShift = 0x10;
    public const int VkControl = 0x11;
    public const int VkLeftWin = 0x5B;
    public const int VkRightWin = 0x5C;

    /// <summary>
    /// Down in the queue's key state or physically down now. Either one counts, so a modifier is never missed
    /// because one of the two is out of date: a missed Ctrl would let AltGr (Ctrl+Alt) reach the shell.
    /// </summary>
    public static bool IsDown(int virtualKey) =>
        (GetKeyState(virtualKey) & 0x8000) != 0 || (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    [LibraryImport("user32.dll")]
    private static partial short GetKeyState(int virtualKey);

    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int virtualKey);
}
