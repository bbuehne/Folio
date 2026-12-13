using System.Collections.Frozen;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// The shell keys of one window, for <see cref="EditorKeyRouter"/> (ADR 0136): the access keys of the main menu's
/// top-level items and whether F10 may activate the menu. Immutable; built on the UI thread and read on the WebView2
/// thread.
/// </summary>
internal sealed class ShellKeyMap
{
    private const int VkF10 = 0x79;
    private const int VkF6 = 0x75;

    /// <summary>
    /// Gestures the browser takes before the page in windowed hosting: WebView2 handles F6 and Shift+F6 as Focus Next/Previous
    /// Pane, "supported in windowed hosting mode" (WebView2 docs, Browser features, keyboard shortcuts that are turned off),
    /// and that setting is not covered by <c>AreBrowserAcceleratorKeysEnabled</c>. A command bound to them would never reach
    /// the page's key forwarding (ADR 0123), so the shell takes them itself (ADR 0821).
    /// </summary>
    public static readonly IReadOnlySet<string> BrowserPaneGestures = new HashSet<string>(StringComparer.Ordinal) { "F6", "Shift+F6" };

    /// <summary>No shell keys: every key goes to the page.</summary>
    public static readonly ShellKeyMap Empty = new(FrozenSet<char>.Empty, menuKeys: false);

    private readonly FrozenSet<char> _accessKeys;
    private FrozenDictionary<string, string> _paneCommands = FrozenDictionary<string, string>.Empty;

    private ShellKeyMap(FrozenSet<char> accessKeys, bool menuKeys)
    {
        _accessKeys = accessKeys;
        MenuKeys = menuKeys;
    }

    /// <summary>True when a lone Alt or F10 activates the menu bar (there is a menu).</summary>
    public bool MenuKeys { get; }

    /// <summary>The access keys (upper-case ASCII letters and digits) that open a menu with Alt.</summary>
    public IReadOnlySet<char> AccessKeys => _accessKeys;

    /// <summary>F10 activates the menu unless a command is bound to it (then the page forwards it, ADR 0123).</summary>
    public bool F10ActivatesMenu => MenuKeys && !F10Bound;

    private bool F10Bound { get; init; }

    /// <summary>
    /// Builds the map from the menu's access keys and the command gestures (ADR 0064). An access key that is also a
    /// command's <c>Alt+X</c> gesture stays with the command: the page forwards it through the bridge (ADR 0123), so
    /// the shell must not also open the menu.
    /// </summary>
    /// <param name="menuAccessKeys">The access-key characters of the top-level menu items (any case).</param>
    /// <param name="commandGestures">Canonical gestures of the commands (<c>Ctrl+Shift+S</c>, <c>Alt+F4</c>).</param>
    /// <param name="paneCommands">Command ids by gesture; those bound to one of <see cref="BrowserPaneGestures"/> are run by the
    /// shell (<see cref="KeyRoute.ShellCommand"/>). Other gestures in it are ignored.</param>
    public static ShellKeyMap Create(IEnumerable<char> menuAccessKeys, IEnumerable<string> commandGestures, IReadOnlyDictionary<string, string>? paneCommands = null)
    {
        ArgumentNullException.ThrowIfNull(menuAccessKeys);
        ArgumentNullException.ThrowIfNull(commandGestures);
        var bound = new HashSet<char>();
        bool f10Bound = false;
        foreach (string gesture in commandGestures)
        {
            if (gesture.Length == 5 && gesture.StartsWith("Alt+", StringComparison.Ordinal)) bound.Add(gesture[4]);
            if (gesture == "F10") f10Bound = true;
        }

        var keys = new HashSet<char>();
        foreach (char c in menuAccessKeys)
        {
            char upper = char.ToUpperInvariant(c);
            if ((char.IsAsciiLetterUpper(upper) || char.IsAsciiDigit(upper)) && !bound.Contains(upper)) keys.Add(upper);
        }

        return new ShellKeyMap(keys.ToFrozenSet(), menuKeys: true)
        {
            F10Bound = f10Bound,
            _paneCommands = (paneCommands ?? new Dictionary<string, string>())
                .Where(p => BrowserPaneGestures.Contains(p.Key) && p.Value.Length > 0)
                .ToFrozenDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
        };
    }

