using System.Text;
using Folio.Core.History;
using Folio.Core.Paths;
using Folio.Core.Recent;
using Folio.Core.Tests.Watching;
using Folio.Core.Watching;
using Folio.Core.Workspace;
using Xunit;

namespace Folio.Core.Tests.Paths;

/// <summary>
/// An accented letter written as one character (NFC) or as a letter and its accent (NFD): one file on a Mac, two on Windows
/// (folio-kgc.3). The rule is given by argument, so both are tested on every platform.
/// </summary>
public sealed class PathFormTests
{
    private const string Composed = "/work/caf\u00E9/r\u00E9sum\u00E9.md";
    private const string Decomposed = "/work/cafe\u0301/re\u0301sume\u0301.md";

    private static bool OnAMac => OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst();

    [Fact]
    public void AnyForm_BothSpellings_AreOnePath()
    {
        const PathCase rule = PathCase.InsensitiveAnyForm;
        Assert.True(PathIdentity.Equals(Composed, Decomposed, rule));
        Assert.True(PathIdentity.Equals(Composed.ToUpperInvariant(), Decomposed, rule));
        Assert.False(PathIdentity.Equals(Composed, "/work/cafe/resume.md", rule)); // without the accents it is another name
        Assert.False(PathIdentity.Equals(Composed, null, rule));
        Assert.True(PathIdentity.Equals(null, null, rule));
        Assert.Equal(PathIdentity.CaseKey(Composed, rule), PathIdentity.CaseKey(Decomposed.ToUpperInvariant(), rule), StringComparer.Ordinal);

        StringComparer comparer = PathIdentity.ComparerFor(rule);
        Assert.Equal(comparer.GetHashCode(Composed), comparer.GetHashCode(Decomposed.ToUpperInvariant()));
        Assert.Equal(0, comparer.Compare(Composed, Decomposed));
        Assert.Equal(Composed, Assert.Single(new HashSet<string>(comparer) { Composed, Decomposed }));
    }

    [Theory]
    [InlineData(PathCase.Insensitive)]
    [InlineData(PathCase.Sensitive)]
    public void OtherRules_KeepTheTwoSpellingsApart(PathCase rule)
    {
        Assert.False(PathIdentity.Equals(Composed, Decomposed, rule));
        Assert.NotEqual(PathIdentity.CaseKey(Composed, rule), PathIdentity.CaseKey(Decomposed, rule));
        Assert.Null(PathIdentity.Below(Decomposed, "/work/caf\u00E9", rule, '/'));
    }

