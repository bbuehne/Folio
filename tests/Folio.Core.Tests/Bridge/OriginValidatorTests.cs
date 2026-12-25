using Folio.Core.Bridge;
using Xunit;

namespace Folio.Core.Tests.Bridge;

public class OriginValidatorTests
{
    [Theory]
    [InlineData("https://app.folio.invalid")]
    [InlineData("https://app.folio.invalid/")]
    [InlineData("https://app.folio.invalid/editor.html")]
    [InlineData("https://app.folio.invalid/editor.html?build=1.0.0+abc")]
    [InlineData("https://app.folio.invalid/editor.html#top")]
    [InlineData("https://app.folio.invalid?x=1")]
    [InlineData("https://app.folio.invalid#x")]
    // ARCHITECTURE 6.4: scheme and host compare case-insensitively (ASCII only).
    [InlineData("HTTPS://APP.FOLIO.INVALID/editor.html")]
    [InlineData("https://App.Folio.Invalid/")]
    public void Accepts_the_app_origin(string source)
    {
        Assert.True(OriginValidator.IsAppOrigin(source), source);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://app.folio.invalid.")] // ADR 0017: WebView2 keeps the trailing dot
    [InlineData("https://app.folio.invalid./editor.html")]
    [InlineData("https://app.folio.invalid:443/")] // explicit port, even the default one
    [InlineData("https://app.folio.invalid:8443/")]
    [InlineData("https://app.folio.invalid:/")]
    [InlineData("http://app.folio.invalid/")]
    [InlineData("wss://app.folio.invalid/")]
    [InlineData("file:///C:/web/editor.html")]
    [InlineData("about:blank")]
    [InlineData("null")]
    [InlineData("https://app.folio.invalid.evil.com/")]
    [InlineData("https://app.folio.invalidx/")]
    [InlineData("https://xapp.folio.invalid/")]
    [InlineData("https://evil.app.folio.invalid/")]
    [InlineData("https://doc-0123456789abcdef.folio.invalid/")] // document folder host
    [InlineData("https://0123456789abcdef.folio-user.invalid/")] // user content host
    [InlineData("https://app.folio.invalid@evil.com/")] // userinfo trick: host is evil.com
    [InlineData("https://user@app.folio.invalid/")]
    [InlineData("https://user:pw@app.folio.invalid/")]
    [InlineData("https://app.folio.invalid\\@evil.com/")]
    [InlineData("https:\\\\app.folio.invalid\\")]
    [InlineData("https:/app.folio.invalid/")]
    [InlineData("https:///app.folio.invalid/")]
    [InlineData("https//app.folio.invalid/")]
    [InlineData("//app.folio.invalid/")]
    [InlineData("app.folio.invalid")]
    [InlineData("https://app%2Efolio.invalid/")] // percent-encoded host
    [InlineData("https://app.folio%2Einvalid/")]
    [InlineData("https://app.folio.invalid%2F/")]
    [InlineData(" https://app.folio.invalid/")] // leading space
    [InlineData("https://app.folio.invalid /")]
    [InlineData("https://app.folio.invalid\t/")]
    [InlineData("https://app.folio.invalid/\n")]
    [InlineData("https://app.folio.invalid\u0000/")]
    [InlineData("https://app.fol\u0131o.invalid/")] // dotless i: OrdinalIgnoreCase would match it
    [InlineData("https://app.foli\u00f6.invalid/")]
    [InlineData("https://\uff41pp.folio.invalid/")] // full-width a
    [InlineData("https://app\u3002folio.invalid/")] // ideographic full stop, IDNA maps it to '.'
    [InlineData("https://app.folio.invalid\u200b/")] // zero-width space
    [InlineData("https://xn--pp-qja.folio.invalid/")]
    [InlineData("https://127.0.0.1/")]
    [InlineData("https://localhost/")]
    [InlineData("https://[::1]/")]
    [InlineData("blob:https://app.folio.invalid/0b7a")] // blob URL wrapping the origin
    [InlineData("view-source:https://app.folio.invalid/")]
    [InlineData("https://app.folio.invalid.\u200b/")]
    public void Rejects_everything_else(string? source)
    {
        Assert.False(OriginValidator.IsAppOrigin(source), source ?? "(null)");
    }

    [Fact]
    public void Rejects_a_trailing_dot_explicitly()
    {
        // The folio-7aq.1 Beads note: WebView2 does not normalize a trailing dot (ADR 0017).
        Assert.False(OriginValidator.IsAppOrigin("https://app.folio.invalid./"));
        Assert.True(OriginValidator.IsAppOrigin("https://app.folio.invalid/"));
    }

    [Fact]
    public void The_main_frame_of_the_WebKit_app_pages_counts_as_the_app_origin()
    {
        string? source = OriginValidator.FromWebKit("folio-app", "app", 0, isMainFrame: true);
        Assert.Equal(OriginValidator.AppOrigin, source);
        Assert.True(OriginValidator.IsAppOrigin(source));
    }

    [Theory]
    [InlineData("folio-app", "app", 0, false)] // a frame, even of the app pages
    [InlineData("folio-app", "app", 80, true)]
    [InlineData("folio-app", "app", -1, true)]
    [InlineData("folio-user", "doc", 0, true)] // a user's own HTML
    [InlineData("folio-user", "app", 0, true)]
    [InlineData("folio-app", "doc", 0, true)]
    [InlineData("folio-app", "app.", 0, true)]
    [InlineData("folio-app", "", 0, true)]
    [InlineData("folio-app", null, 0, true)]
    [InlineData("Folio-App", "app", 0, true)]
    [InlineData("folio-app:", "app", 0, true)]
    [InlineData("https", "app.folio.invalid", 0, true)] // the Windows address has no meaning in WebKit
    [InlineData("https", "app", 0, true)]
    [InlineData("file", "", 0, true)]
    [InlineData("", "", 0, true)] // an opaque origin
    [InlineData(null, null, 0, true)]
    public void Any_other_WebKit_sender_is_refused(string? protocol, string? host, long port, bool isMainFrame)
    {
        string? source = OriginValidator.FromWebKit(protocol, host, port, isMainFrame);
        Assert.Null(source);
        Assert.False(OriginValidator.IsAppOrigin(source));
    }
}
