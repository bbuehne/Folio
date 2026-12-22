using System.Runtime.CompilerServices;
using System.Text;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Export;
using Folio.Core.Net;
using Folio.Core.Preview;
using Folio.Core.Tests.Watching;
using Xunit;

namespace Folio.Core.Tests.Export;

/// <summary>
/// The host's half of the HTML export (folio-u6y.2, ADR 0601): tokens become data: URLs only for images the preview may
/// load, under the same folder rules (a real temp tree) and the remote policy; everything else is left out and no token
/// survives.
/// </summary>
public sealed class HtmlExportImagesTests : IDisposable
{
    private const string Nonce = "0123456789abcdef0123456789abcdef";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
    private readonly string _root = Path.Combine(Path.GetTempPath(), "folio-export-images-tests", Guid.NewGuid().ToString("N"));
    private readonly string _folder;
    private readonly string _host;

    public HtmlExportImagesTests()
    {
        _folder = Path.Combine(_root, "doc");
        Directory.CreateDirectory(Path.Combine(_folder, "images"));
        File.WriteAllBytes(Path.Combine(_folder, "images", "a b.png"), Png);
        File.WriteAllText(Path.Combine(_folder, "images", "logo.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\"/>");
        File.WriteAllText(Path.Combine(_folder, "notes.txt"), "secret");
        File.WriteAllBytes(Path.Combine(_root, "outside.png"), Png);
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

    private static string Token(int n) => $"folio-export-image-{Nonce}-{n}";

    private static string Page(int count) =>
        "<!DOCTYPE html><html><body>" + string.Concat(Enumerable.Range(0, count).Select(n => $"<img alt=\"i{n}\" src=\"{Token(n)}\">")) + "</body></html>";

    private string Local(string path) => $"https://{_host}/{path}";

    private HtmlExportImageSources Sources(bool remote = false, Func<RemoteFetchRequest, CancellationToken, Task<RemoteFetchResponse>>? fetch = null) =>
        new(_folder, _host, remote, fetch);

    private static RemoteFetchResponse Answer(int status, string? type, byte[]? body, RemoteFetchOutcome outcome = RemoteFetchOutcome.Fetched) =>
        new(outcome, status, "x", type is null ? [] : [new("Content-Type", type)], body, outcome == RemoteFetchOutcome.Fetched ? null : "refused: private address");

    /// <summary>
    /// ADR 0813 amendment (folio-kmr): while the image is read in a loop, a writer that renames a new file over it and a deleter
    /// that removes and recreates it are never refused (the read opens with FileShare.ReadWrite | Delete and closes before it
    /// returns). A refused in-place write or delete throws on the writer task; the rename-over is retried for 5 s per attempt
    /// (Windows refuses a replace while any handle is open, see AgentWrites), so a handle the read leaked would exhaust that.
    /// </summary>
    /// <summary>
    /// A file deleted while a reader still holds its (delete-sharing) handle stays "delete pending" until that handle closes, and
    /// refuses a new file of the same name until then (Windows semantics, not a refused delete). Only this step waits for it.
    /// </summary>
    private static void RecreateAfterDelete(string image, byte[] content)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.WriteAllBytes(image, content);
                return;
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException && attempt < 500)
            {
                Thread.Sleep(10);
            }
        }
    }

    [Fact]
    public async Task During_reads_writers_and_deleters_are_never_refused()
    {
        string image = Path.Combine(_folder, "images", "big.png");
        byte[] big = Png.Concat(new byte[4 * 1024 * 1024]).ToArray();
        await File.WriteAllBytesAsync(image, big, TestContext.Current.CancellationToken);
        using var stop = new CancellationTokenSource();
        var renaming = new StrongBox<TaskCompletionSource?>(); // set while the writer's rename-over runs

        // The rename-over races exactly one read, not the back-to-back loop (see RichClipboardTests, folio-s67).
        Task writer = Task.Run(() =>
        {
            for (int i = 0; i < 150 && !stop.IsCancellationRequested; i++)
            {
                string temp = image + ".tmp";
                File.WriteAllBytes(image, big);          // an in-place write: strict, the read must share Write
                File.WriteAllBytes(temp, big);
                var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                Volatile.Write(ref renaming.Value, done);
                try
                {
                    AgentWrites.ReplaceByRename(temp, image); // races the read in progress, if any; retried (5 s) while its handle is open
                }
                finally
                {
                    Volatile.Write(ref renaming.Value, null);
                    done.SetResult();
                }

                File.Delete(image);                      // and a delete: strict, the read must share Delete
                RecreateAfterDelete(image, big);
            }
        }, CancellationToken.None);

        try
        {
            while (!writer.IsCompleted)
            {
                if (Volatile.Read(ref renaming.Value) is { } rename)
                {
                    await rename.Task;
                }

                await ReadOnceAsync(image);
            }
        }
        finally
        {
            await stop.CancelAsync();
        }

        await writer; // rethrows a refused write or delete
    }

    private async Task ReadOnceAsync(string image)
    {
        ExportImage[] images = [new() { Token = Token(0), Url = Local("images/big.png") }];
        HtmlExportImagesResult result = await HtmlExportImages.EmbedAsync(Page(1), images, Sources(), TestContext.Current.CancellationToken);
        Assert.Equal(1, result.Embedded + result.Missing); // read, or gone for the moment; never an exception
    }

    [Fact]
    public async Task Folder_images_become_data_urls_with_the_preview_content_type()
    {
        ExportImage[] images = [new() { Token = Token(0), Url = Local("images/a%20b.png") }, new() { Token = Token(1), Url = Local("images/logo.svg") }];

        HtmlExportImagesResult result = await HtmlExportImages.EmbedAsync(Page(2), images, Sources(), TestContext.Current.CancellationToken);

        Assert.Equal(2, result.Embedded);
        Assert.Equal(0, result.Missing);
        Assert.Contains($"src=\"data:image/png;base64,{Convert.ToBase64String(Png)}\"", result.Html, StringComparison.Ordinal);
        Assert.Contains("src=\"data:image/svg+xml;base64,", result.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("folio-export-image-", result.Html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("notes.txt", "not an image file")]
    [InlineData("missing.png", "file not found")]
    [InlineData("..%2foutside.png", "encoded separator")]
    [InlineData("images/../../outside.png", "")]
    public async Task Folder_images_the_preview_would_refuse_are_left_out(string path, string reason)
    {
        ExportImage[] images = [new() { Token = Token(0), Url = Local(path) }];

        HtmlExportImagesResult result = await HtmlExportImages.EmbedAsync(Page(1), images, Sources(), TestContext.Current.CancellationToken);

        Assert.Equal(0, result.Embedded);
        Assert.Equal(1, result.Missing);
        Assert.Contains(reason, Assert.Single(result.Problems), StringComparison.Ordinal);
        Assert.Contains("<img alt=\"i0\" src=\"\">", result.Html, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToBase64String(Png), result.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Another_documents_folder_host_and_other_schemes_are_never_read()
    {
        string otherHost = DocumentFolderHost.HostFor(_root)!;
        ExportImage[] images =
        [
            new() { Token = Token(0), Url = $"https://{otherHost}/outside.png" },
            new() { Token = Token(1), Url = "file:///" + Path.Combine(_root, "outside.png").Replace('\\', '/') },
            new() { Token = Token(2), Url = "images/a%20b.png" },
        ];
        int fetched = 0;

        HtmlExportImagesResult result = await HtmlExportImages.EmbedAsync(
            Page(3), images, Sources(remote: false, (_, _) => { fetched++; return Task.FromResult(Answer(200, "image/png", Png)); }), TestContext.Current.CancellationToken);

        Assert.Equal(0, result.Embedded);
        Assert.Equal(3, result.Missing);
        Assert.Equal(0, fetched);
        Assert.DoesNotContain("data:", result.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Remote_images_are_fetched_only_when_allowed_and_only_as_images()
    {
        var requests = new List<RemoteFetchRequest>();
        Task<RemoteFetchResponse> Fetch(RemoteFetchRequest request, CancellationToken _)
        {
            requests.Add(request);
            return Task.FromResult(request.Url switch
            {
                "https://img.example.test/ok.png" => Answer(200, "image/PNG; charset=binary", Png),
                "https://img.example.test/page" => Answer(200, "text/html", Encoding.UTF8.GetBytes("<script>")),
                "https://img.example.test/gone.png" => Answer(404, "image/png", []),
                _ => Answer(403, null, null, RemoteFetchOutcome.Refused),
            });
        }

        ExportImage[] images =
        [
            new() { Token = Token(0), Url = "https://img.example.test/ok.png" },
            new() { Token = Token(1), Url = "https://img.example.test/page" },
            new() { Token = Token(2), Url = "https://img.example.test/gone.png" },
            new() { Token = Token(3), Url = "http://10.0.0.1/private.png" },
        ];

        HtmlExportImagesResult blocked = await HtmlExportImages.EmbedAsync(Page(4), images, Sources(remote: false, Fetch), TestContext.Current.CancellationToken);
        Assert.Empty(requests);
        Assert.Equal(4, blocked.Missing);
        Assert.All(blocked.Problems, p => Assert.Contains("remote content is blocked", p, StringComparison.Ordinal));

        HtmlExportImagesResult allowed = await HtmlExportImages.EmbedAsync(Page(4), images, Sources(remote: true, Fetch), TestContext.Current.CancellationToken);
        Assert.Equal(4, requests.Count);
        Assert.All(requests, r => Assert.Equal("GET", r.Method));
        Assert.Equal(1, allowed.Embedded);
        Assert.Equal(3, allowed.Missing);
        Assert.Contains($"src=\"data:image/png;base64,{Convert.ToBase64String(Png)}\"", allowed.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>", allowed.Html, StringComparison.Ordinal);
        Assert.Contains(allowed.Problems, p => p.Contains("not an image", StringComparison.Ordinal));
        Assert.Contains(allowed.Problems, p => p.Contains("private address", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Without_a_fetcher_remote_images_are_left_out_even_when_allowed()
    {
        ExportImage[] images = [new() { Token = Token(0), Url = "https://img.example.test/ok.png" }];
        HtmlExportImagesResult result = await HtmlExportImages.EmbedAsync(Page(1), images, Sources(remote: true, fetch: null), TestContext.Current.CancellationToken);
        Assert.Equal(1, result.Missing);
    }

    [Fact]
    public async Task The_same_url_is_read_once_and_used_for_every_token()
    {
        int fetched = 0;
        ExportImage[] images = [new() { Token = Token(0), Url = "https://img.example.test/ok.png" }, new() { Token = Token(1), Url = "https://img.example.test/ok.png" }];

        HtmlExportImagesResult result = await HtmlExportImages.EmbedAsync(
            Page(2), images, Sources(remote: true, (_, _) => { fetched++; return Task.FromResult(Answer(200, "image/png", Png)); }), TestContext.Current.CancellationToken);

        Assert.Equal(1, fetched);
        Assert.Equal(2, result.Embedded);
    }

    /// <summary>folio-927.11: a picture used many times is written into the file each time, so each use counts.</summary>
    [Fact]
    public async Task The_size_limit_counts_every_use_of_a_picture_and_says_which_uses_are_left_out()
    {
        ExportImage[] images = [.. Enumerable.Range(0, 5).Select(n => new ExportImage { Token = Token(n), Url = Local(n == 0 ? "images/logo.svg" : "images/a%20b.png") })];
        long logo = new FileInfo(Path.Combine(_folder, "images", "logo.svg")).Length;

        HtmlExportImagesResult result = await HtmlExportImages.EmbedAsync(
            Page(5), images, Sources(), (2 * Png.Length) + logo, TestContext.Current.CancellationToken);

        Assert.Equal((3, 2), (result.Embedded, result.Missing)); // the logo and two uses; the third and fourth do not fit
        Assert.All(result.Problems, p => Assert.Contains("image size limit", p, StringComparison.Ordinal));
        Assert.Equal(2, result.Problems.Count);
        Assert.Equal(2, result.Html.Split("data:image/png").Length - 1);
        Assert.DoesNotContain("folio-export-image-", result.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Malformed_repeated_or_misplaced_tokens_are_not_embedded_and_no_token_survives()
    {
        string html = $"<p>{Token(0)}</p><img src=\"{Token(1)}\"><img src=\"{Token(1)}\"><img src=\"folio-export-image-XYZ-0\"><img src=\"{Token(3)}\"><img src=\"{Token(4)}\">";
        ExportImage[] images =
        [
            new() { Token = Token(0), Url = Local("images/a%20b.png") }, // only as text, not as an src value
            new() { Token = Token(1), Url = Local("images/a%20b.png") }, // twice in the file
            new() { Token = "folio-export-image-XYZ-0", Url = Local("images/a%20b.png") }, // wrong shape
            new() { Token = Token(3), Url = Local("images/a%20b.png") },
            new() { Token = Token(3), Url = Local("images/logo.svg") }, // the same token listed again
        ];

        HtmlExportImagesResult result = await HtmlExportImages.EmbedAsync(html, images, Sources(), TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Embedded);
        Assert.Equal(4, result.Missing);
        Assert.Contains($"<p>{Token(0)}</p>", result.Html, StringComparison.Ordinal); // text is the document's own, left alone
        Assert.DoesNotContain("src=\"folio-export-image-", result.Html, StringComparison.Ordinal);
        Assert.Equal(1, CountOf(result.Html, "src=\"data:image/png;base64,"));
        Assert.DoesNotContain("image/svg+xml", result.Html, StringComparison.Ordinal);
        Assert.Equal(4, CountOf(result.Html, "src=\"\""));
    }

    [Fact]
    public async Task An_untitled_document_embeds_no_folder_image()
    {
        ExportImage[] images = [new() { Token = Token(0), Url = Local("images/a%20b.png") }];
        HtmlExportImagesResult result = await HtmlExportImages.EmbedAsync(Page(1), images, new HtmlExportImageSources(null, null, false, null), TestContext.Current.CancellationToken);
        Assert.Equal(1, result.Missing);
    }

    [Fact]
    public async Task Cancellation_stops_the_export()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        ExportImage[] images = [new() { Token = Token(0), Url = Local("images/a%20b.png") }];
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => HtmlExportImages.EmbedAsync(Page(1), images, Sources(), cts.Token));
    }

    private static int CountOf(string text, string value) => (text.Length - text.Replace(value, string.Empty, StringComparison.Ordinal).Length) / value.Length;
}
