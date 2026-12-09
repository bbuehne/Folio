using Folio.App.Wpf.WebHost;

namespace Folio.App.Wpf.Tests;

/// <summary>Pure rules of the app-page lockdown (ARCHITECTURE 5.3, 6.4; ADR 0047, 0090).</summary>
public class AppPagePolicyTests
{
    [Theory]
    [InlineData("https://app.folio.invalid/editor.html?build=dev")]
    [InlineData("https://app.folio.invalid/")]
    [InlineData("https://app.folio.invalid/assets/editor-abc.js")]
    [InlineData("HTTPS://APP.FOLIO.INVALID/editor.html")]
    [InlineData("https://app.folio.invalid#x")]
    public void App_origin_uris_may_navigate_and_load(string uri)
    {
        Assert.True(AppPagePolicy.IsAllowedNavigation(uri));
        Assert.True(AppPagePolicy.IsAllowedRequest(uri));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("about:blank")]
    [InlineData("https://example.com/")]
    [InlineData("http://app.folio.invalid/editor.html")]
    [InlineData("https://app.folio.invalid./editor.html")]
    [InlineData("https://app.folio.invalid:443/editor.html")]
    [InlineData("https://app.folio.invalid.example.com/")]
    [InlineData("https://user@app.folio.invalid/")]
    [InlineData("https://doc-0123456789abcdef.folio.invalid/a.png")]
    [InlineData("https://0123456789abcdef.folio-user.invalid/index.html")]
    [InlineData("file:///C:/Windows/win.ini")]
    [InlineData("data:text/html,<script>1</script>")]
    [InlineData("blob:https://app.folio.invalid/6f1c0c1e-0000-4000-8000-000000000000")]
    [InlineData("javascript:alert(1)")]
    [InlineData("edge://settings")]
    [InlineData("view-source:https://app.folio.invalid/editor.html")]
    [InlineData("https://app.folio.invalid\\@example.com/")]
    [InlineData("https://app.folіo.invalid/")] // Cyrillic i
    public void Everything_else_is_blocked(string? uri)
    {
        Assert.False(AppPagePolicy.IsAllowedNavigation(uri));
        Assert.False(AppPagePolicy.IsAllowedRequest(uri));
    }

    [Fact]
    public void Editor_page_uri_is_on_the_app_origin_and_carries_the_build_id()
    {
        Uri uri = AppPagePolicy.EditorPageUri("1.2.3+abc def");
        Assert.Equal("https://app.folio.invalid/editor.html?build=1.2.3%2Babc%20def", uri.AbsoluteUri);
        Assert.True(AppPagePolicy.IsAllowedNavigation(uri.AbsoluteUri));
        Assert.Throws<ArgumentException>(() => AppPagePolicy.EditorPageUri(" "));
    }

    [Fact]
    public void Web_message_is_accepted_only_from_this_tabs_webview_and_the_app_origin()
    {
        object mine = new();
        object other = new();
        const string app = "https://app.folio.invalid/editor.html?build=dev";

        Assert.Equal(WebMessageVerdict.Accept, AppPagePolicy.CheckWebMessage(mine, mine, app));
        Assert.Equal(WebMessageVerdict.WrongSender, AppPagePolicy.CheckWebMessage(other, mine, app));
        Assert.Equal(WebMessageVerdict.WrongSender, AppPagePolicy.CheckWebMessage(null, mine, app));
        Assert.Equal(WebMessageVerdict.WrongSender, AppPagePolicy.CheckWebMessage(mine, null, app));
        Assert.Equal(WebMessageVerdict.WrongOrigin, AppPagePolicy.CheckWebMessage(mine, mine, "https://evil.folio.invalid/x.html"));
        Assert.Equal(WebMessageVerdict.WrongOrigin, AppPagePolicy.CheckWebMessage(mine, mine, "https://app.folio.invalid./"));
        Assert.Equal(WebMessageVerdict.WrongOrigin, AppPagePolicy.CheckWebMessage(mine, mine, null));
        Assert.Equal(WebMessageVerdict.WrongOrigin, AppPagePolicy.CheckWebMessage(mine, mine, "about:blank"));
    }

    [Fact]
    public void Developer_features_follow_the_build_configuration()
    {
#if DEBUG
        Assert.True(AppPageLockdown.DeveloperFeatures);
#else
        Assert.False(AppPageLockdown.DeveloperFeatures);
#endif
    }
}
