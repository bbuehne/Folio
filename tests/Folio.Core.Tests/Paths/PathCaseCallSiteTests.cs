using Folio.Core.Paths;
using Folio.Core.Recent;
using Folio.Core.Tests.Watching;
using Folio.Core.Watching;
using Folio.Core.Workspace;
using Xunit;

namespace Folio.Core.Tests.Paths;

/// <summary>
/// Path identity with another platform's case rule at real call sites (folio-ltg.4, ADR 0842 addendum): each site takes the rule
/// from its options or constructor, so a case-sensitive platform (Linux, a case-sensitive macOS volume) keeps two paths that differ
/// only in case apart, while Windows keeps treating them as one.
/// </summary>
public sealed class PathCaseCallSiteTests
{
    [Fact]
    public void CaseKey_FoldsCaseOnlyWhenCaseDoesNotMatter()
    {
        Assert.Equal(@"C:\DOCS\ÄNDERUNG.MD", PathIdentity.CaseKey(@"C:\Docs\änderung.md", PathCase.Insensitive));
        Assert.Equal("/home/me/Notes.md", PathIdentity.CaseKey("/home/me/Notes.md", PathCase.Sensitive));
        Assert.Throws<ArgumentNullException>(() => PathIdentity.CaseKey(null!, PathCase.Insensitive));
    }

    [Fact]
    public void CaseKey_OnWindows_IsTheUpperCaseKeyFolioAlreadyStored()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The stored keys (history, pipe name, preview hosts) were made on Windows.");
        const string path = @"C:\Users\me\Docs\Plan.md";
        Assert.Equal(path.ToUpperInvariant(), PathIdentity.CaseKey(path));
    }

    [Theory]
    [InlineData(@"c:\docs\A.MD", @"c:\docs\A.MD", @"C:\docs\A.MD")] // only the project spelling upper-cases the drive letter
    [InlineData(@"\\.\C:\Docs\a.md", @"\\.\C:\Docs\a.md", @"C:\Docs\a.md")] // only the project spelling drops \\.\
    [InlineData(@"\\?\C:\Docs\", @"C:\Docs", @"C:\Docs")]
    [InlineData(@"\\?\UNC\srv\share\a.md", @"\\srv\share\a.md", @"\\srv\share\a.md")]
    [InlineData("C:/Docs/sub/../a.md", @"C:\Docs\a.md", @"C:\Docs\a.md")]
    public void OneNormalizer_KeepsBothStoredSpellings(string input, string recent, string project)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows path spellings.");
        Assert.Equal(recent, RecentPath.Normalize(input));
        Assert.Equal(project, ProjectIdentity.Normalize(input));
        Assert.Equal(recent, PathNormalization.Normalize(input, PathSpelling.Recent));
        Assert.Equal(project, PathNormalization.Normalize(input, PathSpelling.Project));
    }

    [Fact]
    public void ChangeMonitor_CaseSensitive_WatchesTwoFilesThatDifferOnlyInCase()
    {
        var fs = new FakeFileSystem(StringComparer.Ordinal);
        fs.AddDirectory(EngineHarness.Dir);
        using var h = new EngineHarness(new FileChangeMonitorOptions { PathCase = PathCase.Sensitive }, fs);
        string lower = EngineHarness.P("notes.md");
        string upper = EngineHarness.P("NOTES.md");
        fs.Write(lower, "lower");
        fs.Write(upper, "upper");
        h.Engine.AddFile(lower, EngineHarness.Hash("lower"));
        h.Engine.AddFile(upper, EngineHarness.Hash("upper"));
        h.Pump();
        h.Events.Clear();

        // A change to one is that file's alone: the other is a different file with its own key.
        fs.Write(upper, "upper 2");
        h.Watchers.Changed(upper);
        h.RunMs(100);
        FileChange change = Assert.Single(h.FileChanges);
        Assert.Equal(upper, change.Path, StringComparer.Ordinal);
        Assert.Equal(EngineHarness.Hash("upper 2"), change.Content!.Sha256);

        // Unwatching one leaves the other watched.
        h.Events.Clear();
        h.Engine.RemoveFile(upper);
        fs.Write(lower, "lower 2");
        h.Watchers.Changed(lower);
        h.RunMs(100);
        FileChange other = Assert.Single(h.FileChanges);
        Assert.Equal(lower, other.Path, StringComparer.Ordinal);
    }

    [Fact]
    public void ChangeMonitor_PlatformDefault_OnWindows_KeysBothSpellingsAsOneFile()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows folds case.");
        Assert.Equal(PathCase.Insensitive, new FileChangeMonitorOptions().PathCase);
        using var h = new EngineHarness();
        string lower = h.OpenWatched("notes.md", "one");
        h.Engine.AddFile(EngineHarness.P("NOTES.md"), EngineHarness.Hash("one"));
        h.Pump();
        h.Events.Clear();

        // Both spellings are one entry with two users: removing the first spelling leaves the file watched.
        h.Engine.RemoveFile(lower);
        h.Fs.Write(lower, "two");
        h.Watchers.Changed(lower);
        h.RunMs(100);
        Assert.Single(h.FileChanges);
    }

    [Fact]
    public void WorkspaceTree_CaseSensitive_PathOutsideTheRootByCaseIsNotInside()
    {
        string root = OperatingSystem.IsWindows() ? @"C:\Work\Repo" : "/work/Repo";
        string sameCase = Path.Combine(root, "docs", "a.md");
        string otherCase = Path.Combine(root.ToLowerInvariant(), "docs", "a.md");

        var sensitive = new WorkspaceTreeLister(root, pathCase: PathCase.Sensitive);
        Assert.Equal("docs/a.md", sensitive.RelativeOf(sameCase));
        Assert.Null(sensitive.RelativeOf(otherCase));
        Assert.Null(sensitive.RelativeOf(root.ToLowerInvariant()));

        var insensitive = new WorkspaceTreeLister(root, pathCase: PathCase.Insensitive);
        Assert.Equal("docs/a.md", insensitive.RelativeOf(otherCase));
        Assert.Equal(string.Empty, insensitive.RelativeOf(root.ToLowerInvariant()));
    }
}
