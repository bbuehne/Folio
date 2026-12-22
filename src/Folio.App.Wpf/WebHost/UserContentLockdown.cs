using System.Collections.Frozen;
using System.Windows.Input;
using Folio.App.Wpf.Input;
using Folio.ViewModels.Commands;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// The settings of an isolated HTML view (SPEC 5.6; folio-7kw.6, ADR 0400). Applied once per <c>CoreWebView2</c>, before the
/// first navigation, on the user-content WebView2 thread. Unlike app pages (<see cref="AppPageLockdown"/>) nothing here depends
/// on the build: user pages never get dev tools, the full context menu or browser keys, not even in Debug.
/// </summary>
internal static class UserContentLockdown
{
    /// <summary>The only default context-menu items kept (by <c>CoreWebView2ContextMenuItem.Name</c>): copying and editing text.
    /// Gone: back/forward/reload, save as, print, view source, inspect, open link in a new window, share, read aloud, and the rest.</summary>
    public static readonly FrozenSet<string> ContextMenuItems = new[]
    {
        "copy", "copyLinkLocation", "copyImage", "copyImageLocation", "selectAll", "cut", "paste", "pasteAndMatchStyle", "undo", "redo",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// Browser arguments of the user-content environment only (folio-qd3, ADR 0820): Chromium itself connects nowhere. Every
    /// request the view should make raises <c>WebResourceRequested</c> and is answered by the host (the folder, or the host's
    /// remote fetcher, ADR 0407), so nothing legitimate needs Chromium's own network stack. The paths that never raise that event
    /// (WebRTC, WebTransport, preconnect, DNS prefetch, speculation-rules prefetch, and anything else the network stack starts by
    /// itself) are closed here, each covered twice where a second mechanism exists:
    /// <list type="bullet">
    /// <item><c>--host-resolver-rules="MAP * ~NOTFOUND"</c>: every host name and IP literal Chromium's resolver is asked for fails,
    /// so no TCP connect, QUIC handshake or DNS query starts.</item>
    /// <item><c>--proxy-server=http://folio-no-network.invalid:9</c> with <c>--proxy-bypass-list=&lt;-loopback&gt;</c>: every
    /// connection goes through a proxy that cannot be resolved (by the rule above) or reached, and loopback is not exempt, as it is
    /// by default. Also overrides any system or PAC proxy setting.</item>
    /// <item><c>--webrtc-ip-handling-policy=disable_non_proxied_udp</c>: WebRTC sends no UDP (no STUN, no TURN over UDP, no host
    /// candidates) and its TCP goes through the proxy above.</item>
    /// </list>
    /// Each was checked against a real runtime one at a time (ADR 0820); <c>HtmlNetworkPathTests</c> is the tripwire if a runtime
    /// ever stops honouring one.
    /// </summary>
    public const string BrowserArguments =
        "--host-resolver-rules=\"MAP * ~NOTFOUND\" " +
        "--proxy-server=http://folio-no-network.invalid:9 --proxy-bypass-list=<-loopback> " +
        "--webrtc-ip-handling-policy=disable_non_proxied_udp";

    public static void ApplySettings(CoreWebView2Settings settings, bool scriptsEnabled)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.IsScriptEnabled = scriptsEnabled;
        settings.IsWebMessageEnabled = false;          // no bridge: chrome.webview.postMessage reaches nothing (SPEC 3.4)
        settings.AreHostObjectsAllowed = false;
        settings.AreDefaultScriptDialogsEnabled = false; // alert/confirm/prompt raise ScriptDialogOpening, which never accepts
        settings.IsStatusBarEnabled = false;
        settings.IsZoomControlEnabled = true;           // Ctrl+wheel zooms this view (SPEC 5.2 "zoom per view")
        settings.IsPinchZoomEnabled = true;
        settings.IsSwipeNavigationEnabled = false;      // no history navigation
        settings.IsGeneralAutofillEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsReputationCheckingRequired = false;  // nothing is downloaded or navigated to; no URLs leave for SmartScreen
        settings.AreDevToolsEnabled = false;
        settings.AreDefaultContextMenusEnabled = true;  // reduced to ContextMenuItems by the guard
        settings.AreBrowserAcceleratorKeysEnabled = false; // no print, save, find, reload, caret browsing, history keys
        settings.IsBuiltInErrorPageEnabled = true;
    }

