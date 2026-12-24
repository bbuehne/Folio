using Folio.Core.Paths;
using Folio.Core.Tests.Documents;
using Folio.Core.Workspace;
using Xunit;

namespace Folio.Core.Tests.Workspace;

public sealed class WorkspaceFileEnumeratorTests
{
    private static void Write(string root, string relative, string content = "x")
    {
        string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private static List<string> List(string root, WorkspaceEnumerationOptions? options = null, WorkspaceEnumerationStats? stats = null, IWorkspaceFileSystem? fs = null) =>
        [.. new WorkspaceFileEnumerator(fs).Enumerate(root, options, stats).Select(f => f.RelativePath)];

    [Fact]
    public void DefaultSkips_LeaveOutNodeModulesGitBinObj_AtAnyDepth_WithoutListingThem()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "readme.md");
        Write(temp.Path, "node_modules/pkg/index.js");
        Write(temp.Path, ".git/HEAD");
        Write(temp.Path, "src/app/bin/Debug/app.dll");
        Write(temp.Path, "src/app/OBJ/x.cs");
        Write(temp.Path, "src/app/program.cs");
        Write(temp.Path, "binary-notes.md");
        var fs = new CountingFileSystem();
        var stats = new WorkspaceEnumerationStats();

        List<string> files = List(temp.Path, stats: stats, fs: fs);

