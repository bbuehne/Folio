using Folio.Core.Preview;
using Folio.Core.Settings;
using Folio.Core.Tests.Settings;
using Xunit;

namespace Folio.Core.Tests.Preview;

/// <summary>What the link prompt of the HTML view shows and which sites the user can choose to always open (folio-yzu.5, ADR 0857).</summary>
public sealed class ExternalLinkTests
{
    [Theory]
    [InlineData("https://example.com/a?b=c#d", "https://example.com", "https://example.com/a?b=c#d")]
    [InlineData("HTTPS://Example.COM", "https://example.com", "https://example.com/")]
    [InlineData("http://example.com/", "http://example.com", "http://example.com/")]
    [InlineData("https://example.com:8443/x", "https://example.com:8443", "https://example.com:8443/x")]
    [InlineData("https://example.com:443/x", "https://example.com", "https://example.com/x")]
    [InlineData("https://sub.example.com/", "https://sub.example.com", "https://sub.example.com/")]
    [InlineData("https://b\u00fccher.example/\u00fc?q=\u00e9", "https://xn--bcher-kva.example", "https://xn--bcher-kva.example/%C3%BC?q=%C3%A9")]
    [InlineData("https://xn--bcher-kva.example/", "https://xn--bcher-kva.example", "https://xn--bcher-kva.example/")]
    [InlineData("http://[2001:DB8::1]:8080/x", "http://[2001:db8::1]:8080", "http://[2001:db8::1]:8080/x")]
    public void A_web_link_shows_its_exact_site_and_the_address_that_is_opened(string uri, string site, string address)
    {
        ExternalLink link = ExternalLink.From(new Uri(uri))!;
        Assert.False(link.IsMail);
        Assert.Equal(site, link.Site);
        Assert.Equal(address, link.Address);
        Assert.Equal(new Uri(address), link.Target);
        Assert.All(link.Address, c => Assert.InRange(c, ' ', '~')); // nothing that could reorder or hide text
    }

    [Theory]
    [InlineData("mailto:a@example.com", "a@example.com", "")]
    [InlineData("mailto:a@example.com?subject=Hi&body=some%20text", "a@example.com", "subject, body")]
    [InlineData("mailto:a@example.com?to=b@example.com&cc=c@example.com&BCC=d%40example.com", "a@example.com, b@example.com, c@example.com, d@example.com", "")]
    [InlineData("mailto:?to=a@example.com&body=x", "a@example.com", "body")]
    [InlineData("mailto:?body=x", "", "body")]
    public void A_mail_link_has_no_site_and_names_every_recipient_and_what_else_it_fills_in(string uri, string recipients, string fields)
    {
        ExternalLink link = ExternalLink.From(new Uri(uri))!;
        Assert.True(link.IsMail);
        Assert.Null(link.Site);
        Assert.Equal(recipients, string.Join(", ", link.Recipients));
        Assert.Equal(fields, string.Join(", ", link.FilledFields));
    }

    [Theory]
    [InlineData("file:///c:/x.html")]
    [InlineData("ms-settings:privacy")]
    [InlineData("https://user@example.com/")]
    [InlineData("https://abc.folio-user.invalid/x")]
    public void Anything_that_is_not_a_web_or_mail_link_is_no_external_link(string uri) =>
        Assert.Null(ExternalLink.From(new Uri(uri)));

    [Fact]
    public void An_address_longer_than_the_system_can_open_is_refused()
    {
        Assert.NotNull(ExternalLink.From(new Uri("https://example.com/?" + new string('a', 8000))));
        Assert.Null(ExternalLink.From(new Uri("https://example.com/?" + new string('a', ExternalLink.MaxAddressLength))));
    }

    [Theory]
    [InlineData("https://example.com", "https://example.com")]
    [InlineData(" https://Example.com/ ", "https://example.com")]
    [InlineData("http://localhost:3000", "http://localhost:3000")]
    [InlineData("https://b\u00fccher.example", "https://xn--bcher-kva.example")]
    public void A_site_is_stored_in_one_form(string text, string site)
    {
        Assert.Null(ExternalLink.ValidateSite(text));
        Assert.Equal(site, ExternalLink.NormalizeSite(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("example.com")]
    [InlineData("https://")]
    [InlineData("https://example.com/path")]
    [InlineData("https://example.com?x")]
    [InlineData("https://example.com#x")]
    [InlineData("https://*.example.com")]
    [InlineData("https://user@example.com")]
    [InlineData("mailto:a@example.com")]
    [InlineData("file:///c:/")]
    public void Only_a_scheme_host_and_port_is_a_site(string text)
    {
        Assert.NotNull(ExternalLink.ValidateSite(text));
        Assert.Null(ExternalLink.NormalizeSite(text));
    }

    [Fact]
    public void Only_the_exact_site_is_always_opened()
    {
        StringListSetting sites = ["https://example.com", "http://Other.example:8080/"];
        Assert.True(Always("https://example.com/any?x=1"));
        Assert.True(Always("https://EXAMPLE.com:443/"));
        Assert.True(Always("http://other.example:8080/"));
        Assert.False(Always("http://example.com/"));
        Assert.False(Always("https://www.example.com/"));
        Assert.False(Always("https://example.com:8443/"));
        Assert.False(Always("https://example.com.evil.example/"));
        Assert.False(Always("https://example.com./"));
        Assert.False(Always("mailto:a@example.com"));

        bool Always(string uri) => ExternalLink.From(new Uri(uri))!.IsAlwaysOpened(sites);
    }

    [Fact]
    public void The_list_is_a_setting_that_starts_empty_and_can_be_reset()
    {
        const string key = "html.openLinksWithoutAsking";
        using var dir = new TempSettingsDir();
        using (SettingsStore store = new SettingsStore(dir.Paths))
        {
            Assert.Empty(store.Current.Html.OpenLinksWithoutAsking);
            Assert.True(store.Update(s => s with { Html = s.Html with { OpenLinksWithoutAsking = ["https://example.com"] } }).Written);
        }

        using SettingsStore again = new SettingsStore(dir.Paths);
        Assert.Equal(["https://example.com"], again.Current.Html.OpenLinksWithoutAsking);
        Assert.True(again.ResetToDefault(key).Success);
        Assert.Empty(again.Current.Html.OpenLinksWithoutAsking);

        dir.WriteSettings("""{ "html": { "openLinksWithoutAsking": ["https://*.example.com"] } }""");
        using SettingsStore bad = new SettingsStore(dir.Paths);
        Assert.Empty(bad.Current.Html.OpenLinksWithoutAsking);
        Assert.Single(bad.Diagnostics, d => d.Key == key);
    }
}