    /// <summary>Removes every context-menu item not in <see cref="ContextMenuItems"/> (and separators left at the ends).</summary>
    public static void ReduceContextMenu(IList<CoreWebView2ContextMenuItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        for (int i = items.Count - 1; i >= 0; i--)
        {
            CoreWebView2ContextMenuItem item = items[i];
            if (item.Kind != CoreWebView2ContextMenuItemKind.Separator && !ContextMenuItems.Contains(item.Name))
            {
                items.RemoveAt(i);
            }
        }

        // Tidy separators: none first, none last, never two in a row.
        for (int i = items.Count - 1; i >= 0; i--)
        {
            bool separator = items[i].Kind == CoreWebView2ContextMenuItemKind.Separator;
            if (separator && (i == 0 || i == items.Count - 1 || items[i - 1].Kind == CoreWebView2ContextMenuItemKind.Separator))
            {
                items.RemoveAt(i);
            }
        }
    }
}

/// <summary>What a key pressed in an isolated HTML view does (<see cref="HtmlViewKeys"/>).</summary>
internal enum HtmlKeyAction
{
    /// <summary>Not Folio's: the page gets it (browser accelerator keys are off, so the browser does nothing with it).</summary>
    Page,

    /// <summary>F5 or Ctrl+R: load the document again.</summary>
    Reload,

    /// <summary>Ctrl+C or Ctrl+Insert: Folio's cleaned copy of the selection (folio-u6y.8, ADR 0623), not the browser's.</summary>
    Copy,

    /// <summary>A shell command's gesture (<see cref="HtmlKeyDecision.CommandId"/>): run it in the shell.</summary>
    Command,

    /// <summary>The release or auto-repeat of a key Folio took: swallowed.</summary>
    Swallow,
}

/// <summary>The decision for one key.</summary>
internal readonly record struct HtmlKeyDecision(HtmlKeyAction Action, string? CommandId = null)
{
    public static readonly HtmlKeyDecision Page = new(HtmlKeyAction.Page);

    public bool Handled => Action != HtmlKeyAction.Page;
}

/// <summary>
/// Keys of the isolated HTML view (ADR 0406; Ctrl+C and Ctrl+Insert copy through Folio, ADR 0623). The page has no bridge to forward shell chords as the editor page does (ADR 0123),
/// so the view's <c>AcceleratorKeyPressed</c> handler takes them: the gestures of the command registry (Ctrl+Shift+V cycles the
/// view mode, Ctrl+S saves, Ctrl+W closes, Ctrl+= / Ctrl+- / Ctrl+0 zoom the tab...), F5/Ctrl+R (reload the view) and the other
/// zoom keys (numpad plus, minus and 0, Ctrl+Shift+=), which run the same zoom commands (ADR 0734) while those have their default
/// shortcut. Everything else
/// goes to the page; with browser accelerator keys off the browser itself acts on none of them. <see cref="Update"/> follows a
/// change of the shortcuts (ADR 0866) from the UI thread; <see cref="Route"/> runs on the user-content WebView2 thread.
/// </summary>
internal sealed class HtmlViewKeys
{
    private const int VkF5 = 0x74;
    private const int VkR = 0x52;
    private const int VkC = 0x43;
    private const int VkInsert = 0x2D;
    private const int VkNumpad0 = 0x60;
    private const int VkAdd = 0x6B;
    private const int VkSubtract = 0x6D;
    private const int VkOemPlus = 0xBB;

    private volatile Table _table;
    private readonly HashSet<int> _taken = [];

    public HtmlViewKeys(IEnumerable<FolioCommand> commands) => _table = CreateTable(commands);

    /// <summary>Uses the shortcuts <paramref name="commands"/> have now: one immutable table replaces the other.</summary>
    public void Update(IEnumerable<FolioCommand> commands) => _table = CreateTable(commands);

    /// <param name="Commands">The command of each chord.</param>
    /// <param name="Zoom">The zoom commands whose other zoom keys work: those with their default shortcut.</param>
    private sealed record Table(FrozenDictionary<(Key Key, ModifierKeys Modifiers), string> Commands, FrozenSet<string> Zoom);

