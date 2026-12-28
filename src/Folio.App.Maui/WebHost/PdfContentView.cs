using Folio.Core.Latex;
using Foundation;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Handlers;
using UIKit;
using WebKit;

namespace Folio.App.Maui.WebHost;

/// <summary>
/// The web view that draws a compiled PDF (ADR 0203, 0894): Folio's PDF page with pdf.js, on data that is the user's. It has the locks of
/// <see cref="UserContentWeb"/> and no bridge. The page gets its own files and the newest PDF, and nothing else; its messages are read by
/// <see cref="PdfViewChannel"/>. Main thread, but <see cref="Pdf"/> is called on any.
/// </summary>
internal sealed class PdfContentView : View
{
    private const string FocusDocument = "document.querySelector('.folio-pdf-slot:not(.folio-pdf-slot-pending)')?.focus({ preventScroll: true })";

    private static readonly NSString Argument = new(PdfViewWebKit.Argument);

    public required UserContentWeb UserWeb { get; init; }

    public required string WebRoot { get; init; }

    /// <summary>The PDF of a revision, null for an older one.</summary>
    public required Func<long, byte[]?> Pdf { get; init; }

    public required Action<PdfPageMessage> Received { get; init; }

    /// <summary>A link of the PDF; true when the user's own click led to it.</summary>
    public required Action<Uri, bool> LinkPressed { get; init; }

    /// <summary>The user tapped, clicked or pressed a key in the page.</summary>
    public required Action Used { get; init; }

    public required Action ZoomIn { get; init; }

    public required Action ProcessEnded { get; init; }

    public required ILogger Log { get; init; }

    public WKWebView? Web { get; internal set; }

    public void Load() => Web?.LoadRequest(new NSUrlRequest(new NSUrl(PdfViewWebKit.PageUrl)));

    public void Send(string json)
    {
        if (Web is not { } web) return;
        using var arguments = NSDictionary<NSString, NSObject>.FromObjectsAndKeys([new NSString(json)], [Argument], 1);
        web.CallAsyncJavaScript(PdfViewWebKit.Receive, arguments, null, WKContentWorld.Page, (_, error) =>
        {
            if (error is not null) Log.LogWarning("PDF view: the page did not take a message ({Domain} {Code})", error.Domain, error.Code);
        });
    }

    /// <summary>The arrow keys scroll what has the focus in the page.</summary>
    public void TakeKeyboard()
    {
        if (Web is not { } web) return;
        web.BecomeFirstResponder();
        web.EvaluateJavaScript(FocusDocument, static (_, _) => { });
    }
}

internal sealed class PdfContentViewHandler() : ViewHandler<PdfContentView, WKWebView>(Mapper)
{
    public static readonly PropertyMapper<PdfContentView, PdfContentViewHandler> Mapper = new(ViewMapper);

    protected override WKWebView CreatePlatformView()
    {
        PdfContentView view = VirtualView;
        WKWebViewConfiguration configuration = view.UserWeb.NewConfiguration();
        configuration.SetUrlSchemeHandler(new PdfPageHandler(view), PdfViewWebKit.Scheme);
        configuration.UserContentController.AddScriptMessageHandler(new Receiver(view), PdfViewWebKit.Handler);
        var input = new InputWatch(view.Used);
        var web = new UserPageWebView(configuration, view.ZoomIn)
        {
            NavigationDelegate = new Navigation(view, input),
            UIDelegate = new Refusals(view, input),
            AllowsBackForwardNavigationGestures = false,
            AllowsLinkPreview = false,
            Opaque = false, // else it is white until the page draws itself
            BackgroundColor = UIColor.SystemBackground,
        };
        web.ScrollView.ScrollEnabled = false; // the page scrolls the PDF
        web.AddGestureRecognizer(input);
        view.Web = web;
        view.Load();
        return web;
    }

