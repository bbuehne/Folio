using System.Diagnostics;
using System.Text;
using Folio.Core.Preview;
using Xunit;

namespace Folio.Core.Tests.Preview;

/// <summary>
/// Chart and map data next to a document (folio-7aq.20, ADR 0310): the ADR 0233 containment rules on a real temp tree,
/// data extensions only, the size cap, shared reading of a file another handle is writing, decoding.
/// </summary>
public sealed class DocumentDataFilesTests : IDisposable
{
    private const string Csv = "a,b\n1,2\n";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "folio-data-files-tests", Guid.NewGuid().ToString("N"));
    private readonly string _folder;

    public DocumentDataFilesTests()
    {
        _folder = Path.Combine(_root, "doc");
        Directory.CreateDirectory(Path.Combine(_folder, "data"));
        Directory.CreateDirectory(Path.Combine(_folder, "sub"));
        File.WriteAllText(Path.Combine(_folder, "data.csv"), Csv);
        File.WriteAllText(Path.Combine(_folder, "data", "cars.csv"), Csv);
        File.WriteAllText(Path.Combine(_folder, "data", "my cars.TSV"), "a\tb\n");
        File.WriteAllText(Path.Combine(_folder, "data", "x.json"), "[1]");
        File.WriteAllText(Path.Combine(_folder, "data", "x.geojson"), "{}");
        File.WriteAllText(Path.Combine(_folder, "data", "x.topojson"), "{}");
        File.WriteAllText(Path.Combine(_folder, "data", "notes.md"), "# x");
        File.WriteAllText(Path.Combine(_folder, "data", "script.js"), "x");
        File.WriteAllText(Path.Combine(_root, "secret.csv"), "secret");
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

    private Task<DataReadResult> ReadAsync(string path) => DocumentDataFiles.ReadTextAsync(_folder, path, TestContext.Current.CancellationToken);

    [Theory]
    [InlineData("data.csv")]
    [InlineData("data/cars.csv")]
    [InlineData("data/my%20cars.TSV")]
    [InlineData("data/x.json")]
    [InlineData("data/x.geojson")]
    [InlineData("data/x.topojson")]
    [InlineData("%64ata/cars.csv")]
    public async Task Reads_data_files_inside_the_folder(string path)
    {
        DataReadResult result = await ReadAsync(path);
        Assert.True(result.IsRead, result.Reason);
        Assert.Equal(DocumentFileProblem.None, result.Problem);
    }

    [Fact]
    public async Task Returns_the_text_of_the_file()
    {
        Assert.Equal(Csv, (await ReadAsync("data/cars.csv")).Text);
    }

    [Theory]
    [InlineData("../secret.csv")]
    [InlineData("../../secret.csv")]
    [InlineData("sub/../../secret.csv")]
    [InlineData("data/../data.csv")]
    [InlineData("./data.csv")]
    [InlineData("%2e%2e/secret.csv")]
    [InlineData("..%2fsecret.csv")]
    [InlineData("..%5csecret.csv")]
    [InlineData("..\\secret.csv")]
    [InlineData("/data.csv")]
    [InlineData("//server/share/x.csv")]
    [InlineData("\\\\server\\share\\x.csv")]
    [InlineData("%5c%5cserver%5cshare%5cx.csv")]
    [InlineData("C:/Windows/win.csv")]
    [InlineData("C%3a/Windows/win.csv")]
    [InlineData("data.csv:stream")]
    [InlineData("data.csv:stream.csv")]
    [InlineData("data.csv::$DATA")]
    [InlineData("data.csv%00.csv")]
    [InlineData("data.csv.")]
    [InlineData("data.csv%20")]
    [InlineData("CON.csv")]
    [InlineData("data/nul.json")]
    [InlineData("com1.csv")]
    [InlineData("LPT1.tsv")]
    [InlineData("data/notes.md")]
    [InlineData("data/script.js")]
    [InlineData("data")]
    [InlineData("data/")]
    [InlineData("data.csv?x=1")]
    [InlineData("data.csv#x")]
    [InlineData("")]
    public async Task Refuses_everything_that_is_not_a_data_file_inside_the_folder(string path)
    {
        DataReadResult result = await ReadAsync(path);
        Assert.False(result.IsRead, $"{path} was read");
        Assert.NotEqual(DocumentFileProblem.None, result.Problem);
        Assert.False(string.IsNullOrEmpty(result.Reason));
    }

    [Fact]
    public async Task Refuses_the_absolute_path_of_an_outside_file_in_any_spelling()
    {
        string secret = Path.Combine(_root, "secret.csv");
        Assert.False((await ReadAsync(secret)).IsRead);
        Assert.False((await ReadAsync(secret.Replace('\\', '/'))).IsRead);
        Assert.False((await ReadAsync(Uri.EscapeDataString(secret))).IsRead);
        Assert.False((await ReadAsync(Uri.EscapeDataString(@"\\?\" + secret))).IsRead);
        Assert.False((await ReadAsync("file:///" + secret.Replace('\\', '/'))).IsRead);
    }

    [Fact]
    public async Task A_wrong_extension_is_refused_with_a_reason()
    {
        DataReadResult result = await ReadAsync("data/notes.md");
        Assert.Equal(DocumentFileProblem.Refused, result.Problem);
        Assert.Contains(".csv", result.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_file_is_not_found()
    {
        DataReadResult result = await ReadAsync("data/missing.csv");
        Assert.Equal(DocumentFileProblem.NotFound, result.Problem);
        Assert.Equal(DocumentFileProblem.NotFound, (await ReadAsync("nope/missing.csv")).Problem);
    }

    [Fact]
    public async Task A_file_over_the_cap_is_too_large()
    {
        string big = Path.Combine(_folder, "big.csv");
        using (var stream = new FileStream(big, FileMode.Create))
        {
            stream.SetLength(DocumentDataFiles.MaxFileBytes + 1);
        }

        DataReadResult result = await ReadAsync("big.csv");
        Assert.Equal(DocumentFileProblem.TooLarge, result.Problem);
        Assert.Contains("20 MB", result.Reason, StringComparison.Ordinal);

        using (var stream = new FileStream(big, FileMode.Create))
        {
            stream.SetLength(DocumentDataFiles.MaxFileBytes);
        }

        Assert.True((await ReadAsync("big.csv")).IsRead);
    }

    [Theory]
    [InlineData(FileShare.Read)]
    [InlineData(FileShare.ReadWrite)]
    [InlineData(FileShare.ReadWrite | FileShare.Delete)]
    public async Task A_file_another_handle_is_writing_is_still_readable_and_the_writer_is_not_disturbed(FileShare writerShare)
    {
        string path = Path.Combine(_folder, "live.csv");
        File.WriteAllText(path, Csv);
        using var writer = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, writerShare);
        DataReadResult result = await ReadAsync("live.csv");
        Assert.True(result.IsRead, result.Reason);
        Assert.Equal(Csv, result.Text);
        writer.Seek(0, SeekOrigin.End);
        writer.Write("3,4\n"u8);
        writer.Flush();
        Assert.Equal(Csv + "3,4\n", (await ReadAsync("live.csv")).Text);
    }

    [Fact]
    public void Reading_does_not_block_a_writer_or_a_delete_while_open()
    {
        string path = Path.Combine(_folder, "held.csv");
        File.WriteAllText(path, Csv);
        DocumentFileResult resolved = DocumentDataFiles.Resolve(_folder, "held.csv");
        Assert.True(resolved.IsServed);
        // The preview's own handle shares writing and deleting: an agent's rewrite and atomic replace still succeed.
        using var preview = new FileStream(resolved.Path!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        File.WriteAllText(path, "x,y\n");
        File.Delete(path);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task Decodes_by_byte_order_mark_else_utf8()
    {
        File.WriteAllBytes(Path.Combine(_folder, "bom8.csv"), [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes("é,1\n")]);
        File.WriteAllBytes(Path.Combine(_folder, "bom16.csv"), [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("é,1\n")]);
        File.WriteAllBytes(Path.Combine(_folder, "plain.csv"), Encoding.UTF8.GetBytes("é,1\n"));
        File.WriteAllBytes(Path.Combine(_folder, "broken.csv"), [0x61, 0xFF, 0x62]);
        Assert.Equal("é,1\n", (await ReadAsync("bom8.csv")).Text);
        Assert.Equal("é,1\n", (await ReadAsync("bom16.csv")).Text);
        Assert.Equal("é,1\n", (await ReadAsync("plain.csv")).Text);
        Assert.Equal("a\uFFFDb", (await ReadAsync("broken.csv")).Text);
    }

    [Fact]
    public async Task Refuses_files_behind_a_junction()
    {
        // A directory junction needs no privilege (unlike a symbolic link), so this check always runs.
        string junction = Path.Combine(_folder, "link");
        using (var mklink = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", junction, _root])
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!)
        {
            await mklink.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.Equal(0, mklink.ExitCode);
        }

        try
        {
            Assert.True(File.Exists(Path.Combine(junction, "secret.csv")));
            DataReadResult result = await ReadAsync("link/secret.csv");
            Assert.False(result.IsRead);
            Assert.Contains("junction", result.Reason, StringComparison.Ordinal);
            Assert.Null(DocumentDataFiles.Resolve(_folder, "link/secret.csv").WatchPath);

            // A missing file behind it: its place outside the folder must not be followed (ADR 0310 addendum).
            DocumentFileResult missing = DocumentDataFiles.Resolve(_folder, "link/none.csv");
            Assert.Equal(DocumentFileProblem.NotFound, missing.Problem);
            Assert.Null(missing.WatchPath);
            Assert.Null(DocumentDataFiles.Resolve(_folder, "link/none/none.csv").WatchPath);
        }
        finally
        {
            Directory.Delete(junction); // removes the junction only, not its target
        }
    }

    [Theory]
    [InlineData("none.csv")]
    [InlineData("data/none.json")]
    [InlineData("later/none.json")] // the folder does not exist either
    public void A_missing_file_that_would_be_read_has_a_path_to_follow(string path)
    {
        DocumentFileResult result = DocumentDataFiles.Resolve(_folder, path);
        Assert.Equal(DocumentFileProblem.NotFound, result.Problem);
        Assert.False(result.IsServed);
        Assert.Equal(Path.Combine(_folder, path.Replace('/', Path.DirectorySeparatorChar)), result.WatchPath, ignoreCase: true);
    }

    [Fact]
    public void A_file_over_the_cap_has_a_path_to_follow()
    {
        using (FileStream big = File.Create(Path.Combine(_folder, "big.csv")))
        {
            big.SetLength(DocumentDataFiles.MaxFileBytes + 1);
        }

        DocumentFileResult result = DocumentDataFiles.Resolve(_folder, "big.csv");
        Assert.Equal(DocumentFileProblem.TooLarge, result.Problem);
        Assert.Equal(Path.Combine(_folder, "big.csv"), result.WatchPath, ignoreCase: true);
    }

    [Theory]
    [InlineData("../secret.csv")]
    [InlineData("../none.csv")]
    [InlineData("..%2fnone.csv")]
    [InlineData("none.txt")]
    [InlineData("none.csv:stream.csv")]
    [InlineData("CON.csv")]
    [InlineData("/none.csv")]
    [InlineData("C:/none.csv")]
    public void A_path_that_a_rule_refuses_has_none(string path) => Assert.Null(DocumentDataFiles.Resolve(_folder, path).WatchPath);

    [Fact]
    public void Refuses_a_folder_that_cannot_be_read()
    {
        Assert.False(DocumentDataFiles.Resolve("relative", "data.csv").IsServed);
    }

    [Fact]
    public void The_extensions_are_the_data_ones()
    {
        Assert.Equal(new[] { ".csv", ".geojson", ".json", ".topojson", ".tsv" }, DocumentDataFiles.Extensions.Order(StringComparer.Ordinal));
    }
}
