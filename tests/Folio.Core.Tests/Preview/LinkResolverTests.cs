using Folio.Core.Preview;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.Preview;

public sealed class LinkResolverTests
{
    private static readonly string Doc = Here(@"C:\notes\project\readme.md");

    [Theory]
    [InlineData("https://example.com/a?b=1#c", "https://example.com/a?b=1#c")]
    [InlineData("http://example.com/", "http://example.com/")]
    [InlineData("HTTPS://Example.com/x", "https://example.com/x")]
    [InlineData("  https://example.com/  ", "https://example.com/")]
    [InlineData("ht\ttps://example.com/", "https://example.com/")]
    [InlineData("mailto:me@example.com?subject=hi", "mailto:me@example.com?subject=hi")]
    public void Http_https_and_mailto_are_external(string href, string expected)
    {
        LinkTarget target = LinkResolver.Resolve(href, Doc);
        Assert.Equal(LinkTargetKind.External, target.Kind);
        Assert.Equal(expected, target.Uri!.AbsoluteUri);
    }

    [Fact]
    public void External_links_work_from_an_untitled_document()
    {
        Assert.Equal(LinkTargetKind.External, LinkResolver.Resolve("https://example.com/", null).Kind);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("JavaScript:alert(1)")]
    [InlineData("java\tscript:alert(1)")]
    [InlineData("\u0001javascript:alert(1)")]
    [InlineData("vbscript:msgbox(1)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("file://server/share/x.exe")]
    [InlineData("ms-settings:privacy")]
    [InlineData("search-ms:query=x")]
    [InlineData("shell:startup")]
    [InlineData("ftp://example.com/x")]
    [InlineData("about:blank")]
    [InlineData("https://user:pass@example.com/")]
    [InlineData("https://user@example.com/")]
    [InlineData("https:///nohost")]
    [InlineData("https:example.com")]
    [InlineData("http://[::1")]
    public void Other_schemes_and_malformed_urls_are_refused(string href)
    {
        Assert.Equal(LinkTargetKind.Refused, LinkResolver.Resolve(href, Doc).Kind);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("#section")]
    [InlineData("C:\\Windows\\System32\\calc.exe")]
    [InlineData("C:/Windows/System32/calc.exe")]
    [InlineData("C:calc.exe")]
    [InlineData("/Windows/System32/calc.exe")]
    [InlineData("\\Windows\\calc.exe")]
    [InlineData("\\\\server\\share\\x.md")]
    [InlineData("//server/share/x.md")]
    [InlineData("%5C%5Cserver%5Cshare%5Cx.md")]
    [InlineData("%2FWindows%2Fwin.ini")]
    [InlineData("other.md:stream")]
    [InlineData("other%3Astream.md")]
    [InlineData("a%00b.md")]
    [InlineData("a%0Ab.md")]
    [InlineData("a*.md")]
    [InlineData("a%3F.md")]
    [InlineData("sub/")]
    [InlineData("sub\\")]
    [InlineData("sub\\..")]
    [InlineData("..")]
    [InlineData("?query")]
    public void Unsafe_or_unusable_local_links_are_refused(string href)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() || href is not ("a*.md" or "a%3F.md"), "Only Windows refuses these characters in a name.");
        Assert.Equal(LinkTargetKind.Refused, LinkResolver.Resolve(href, Doc).Kind);
    }

