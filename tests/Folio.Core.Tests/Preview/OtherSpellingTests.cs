using System.Runtime.InteropServices;
using System.Text;
using Folio.Core.Preview;
using Xunit;

namespace Folio.Core.Tests.Preview;

/// <summary>
/// The document-folder resolvers serve a file only under the name it has on disk (folio-yzu.5, ADR 0233 and 0401 addenda):
/// other spellings that Windows treats as the same file are refused, for the HTML view, Markdown images, data files and export.
/// </summary>
public sealed class OtherSpellingTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "folio-spelling-tests", Guid.NewGuid().ToString("N"));
    private readonly string _imageHost;
    private readonly string _pageHost;

    public OtherSpellingTests()
    {
        foreach (string directory in new[] { ".hidden-folder", "a long folder name" })
        {
            Directory.CreateDirectory(Path.Combine(_folder, directory));
            foreach (string name in new[] { "p.png", "d.csv", "a long file name.png", "a long file name.csv" })
            {
                File.WriteAllText(Path.Combine(_folder, directory, name), "x");
            }
        }

        _imageHost = DocumentFolderHost.HostFor(_folder)!;
        _pageHost = UserContentHost.HostFor(_folder)!;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private DocumentFileResult Page(string path) => UserContentFiles.Resolve(_folder, _pageHost, $"https://{_pageHost}/{path}");

    private DocumentFileResult Image(string path) => DocumentFolderFiles.Resolve(_folder, _imageHost, $"https://{_imageHost}/{path}");

    private DocumentFileResult Data(string path) => DocumentDataFiles.Resolve(_folder, path);

    /// <summary>The 8.3 name of one entry; the test is skipped on a volume that makes none (the seam tests below cover the rule there).</summary>
    private string ShortNameOf(params string[] parts)
    {
        string path = Path.Combine([_folder, .. parts]);
        var buffer = new StringBuilder(1024);
        Assert.SkipUnless(OperatingSystem.IsWindows() && GetShortPathName(path, buffer, buffer.Capacity) is > 0, "No short names on this system.");
        string name = Path.GetFileName(buffer.ToString());
        Assert.SkipWhen(string.Equals(name, parts[^1], StringComparison.OrdinalIgnoreCase), "This volume makes no short names.");
        return name;
    }

    [Fact]
    public void A_short_name_of_a_folder_is_refused_by_every_resolver()
    {
        foreach (string folder in new[] { ".hidden-folder", "a long folder name" })
        {
            string name = ShortNameOf(folder);
            Assert.DoesNotContain('.', name);
            Assert.False(Page($"{name}/p.png").IsServed);
            Assert.False(Page($"{name.Replace("~", "%7E", StringComparison.Ordinal)}/p.png").IsServed);
            Assert.False(Page($"{name.ToLowerInvariant()}/p.png").IsServed);
            Assert.False(Image($"{name}/p.png").IsServed);
            Assert.False(Data($"{name}/d.csv").IsServed);
        }
    }

    [Fact]
    public void A_short_name_of_a_file_is_refused_by_every_resolver()
    {
        string png = ShortNameOf("a long folder name", "a long file name.png");
        string csv = ShortNameOf("a long folder name", "a long file name.csv");
        Assert.False(Page($"a%20long%20folder%20name/{png}").IsServed);
        Assert.False(Image($"a%20long%20folder%20name/{png}").IsServed);
        Assert.False(Data($"a%20long%20folder%20name/{csv}").IsServed);
    }

    [Fact]
    public void The_name_on_disk_is_served_in_any_case_and_a_tilde_in_a_real_name_is_fine()
    {
        Assert.True(Page("a%20long%20folder%20name/p.png").IsServed);
        Assert.True(Page("A%20LONG%20Folder%20name/P.PNG").IsServed);
        Assert.True(Image("A%20LONG%20Folder%20name/P.PNG").IsServed);
        Assert.True(Data("A%20LONG%20Folder%20name/D.CSV").IsServed);
        File.WriteAllText(Path.Combine(_folder, "REPORT~1.png"), "x");
        File.WriteAllText(Path.Combine(_folder, "notes~2026.png"), "x");
        Assert.True(Page("REPORT~1.png").IsServed);
        Assert.True(Image("notes~2026.png").IsServed);
    }

    [Theory]
    [InlineData(".hidden-folder/p.png")]
    [InlineData("%2ehidden-folder/p.png")]
    [InlineData(".HIDDEN-FOLDER/p.png")]
    [InlineData(".hidden-folder./p.png")]
    [InlineData(".hidden-folder%20/p.png")]
    [InlineData("a%20long%20folder%20name./p.png")]
    [InlineData("a%20long%20folder%20name%20/p.png")]
    [InlineData("a%20long%20folder%20name/p.png.")]
    [InlineData("a%20long%20folder%20name/p.png%20")]
    [InlineData("a%20long%20folder%20name/p.png::$DATA")]
    [InlineData("a%20long%20folder%20name::$INDEX_ALLOCATION/p.png")]
    [InlineData("a%20long%20folder%20name:$I30:$INDEX_ALLOCATION/p.png")]
    [InlineData("a%20long%20folder%20name/p.png%3astream")]
    [InlineData("%5c%5c%3f%5cC%3a/p.png")]
    [InlineData("%3f/C:/p.png")]
    [InlineData("%3f%3f/p.png")]
    [InlineData("a%20long%20folder%20name//p.png")]
    [InlineData("NUL.png")]
    [InlineData("COM1.png")]
    [InlineData("com%C2%B9.png")]
    [InlineData("LPT%C2%B2")]
    [InlineData("a%20long%20folder%20name/lpt%C2%B3.png")]
    [InlineData("p%2a.png")]
    public void Other_spellings_windows_accepts_are_refused(string path)
    {
        Assert.False(Page(path).IsServed);
        if (!path.StartsWith('.') && !path.StartsWith("%2e", StringComparison.Ordinal))
        {
            Assert.False(Image(path).IsServed);
        }
    }

    [Theory]
    [InlineData("a long folder name", true)] // what a volume without short names answers
    [InlineData("A Long Folder Name", true)]
    [InlineData(".hidden-folder", false)]
    [InlineData("another name", false)]
    [InlineData(null, false)] // the name could not be read
    public void Only_a_segment_that_is_the_name_on_disk_is_served(string? onDisk, bool served)
    {
        string root = DocumentFolderHost.Normalize(_folder)!;
        DocumentFileResult result = DocumentFolderFiles.ResolveEncodedPath(
            root, "a%20long%20folder%20name/p.png", new Dictionary<string, string> { [".png"] = "image/png" }, 1000, "type",
            path => path.EndsWith("p.png", StringComparison.Ordinal) ? "p.png" : onDisk);
        Assert.Equal(served, result.IsServed);
    }

#pragma warning disable SYSLIB1054 // a test helper; no source generator needed
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetShortPathNameW")]
    private static extern int GetShortPathName(string longPath, StringBuilder shortPath, int size);
#pragma warning restore SYSLIB1054
}