    protected override void DisconnectHandler(WKWebView platformView)
    {
        PdfContentView view = VirtualView;
        platformView.StopLoading();
        platformView.Configuration.UserContentController.RemoveScriptMessageHandler(PdfViewWebKit.Handler);
        platformView.NavigationDelegate = null!;
        platformView.UIDelegate = null!;
        view.Web = null;
        view.UserWeb.EndProcess(platformView);
        base.DisconnectHandler(platformView);
    }

    /// <summary>pdf.js draws a link as an address of the page itself; the page never goes there.</summary>
    private static void Follow(PdfContentView view, InputWatch input, string? address)
    {
        if (Uri.TryCreate(address, UriKind.Absolute, out Uri? target)) view.LinkPressed(target, input.JustUsed);
    }

    /// <summary>What Windows answers over https (<see cref="PdfViewHosting"/>), with the same headers.</summary>
    private sealed class PdfPageHandler(PdfContentView view) : SchemeHandler(view.Log)
    {
        private readonly string _folder = PdfViewHosting.FolderIn(view.WebRoot);

        protected override Answer Load(string url)
        {
            PdfViewRequest request = PdfViewWebKit.ToLogical(url) is { } logical ? PdfViewHosting.Classify(logical, "GET", _folder) : PdfViewRequest.Refuse("another scheme");
            byte[]? body = request.Kind switch
            {
                PdfViewRequestKind.PageFile => PdfViewHosting.ReadPageFile(request),
                PdfViewRequestKind.Document => view.Pdf(request.Revision),
                _ => null,
            };
            if (body is null)
            {
                Log.LogInformation("PDF view: a request was refused ({Reason})", request.Reason ?? "not there");
                return Refused(request.Kind == PdfViewRequestKind.Refused ? 403 : 404);
            }

            return new(200, body, request.ContentType!) { MoreHeaders = [.. PdfViewHosting.HeadersFor(request).Split("\r\n").Select(Header)] };
        }

        private static (string Name, string Value) Header(string line)
        {
            int colon = line.IndexOf(':', StringComparison.Ordinal);
            return (line[..colon], line[(colon + 1)..].Trim());
        }
    }

    private sealed class Receiver(PdfContentView view) : NSObject, IWKScriptMessageHandler
    {
        public void DidReceiveScriptMessage(WKUserContentController userContentController, WKScriptMessage message)
        {
            WKSecurityOrigin origin = message.FrameInfo.SecurityOrigin;
            bool heard = PdfViewWebKit.IsPage(origin.Protocol, origin.Host, origin.Port, message.FrameInfo.MainFrame);
            if (heard && message.Body is NSString text && PdfViewChannel.ParsePageMessage(text.ToString()) is { } read) view.Received(read);
            else view.Log.LogWarning("PDF view: a message was refused");
        }
    }

    private sealed class Navigation(PdfContentView view, InputWatch input) : WKNavigationDelegate
    {
        public override void DecidePolicy(WKWebView webView, WKNavigationAction navigationAction, Action<WKNavigationActionPolicy> decisionHandler)
        {
            string? address = navigationAction.Request.Url?.AbsoluteString;
            bool mainFrame = navigationAction.TargetFrame is { MainFrame: true };
            bool allowed = mainFrame && address == PdfViewWebKit.PageUrl && !navigationAction.ShouldPerformDownload;
            decisionHandler(allowed ? WKNavigationActionPolicy.Allow : WKNavigationActionPolicy.Cancel);
            if (!allowed && mainFrame) Follow(view, input, address);
        }

        public override void DidFailProvisionalNavigation(WKWebView webView, WKNavigation navigation, NSError error) =>
            view.Log.LogError("PDF view: the page could not be loaded: {Domain} {Code}", error.Domain, error.Code);

        public override void ContentProcessDidTerminate(WKWebView webView) => view.ProcessEnded();
    }

    private sealed class Refusals(PdfContentView view, InputWatch input) : UserPageRefusals
    {
        protected override void WindowWanted(string? url) => Follow(view, input, url);
    }
}
