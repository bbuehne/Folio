using System.Text;
using Folio.Core.Export;
using Xunit;

namespace Folio.Core.Tests.Export;

/// <summary>
/// The CF_HTML builder (folio-u6y.3, ADR 0620): every offset is a UTF-8 byte count from the first byte, checked by hand
/// against the bytes (not only by the parser), with non-ASCII and astral text, the marker comments verbatim, and the refusals.
/// </summary>
public sealed class CfHtmlTests
{
    private static string Ascii(byte[] data, int start, int length) => Encoding.ASCII.GetString(data, start, length);

    private static int HeaderValue(byte[] data, string name)
    {
        string text = Encoding.UTF8.GetString(data);
        int at = text.IndexOf(name + ":", StringComparison.Ordinal);
        Assert.True(at >= 0, $"no {name} header");
        int end = text.IndexOf("\r\n", at, StringComparison.Ordinal);
        return int.Parse(text[(at + name.Length + 1)..end], System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public void The_offsets_of_an_ascii_fragment_point_at_the_context_and_the_fragment()
    {
        const string fragment = "<div><p>Hello</p></div>";
        byte[] data = CfHtml.Build(fragment);

        int startHtml = HeaderValue(data, "StartHTML");
        int endHtml = HeaderValue(data, "EndHTML");
        int startFragment = HeaderValue(data, "StartFragment");
        int endFragment = HeaderValue(data, "EndFragment");

        Assert.Equal("Version:0.9\r\nStartHTML:", Ascii(data, 0, 23));
        Assert.Equal("<html>", Ascii(data, startHtml, 6));
        Assert.Equal(data.Length, endHtml);
        Assert.EndsWith("</html>", Ascii(data, 0, endHtml), StringComparison.Ordinal);
        Assert.Equal(fragment, Ascii(data, startFragment, endFragment - startFragment));
        Assert.Equal(CfHtml.StartMarker, Ascii(data, startFragment - CfHtml.StartMarker.Length, CfHtml.StartMarker.Length));
        Assert.Equal(CfHtml.EndMarker, Ascii(data, endFragment, CfHtml.EndMarker.Length));
        // The header is exactly the bytes before StartHTML, all ASCII, every offset ten digits.
        string header = Ascii(data, 0, startHtml);
        Assert.Equal(
            "Version:0.9\r\nStartHTML:" + startHtml.ToString("D10", System.Globalization.CultureInfo.InvariantCulture) + "\r\nEndHTML:" +
            endHtml.ToString("D10", System.Globalization.CultureInfo.InvariantCulture) + "\r\nStartFragment:" +
            startFragment.ToString("D10", System.Globalization.CultureInfo.InvariantCulture) + "\r\nEndFragment:" +
            endFragment.ToString("D10", System.Globalization.CultureInfo.InvariantCulture) + "\r\n",
            header);
    }

    [Theory]
    [InlineData("<div><h2>Ünïcödé</h2></div>")] // two-byte characters
    [InlineData("<div><p>日本語のテキスト</p></div>")] // three-byte characters
    [InlineData("<div><p>😀 and 𝄞 (astral)</p></div>")] // four-byte characters (surrogate pairs in .NET)
    [InlineData("<div><p>mixed ü 日 😀 &amp; &lt;tags&gt;</p></div>")]
    public void Non_ascii_offsets_count_utf8_bytes_not_characters(string fragment)
    {
        byte[] data = CfHtml.Build(fragment);
        int startFragment = HeaderValue(data, "StartFragment");
        int endFragment = HeaderValue(data, "EndFragment");

        byte[] expected = Encoding.UTF8.GetBytes(fragment);
        Assert.Equal(expected.Length, endFragment - startFragment);
        Assert.True(expected.Length > fragment.Length); // the case is not trivially ASCII
        Assert.Equal(expected, data[startFragment..endFragment]);
        Assert.Equal(data.Length, HeaderValue(data, "EndHTML"));
        Assert.Equal(Encoding.UTF8.GetByteCount(Encoding.UTF8.GetString(data)), data.Length);
    }

    [Fact]
    public void Parse_reads_back_what_Build_wrote_including_the_source_url()
    {
        var source = new Uri(@"C:\Docs\Ünïcödé notes.md");
        byte[] data = CfHtml.Build("<div><p>😀 ü</p></div>", source);

        CfHtmlDocument parsed = CfHtml.Parse(data);

        Assert.Equal("0.9", parsed.Version);
        Assert.Equal("<div><p>😀 ü</p></div>", parsed.Fragment);
        Assert.Equal("file:///C:/Docs/%C3%9Cn%C3%AFc%C3%B6d%C3%A9%20notes.md", parsed.SourceUrl);
        Assert.StartsWith("<html>\r\n<head>\r\n<meta charset=\"utf-8\">", parsed.Html, StringComparison.Ordinal);
        Assert.Contains("<body>\r\n<!--StartFragment--><div>", parsed.Html, StringComparison.Ordinal);
        Assert.EndsWith("<!--EndFragment-->\r\n</body>\r\n</html>", parsed.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_ignores_a_trailing_nul_as_the_clipboard_adds_it()
    {
        byte[] data = [.. CfHtml.Build("<div>x</div>"), 0];
        Assert.Equal("<div>x</div>", CfHtml.Parse(data).Fragment);
    }

    [Fact]
    public void Parse_rejects_offsets_that_do_not_point_at_the_markers()
    {
        byte[] data = CfHtml.Build("<div>x</div>");
        string text = Encoding.ASCII.GetString(data);
        int start = HeaderValue(data, "StartFragment");
        byte[] shifted = Encoding.ASCII.GetBytes(text.Replace(
            "StartFragment:" + start.ToString("D10", System.Globalization.CultureInfo.InvariantCulture),
            "StartFragment:" + (start + 1).ToString("D10", System.Globalization.CultureInfo.InvariantCulture),
            StringComparison.Ordinal));

        Assert.Throws<FormatException>(() => CfHtml.Parse(shifted));
        Assert.Throws<FormatException>(() => CfHtml.Parse("not cf html"u8));
    }

    [Theory]
    [InlineData("<div><!--StartFragment--></div>")]
    [InlineData("<div><!--EndFragment--></div>")]
    [InlineData("<div><!--startfragment --></div>")]
    public void A_fragment_holding_a_marker_comment_is_refused(string fragment)
    {
        Assert.Throws<ArgumentException>(() => CfHtml.Build(fragment));
    }

    [Fact]
    public void A_nul_becomes_a_replacement_character_and_a_lone_surrogate_is_encoded_as_one()
    {
        byte[] data = CfHtml.Build("<div>a\0b\ud800c</div>");
        CfHtmlDocument parsed = CfHtml.Parse(data);
        Assert.Equal("<div>a\uFFFDb\uFFFDc</div>", parsed.Fragment);
        Assert.DoesNotContain((byte)0, data);
    }

    [Fact]
    public void A_relative_source_url_is_refused()
    {
        Assert.Throws<ArgumentException>(() => CfHtml.Build("<div/>", new Uri("a/b.md", UriKind.Relative)));
    }
}
