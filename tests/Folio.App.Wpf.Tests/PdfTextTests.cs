using System.IO;
using System.IO.Compression;
using System.Text;
using Folio.App.Wpf.Tests.Infrastructure;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The test-only PDF reader the real-WebView2 print tests rely on (folio-eeb), on a hand-made PDF shaped as the print engine writes
/// them (Flate streams, a Type0 font's ToUnicode CMap with two-byte codes, an image in an ICC-based RGB space), so a print test
/// that finds no text or no canvas colour fails because the PDF lacks it, not because the reader cannot see it.
/// </summary>
public sealed class PdfTextTests
{
    private static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var z = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true)) z.Write(data);
        return output.ToArray();
    }

    private static byte[] SamplePdf()
    {
        var pdf = new MemoryStream();
        void Text(string s) => pdf.Write(Encoding.Latin1.GetBytes(s));
        void Stream(int id, string dictionary, byte[] data)
        {
            byte[] packed = Deflate(data);
            Text($"{id} 0 obj\n<<{dictionary} /Filter /FlateDecode /Length {packed.Length}>> stream\n");
            pdf.Write(packed);
            Text("\nendstream\nendobj\n");
        }

        Text("%PDF-1.4\n1 0 obj\n<</Type /Pages /Count 2>>\nendobj\n2 0 obj\n<</Type /Page /Parent 1 0 R /MediaBox [0 0 419.53 595.28]>>\nendobj\n");
        Text("3 0 obj\n<</Type /Page /Parent 1 0 R /MediaBox [0 0 419.53 595.28]>>\nendobj\n");
        Stream(4, "", Encoding.Latin1.GetBytes("/CIDInit /ProcSet findresource begin\nbegincmap\n1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n"
            + "2 beginbfchar\n<0001> <0050>\n<0002> <0044>\nendbfchar\n1 beginbfrange\n<0010> <0012> <0041>\nendbfrange\nendcmap\n"));
        Stream(5, "", Encoding.Latin1.GetBytes("q 1 0 0 1 0 0 cm BT /F1 12 Tf [<00010002> -20 <001000110012>] TJ ET Q\n"));
        Stream(6, "/Type /XObject /Subtype /Image /Width 2 /Height 1 /ColorSpace [/ICCBased 7 0 R] /BitsPerComponent 8", [255, 255, 255, 12, 34, 56]);
        Stream(8, "/Type /XObject /Subtype /Image /Width 3 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8", [12, 34, 56, 0, 0, 0]);
        Text("%%EOF\n");
        return pdf.ToArray();
    }

    [Fact]
    public void Pages_paper_text_and_image_colours_are_read_as_the_print_engine_writes_them()
    {
        byte[] pdf = SamplePdf();

        Assert.Equal(2, PdfText.Pages(pdf)); // the /Pages node is not a page
        (double width, double height) = PdfText.MediaBox(pdf);
        Assert.Equal(419.53, width, 0.01);
        Assert.Equal(595.28, height, 0.01);
        Assert.Contains("PDABC", PdfText.Text(pdf), StringComparison.Ordinal); // bfchar then a bfrange, across a TJ kerning number

        IReadOnlyList<(string Dictionary, bool HasColour)> images = PdfText.Images(pdf, 12, 34, 56);
        Assert.Equal(2, images.Count);
        Assert.True(images[0].HasColour);   // RGB samples in an ICC-based space: the colour is a pixel
        Assert.False(images[1].HasColour);  // gray samples that happen to hold the bytes: not three components, not read
        Assert.DoesNotContain(PdfText.Images(pdf, 56, 34, 12), i => i.HasColour);
    }
}
