using Folio.Core.Preview;
using Xunit;

namespace Folio.Core.Tests.Preview;

/// <summary>The isolated HTML view in WebKit (ADR 0820): its address, and what the policy leaves out there.</summary>
public sealed class UserContentWebKitTests
{
    private const string Host = "0123456789abcdef.folio-user.invalid";

    [Fact]
    public void The_document_address_goes_to_WebKit_and_back_unchanged()
    {
        var logical = new Uri($"https://{Host}/a%20page%23.html");

        string address = UserContentWebKit.AddressOf(logical);

        Assert.Equal($"folio-user://{Host}/a%20page%23.html", address);
        Assert.Equal(logical.AbsoluteUri, UserContentWebKit.ToLogical(address));
    }

    [Theory]
    [InlineData("https://example.com/a.html")]
    [InlineData("http://0123456789abcdef.folio-user.invalid/a.html")]
    [InlineData("file:///tmp/a.html")]
    public void Only_a_document_address_can_be_loaded(string other) =>
        Assert.Throws<ArgumentException>(() => UserContentWebKit.AddressOf(new Uri(other)));

    [Theory]
    [InlineData($"https://{Host}/other.html")]
    [InlineData($"http://{Host}/other.html")]
    [InlineData($"HTTPS://{Host}./other.html")]
    [InlineData("https://app.folio.invalid/editor.html")]
    [InlineData(null)]
    public void A_Folio_address_written_in_the_document_is_nothing(string? address) =>
        Assert.Null(UserContentWebKit.ToLogical(address));

    [Theory]
    [InlineData("https://example.com/a?b=c")]
    [InlineData("mailto:someone@example.com")]
    [InlineData("about:srcdoc")]
    [InlineData("javascript:alert(1)")]
    [InlineData("folio-app://app/editor.html")]
    [InlineData("not an address")]
    public void Any_other_address_stays_what_it_is(string address) =>
        Assert.Equal(address, UserContentWebKit.ToLogical(address));

    [Theory]
    [InlineData($"folio-user://{Host}/page.html", UserNavigationAction.Allow)]
    [InlineData($"folio-user://{Host}/page.html#part", UserNavigationAction.Allow)]
    [InlineData($"folio-user://{Host}/other.html", UserNavigationAction.OpenInFolio)]
    [InlineData($"folio-user://{Host}:8080/page.html", UserNavigationAction.Block)]
    [InlineData($"folio-user://someone@{Host}/page.html", UserNavigationAction.Block)]
    [InlineData("folio-user://fedcba9876543210.folio-user.invalid/page.html", UserNavigationAction.Block)]
    [InlineData($"https://{Host}/page.html", UserNavigationAction.Block)]
    [InlineData("folio-app://app/editor.html", UserNavigationAction.Block)]
    [InlineData("https://example.com/", UserNavigationAction.OpenExternal)]
    public void The_navigation_rules_hold_for_WebKit_addresses(string address, UserNavigationAction expected) =>
        Assert.Equal(expected, UserContentPolicy.ClassifyNavigation(UserContentWebKit.ToLogical(address), new Uri($"https://{Host}/page.html")));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Without_a_host_that_sees_remote_requests_the_policy_names_no_remote_address(bool scripts)
    {
        string policy = UserContentPolicy.ContentSecurityPolicy(scripts, remoteReachesHost: false);

        Assert.DoesNotContain("http", policy, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(policy, UserContentPolicy.ContentSecurityPolicy(scripts).Replace(" https: http:", string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public void The_scripts_for_WebKit_are_constants_that_name_their_handler()
    {
        Assert.Contains($"webkit.messageHandlers.{UserContentScripts.BlockedRemoteHandler}.postMessage(1)", UserContentScripts.NoteBlockedRemote, StringComparison.Ordinal);
        Assert.Contains("if (!told && /^(https?|wss?)/i.test(e.blockedURI)) { told = true; webkit.", UserContentScripts.NoteBlockedRemote, StringComparison.Ordinal); // one report, or a page could flood the host
        Assert.DoesNotContain("messageHandlers", UserContentScripts.CountRemote, StringComparison.Ordinal);
    }

    [Fact]
    public void The_zoom_script_holds_only_the_number_and_sets_no_zoom_at_100_percent()
    {
        Assert.Contains("s.setProperty('zoom', '1.25', 'important')", UserContentScripts.SetZoom(1.25), StringComparison.Ordinal);
        Assert.Contains("s.removeProperty('zoom')", UserContentScripts.SetZoom(1), StringComparison.Ordinal);
        Assert.DoesNotContain("setProperty('zoom'", UserContentScripts.SetZoom(1), StringComparison.Ordinal);
        Assert.Contains("'-webkit-text-size-adjust', 'none'", UserContentScripts.SetZoom(1), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void No_script_is_made_for_a_zoom_that_is_none(double zoom) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => UserContentScripts.SetZoom(zoom));
}
