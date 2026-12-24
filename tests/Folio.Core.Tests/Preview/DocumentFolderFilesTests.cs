using Folio.Core.Paths;
using Folio.Core.Preview;
using Xunit;

namespace Folio.Core.Tests.Preview;

/// <summary>Traversal and absolute-path tricks against the document-folder server (ADR 0233), on a real temp tree.</summary>
public sealed class DocumentFolderFilesTests : IDisposable
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private readonly string _root = Path.Combine(Path.GetTempPath(), "folio-folder-files-tests", Guid.NewGuid().ToString("N"));
    private readonly string _folder;
    private readonly string _host;

    public DocumentFolderFilesTests()
    {
        _folder = Path.Combine(_root, "doc");
        Directory.CreateDirectory(Path.Combine(_folder, "images"));
        Directory.CreateDirectory(Path.Combine(_folder, "sub"));
        File.WriteAllBytes(Path.Combine(_folder, "images", "a.png"), Png);
        File.WriteAllBytes(Path.Combine(_folder, "images", "my image.JPG"), Png);
        File.WriteAllBytes(Path.Combine(_folder, "images", "notes.md"), Png);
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

    private DocumentFileResult Get(string pathAndQuery) => DocumentFolderFiles.Resolve(_folder, _host, $"https://{_host}{pathAndQuery}");

    // A Mac finds a name with an accent by either spelling, and the disk keeps the one it was made with.
    [Theory]
    [InlineData("cafe\u0301", "caf\u00e9")]
    [InlineData("caf\u00e9", "cafe\u0301")]
    public void A_picture_is_found_however_the_document_and_the_disk_spell_its_accents(string onDisk, string inDocument)
    {
        Assert.SkipUnless(PathIdentity.PlatformCase == PathCase.InsensitiveAnyForm, "Elsewhere the two spellings are two names.");
        Directory.CreateDirectory(Path.Combine(_folder, onDisk));
        File.WriteAllBytes(Path.Combine(_folder, onDisk, onDisk + ".png"), Png);
        string name = Uri.EscapeDataString(inDocument);

        DocumentFileResult result = Get($"/{name}/{name}.png");

        Assert.Null(result.Reason);
        Assert.Equal("image/png", result.ContentType);
    }

    [Theory]
    [InlineData("/images/a.png", "image/png")]
    [InlineData("/images/a.png?v=2#x", "image/png")]
    [InlineData("/images/my%20image.JPG", "image/jpeg")]
    [InlineData("/sub/../images/a.png", "image/png")]
    [InlineData("/images/./a.png", "image/png")]
    [InlineData("/%69mages/a.png", "image/png")]
    public void Serves_images_inside_the_folder(string path, string contentType)
    {
        DocumentFileResult result = Get(path);
        Assert.True(result.IsServed, result.Reason);
        Assert.Equal(contentType, result.ContentType);
        Assert.StartsWith(_folder + Path.DirectorySeparatorChar, result.Path, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("/../secret.png")]
    [InlineData("/../../secret.png")]
    [InlineData("/%2e%2e/secret.png")]
    [InlineData("/%2E%2E/%2E%2E/secret.png")]
    [InlineData("/.%2e/secret.png")]
    [InlineData("/..%2fsecret.png")]
    [InlineData("/..%2Fsecret.png")]
    [InlineData("/..%5csecret.png")]
    [InlineData("/..%5C..%5Csecret.png")]
    [InlineData("/sub/..%5c..%5csecret.png")]
    [InlineData("/images/..%2f..%2fsecret.png")]
    [InlineData("/C:/Windows/win.ini")]
    [InlineData("/C%3a/Windows/win.ini")]
    [InlineData("/%43:%5cWindows%5cwin.ini")]
    [InlineData("/%5c%5cserver%5cshare%5cx.png")]
    [InlineData("//server/share/x.png")]
    [InlineData("/images/a.png%00.png")]
    [InlineData("/images/a.png::$DATA")]
    [InlineData("/images/a.png:stream.png")]
    [InlineData("/images/a.png.")]
    [InlineData("/images/a.png%20")]
    [InlineData("/CON.png")]
    [InlineData("/images/nul.png")]
    [InlineData("/com1.png")]
    [InlineData("/images/")]
    [InlineData("/")]
    [InlineData("/images/notes.md")]
    [InlineData("/images/missing.png")]
    [InlineData("/images/a.png%0a")]
    [InlineData("/images/a%2a.png")]
    public void Refuses_everything_that_is_not_an_image_inside_the_folder(string path)
    {
        DocumentFileResult result = Get(path);
        Assert.False(result.IsServed, $"{path} was served as {result.Path}");
    }

    [Fact]
    public void Refuses_an_absolute_path_of_the_outside_file_in_any_spelling()
    {
        string secret = Path.Combine(_root, "secret.png");
        Assert.False(Get("/" + Uri.EscapeDataString(secret)).IsServed);
        Assert.False(Get("/" + secret.Replace('\\', '/')).IsServed);
        Assert.False(Get("/" + Uri.EscapeDataString(@"\\?\" + secret)).IsServed);
    }

    [Theory]
    [InlineData("https://doc-ffffffffffffffff.folio.invalid/images/a.png")]
    [InlineData("http://{host}/images/a.png")]
    [InlineData("https://{host}:8443/images/a.png")]
    [InlineData("https://user@{host}/images/a.png")]
    [InlineData("https://app.folio.invalid/images/a.png")]
    [InlineData("file:///C:/x.png")]
    [InlineData("not a url")]
    public void Refuses_requests_to_another_host_port_user_or_scheme(string url)
    {
        Assert.False(DocumentFolderFiles.Resolve(_folder, _host, url.Replace("{host}", _host, StringComparison.Ordinal)).IsServed);
    }

    [Fact]
    public void Refuses_files_behind_a_junction()
    {
        string junction = Path.Combine(_folder, "link");
        try
        {
            Directory.CreateSymbolicLink(junction, _root);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Creating symbolic links needs developer mode or elevation; the check is then covered by review only.
            Assert.Skip("Cannot create a symbolic link here: " + e.Message);
        }

        Assert.False(Get("/link/secret.png").IsServed);
    }

    [Fact]
    public void Refuses_a_folder_that_cannot_be_served()
    {
        Assert.False(DocumentFolderFiles.Resolve("relative", _host, $"https://{_host}/a.png").IsServed);
    }
}