    [Fact]
    public void A_link_may_name_a_file_that_only_Windows_could_not_have()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows refuses these characters in a name.");
        LinkTarget target = LinkResolver.Resolve("Why%3F%20*.md?x=1#top", "/Users/ada/notes.md");
        Assert.Equal("/Users/ada/Why? *.md", target.Path);
        Assert.Equal("top", target.Fragment);
    }

    [Theory]
    [InlineData("other.md", @"C:\notes\project\other.md", null)]
    [InlineData("./docs/guide.md#install", @"C:\notes\project\docs\guide.md", "install")]
    [InlineData("docs\\guide.md", @"C:\notes\project\docs\guide.md", null)]
    [InlineData("docs%5Cguide.md#a", @"C:\notes\project\docs\guide.md", "a")]
    [InlineData("..\\shared/sub\\intro.md", @"C:\notes\shared\sub\intro.md", null)]
    [InlineData("my%20notes.md?x=1#a%20b", @"C:\notes\project\my notes.md", "a b")]
    [InlineData("other.md#caf%C3%A9-au-lait", @"C:\notes\project\other.md", "café-au-lait")] // folio-dz3: the fragment reaches the host decoded
    [InlineData("other.md#", @"C:\notes\project\other.md", null)]
    [InlineData("../shared/intro.md", @"C:\notes\shared\intro.md", null)]
    [InlineData("%2e%2e/shared/intro.md", @"C:\notes\shared\intro.md", null)]
    [InlineData("../../../../../../x.md", @"C:\x.md", null)]
    [InlineData("a%zz.md", @"C:\notes\project\a%zz.md", null)] // an invalid escape stays literal, as in the browser
    public void Relative_links_resolve_against_the_document_folder(string href, string path, string? fragment)
    {
        LinkTarget target = LinkResolver.Resolve(href, Doc);
        Assert.Equal(LinkTargetKind.LocalFile, target.Kind);
        Assert.Equal(Here(path), target.Path);
        Assert.Equal(fragment, target.Fragment);
    }

    [Fact]
    public void Relative_links_stay_on_the_share_of_a_unc_document()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsForms);

        const string unc = @"\\server\share\notes\a.md";
        Assert.Equal(@"\\server\share\b.md", LinkResolver.Resolve("../b.md", unc).Path);
        // GetFullPath never climbs above the share root, so the root check holds even here.
        Assert.Equal(@"\\server\share\x.md", LinkResolver.Resolve("../../../x.md", unc).Path);
    }

    [Theory]
    [InlineData("/docs/a.md", LinkRefusal.RootAbsolute)]
    [InlineData(@"\docs\a.md", LinkRefusal.RootAbsolute)]
    [InlineData("%2Fdocs%2Fa.md", LinkRefusal.RootAbsolute)]
    [InlineData("C:/x.md", LinkRefusal.DrivePath)]
    [InlineData(@"c:\x.md", LinkRefusal.DrivePath)]
    [InlineData(@"\\server\share\a.md", LinkRefusal.Network)]
    [InlineData("//server/share", LinkRefusal.Network)]
    [InlineData("ftp://x/y.md", LinkRefusal.Other)]
    [InlineData("a.md:stream", LinkRefusal.Other)]
    public void Refused_path_forms_say_which_form_they_are(string href, LinkRefusal expected)
    {
        LinkTarget target = LinkResolver.Resolve(href, Doc);
        Assert.Equal(LinkTargetKind.Refused, target.Kind);
        Assert.Equal(expected, target.Refusal);
    }

    [Theory]
    [InlineData("../../../net/server/a.md", "/Users/me/docs/doc.md", null)]
    [InlineData("../../../dev/tty", "/Users/me/docs/doc.md", null)]
    [InlineData("a.md/..namedfork/rsrc", "/Users/me/docs/doc.md", null)]
    [InlineData("../other.md", "/Users/me/docs/doc.md", "/Users/me/other.md")]
    [InlineData("../../../Volumes/USB/a.md", "/Users/me/docs/doc.md", "/Volumes/USB/a.md")]
    [InlineData("other.md", "/net/server/docs/doc.md", "/net/server/docs/other.md")] // where the document is itself
    public void On_a_mac_links_stay_out_of_devices_and_other_computers(string href, string document, string? expected)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Paths that start with / are absolute on macOS only.");
        LinkTarget target = LinkResolver.Resolve(href, document);
        Assert.Equal(expected is null ? LinkTargetKind.Refused : LinkTargetKind.LocalFile, target.Kind);
        Assert.Equal(expected, target.Path);
    }

    [Fact]
    public void Relative_links_of_an_untitled_document_are_refused()
    {
        Assert.Equal(LinkTargetKind.Refused, LinkResolver.Resolve("other.md", null).Kind);
        Assert.Equal(LinkTargetKind.Refused, LinkResolver.Resolve("other.md", "relative\\doc.md").Kind);
    }

    [Fact]
    public void Very_long_links_are_refused()
    {
        Assert.Equal(LinkTargetKind.Refused, LinkResolver.Resolve("https://example.com/" + new string('a', 9000), Doc).Kind);
    }
}