    /// <summary>The commands among <paramref name="commands"/> bound to one of <see cref="BrowserPaneGestures"/>, by gesture.</summary>
    public static IReadOnlyDictionary<string, string> PaneCommandsOf(IEnumerable<(string Id, string? Gesture)> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string id, string? gesture) in commands)
        {
            if (gesture is not null && BrowserPaneGestures.Contains(gesture)) result.TryAdd(gesture, id);
        }

        return result;
    }

    /// <summary>The command bound to F6 (Shift+F6 with <paramref name="shift"/>) when <paramref name="virtualKey"/> is F6.</summary>
    internal bool TryGetPaneCommand(int virtualKey, bool shift, out string commandId)
    {
        commandId = string.Empty;
        return virtualKey == VkF6 && _paneCommands.TryGetValue(shift ? "Shift+F6" : "F6", out commandId!);
    }

    /// <summary>The access key of virtual key <paramref name="virtualKey"/> (VK_A..VK_Z, VK_0..VK_9), if it is one.</summary>
    internal bool TryGetAccessKey(int virtualKey, out char key)
    {
        key = virtualKey is (>= 0x41 and <= 0x5A) or (>= 0x30 and <= 0x39) ? (char)virtualKey : '\0';
        return key != '\0' && _accessKeys.Contains(key);
    }

    internal static bool IsF10(int virtualKey) => virtualKey == VkF10;
}

/// <summary>Where an accelerator key of the page goes (ADR 0136).</summary>
internal enum KeyRoute
{
    /// <summary>Not handled: the page (Monaco, the bridge forwarding of ADR 0123) and then the browser get it.</summary>
    Page,

    /// <summary>Handled: open the menu whose access key is <see cref="KeyDecision.AccessKey"/>.</summary>
    ShellAccessKey,

    /// <summary>Handled: put the menu bar in menu mode (lone Alt, F10).</summary>
    ShellActivateMenu,

    /// <summary>Handled, nothing to do: the release or auto-repeat of a key the shell already took.</summary>
    Swallow,

    /// <summary>Handled: run the command <see cref="KeyDecision.CommandId"/>, a gesture the browser would take first (ADR 0821).</summary>
    ShellCommand,
}

/// <summary>The routing of one key event. <see cref="Handled"/> is what the <c>AcceleratorKeyPressed</c> handler sets.</summary>
internal readonly record struct KeyDecision(KeyRoute Route, char AccessKey = '\0', string? CommandId = null)
{
    public static readonly KeyDecision Page = new(KeyRoute.Page);

    public bool Handled => Route != KeyRoute.Page;
}

/// <summary>One <c>AcceleratorKeyPressed</c> event with the keyboard state at that moment.</summary>
/// <param name="Kind">The WebView2 event kind.</param>
/// <param name="VirtualKey">Win32 virtual key.</param>
/// <param name="IsRepeat">Auto-repeat (the key was already down).</param>
/// <param name="Alt">Alt is down (the context-code bit of the key message).</param>
/// <param name="Ctrl">Ctrl is down. AltGr on international layouts reports Ctrl+Alt.</param>
/// <param name="Shift">Shift is down.</param>
/// <param name="Win">A Windows key is down.</param>
/// <param name="PointerDowns">A counter of mouse-button presses in the page; a change while Alt is held means Alt+click.</param>
internal readonly record struct AcceleratorKey(
    CoreWebView2KeyEventKind Kind,
    int VirtualKey,
    bool IsRepeat,
    bool Alt,
    bool Ctrl,
    bool Shift,
    bool Win,
    long PointerDowns = 0)
{
    public bool IsDown => Kind is CoreWebView2KeyEventKind.KeyDown or CoreWebView2KeyEventKind.SystemKeyDown;
}