        Assert.Equal(["binary-notes.md", "readme.md", "src/app/program.cs"], files);
        Assert.Empty(fs.Touched("node_modules"));
        Assert.DoesNotContain(fs.Listed, p => p.Contains(".git", StringComparison.Ordinal));
        Assert.All(fs.Touched(".git"), p => Assert.EndsWith(Path.Combine(".git", "info", "exclude"), p)); // the only read there
        Assert.Empty(fs.Touched("bin"));
        Assert.Empty(fs.Touched("OBJ"));
        Assert.Equal(4, stats.ExcludedDirectories);
        Assert.Equal(3, stats.FilesReturned);
    }

    [Fact]
    public void ExcludedDirectoryNames_CanBeReplaced()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "node_modules/a.js");
        Write(temp.Path, "drafts/b.md");

        List<string> files = List(temp.Path, new WorkspaceEnumerationOptions { ExcludedDirectoryNames = ["drafts"] });

        Assert.Equal(["node_modules/a.js"], files);
    }

    [Theory]
    [InlineData("Priv\u00e9", "prive\u0301")]
    [InlineData("Prive\u0301", "priv\u00e9")]
    public void A_skipped_folder_with_accents_is_skipped_however_the_disk_spells_it(string setting, string onDisk)
    {
        Assert.SkipUnless(PathIdentity.PlatformCase == PathCase.InsensitiveAnyForm, "Elsewhere the two spellings are two names.");
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md");
        Write(temp.Path, onDisk + "/b.md");
        var lister = new WorkspaceTreeLister(temp.Path);

        Assert.Equal(["a.md"], List(temp.Path, new WorkspaceEnumerationOptions { ExcludedDirectoryNames = [setting] }));
        Assert.Equal(
            ["a.md"],
            lister.List(temp.Path, new WorkspaceTreeOptions { ShowIgnored = false, ExcludedDirectoryNames = [setting] }, TestContext.Current.CancellationToken).Select(e => e.Name));
    }

    [Fact]
    public void Gitignore_NestedFilesNegationAndDirectoryPatterns_AreHonoured_AndIgnoredFoldersAreNotListed()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(Path.Combine(temp.Path, ".git"));
        Write(temp.Path, ".gitignore", "*.log\n/dist/\ncache/\n!keep.log\n");
        Write(temp.Path, "a.log");
        Write(temp.Path, "keep.log");
        Write(temp.Path, "dist/out.md");
        Write(temp.Path, "docs/dist/kept.md");
        Write(temp.Path, "docs/cache/gone.md");
        Write(temp.Path, "docs/.gitignore", "*.md\n!index.md\n");
        Write(temp.Path, "docs/index.md");
        Write(temp.Path, "docs/other.md");
        Write(temp.Path, "docs/sub/deep.md");
        Write(temp.Path, "docs/sub/deep.txt");
        Write(temp.Path, "notes.md");
        var fs = new CountingFileSystem();
        var stats = new WorkspaceEnumerationStats();

        List<string> files = List(temp.Path, stats: stats, fs: fs);

        Assert.Equal([".gitignore", "keep.log", "notes.md", "docs/.gitignore", "docs/index.md", "docs/sub/deep.txt"], files);
        Assert.Empty(fs.Touched("cache"));
        Assert.DoesNotContain(fs.Listed, p => p.EndsWith(Path.DirectorySeparatorChar + "dist", StringComparison.Ordinal) && !p.Contains("docs", StringComparison.Ordinal));
        // "/dist/" is anchored at the root, so docs/dist is listed (its kept.md is then ignored by docs/.gitignore "*.md").
        Assert.Contains(fs.Listed, p => p.EndsWith(Path.Combine("docs", "dist"), StringComparison.Ordinal));
        Assert.Equal(2, stats.IgnoredDirectories); // dist, docs/cache
        Assert.Equal(4, stats.IgnoredFiles); // a.log, docs/other.md, docs/dist/kept.md, docs/sub/deep.md

    }

    [Fact]
    public void UseIgnoreFiles_False_ReadsNoIgnoreFile()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, ".gitignore", "*.md\n");
        Write(temp.Path, "a.md");
        var fs = new CountingFileSystem();

        List<string> files = List(temp.Path, new WorkspaceEnumerationOptions { UseIgnoreFiles = false }, fs: fs);

        Assert.Equal([".gitignore", "a.md"], files);
        Assert.Empty(fs.Read);
    }

    [Fact]
    public void WorkspaceInsideARepository_UsesParentGitignoresAndInfoExclude()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(Path.Combine(temp.Path, ".git", "info"));
        File.WriteAllText(Path.Combine(temp.Path, ".git", "info", "exclude"), "*.secret\n");
        Write(temp.Path, ".gitignore", "*.tmp\n/docs/private/\n");
        Write(temp.Path, "docs/.gitignore", "!keep.tmp\n");
        Write(temp.Path, "docs/a.md");
        Write(temp.Path, "docs/b.tmp");
        Write(temp.Path, "docs/keep.tmp");
        Write(temp.Path, "docs/c.secret");
        Write(temp.Path, "docs/private/p.md");

        List<string> files = List(Path.Combine(temp.Path, "docs"));

        Assert.Equal([".gitignore", "a.md", "keep.tmp"], files);
    }

    [Fact]
    public void OpeningAnIgnoredFolder_DropsTheParentRules()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(Path.Combine(temp.Path, ".git"));
        Write(temp.Path, ".gitignore", "build/\n*.md\n");
        Write(temp.Path, "build/report.md");

        List<string> files = List(Path.Combine(temp.Path, "build"));

        Assert.Equal(["report.md"], files);
    }

    [Fact]
    public void IncludeAndExcludeGlobs_FilterFiles_AndExcludePrunesFolders()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md");
        Write(temp.Path, "b.txt");
        Write(temp.Path, "docs/c.md");
        Write(temp.Path, "docs/drafts/d.md");
        Write(temp.Path, "src/e.cs");
        var fs = new CountingFileSystem();

        List<string> files = List(
            temp.Path,
            new WorkspaceEnumerationOptions { Include = PathGlobSet.Parse("*.md, src"), Exclude = PathGlobSet.Parse("drafts") },
            fs: fs);

        Assert.Equal(["a.md", "docs/c.md", "src/e.cs"], files);
        Assert.Empty(fs.Touched("drafts"));
    }

    [Fact]
    public void Cancellation_StopsTheEnumeration()
    {
        using var temp = new TempDirectory();
        for (int i = 0; i < 5; i++)
        {
            Write(temp.Path, $"d{i}/f.md");
        }

        using var cts = new CancellationTokenSource();
        var files = new List<string>();
        Assert.Throws<OperationCanceledException>(() =>
        {
            foreach (WorkspaceFile file in new WorkspaceFileEnumerator().Enumerate(temp.Path, cancellationToken: cts.Token))
            {
                files.Add(file.RelativePath);
                cts.Cancel();
            }
        });

        Assert.Single(files);
    }

    [Fact]
    public void MissingRoot_Throws()
    {
        using var temp = new TempDirectory();

        Assert.Throws<DirectoryNotFoundException>(() => List(Path.Combine(temp.Path, "missing")));
    }

    [Fact]
    public void FolderJunctions_AreNotFollowed()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "real/a.md");
        string link = Path.Combine(temp.Path, "loop");
        FolderLink.Create(link, temp.Path);

        var stats = new WorkspaceEnumerationStats();
        try
        {
            Assert.Equal(["real/a.md"], List(temp.Path, stats: stats));
            Assert.Equal(1, stats.SkippedLinks);
        }
        finally
        {
            Directory.Delete(link); // removes the link only
        }
    }
}
