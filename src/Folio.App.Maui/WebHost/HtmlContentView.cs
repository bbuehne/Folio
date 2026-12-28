using Folio.Core.Preview;
using Folio.ViewModels.Editor;
using Foundation;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Handlers;
using UIKit;
using WebKit;

namespace Folio.App.Maui.WebHost;

/// <summary>
/// The web view that shows a user's HTML file (ADR 0400, 0820). It has nothing of Folio's: no bridge, no page of Folio, a store of its own.
/// The page may load files of its folder and nothing else, opens no window, panel, dialog or download, and never leaves its document.
/// </summary>
internal sealed class HtmlContentView : View
{
    public required UserContentWeb UserWeb { get; init; }

    public required HtmlPreviewSession Session { get; init; }

    /// <summary>The load the page belongs to.</summary>
    public required Func<UserPageLoad> Page { get; init; }

    /// <summary>The user tapped, clicked or pressed a key in the page.</summary>
    public required Action Used { get; init; }

    public required Action PageStarted { get; init; }

    public required Action PageLoaded { get; init; }

    /// <summary>The page wanted something from the network and did not get it.</summary>
    public required Action RemoteBlocked { get; init; }

    /// <summary>The keys of Zoom In that a menu item cannot carry were pressed.</summary>
    public required Action ZoomIn { get; init; }

    public required Action ProcessEnded { get; init; }

    public WKWebView? Web { get; internal set; }

    /// <summary>What answers the page's requests.</summary>
    public UserContentHandler? Requests { get; internal set; }

    /// <summary>Runs one of Folio's constant scripts where the page cannot see it. The answer as JSON, or null.</summary>
    public async Task<string?> RunAsync(string script)
    {
        if (Web is not { } web) return null;
        try
        {
            NSObject? answer = await web.EvaluateJavaScriptAsync($"JSON.stringify({script})", null, HtmlContentViewHandler.World).ConfigureAwait(true);
            return (answer as NSString)?.ToString();
        }
        catch (NSErrorException)
        {
            return null; // the page went away
        }
    }
}

internal sealed class HtmlContentViewHandler() : ViewHandler<HtmlContentView, WKWebView>(Mapper)
{
    public static readonly PropertyMapper<HtmlContentView, HtmlContentViewHandler> Mapper = new(ViewMapper);

    public static WKContentWorld World { get; } = WKContentWorld.Create(UserContentScripts.WebKitWorldName);

    protected override WKWebView CreatePlatformView()
    {
        HtmlContentView view = VirtualView;
        WKWebViewConfiguration configuration = view.UserWeb.NewConfiguration();
        view.Requests = new UserContentHandler(view.Session, view.Page, view.UserWeb.Log);
        configuration.SetUrlSchemeHandler(view.Requests, UserContentWebKit.Scheme);
        WKUserContentController content = configuration.UserContentController;
        content.AddScriptMessageHandler(new BlockedReceiver(view), World, UserContentScripts.BlockedRemoteHandler);
        content.AddUserScript(new WKUserScript((NSString)UserContentScripts.NoteBlockedRemote, WKUserScriptInjectionTime.AtDocumentStart, false, World));
        var input = new InputWatch(view.Used);
        var web = new UserPageWebView(configuration, view.ZoomIn)
        {
            NavigationDelegate = new Navigation(view, input),
            UIDelegate = new Refusals(view, input),
            AllowsBackForwardNavigationGestures = false,
            AllowsLinkPreview = false,
            FindInteractionEnabled = true,
        };
        web.AddGestureRecognizer(input);
        view.Web = web;
        return web;
    }

    protected override void DisconnectHandler(WKWebView platformView)
    {
        HtmlContentView view = VirtualView;
        platformView.StopLoading();
        WKUserContentController content = platformView.Configuration.UserContentController;
        content.RemoveScriptMessageHandler(UserContentScripts.BlockedRemoteHandler, World);
        content.RemoveAllUserScripts();
        platformView.NavigationDelegate = null!;
        platformView.UIDelegate = null!;
        view.Web = null;
        view.UserWeb.EndProcess(platformView);
        base.DisconnectHandler(platformView);
    }

    /// <summary>A link of the page: to the system or into Folio after the user's own click, by the rules of the session; never in this view.</summary>
    private static async void Follow(HtmlContentView view, InputWatch input, string? address, UserNavigationAction action)
    {
        if (action is not (UserNavigationAction.OpenExternal or UserNavigationAction.OpenInFolio)) return;
        bool byUser = input.JustUsed;
        try
        {
            await view.Session.FollowLinkAsync(new Uri(address!), action, byUser).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            view.UserWeb.Log.LogError(ex, "HTML view: a link could not be followed");
        }
    }

    private static UserNavigationAction Classify(HtmlContentView view, string? address) =>
        view.Session.State.DocumentUri is { } document ? UserContentPolicy.ClassifyNavigation(address, document) : UserNavigationAction.Block;

    private sealed class Navigation(HtmlContentView view, InputWatch input) : WKNavigationDelegate
    {
        public override void DecidePolicy(WKWebView webView, WKNavigationAction navigationAction, WKWebpagePreferences preferences, Action<WKNavigationActionPolicy, WKWebpagePreferences> decisionHandler)
        {
            preferences.AllowsContentJavaScript = view.Page().Scripts;
            string? address = UserContentWebKit.ToLogical(navigationAction.Request.Url?.AbsoluteString);
            bool allowed;
            if (navigationAction.TargetFrame is { MainFrame: false })
            {
                allowed = view.Session.State.Host is { } host && UserContentPolicy.IsAllowedFrameNavigation(address, host, remoteAllowed: false);
            }
            else
            {
                UserNavigationAction action = Classify(view, address);
                allowed = action == UserNavigationAction.Allow && navigationAction.TargetFrame is not null;
                if (!allowed) Follow(view, input, address, action);
            }

            allowed &= !navigationAction.ShouldPerformDownload;
            decisionHandler(allowed ? WKNavigationActionPolicy.Allow : WKNavigationActionPolicy.Cancel, preferences);
        }

        public override void DecidePolicy(WKWebView webView, WKNavigationResponse navigationResponse, Action<WKNavigationResponsePolicy> decisionHandler) =>
            decisionHandler(navigationResponse.CanShowMimeType ? WKNavigationResponsePolicy.Allow : WKNavigationResponsePolicy.Cancel);

        public override void DidCommitNavigation(WKWebView webView, WKNavigation navigation) => view.PageStarted();

        public override void DidFinishNavigation(WKWebView webView, WKNavigation navigation) => view.PageLoaded();

        public override void DidFailProvisionalNavigation(WKWebView webView, WKNavigation navigation, NSError error) =>
            view.UserWeb.Log.LogInformation("HTML view: a load ended early: {Domain} {Code}", error.Domain, error.Code);

        public override void ContentProcessDidTerminate(WKWebView webView) => view.ProcessEnded();
    }

    private sealed class Refusals(HtmlContentView view, InputWatch input) : UserPageRefusals
    {
        protected override void WindowWanted(string? url)
        {
            string? address = UserContentWebKit.ToLogical(url);
            Follow(view, input, address, Classify(view, address));
        }
    }

    private sealed class BlockedReceiver(HtmlContentView view) : NSObject, IWKScriptMessageHandler
    {
        public void DidReceiveScriptMessage(WKUserContentController userContentController, WKScriptMessage message) => view.RemoteBlocked();
    }
}