    [Theory]
    [InlineData("C:\\Docs\\\u00C4nderung \u00E9.md", "a05a039724fdd90f914115e58ecd335f90e02d92b77d1b6f6da64882c236c6e6")]
    [InlineData("C:\\Docs\\A\u0308nderung e\u0301.md", "d9798fb11ff45e0d2d9e4d52bd75ba8449c230c231a01c020e335448db1d0146")]
    public void KeysStoredOnWindows_AreUnchanged(string path, string storedKey)
    {
        // History and comment files are named by this hash: another key would lose them.
        Assert.Equal(storedKey, ContentHashOf(PathIdentity.CaseKey(path, PathCase.Insensitive)));
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(storedKey, HistoryStore.FileKey(path));
        }
    }

    [Fact]
    public void TextThatIsNotUnicode_IsComparedAsItIs()
    {
        const string broken = "/work/\uD800\u00E9.md";
        Assert.True(PathIdentity.Equals(broken, broken.ToUpperInvariant(), PathCase.InsensitiveAnyForm));
        Assert.False(PathIdentity.Equals(broken, "/work/\uD800e\u0301.md", PathCase.InsensitiveAnyForm));
    }

    [Theory]
    [InlineData("/work/caf\u00E9", "re\u0301sume\u0301.md")]
    [InlineData("/WORK/CAFE\u0301/", "re\u0301sume\u0301.md")]
    [InlineData("/work", "cafe\u0301/re\u0301sume\u0301.md")]
    [InlineData("/", "work/cafe\u0301/re\u0301sume\u0301.md")]
    [InlineData("/work/caf", null)]
    [InlineData("/work/cafe", null)]
    [InlineData("/work/caf\u00E9/x", null)]
    [InlineData("/work/caf\u00E9/r\u00E9sum\u00E9.md", null)] // the path itself is not below itself
    [InlineData("/work/caf\u00E9/r\u00E9sum\u00E9.md/x", null)]
    public void Below_AnyForm_GivesTheRestAsThePathSpellsIt(string folder, string? rest) =>
        Assert.Equal(rest, PathIdentity.Below(Decomposed, folder, PathCase.InsensitiveAnyForm, '/'));

    [Theory]
    [InlineData(@"C:\Docs\a.md", @"c:\docs", "a.md")]
    [InlineData(@"C:\Docs\a.md", @"C:\", @"Docs\a.md")]
    [InlineData(@"C:\Docs2\a.md", @"C:\Docs", null)]
    [InlineData(@"C:\", @"C:\", null)]
    [InlineData(@"C:\Docs", @"C:\Docs", null)]
    [InlineData(@"C:\Do", @"C:\Docs", null)]
    public void Below_Windows(string path, string folder, string? rest) =>
        Assert.Equal(rest, PathIdentity.Below(path, folder, PathCase.Insensitive, '\\'));

    [Fact]
    public void ChangeMonitor_AnyForm_KeysBothSpellingsAsOneFile()
    {
        var fs = new FakeFileSystem(PathIdentity.ComparerFor(PathCase.InsensitiveAnyForm));
        fs.AddDirectory(EngineHarness.Dir);
        using var h = new EngineHarness(new FileChangeMonitorOptions { PathCase = PathCase.InsensitiveAnyForm }, fs);
        string composed = EngineHarness.P("caf\u00E9.md");
        string decomposed = EngineHarness.P("cafe\u0301.md");
        fs.Write(composed, "one");
        h.Engine.AddFile(composed, EngineHarness.Hash("one"));
        h.Engine.AddFile(decomposed, EngineHarness.Hash("one"));
        h.Pump();
        h.Events.Clear();

        h.Engine.RemoveFile(composed);
        fs.Write(composed, "two");
        h.Watchers.Changed(decomposed);
        h.RunMs(100);
        Assert.Single(h.FileChanges);
    }

    [Fact]
    public void WorkspaceTree_AnyForm_FindsAPathInTheOtherSpellingOfItsRoot()
    {
        string root = OperatingSystem.IsWindows() ? "C:\\Work\\caf\u00E9" : "/Work/caf\u00E9";
        string path = Path.Combine(root.Normalize(NormalizationForm.FormD), "docs", "a.md");
        Assert.Equal("docs/a.md", new WorkspaceTreeLister(root, pathCase: PathCase.InsensitiveAnyForm).RelativeOf(path));
        Assert.Null(new WorkspaceTreeLister(root, pathCase: PathCase.Insensitive).RelativeOf(path));
    }

    [Fact]
    public void OnAMac_TheDiskAgrees_AndEachPlaceTreatsThemAsOneFile()
    {
        Assert.SkipUnless(OnAMac, "Only APFS finds a file by either spelling.");
        string temp = Directory.CreateTempSubdirectory("folio-form-").FullName;
        try
        {
            string folder = Path.Combine(temp, "cafe\u0301");
            Directory.CreateDirectory(folder);
            string stored = Path.Combine(folder, "re\u0301sume\u0301.md");
            File.WriteAllText(stored, "text");
            string typed = stored.Normalize(NormalizationForm.FormC);
            Assert.NotEqual(stored, typed);
            Assert.True(File.Exists(typed));

            Assert.True(PathIdentity.Equals(stored, typed));
            Assert.Equal(HistoryStore.FileKey(stored), HistoryStore.FileKey(typed));
            Assert.Equal(typed, RecentPath.Normalize(typed), StringComparer.Ordinal); // the spelling itself is kept
            Assert.True(WorkspaceFileOperations.IsSameOrUnder(typed, folder));
            Assert.Equal(Path.Combine(temp, "new", Path.GetFileName(typed)), WorkspaceFileOperations.MapMovedPath(typed, folder, Path.Combine(temp, "new")));
            Assert.EndsWith("/cafe\u0301/re\u0301sume\u0301.md", ProjectIdentity.WithDiskCase(typed), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    private static string ContentHashOf(string text) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