/// <summary>
/// Decides, on the WebView2 thread and without waiting for any other thread, which accelerator keys of an editor
/// page the shell takes (ADR 0136). The page keeps everything except:
/// <list type="bullet">
/// <item>Alt+X where X is an access key of a top-level menu item (no Ctrl, Shift or Windows key);</item>
/// <item>F10 alone, and Alt pressed and released alone (no other key, no mouse click in between): menu mode;</item>
/// <item>F6 and Shift+F6 while a command is bound to them (region cycling, ADR 0821): in windowed hosting WebView2 takes them as
/// Focus Next/Previous Pane before the page sees them, so the page could not forward them;</item>
/// <item>the auto-repeats and releases of keys the shell took.</item>
/// </list>
/// Anything with Ctrl (so AltGr, which Windows reports as Ctrl+Alt, and every Ctrl+Alt chord) goes to the page; the
/// page forwards host chords through the bridge (ADR 0123), so a shell command never fires twice. One instance per
/// controller; not thread-safe (the WebView2 thread only).
/// </summary>
internal sealed class EditorKeyRouter
{
    private const int VkMenu = 0x12;
    private readonly HashSet<int> _taken = [];
    private bool _altAlone;
    private long _altPointerDowns;

    public KeyDecision Route(AcceleratorKey key, ShellKeyMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (!key.IsDown)
        {
            return RouteUp(key, map);
        }

        if (key.VirtualKey == VkMenu)
        {
            // Alt itself goes to the page; a press starts a possible lone-Alt sequence.
            if (!key.IsRepeat) _altAlone = !key.Ctrl && !key.Shift && !key.Win;
            _altPointerDowns = key.IsRepeat ? _altPointerDowns : key.PointerDowns;
            return KeyDecision.Page;
        }

        // Any other key while Alt is held makes it a chord, not a lone Alt.
        _altAlone = false;
        if (_taken.Contains(key.VirtualKey))
        {
            if (key.IsRepeat) return new KeyDecision(KeyRoute.Swallow); // auto-repeat of a key the shell took

            // A fresh press: the release of the taken key went to the menu (it had the keyboard by then), not here.
            _taken.Remove(key.VirtualKey);
        }

        if (key.Ctrl || key.Win)
        {
            return KeyDecision.Page;
        }

        if (key.Alt && !key.Shift && !key.IsRepeat && map.TryGetAccessKey(key.VirtualKey, out char accessKey))
        {
            _taken.Add(key.VirtualKey);
            return new KeyDecision(KeyRoute.ShellAccessKey, accessKey);
        }

        if (!key.Alt && !key.IsRepeat && map.TryGetPaneCommand(key.VirtualKey, key.Shift, out string commandId))
        {
            _taken.Add(key.VirtualKey);
            return new KeyDecision(KeyRoute.ShellCommand, CommandId: commandId);
        }

        if (!key.Alt && !key.Shift && !key.IsRepeat && ShellKeyMap.IsF10(key.VirtualKey) && map.F10ActivatesMenu)
        {
            _taken.Add(key.VirtualKey);
            return new KeyDecision(KeyRoute.ShellActivateMenu);
        }

        return KeyDecision.Page;
    }

    private KeyDecision RouteUp(AcceleratorKey key, ShellKeyMap map)
    {
        if (_taken.Remove(key.VirtualKey))
        {
            return new KeyDecision(KeyRoute.Swallow);
        }

        if (key.VirtualKey != VkMenu)
        {
            return KeyDecision.Page;
        }

        bool lone = _altAlone && !key.Ctrl && !key.Shift && !key.Win && key.PointerDowns == _altPointerDowns && map.MenuKeys;
        _altAlone = false;
        return lone ? new KeyDecision(KeyRoute.ShellActivateMenu) : KeyDecision.Page;
    }
}
