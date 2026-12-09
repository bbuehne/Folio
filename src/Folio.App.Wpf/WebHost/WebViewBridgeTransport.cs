using System.Windows.Threading;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// Host-to-page half of the bridge transport over <c>PostWebMessageAsJson</c> (ARCHITECTURE 6.1,
/// 7). Serialization and chunking happen on the caller's (thread-pool) thread inside
/// <see cref="BridgeEndpoint"/>; only the post itself is marshalled to the UI thread, one message
/// per dispatcher operation, so input and rendering interleave with a large transfer.
/// </summary>
/// <remarks>
/// Suspension (ADR 0018, 0091): a page suspended with <c>TrySuspendAsync</c> does not run script,
/// so a message posted to it is not handled until it resumes, while the endpoint's request timers
/// keep running. To keep every host-to-page message deliverable, the transport resumes a suspended
/// page before posting and reports it through <paramref name="onResumedForSend"/>, so the owner
/// can suspend it again after a quiet period.
/// </remarks>
internal sealed class WebViewBridgeTransport(
    Dispatcher dispatcher, Func<CoreWebView2?> currentCore, Action? onResumedForSend = null) : IBridgeTransport
{
    public async ValueTask SendAsync(string json, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(json);
        await dispatcher.InvokeAsync(() => Post(json), DispatcherPriority.Normal, cancellationToken);
    }

    private void Post(string json)
    {
        CoreWebView2 core = currentCore()
            ?? throw new BridgeException(ErrorCode.Cancelled, "The page is not available (WebView closed or being recreated).");
        if (core.IsSuspended)
        {
            core.Resume();
            onResumedForSend?.Invoke();
        }

        core.PostWebMessageAsJson(json);
    }
}
