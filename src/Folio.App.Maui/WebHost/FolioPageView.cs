using CoreGraphics;
using Folio.Core.Bridge;
using Folio.ViewModels.Editor;
using Foundation;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Handlers;
using UIKit;
using WebKit;

namespace Folio.App.Maui.WebHost;

/// <summary>
/// One of Folio's own pages in a WKWebView whose configuration Folio makes (ADR 0850): the scheme handlers, the bridge handler and
/// the block of every http and https request are in place before the page loads. Never for a user's HTML.
/// </summary>
internal sealed class FolioPageView : View
{
    public required string WebRoot { get; init; }

    public required string StartAddress { get; init; }

    /// <summary>Blocks http and https in the page: WebKit gives an app no other say over them.</summary>
    public required WKContentRuleList NetworkBlock { get; init; }

    /// <summary>Nothing is kept on disk (a run on an overridden data folder).</summary>
    public required bool Private { get; init; }

    public required Func<PreviewContentPolicy> Policy { get; init; }

    /// <summary>A message of the page: the source for <see cref="BridgeEndpoint.ReceiveAsync"/>, null when it is not Folio's page, and the text.</summary>
    public required Action<string?, string> Received { get; init; }

    public required Action ProcessEnded { get; init; }

    /// <summary>The user tapped, clicked or pressed a key in the page.</summary>
    public required Action Used { get; init; }

    public required ILogger Log { get; init; }

    public WKWebView? Web { get; internal set; }

    /// <summary>Keeps what is typed until the page has opened its document.</summary>
    public EarlyKeys? Keys { get; internal set; }

    public void Load()
    {
        if (Web is not { } web) return;
        Keys?.Begin(web);
        web.LoadRequest(new NSUrlRequest(new NSUrl(StartAddress)));
    }
}

internal sealed class FolioPageViewHandler() : ViewHandler<FolioPageView, WKWebView>(Mapper)
{
    private const string BridgeName = "folio";

    private static readonly UIColor Paper = UIColor.FromDynamicProvider(traits =>
        traits.UserInterfaceStyle == UIUserInterfaceStyle.Dark ? UIColor.FromRGB(0x1e, 0x1e, 0x1e) : UIColor.White);

    public static readonly PropertyMapper<FolioPageView, FolioPageViewHandler> Mapper = new(ViewMapper);

    protected override WKWebView CreatePlatformView()
    {
        FolioPageView view = VirtualView;
        var configuration = new WKWebViewConfiguration
        {
            WebsiteDataStore = view.Private ? WKWebsiteDataStore.NonPersistentDataStore : WKWebsiteDataStore.DefaultDataStore,
        };
        configuration.SetUrlSchemeHandler(new AppPageHandler(view.WebRoot, view.Log), OriginValidator.WebKitAppScheme);
        configuration.SetUrlSchemeHandler(new DocumentPictureHandler(view.Policy, view.Log), DocumentPictureHandler.Scheme);
        configuration.UserContentController.AddContentRuleList(view.NetworkBlock);
        configuration.UserContentController.AddScriptMessageHandler(new BridgeReceiver(view), BridgeName);
        CopiedText.Attach(configuration.UserContentController, view);
        var web = new WKWebView(CGRect.Empty, configuration)
        {
            NavigationDelegate = new PageNavigation(view),
            UIDelegate = new NoNewWindows(view.Log),
            AllowsBackForwardNavigationGestures = false,
            AllowsLinkPreview = false,
            Opaque = false, // else it is white until the page draws itself, a flash in the dark theme
            BackgroundColor = Paper,
#if DEBUG
            Inspectable = true,
#endif
        };
        web.ScrollView.ScrollEnabled = false; // the page scrolls its own panes
        web.AddGestureRecognizer(new InputWatch(view.Used));
        view.Keys = new EarlyKeys();
        view.Web = web;
        view.Load();
        return web;
    }

    protected override void DisconnectHandler(WKWebView platformView)
    {
        platformView.StopLoading();
        platformView.Configuration.UserContentController.RemoveScriptMessageHandler(BridgeName);
        CopiedText.Detach(platformView.Configuration.UserContentController);
        platformView.NavigationDelegate = null!;
        platformView.UIDelegate = null!;
        VirtualView.Web = null;
        VirtualView.Keys = null;
        base.DisconnectHandler(platformView);
    }

    /// <summary>The page-to-host half: WebKit names the sender, and only Folio's page in the main frame has a source (ADR 0884).</summary>
    private sealed class BridgeReceiver(FolioPageView view) : NSObject, IWKScriptMessageHandler
    {
        public void DidReceiveScriptMessage(WKUserContentController userContentController, WKScriptMessage message)
        {
            WKSecurityOrigin origin = message.FrameInfo.SecurityOrigin;
            string? source = OriginValidator.FromWebKit(origin.Protocol, origin.Host, origin.Port, message.FrameInfo.MainFrame);
            if (message.Body is NSString text) view.Received(source, text.ToString());
            else view.Log.LogWarning("A page message that is not text was dropped");
        }
    }

    private sealed class PageNavigation(FolioPageView view) : WKNavigationDelegate
    {
        public override void DecidePolicy(WKWebView webView, WKNavigationAction navigationAction, Action<WKNavigationActionPolicy> decisionHandler)
        {
            bool allowed = navigationAction.TargetFrame is { MainFrame: true } && AppPageAddress.IsApp(navigationAction.Request.Url?.AbsoluteString);
            if (!allowed) view.Log.LogWarning("A navigation of the page was refused");
            decisionHandler(allowed ? WKNavigationActionPolicy.Allow : WKNavigationActionPolicy.Cancel);
        }

        public override void DidFailProvisionalNavigation(WKWebView webView, WKNavigation navigation, NSError error) =>
            view.Log.LogError("The page could not be loaded: {Domain} {Code}", error.Domain, error.Code);

        public override void ContentProcessDidTerminate(WKWebView webView) => view.ProcessEnded();
    }

    private sealed class NoNewWindows(ILogger log) : WKUIDelegate
    {
        public override WKWebView? CreateWebView(WKWebView webView, WKWebViewConfiguration configuration, WKNavigationAction navigationAction, WKWindowFeatures windowFeatures)
        {
            log.LogWarning("A new window of the page was refused");
            return null;
        }

        public override void RequestMediaCapturePermission(WKWebView webView, WKSecurityOrigin origin, WKFrameInfo frame, WKMediaCaptureType type, Action<WKPermissionDecision> decisionHandler) =>
            decisionHandler(WKPermissionDecision.Deny);
    }
}
