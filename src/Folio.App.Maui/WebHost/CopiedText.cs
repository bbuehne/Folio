using Folio.Core.Bridge;
using Foundation;
using UIKit;
using Microsoft.Extensions.Logging;
using WebKit;

namespace Folio.App.Maui.WebHost;

/// <summary>
/// Puts the plain text of a copy on the pasteboard. In a Mac Catalyst app WebKit drops the <c>text/plain</c> that a page sets in its
/// <c>copy</c> or <c>cut</c> event (the HTML and WebKit's own data arrive), so nothing could be pasted as text. A script in a content
/// world of its own, which the page cannot reach, reads what the page set and sends it here after WebKit has written the pasteboard.
/// </summary>
internal sealed class CopiedText(FolioPageView view) : NSObject, IWKScriptMessageHandler
{
    private const string Name = "folioCopied";
    private const string PlainText = "public.utf8-plain-text";
    private const string Script = """
        for (const kind of ['copy', 'cut']) {
          window.addEventListener(kind, (event) => {
            const text = event.defaultPrevented ? event.clipboardData?.getData('text/plain') : '';
            if (text) setTimeout(() => window.webkit.messageHandlers.folioCopied.postMessage(text), 0);
          });
        }
        """;

    private static readonly WKContentWorld World = WKContentWorld.Create("folio-shell");

    public static void Attach(WKUserContentController controller, FolioPageView view)
    {
        controller.AddUserScript(new WKUserScript(new NSString(Script), WKUserScriptInjectionTime.AtDocumentStart, isForMainFrameOnly: true, World));
        controller.AddScriptMessageHandler(new CopiedText(view), World, Name);
    }

    public static void Detach(WKUserContentController controller)
    {
        controller.RemoveScriptMessageHandler(Name, World);
        controller.RemoveAllUserScripts();
    }

    public void DidReceiveScriptMessage(WKUserContentController userContentController, WKScriptMessage message)
    {
        WKSecurityOrigin origin = message.FrameInfo.SecurityOrigin;
        if (OriginValidator.FromWebKit(origin.Protocol, origin.Host, origin.Port, message.FrameInfo.MainFrame) is null || message.Body is not NSString text) return;
        UIPasteboard pasteboard = UIPasteboard.General;
        // Copy as Rich Text writes the pasteboard itself, with its text.
        if (pasteboard.HasStrings) return;
        var item = new NSMutableDictionary();
        if (pasteboard.Items is [{ } copied, ..]) item.AddEntries(copied);
        item[(NSString)PlainText] = text.Encode(NSStringEncoding.UTF8);
        pasteboard.Items = [item];
        view.Log.LogDebug("The plain text of a copy was added");
    }
}
