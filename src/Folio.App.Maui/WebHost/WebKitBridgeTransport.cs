using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.ViewModels.Shell;
using Foundation;
using WebKit;

namespace Folio.App.Maui.WebHost;

/// <summary>
/// Host-to-page half of the bridge in a WKWebView (ADR 0884): <c>folioReceive(json)</c> in the page's world, the text as an argument.
/// The main queue keeps the order; one message per turn, so a long transfer leaves room for the user's input.
/// </summary>
internal sealed class WebKitBridgeTransport(IUiDispatcher dispatcher, Func<WKWebView?> page) : IBridgeTransport
{
    private static readonly NSString Argument = new("json");

    public ValueTask SendAsync(string json, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (cancellationToken.IsCancellationRequested) return ValueTask.FromCanceled(cancellationToken);
        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        dispatcher.Post(() =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                sent.TrySetCanceled(cancellationToken);
                return;
            }

            if (page() is not { } web)
            {
                sent.TrySetException(new BridgeException(ErrorCode.Cancelled, "The page is not available."));
                return;
            }

            using var arguments = NSDictionary<NSString, NSObject>.FromObjectsAndKeys([new NSString(json)], [Argument], 1);
            web.CallAsyncJavaScript("window.folioReceive(json)", arguments, null, WKContentWorld.Page, (_, error) =>
            {
                if (error is null) sent.TrySetResult();
                else sent.TrySetException(new BridgeException(ErrorCode.Cancelled, "The page did not take the message: " + error.LocalizedDescription));
            });
        });
        return new ValueTask(sent.Task);
    }
}
