using System.Runtime.InteropServices;
using System.Text;
using Folio.Core.Export;
using Xunit;

namespace Folio.Core.Tests.Export;

/// <summary>
/// Writing the exported PDF (folio-u6y.1, ADR 0610): the bytes land exactly, atomically, never over the source document
/// (by name, by case, or through a hard link), and bytes that are not a PDF are refused before anything is touched.
/// </summary>
public sealed class PdfExportFileTests : IDisposable
{
    private static readonly byte[] SamplePdf = Encoding.Latin1.GetBytes("%PDF-1.4\n1 0 obj\n<<>>\nendobj\n%%EOF\n").Concat(new byte[] { 0x00, 0xFF, 0x80, 0x0D, 0x0A }).ToArray();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "folio-pdf-export-tests", Guid.NewGuid().ToString("N"));

    public PdfExportFileTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void Writes_the_bytes_exactly_and_leaves_no_temp_file()
    {
        string path = Path.Combine(_root, "out.pdf");

        PdfExportFile.Write(path, SamplePdf, sourcePath: null);

        Assert.Equal(SamplePdf, File.ReadAllBytes(path));
        Assert.Equal(["out.pdf"], Directory.GetFiles(_root).Select(Path.GetFileName));
    }

    [Fact]
    public void Replaces_an_existing_file_whole()
    {
        string path = Path.Combine(_root, "out.pdf");
        File.WriteAllBytes(path, new byte[100_000]);

        PdfExportFile.Write(path, SamplePdf, sourcePath: null);

        Assert.Equal(SamplePdf, File.ReadAllBytes(path));
        Assert.Single(Directory.GetFiles(_root));
    }

    [Fact]
    public void A_target_another_program_holds_open_fails_with_an_io_error_keeps_the_file_and_leaves_no_temp_file()
    {
        // folio-06s.2: a LaTeX export goes through the same writer; a PDF open in a viewer that locks it must fail cleanly.
        string path = Path.Combine(_root, "out.pdf");
        File.WriteAllText(path, "kept");

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(() => PdfExportFile.Write(path, SamplePdf, sourcePath: null));
        }

        Assert.Equal("kept", File.ReadAllText(path));
        Assert.Equal(["out.pdf"], Directory.GetFiles(_root).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData("")]
    [InlineData("PDF-1.4")]
    [InlineData("<!DOCTYPE html><html></html>")]
    public void Refuses_bytes_that_are_not_a_pdf_and_keeps_an_existing_file(string text)
    {
        string path = Path.Combine(_root, "out.pdf");
        File.WriteAllBytes(path, SamplePdf);

        Assert.Throws<ArgumentException>(() => PdfExportFile.Write(path, Encoding.UTF8.GetBytes(text), sourcePath: null));

        Assert.Equal(SamplePdf, File.ReadAllBytes(path));
        Assert.Single(Directory.GetFiles(_root));
    }

    [Fact]
    public void LooksLikePdf_checks_the_signature_only_at_the_start()
    {
        Assert.True(PdfExportFile.LooksLikePdf(SamplePdf));
        Assert.False(PdfExportFile.LooksLikePdf("x%PDF-1.4"u8));
        Assert.False(PdfExportFile.LooksLikePdf("%PDF"u8));
        Assert.False(PdfExportFile.LooksLikePdf([]));
    }

    [Fact]
    public void Refuses_to_write_over_the_source_document_by_any_spelling()
    {
        string source = Path.Combine(_root, "Notes.md");
        File.WriteAllText(source, "# keep me\r\n");

        Assert.Throws<ArgumentException>(() => PdfExportFile.Write(source, SamplePdf, source));
        Assert.Throws<ArgumentException>(() => PdfExportFile.Write(Path.Combine(_root, "NOTES.MD"), SamplePdf, source));
        Assert.Throws<ArgumentException>(() => PdfExportFile.Write(Path.Combine(_root, "sub", "..", "Notes.md"), SamplePdf, source));

        Assert.Equal("# keep me\r\n", File.ReadAllText(source));
    }

    [Fact]
    public void Refuses_a_hard_link_to_the_source_document()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Hard links are created with the Windows API here.");
        string source = Path.Combine(_root, "doc.md");
        string link = Path.Combine(_root, "doc-link.pdf");
        File.WriteAllText(source, "# keep me\n");
        Assert.True(CreateHardLink(link, source, IntPtr.Zero), "CreateHardLink failed");

        Assert.Throws<ArgumentException>(() => PdfExportFile.Write(link, SamplePdf, source));
        Assert.Equal("# keep me\n", File.ReadAllText(source));
    }

    [Fact]
    public void Refuses_a_relative_path_and_a_missing_folder()
    {
        Assert.Throws<ArgumentException>(() => PdfExportFile.Write("out.pdf", SamplePdf, sourcePath: null));
        Assert.Throws<DirectoryNotFoundException>(() => PdfExportFile.Write(Path.Combine(_root, "missing", "out.pdf"), SamplePdf, sourcePath: null));
        Assert.Empty(Directory.GetFiles(_root));
        Assert.Empty(Directory.GetDirectories(_root));
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(string fileName, string existingFileName, IntPtr securityAttributes);
}
