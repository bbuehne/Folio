using CoreGraphics;
using Foundation;
using ObjCRuntime;
using UIKit;
using WebKit;

namespace Folio.App.Maui.WebHost;

/// <summary>
/// The web view of the isolated pages (HTML and PDF). Zoom In also answers to the "=" key with and without Shift, as in the editor page; a
/// menu item has one key only.
/// </summary>
internal sealed class UserPageWebView(WKWebViewConfiguration configuration, Action zoomIn) : WKWebView(CGRect.Empty, configuration)
{
    private readonly UIKeyCommand[] _keys =
    [
        .. new[] { ("=", UIKeyModifierFlags.Command), ("=", UIKeyModifierFlags.Command | UIKeyModifierFlags.Shift), ("+", UIKeyModifierFlags.Command) }.Select(k =>
        {
            UIKeyCommand key = UIKeyCommand.Create((NSString)k.Item1, k.Item2, new Selector("folioZoomIn:"));
            key.WantsPriorityOverSystemBehavior = true;
            return key;
        }),
    ];

    public override UIKeyCommand[] KeyCommands => _keys;

    [Export("folioZoomIn:")]
    private void OnZoomIn(UIKeyCommand key) => zoomIn();
}

/// <summary>No windows, file panels, camera, microphone, place or motion. Nothing here shows a dialog of a page either.</summary>
internal abstract class UserPageRefusals : WKUIDelegate
{
    /// <summary>A link of the page asks for a window of its own.</summary>
    protected abstract void WindowWanted(string? url);

    public override WKWebView? CreateWebView(WKWebView webView, WKWebViewConfiguration configuration, WKNavigationAction navigationAction, WKWindowFeatures windowFeatures)
    {
        WindowWanted(navigationAction.Request.Url?.AbsoluteString);
        return null;
    }

    public override void RunOpenPanel(WKWebView webView, WKOpenPanelParameters parameters, WKFrameInfo frame, Action<NSUrl[]> completionHandler) =>
        completionHandler([]); // no file chosen; the binding throws on null, which ends the app

    public override void RequestMediaCapturePermission(WKWebView webView, WKSecurityOrigin origin, WKFrameInfo frame, WKMediaCaptureType type, Action<WKPermissionDecision> decisionHandler) =>
        decisionHandler(WKPermissionDecision.Deny);

    public override void RequestDeviceOrientationAndMotionPermission(WKWebView webView, WKSecurityOrigin origin, WKFrameInfo frame, Action<WKPermissionDecision> decisionHandler) =>
        decisionHandler(WKPermissionDecision.Deny);

    public override void RequestGeolocationPermission(WKWebView webView, WKSecurityOrigin origin, WKFrameInfo frame, WKUIDelegateRequestGeolocationPermissionCallback decisionHandler) =>
        decisionHandler(WKPermissionDecision.Deny);
}
