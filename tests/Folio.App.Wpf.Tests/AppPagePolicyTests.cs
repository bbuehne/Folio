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

    [Theory]
    [InlineData("https://example.com/a.png", true, true, true)]
    [InlineData("http://example.com/a.png", true, true, true)]
    [InlineData("https://93.184.215.14/a.png", true, true, true)]
    // Local, private and reserved addresses never pass, in any spelling (ADR 0407; was allowed before folio-nbp).
    [InlineData("https://192.0.2.1/a.png", true, true, false)]
    [InlineData("http://127.0.0.1/a.png", true, true, false)]
    [InlineData("http://2130706433/a.png", true, true, false)]
    [InlineData("http://[::ffff:127.0.0.1]/a.png", true, true, false)]
    [InlineData("http://192.168.1.1/a.png", true, true, false)]
    [InlineData("http://169.254.169.254/a.png", true, true, false)]
    [InlineData("http://localhost/a.png", true, true, false)]
    [InlineData("http://printer.local/a.png", true, true, false)]
    [InlineData("http://router/a.png", true, true, false)]
    [InlineData("https://example.com/a.png", true, false, false)] // not allowed by the policy
    [InlineData("https://example.com/a.js", false, true, false)] // not an image request
    [InlineData("https://user@example.com/a.png", true, true, false)]
    [InlineData("https://doc-0123456789abcdef.folio.invalid/a.png", true, true, false)]
    [InlineData("https://evil.folio.invalid./a.png", true, true, false)]
    [InlineData("ftp://example.com/a.png", true, true, false)]
    [InlineData("file:///C:/a.png", true, true, false)]
    [InlineData("data:image/png;base64,AA", true, true, false)]
    [InlineData("https://app.folio.invalid/x.png", false, false, true)] // the app origin always
    public void Remote_images_pass_only_as_images_and_only_when_allowed(string uri, bool image, bool allowed, bool expected)
    {
        Assert.Equal(expected, AppPagePolicy.IsAllowedRequest(uri, image, allowed));
    }

    [Fact]
    public void Requests_to_a_host_match_its_name_only()
    {
        const string host = "doc-0123456789abcdef.folio.invalid";
        Assert.True(AppPagePolicy.IsRequestToHost($"https://{host}/a.png", host));
        Assert.True(AppPagePolicy.IsRequestToHost($"https://DOC-0123456789ABCDEF.folio.invalid./a.png", host));
        Assert.False(AppPagePolicy.IsRequestToHost("https://doc-ffffffffffffffff.folio.invalid/a.png", host));
        Assert.False(AppPagePolicy.IsRequestToHost($"https://{host}.evil.test/a.png", host));
        Assert.False(AppPagePolicy.IsRequestToHost(null, host));
    }

    [Theory]
    [InlineData("https://example.com/", true)]
    [InlineData("http://example.com/", true)]
    [InlineData("mailto:me@example.com", true)]
    [InlineData("https://user:pw@example.com/", false)]
    [InlineData("file:///C:/Windows/System32/calc.exe", false)]
    [InlineData("ms-settings:privacy", false)]
    [InlineData("javascript:alert(1)", false)]
    public void The_shell_launcher_opens_only_web_and_mail_links(string uri, bool expected)
    {
        Assert.Equal(expected, Services.ShellExternalLauncher.IsLaunchable(new Uri(uri)));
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
