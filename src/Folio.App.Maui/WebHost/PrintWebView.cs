using System.Text;
using CoreGraphics;
using Foundation;
using Microsoft.Extensions.Logging;
using UIKit;
using WebKit;

namespace Folio.App.Maui.WebHost;

/// <summary>
/// A web view that is never shown, for one exported document (ADR 0892): the document comes from memory, no script of it runs, and every
/// other address, window and download is refused. It has the locks of <see cref="UserContentWeb"/> as well. Main thread.
/// </summary>
internal sealed class PrintWebView : IDisposable
{
    private const string Scheme = "folio-print";
    private const string Address = Scheme + "://document.invalid/document.html";

    private const string PicturesAndFonts =
        "await document.fonts.ready; await Promise.all(Array.from(document.images, i => i.decode().catch(() => {})));";

    private static readonly WKContentWorld World = WKContentWorld.Create("folio-print");

    private readonly TaskCompletionSource _loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly UserContentWeb _owner;

    private PrintWebView(UserContentWeb owner, string html, bool backgrounds, bool light)
    {
        _owner = owner;
        WKWebViewConfiguration configuration = owner.NewConfiguration();
        configuration.Preferences.ShouldPrintBackgrounds = backgrounds;
        configuration.SetUrlSchemeHandler(new OneDocument(Encoding.UTF8.GetBytes(html), owner.Log), Scheme);
        View = new WKWebView(new CGRect(0, 0, 816, 1056), configuration)
        {
            NavigationDelegate = new Navigation(this),
            UIDelegate = new NoWindows(),
            // Without a window it has no style of its own to follow.
            OverrideUserInterfaceStyle = light ? UIUserInterfaceStyle.Light : UITraitCollection.CurrentTraitCollection.UserInterfaceStyle,
        };
    }

    public WKWebView View { get; }

    public static async Task<PrintWebView> OpenAsync(UserContentWeb owner, string html, bool backgrounds, bool light, TimeSpan limit, CancellationToken cancellationToken)
    {
        var page = new PrintWebView(owner, html, backgrounds, light);
        try
        {
            page.View.LoadRequest(new NSUrlRequest(new NSUrl(Address)));
            await page._loaded.Task.WaitAsync(limit, cancellationToken).ConfigureAwait(true);
            await page.View.CallAsyncJavaScriptAsync(PicturesAndFonts, null, null, World).WaitAsync(limit, cancellationToken).ConfigureAwait(true);
            return page;
        }
        catch (TimeoutException)
        {
            page.Dispose();
            throw new TimeoutException("The document took too long to load into the print engine.");
        }
        catch
        {
            page.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        View.StopLoading();
        View.NavigationDelegate = null!;
        View.UIDelegate = null!;
        _owner.EndProcess(View);
        View.Dispose();
    }

    private sealed class OneDocument(byte[] html, ILogger log) : SchemeHandler(log)
    {
        protected override Answer Load(string url) =>
            url == Address ? new(200, html, "text/html; charset=utf-8") { MoreHeaders = [("Referrer-Policy", "no-referrer")] } : Refused(403);
    }

    private sealed class Navigation(PrintWebView page) : WKNavigationDelegate
    {
        public override void DecidePolicy(WKWebView webView, WKNavigationAction navigationAction, WKWebpagePreferences preferences, Action<WKNavigationActionPolicy, WKWebpagePreferences> decisionHandler)
        {
            preferences.AllowsContentJavaScript = false;
            string? address = navigationAction.Request.Url?.AbsoluteString;
            bool allowed = !navigationAction.ShouldPerformDownload
                && (navigationAction.TargetFrame is { MainFrame: false } ? address is "about:srcdoc" or "about:blank" : address == Address);
            decisionHandler(allowed ? WKNavigationActionPolicy.Allow : WKNavigationActionPolicy.Cancel, preferences);
        }

        public override void DidFinishNavigation(WKWebView webView, WKNavigation navigation) => page._loaded.TrySetResult();

        public override void DidFailProvisionalNavigation(WKWebView webView, WKNavigation navigation, NSError error) => Fail(error.LocalizedDescription);

        public override void DidFailNavigation(WKWebView webView, WKNavigation navigation, NSError error) => Fail(error.LocalizedDescription);

        public override void ContentProcessDidTerminate(WKWebView webView) => Fail("its process ended");

        private void Fail(string why) => page._loaded.TrySetException(new InvalidOperationException($"The document could not be loaded ({why})."));
    }

    private sealed class NoWindows : WKUIDelegate
    {
        public override WKWebView? CreateWebView(WKWebView webView, WKWebViewConfiguration configuration, WKNavigationAction navigationAction, WKWindowFeatures windowFeatures) => null;
    }
}
