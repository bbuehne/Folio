using System.Runtime.InteropServices;
using Folio.Core.Preview;
using Foundation;
using Microsoft.Extensions.Logging;
using Network;
using ObjCRuntime;
using WebKit;

namespace Folio.App.Maui.WebHost;

/// <summary>
/// What every isolated HTML view runs in (ADR 0820): a store of its own that keeps nothing on disk, and three locks that together leave a
/// page no way to the network. Main thread.
/// <list type="number">
/// <item>The content rule list blocks every http, https, ws and wss request before it starts.</item>
/// <item>The store sends all its connections to a proxy on this computer that nobody runs, and may not go round it. That holds for the kinds
/// of connection a rule list does not see.</item>
/// <item>WebKit's own switch for peer connections, which use neither rules nor proxy, is off.</item>
/// </list>
/// The last one is not public API. If a macOS lacks it or does not take the value, pages show without scripts (<see cref="ScriptsAllowed"/>).
/// </summary>
internal sealed partial class UserContentWeb
{
    private const string ObjC = "/usr/lib/libobjc.dylib";

    private static readonly Selector PeerConnectionSwitch = new("_setPeerConnectionEnabled:");
    private static readonly Selector PeerConnectionState = new("_peerConnectionEnabled");

    private static readonly Selector KillProcess = new("_killWebContentProcessAndResetState");

    private readonly WKWebsiteDataStore _store = WKWebsiteDataStore.NonPersistentDataStore;
    private readonly WKContentRuleList _networkBlock;

    public UserContentWeb(WKContentRuleList networkBlock, ILogger log)
    {
        _networkBlock = networkBlock;
        Log = log;
        using NWEndpoint nowhere = NWEndpoint.Create("127.0.0.1", "9") ?? throw new InvalidOperationException("The proxy address was refused.");
        NWProxyConfig proxy = NWProxyConfig.CreateHttpConnect(nowhere, null) ?? throw new InvalidOperationException("The proxy was refused.");
        proxy.FailoverAllowed = false;
        _store.ProxyConfigurations = [proxy];
        bool proxied = _store.ProxyConfigurations is [{ FailoverAllowed: false }];
        using var probe = new WKPreferences();
        ScriptsAllowed = proxied && TurnOffPeerConnections(probe);
        if (!ScriptsAllowed) log.LogError("Scripts stay off in HTML files: this macOS cannot keep them from the network (proxy {Proxied})", proxied);
    }

    /// <summary>All three locks are in place. If not, no page may run scripts.</summary>
    public bool ScriptsAllowed { get; }

    public ILogger Log { get; }

    /// <summary>A configuration for one view, with all locks set.</summary>
    public WKWebViewConfiguration NewConfiguration()
    {
        var configuration = new WKWebViewConfiguration
        {
            WebsiteDataStore = _store,
            AllowsAirPlayForMediaPlayback = false,
            AllowsPictureInPictureMediaPlayback = false,
            AllowsInlineMediaPlayback = true,
            UpgradeKnownHostsToHttps = false,
        };
        WKPreferences preferences = configuration.Preferences;
        preferences.JavaScriptCanOpenWindowsAutomatically = false;
        preferences.FraudulentWebsiteWarningEnabled = false; // it asks a server about addresses; the view never opens one
        if (ScriptsAllowed && !TurnOffPeerConnections(preferences)) throw new InvalidOperationException("WebKit did not take the switch for peer connections.");
        configuration.UserContentController.AddContentRuleList(_networkBlock);
        return configuration;
    }

    /// <summary>
    /// Ends the process of a view that is going away. WebKit leaves it running when a script of the page never ends, at full load until
    /// Folio quits (seen on macOS 27.2). Not public API either; without it that page keeps running.
    /// </summary>
    public void EndProcess(WKWebView web)
    {
        if (web.RespondsToSelector(KillProcess)) Call(web.Handle, KillProcess.Handle);
        else Log.LogWarning("HTML view: this macOS offers no way to end the process of a page");
    }

    private static bool TurnOffPeerConnections(WKPreferences preferences)
    {
        if (!preferences.RespondsToSelector(PeerConnectionSwitch) || !preferences.RespondsToSelector(PeerConnectionState)) return false;
        Set(preferences.Handle, PeerConnectionSwitch.Handle, 0);
        return Get(preferences.Handle, PeerConnectionState.Handle) == 0;
    }

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial void Call(nint target, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial void Set(nint target, nint selector, byte value);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial byte Get(nint target, nint selector);
}
