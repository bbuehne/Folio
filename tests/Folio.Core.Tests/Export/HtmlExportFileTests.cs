using System.Runtime.InteropServices;
using System.Text;
using Folio.Core.Export;
using Xunit;

namespace Folio.Core.Tests.Export;

/// <summary>
/// Writing the exported file (folio-u6y.2, ADR 0600): UTF-8 without BOM, atomic replace of an existing file, no temp file
/// left, and never over the source document (by name, by case, or through a hard link).
/// </summary>
public sealed class HtmlExportFileTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "folio-export-file-tests", Guid.NewGuid().ToString("N"));

    public HtmlExportFileTests() => Directory.CreateDirectory(_root);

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
    public void Writes_utf8_without_bom_and_leaves_no_temp_file()
    {
        string path = Path.Combine(_root, "out.html");
        const string html = "<!DOCTYPE html><title>Ünïcödé ✓ 𝛑</title>";

        HtmlExportFile.Write(path, html, sourcePath: null);

        byte[] bytes = File.ReadAllBytes(path);
        Assert.Equal(Encoding.UTF8.GetBytes(html), bytes);
        Assert.NotEqual(0xEF, bytes[0]);
        Assert.Equal(["out.html"], Directory.GetFiles(_root).Select(Path.GetFileName));
    }

    [Fact]
    public void Replaces_an_existing_file_whole()
    {
        string path = Path.Combine(_root, "out.html");
        File.WriteAllText(path, new string('x', 100_000));

        HtmlExportFile.Write(path, "<p>new</p>", sourcePath: null);

        Assert.Equal("<p>new</p>", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(_root));
    }

    [Fact]
    public void Refuses_to_write_over_the_source_document_by_any_spelling()
    {
        string source = Path.Combine(_root, "Notes.md");
        File.WriteAllText(source, "# keep me\r\n");

        Assert.Throws<ArgumentException>(() => HtmlExportFile.Write(source, "<p>x</p>", source));
        Assert.Throws<ArgumentException>(() => HtmlExportFile.Write(Path.Combine(_root, "NOTES.MD"), "<p>x</p>", source));
        Assert.Throws<ArgumentException>(() => HtmlExportFile.Write(Path.Combine(_root, "sub", "..", "Notes.md"), "<p>x</p>", source));

        Assert.Equal("# keep me\r\n", File.ReadAllText(source));
    }

    [Fact]
    public void Refuses_a_hard_link_to_the_source_document()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Hard links are created with the Windows API here.");
        string source = Path.Combine(_root, "doc.md");
        string link = Path.Combine(_root, "doc-link.html");
        File.WriteAllText(source, "# keep me\n");
        Assert.True(CreateHardLink(link, source, IntPtr.Zero), "CreateHardLink failed");

        Assert.Throws<ArgumentException>(() => HtmlExportFile.Write(link, "<p>x</p>", source));
        Assert.Equal("# keep me\n", File.ReadAllText(source));
    }

    [Fact]
    public void Refuses_a_relative_path_and_a_missing_folder()
    {
        Assert.Throws<ArgumentException>(() => HtmlExportFile.Write("out.html", "<p>x</p>", null));
        Assert.Throws<DirectoryNotFoundException>(() => HtmlExportFile.Write(Path.Combine(_root, "missing", "out.html"), "<p>x</p>", null));
    }

    [Fact]
    public void A_failed_write_leaves_the_existing_file_unchanged()
    {
        string path = Path.Combine(_root, "locked.html");
        File.WriteAllText(path, "old");
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(() => HtmlExportFile.Write(path, "new", null));
        }

        Assert.Equal("old", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(_root));
    }

    /// <summary>
    /// folio-2jq: an antivirus or indexer that opens a just-written file without sharing delete makes File.Replace fail for a
    /// moment. The export waits that out instead of failing the user's export. Deterministic: the "scanner" handle is open for
    /// the first attempt and closed in the pause before the second.
    /// </summary>
    [Fact]
    public void A_momentary_lock_on_the_existing_file_is_waited_out()
    {
        string path = Path.Combine(_root, "out.html");
        File.WriteAllText(path, "old");
        var scanner = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); // no FileShare.Delete
        var pauses = new List<TimeSpan>();

        try
        {
            HtmlExportFile.Write(path, "<p>new</p>", sourcePath: null, transientPause: pause =>
            {
                pauses.Add(pause);
                scanner.Dispose();
            });
        }
        finally
        {
            scanner.Dispose();
        }

        Assert.Equal([TimeSpan.FromMilliseconds(50)], pauses);
        Assert.Equal("<p>new</p>", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(_root));
    }

    [Fact]
    public void A_lock_that_outlasts_the_retries_fails_and_leaves_the_file_unchanged()
    {
        string path = Path.Combine(_root, "out.html");
        File.WriteAllText(path, "old");
        var pauses = new List<TimeSpan>();
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            Assert.ThrowsAny<IOException>(() => HtmlExportFile.Write(path, "<p>new</p>", sourcePath: null, transientPause: pauses.Add));
        }

        Assert.Equal([TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(100)], pauses);
        Assert.Equal("old", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(_root));
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);
}
