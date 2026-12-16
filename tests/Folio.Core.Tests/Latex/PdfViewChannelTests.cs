using Folio.Core.Latex;
using Xunit;

namespace Folio.Core.Tests.Latex;

/// <summary>
/// The host's half of the PDF view channel (folio-7kw.4, ADR 0203): only exact protocol v1 page messages are accepted, with the
/// same rules as the page's <c>src/pdfview/protocol.ts</c>; host messages are well-formed and range-clamped.
/// </summary>
public class PdfViewChannelTests
{
    [Fact]
    public void Every_page_message_of_v1_is_read()
    {
        Assert.Equal(new PdfPageReady(), PdfViewChannel.ParsePageMessage("{\"v\":1,\"type\":\"ready\"}"));
        Assert.Equal(new PdfPageOpened(3, 12), PdfViewChannel.ParsePageMessage("{\"v\":1,\"type\":\"opened\",\"revision\":3,\"pageCount\":12}"));
        Assert.Equal(new PdfPageFailed(3, PdfViewFailure.Invalid), PdfViewChannel.ParsePageMessage("{\"v\":1,\"type\":\"failed\",\"revision\":3,\"reason\":\"invalid\"}"));
        Assert.Equal(new PdfPagePosition(3, new PdfPosition(4, 0.5, 0)),
            PdfViewChannel.ParsePageMessage("{\"v\":1,\"type\":\"position\",\"revision\":3,\"page\":4,\"top\":0.5,\"left\":0}"));
        Assert.Equal(new PdfPageZoomRequest(1.1), PdfViewChannel.ParsePageMessage("{\"v\":1,\"type\":\"zoomRequest\",\"zoom\":1.1}"));
        Assert.Equal(new PdfPagePointer(3, 1, 72.5, 700), PdfViewChannel.ParsePageMessage("{\"v\":1,\"type\":\"pointer\",\"revision\":3,\"page\":1,\"x\":72.5,\"y\":700}"));
        Assert.Equal(new PdfPageFindResult(2, 5), PdfViewChannel.ParsePageMessage("{\"v\":1,\"type\":\"findResult\",\"current\":2,\"total\":5}"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("\"ready\"")]
    [InlineData("{\"type\":\"ready\"}")] // no version
    [InlineData("{\"v\":2,\"type\":\"ready\"}")] // another version
    [InlineData("{\"v\":\"1\",\"type\":\"ready\"}")]
    [InlineData("{\"v\":1,\"type\":\"navigate\",\"url\":\"https://example.com\"}")] // unknown type
    [InlineData("{\"v\":1,\"type\":\"ready\",\"extra\":1}")] // extra field
    [InlineData("{\"v\":1,\"type\":\"opened\",\"revision\":3}")] // missing field
    [InlineData("{\"v\":1,\"type\":\"opened\",\"revision\":0,\"pageCount\":1}")] // revision < 1
    [InlineData("{\"v\":1,\"type\":\"opened\",\"revision\":1.5,\"pageCount\":1}")]
    [InlineData("{\"v\":1,\"type\":\"position\",\"revision\":1,\"page\":0,\"top\":0,\"left\":0}")]
    [InlineData("{\"v\":1,\"type\":\"position\",\"revision\":1,\"page\":100001,\"top\":0,\"left\":0}")]
    [InlineData("{\"v\":1,\"type\":\"position\",\"revision\":1,\"page\":1,\"top\":1.5,\"left\":0}")]
    [InlineData("{\"v\":1,\"type\":\"position\",\"revision\":1,\"page\":1,\"top\":\"0\",\"left\":0}")]
    [InlineData("{\"v\":1,\"type\":\"zoomRequest\",\"zoom\":0.1}")]
    [InlineData("{\"v\":1,\"type\":\"zoomRequest\",\"zoom\":50}")]
    [InlineData("{\"v\":1,\"type\":\"pointer\",\"revision\":1,\"page\":1,\"x\":-1,\"y\":0}")]
    [InlineData("{\"v\":1,\"type\":\"pointer\",\"revision\":1,\"page\":1,\"x\":0,\"y\":1e9}")]
    [InlineData("{\"v\":1,\"type\":\"failed\",\"revision\":1,\"reason\":\"<b>quoted from the PDF</b>\"}")]
    [InlineData("{\"v\":1,\"type\":\"findResult\",\"current\":3,\"total\":2}")] // current past total
    [InlineData("{\"v\":1,\"type\":\"findResult\",\"current\":-1,\"total\":2}")]
    [InlineData("{\"v\":1,\"type\":\"ready\",\"v\":1}")] // duplicate key
    public void Anything_else_is_refused_whole(string? json) => Assert.Null(PdfViewChannel.ParsePageMessage(json));

    [Fact]
    public void An_overlong_message_is_refused_before_it_is_parsed()
    {
        string padded = "{\"v\":1,\"type\":\"ready\"" + new string(' ', PdfViewChannel.MaxMessageLength) + "}";
        Assert.Null(PdfViewChannel.ParsePageMessage(padded));
    }

    [Fact]
    public void Host_messages_are_exact_and_clamped()
    {
        Assert.Equal("{\"v\":1,\"type\":\"open\",\"revision\":2,\"restore\":null,\"zoom\":1.25,\"theme\":\"dark\"}", PdfViewChannel.Open(2, null, 1.25, dark: true));
        Assert.Equal(
            "{\"v\":1,\"type\":\"open\",\"revision\":2,\"restore\":{\"page\":4,\"top\":1,\"left\":0},\"zoom\":5,\"theme\":\"light\"}",
            PdfViewChannel.Open(2, new PdfPosition(4, 1.7, -3), 99, dark: false));
        Assert.Equal("{\"v\":1,\"type\":\"open\",\"revision\":1,\"restore\":null,\"zoom\":1,\"theme\":\"light\"}", PdfViewChannel.Open(1, null, double.NaN, dark: false));
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfViewChannel.Open(0, null, 1, false));
        // clear carries the theme and the no-PDF note (folio-06s.5), JSON-escaped and cut to MaxNoteLength.
        Assert.Equal("{\"v\":1,\"type\":\"clear\",\"theme\":\"dark\",\"note\":\"Compiling\\u2026\"}", PdfViewChannel.Clear(true, "Compiling…"));
        Assert.Equal("{\"v\":1,\"type\":\"clear\",\"theme\":\"light\",\"note\":\"a \\u003Cb\\u003E\"}", PdfViewChannel.Clear(false, "a <b>"));
        Assert.Contains("\"note\":\"" + new string('x', PdfViewChannel.MaxNoteLength) + "\"}", PdfViewChannel.Clear(false, new string('x', 900)));
        Assert.Equal("{\"v\":1,\"type\":\"zoom\",\"zoom\":0.25}", PdfViewChannel.Zoom(0.01));
        Assert.Equal("{\"v\":1,\"type\":\"theme\",\"theme\":\"dark\"}", PdfViewChannel.Theme(true));
        Assert.Equal("{\"v\":1,\"type\":\"find\",\"op\":\"previous\",\"query\":\"a \\u0022b\\u0022\",\"matchCase\":true,\"wholeWord\":false}",
            PdfViewChannel.Find(PdfFindOperation.Previous, "a \"b\"", matchCase: true, wholeWord: false));
        Assert.Contains(new string('x', PdfViewChannel.MaxQueryLength) + "\"", PdfViewChannel.Find(PdfFindOperation.Start, new string('x', 5000), false, false));
    }

    [Theory]
    [InlineData("/document/1.pdf", 1L)]
    [InlineData("/document/42.pdf", 42L)]
    [InlineData("/document/0.pdf", null)]
    [InlineData("/document/-1.pdf", null)]
    [InlineData("/document/1.pdf.exe", null)]
    [InlineData("/document/../1.pdf", null)]
    [InlineData("/document/%31.pdf", null)]
    [InlineData("/document/.pdf", null)]
    [InlineData("/documents/1.pdf", null)]
    [InlineData("/document/1234567890123456789.pdf", null)]
    [InlineData(null, null)]
    public void Only_document_revision_paths_name_a_pdf(string? path, long? revision)
    {
        Assert.Equal(revision, PdfViewChannel.ParseDocumentPath(path));
        if (revision is { } r) Assert.Equal(path, PdfViewChannel.DocumentPath(r));
    }
}
