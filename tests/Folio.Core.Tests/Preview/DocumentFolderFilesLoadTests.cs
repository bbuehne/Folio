using System.Diagnostics;
using Folio.Core.Preview;
using Xunit;

namespace Folio.Core.Tests.Preview;

/// <summary>
/// <see cref="DocumentFolderFiles.Load"/> reads a document-folder image into memory and closes it, so the response the web
/// hosts hand to WebView2 never keeps the file open (folio-64r, ADR 0375): other programs can delete, rename and rewrite it,
/// and rename another file over it (the usual atomic save), right after the request was answered.
/// </summary>
public sealed class DocumentFolderFilesLoadTests : IDisposable
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52];
    private readonly string _root = Path.Combine(Path.GetTempPath(), "folio-folder-load-tests", Guid.NewGuid().ToString("N"));
    private readonly string _folder;
    private readonly string _host;
    private readonly string _image;

    public DocumentFolderFilesLoadTests()
    {
        _folder = Path.Combine(_root, "doc");
        Directory.CreateDirectory(Path.Combine(_folder, "images"));
        _image = Path.Combine(_folder, "images", "a.png");
        File.WriteAllBytes(_image, Png);
        File.WriteAllBytes(Path.Combine(_root, "secret.png"), Png);
        _host = DocumentFolderHost.HostFor(_folder)!;
    }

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

    private DocumentFileContent Load(string path) => DocumentFolderFiles.Load(_folder, _host, $"https://{_host}{path}");

    [Fact]
    public void Serves_the_exact_bytes_type_and_path()
    {
        DocumentFileContent file = Load("/images/a.png");

        Assert.True(file.IsServed, file.Reason);
        Assert.Equal(Png, file.Bytes);
        Assert.Equal("image/png", file.ContentType);
        Assert.Equal(_image, file.Path, ignoreCase: true);
        Assert.Equal(DocumentFileProblem.None, file.Problem);
        Assert.Null(file.Reason);
    }

    [Fact]
    public void Response_headers_are_unchanged()
    {
        // The exact header block the request filter answered with before folio-64r (ADR 0233).
        Assert.Equal(
            "Content-Type: image/png\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff",
            DocumentFolderFiles.ResponseHeaders("image/png"));
        Assert.Equal(
            "Content-Type: image/svg+xml\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff",
            DocumentFolderFiles.ResponseHeaders("image/svg+xml"));
    }

    [Theory]
    [InlineData("a.jpg", "image/jpeg")]
    [InlineData("a.svg", "image/svg+xml")]
    [InlineData("a.webp", "image/webp")]
    public void Content_types_come_from_the_extension(string name, string contentType)
    {
        File.WriteAllBytes(Path.Combine(_folder, "images", name), Png);

        Assert.Equal(contentType, Load("/images/" + name).ContentType);
    }

    [Fact]
    public void A_refused_path_is_not_read()
    {
        DocumentFileContent file = Load("/..%2fsecret.png");

        Assert.False(file.IsServed);
        Assert.Null(file.Bytes);
        Assert.Null(file.Path);
        Assert.Equal(DocumentFileProblem.Refused, file.Problem);
    }

    [Fact]
    public void A_missing_file_is_not_found()
    {
        DocumentFileContent file = Load("/images/missing.png");

        Assert.False(file.IsServed);
        Assert.Equal(DocumentFileProblem.NotFound, file.Problem);
    }

    [Fact]
    public void A_file_over_the_cap_is_too_large()
    {
        string big = Path.Combine(_folder, "images", "big.png");
        using (var stream = new FileStream(big, FileMode.CreateNew, FileAccess.Write))
        {
            stream.SetLength(DocumentFolderFiles.MaxFileBytes + 1);
        }

        DocumentFileContent file = Load("/images/big.png");

        Assert.False(file.IsServed);
        Assert.Null(file.Bytes);
        Assert.Equal(DocumentFileProblem.TooLarge, file.Problem);
    }

    [Fact]
    public void After_a_served_request_the_image_can_be_renamed_over_at_once()
    {
        for (int i = 0; i < 50; i++)
        {
            Assert.True(Load("/images/a.png").IsServed);

            // The usual atomic save: write a temp file, rename it over the image. Fails while any handle is open (ADR 0375).
            string temp = _image + ".tmp";
            byte[] next = [.. Png, (byte)i];
            File.WriteAllBytes(temp, next);
            File.Move(temp, _image, overwrite: true);
            Assert.Equal(next, File.ReadAllBytes(_image));
        }
    }

    [Fact]
    public void After_a_served_request_the_image_can_be_rewritten_renamed_away_and_deleted_at_once()
    {
        DocumentFileContent first = Load("/images/a.png");
        Assert.True(first.IsServed);

        byte[] rewritten = [.. Png, 1, 2, 3];
        File.WriteAllBytes(_image, rewritten);
        Assert.Equal(rewritten, Load("/images/a.png").Bytes);
        Assert.Equal(Png, first.Bytes); // the answer already given is a copy, not a view of the file

        string moved = Path.Combine(_folder, "images", "b.png");
        File.Move(_image, moved);
        Assert.Equal(DocumentFileProblem.NotFound, Load("/images/a.png").Problem);
        Assert.Equal(rewritten, Load("/images/b.png").Bytes);

        File.Delete(moved);
        Assert.False(File.Exists(moved));
        Assert.Equal(DocumentFileProblem.NotFound, Load("/images/b.png").Problem);
    }

    [Fact]
    public void An_open_file_stream_does_block_the_rename_over_so_the_test_above_can_fail()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "A rule of NTFS.");

        // The pre-folio-64r answer: a stream with FileShare.ReadWrite | Delete, left open for WebView2. On NTFS any open handle
        // refuses another program's rename over the file (ADR 0375); this checks that premise on the machine running the tests.
        string temp = _image + ".tmp";
        File.WriteAllBytes(temp, Png);
        using (new FileStream(_image, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            Assert.ThrowsAny<UnauthorizedAccessException>(() => File.Move(temp, _image, overwrite: true));
        }

        File.Move(temp, _image, overwrite: true);
    }

    [Fact]
    public async Task During_reads_writers_and_deleters_are_never_refused()
    {
        // A large image so each read keeps the file open for a while; writers truncate, rewrite and delete it meanwhile.
        byte[] large = new byte[32 * 1024 * 1024];
        Random.Shared.NextBytes(large);
        large[0] = 0x89;
        File.WriteAllBytes(_image, large);

        using var stop = new CancellationTokenSource();
        int reads = 0;
        Task reader = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                DocumentFileContent file = Load("/images/a.png"); // never throws: a torn or missing file is an answer too
                Assert.True(file.IsServed || file.Problem is DocumentFileProblem.NotFound or DocumentFileProblem.Refused, file.Reason);
                Interlocked.Increment(ref reads);
            }
        }, TestContext.Current.CancellationToken);

        var clock = Stopwatch.StartNew();
        int writes = 0;
        while (clock.Elapsed < TimeSpan.FromSeconds(3) || Volatile.Read(ref reads) < 20)
        {
            if (clock.Elapsed > TimeSpan.FromSeconds(30))
            {
                break;
            }

            // File.WriteAllBytes opens with FileShare.Read and truncates; File.Delete needs the reader's FileShare.Delete.
            File.WriteAllBytes(_image, large);
            File.Delete(_image);
            File.WriteAllBytes(_image, large);
            writes++;
        }

        await stop.CancelAsync();
        await reader;
        Assert.True(Volatile.Read(ref reads) >= 20, $"only {reads} reads ran");
        Assert.True(writes > 0);
    }
}