    private static Table CreateTable(IEnumerable<FolioCommand> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        var zoom = new HashSet<string>(StringComparer.Ordinal);
        var table = new Dictionary<(Key, ModifierKeys), string>();
        foreach (FolioCommand command in commands)
        {
            // The same rule as the editor page's forwarding (EditorShortcuts.FromCommands): Ctrl or Alt chords and function keys.
            if (command.Shortcut is { } gesture && Folio.ViewModels.Editor.EditorShortcuts.ToChord(gesture) is not null
                && KeyGestures.TryCreate(gesture) is { } wpf)
            {
                table.TryAdd((wpf.Key, wpf.Modifiers), command.Id);
                if (Folio.ViewModels.Editor.EditorShortcuts.HasDefaultShortcut(command))
                {
                    zoom.Add(command.Id);
                }
            }
        }

        return new Table(table.ToFrozenDictionary(), [.. zoom]);
    }

    /// <summary>The command bound to the chord, if any (for tests).</summary>
    public string? CommandFor(Key key, ModifierKeys modifiers) => _table.Commands.GetValueOrDefault((key, modifiers));

    /// <summary>Routes one accelerator key event. Not thread-safe: one instance per view, called on its WebView2 thread.</summary>
    public HtmlKeyDecision Route(AcceleratorKey key)
    {
        if (!key.IsDown)
        {
            return _taken.Remove(key.VirtualKey) ? new HtmlKeyDecision(HtmlKeyAction.Swallow) : HtmlKeyDecision.Page;
        }

        if (key.Win)
        {
            return HtmlKeyDecision.Page;
        }

        if (_taken.Contains(key.VirtualKey))
        {
            if (key.IsRepeat) return new HtmlKeyDecision(HtmlKeyAction.Swallow);
            _taken.Remove(key.VirtualKey);
        }

        ModifierKeys modifiers = (key.Ctrl ? ModifierKeys.Control : 0) | (key.Alt ? ModifierKeys.Alt : 0) | (key.Shift ? ModifierKeys.Shift : 0);
        HtmlKeyDecision decision = Decide(key.VirtualKey, modifiers);
        if (decision.Handled)
        {
            _taken.Add(key.VirtualKey);
            if (key.IsRepeat && decision.Action is HtmlKeyAction.Command or HtmlKeyAction.Copy) return new HtmlKeyDecision(HtmlKeyAction.Swallow);
        }

        return decision;
    }

    private HtmlKeyDecision Decide(int virtualKey, ModifierKeys modifiers)
    {
        // Copy is Folio's before any command gesture (ADR 0623): the page's own copy would put its raw markup on the clipboard.
        if (virtualKey is VkC or VkInsert && modifiers == ModifierKeys.Control)
        {
            return new HtmlKeyDecision(HtmlKeyAction.Copy);
        }

        Table table = _table;
        Key wpfKey = KeyInterop.KeyFromVirtualKey(virtualKey);
        if (table.Commands.TryGetValue((wpfKey, modifiers), out string? id))
        {
            return new HtmlKeyDecision(HtmlKeyAction.Command, id);
        }

        if ((virtualKey == VkF5 && modifiers == ModifierKeys.None) || (virtualKey == VkR && modifiers == ModifierKeys.Control))
        {
            return new HtmlKeyDecision(HtmlKeyAction.Reload);
        }

        // The zoom keys a browser also takes: they run the zoom commands, so the whole tab zooms (the commands own Ctrl+=,
        // Ctrl+- and Ctrl+0 and were matched above).
        string? zoom = (virtualKey, modifiers) switch
        {
            (VkAdd, ModifierKeys.Control) or (VkOemPlus, ModifierKeys.Control | ModifierKeys.Shift) => Folio.ViewModels.Commands.CommandIds.ViewZoomIn,
            (VkSubtract, ModifierKeys.Control) => Folio.ViewModels.Commands.CommandIds.ViewZoomOut,
            (VkNumpad0, ModifierKeys.Control) => Folio.ViewModels.Commands.CommandIds.ViewZoomReset,
            _ => null,
        };
        if (zoom is not null && table.Zoom.Contains(zoom))
        {
            return new HtmlKeyDecision(HtmlKeyAction.Command, zoom);
        }

        return HtmlKeyDecision.Page;
    }
}
