using Folio.ViewModels.Latex;
using Xunit;

namespace Folio.ViewModels.Tests.Latex;

/// <summary>
/// The default <see cref="LatexPreviewSessionOptions.ReadPdf"/> (folio-jj3, ADR 0832 amendment): a shared, synchronous read on a
/// pool thread that returns the PDF byte for byte and holds no handle afterwards, so the next compile's move of a new PDF over
/// it succeeds.
/// </summary>
public sealed class LatexPdfReadTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "folio-tests", Guid.NewGuid().ToString("N"));

    public LatexPdfReadTests() => Directory.CreateDirectory(_dir);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reads_the_pdf_exactly_while_a_writer_shares_it_and_lets_the_next_compile_move_over_it()
    {
        string pdf = Path.Combine(_dir, "doc.pdf");
        byte[] bytes = new byte[300_000];
        new Random(7).NextBytes(bytes);
        await File.WriteAllBytesAsync(pdf, bytes, Ct);
        var options = new LatexPreviewSessionOptions();

        using (new FileStream(pdf, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
        {
            Assert.Equal(bytes, await options.ReadPdf(pdf, Ct));
        }

        Assert.Equal(bytes, await options.ReadPdf(pdf, Ct));
        string staged = Path.Combine(_dir, "staged.pdf");
        await File.WriteAllBytesAsync(staged, [1, 2, 3], Ct);
        File.Move(staged, pdf, overwrite: true); // what TectonicCompiler.PublishAsync does after the next compile
        Assert.Equal(new byte[] { 1, 2, 3 }, await options.ReadPdf(pdf, Ct));
    }

    [Fact]
    public async Task A_cancelled_read_does_not_open_the_file()
    {
        var options = new LatexPreviewSessionOptions();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // A missing file would throw FileNotFoundException if the read opened it.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => options.ReadPdf(Path.Combine(_dir, "missing.pdf"), cts.Token));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
