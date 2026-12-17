using Folio.Core.Tests.Documents;
using Folio.Core.Workspace;
using Xunit;

namespace Folio.Core.Tests.Workspace;

public sealed class WorkspaceTreeListerTests
{
    private static string Write(string root, string relative, string content = "x")
    {
        string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private static string Folder(string root, string relative)
    {
        string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(path);
        return path;
    }

    private static List<string> Names(IReadOnlyList<WorkspaceTreeEntry> entries) => [.. entries.Select(e => e.Name)];

    private static IReadOnlyList<WorkspaceTreeEntry> ListIn(WorkspaceTreeLister lister, string folder, WorkspaceTreeOptions? options = null) =>
        lister.List(folder, options, TestContext.Current.CancellationToken);

    [Fact]
    public void List_PutsFoldersFirst_ThenFiles_InCaseInsensitiveNameOrder_WithRelativePaths()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "b.md");
        Write(temp.Path, "A.txt");
        Folder(temp.Path, "zeta");
        Folder(temp.Path, "Alpha");
        Write(temp.Path, "Alpha/inner.md");
        var lister = new WorkspaceTreeLister(temp.Path);

        IReadOnlyList<WorkspaceTreeEntry> root = ListIn(lister, temp.Path);
        IReadOnlyList<WorkspaceTreeEntry> alpha = ListIn(lister, Path.Combine(temp.Path, "Alpha"));

        Assert.Equal(["Alpha", "zeta", "A.txt", "b.md"], Names(root));
        Assert.True(root[0].IsDirectory);
        Assert.False(root[3].IsDirectory);
        Assert.Equal("Alpha/inner.md", Assert.Single(alpha).RelativePath);
        Assert.Equal(Path.Combine(temp.Path, "Alpha", "inner.md"), alpha[0].FullPath);
    }

    [Fact]
    public void Hidden_DotNamesAndHiddenAttribute_AreLeftOutByDefault_AndMarkedWhenShown()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "visible.md");
        Write(temp.Path, ".env");
        Folder(temp.Path, ".claude");
        string attributeHidden = Write(temp.Path, "secret.md");
        File.SetAttributes(attributeHidden, FileAttributes.Hidden);
        var lister = new WorkspaceTreeLister(temp.Path);

        IReadOnlyList<WorkspaceTreeEntry> defaults = ListIn(lister, temp.Path);
        IReadOnlyList<WorkspaceTreeEntry> shown = ListIn(lister, temp.Path, new WorkspaceTreeOptions { ShowHidden = true });

        Assert.Equal(["visible.md"], Names(defaults));
        Assert.Equal([".claude", ".env", "secret.md", "visible.md"], Names(shown));
        Assert.All(shown.Where(e => e.Name != "visible.md"), e => Assert.True(e.IsHidden, e.Name));
        Assert.False(shown.Single(e => e.Name == "visible.md").IsHidden);
    }

    [Fact]
    public void FileFilter_LeavesOutOtherFiles_ButKeepsEveryFolder()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "notes.md");
        Write(temp.Path, "photo.png");
        Folder(temp.Path, "images");
        var lister = new WorkspaceTreeLister(temp.Path);

        IReadOnlyList<WorkspaceTreeEntry> entries = ListIn(lister, 
            temp.Path, new WorkspaceTreeOptions { FileFilter = name => name.EndsWith(".md", StringComparison.OrdinalIgnoreCase) });

        Assert.Equal(["images", "notes.md"], Names(entries));
    }

    [Fact]
    public void Ignored_GitignoreRulesAndSkippedFolders_AreMarked_InheritedBelow_AndLeftOutWhenNotShown()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, ".gitignore", "*.log\nout/\n");
        Write(temp.Path, "app.log");
        Write(temp.Path, "keep.md");
        Write(temp.Path, "out/report.md");
        Write(temp.Path, "node_modules/pkg/index.js");
        Write(temp.Path, "docs/.gitignore", "draft.md\n");
        Write(temp.Path, "docs/draft.md");
        Write(temp.Path, "docs/final.md");
        var lister = new WorkspaceTreeLister(temp.Path);

        IReadOnlyList<WorkspaceTreeEntry> root = ListIn(lister, temp.Path);
        IReadOnlyList<WorkspaceTreeEntry> inOut = ListIn(lister, Path.Combine(temp.Path, "out"));
        IReadOnlyList<WorkspaceTreeEntry> inModules = ListIn(lister, Path.Combine(temp.Path, "node_modules", "pkg"));
        IReadOnlyList<WorkspaceTreeEntry> docs = ListIn(lister, Path.Combine(temp.Path, "docs"));
        IReadOnlyList<WorkspaceTreeEntry> withoutIgnored = ListIn(lister, temp.Path, new WorkspaceTreeOptions { ShowIgnored = false });

        Assert.Equal(["docs", "node_modules", "out", "app.log", "keep.md"], Names(root));
        Assert.Equal(["node_modules", "out", "app.log"], Names([.. root.Where(e => e.IsIgnored)]));
        Assert.True(Assert.Single(inOut).IsIgnored); // inside an ignored folder
        Assert.True(Assert.Single(inModules).IsIgnored);
        Assert.Equal(["draft.md"], Names([.. docs.Where(e => e.IsIgnored)])); // nested .gitignore
        Assert.Equal(["docs", "keep.md"], Names(withoutIgnored));
    }

    [Fact]
    public void IsShown_AgreesWithWhatListingEveryFolderShows()
    {
        // The activity feed asks per path (ADR 0835); its answer must be the tree's own, folder by folder.
        using var temp = new TempDirectory();
        Write(temp.Path, ".gitignore", "*.log\nout/\n");
        Write(temp.Path, "app.log");
        Write(temp.Path, "keep.md");
        Write(temp.Path, "notes.txt");
        Write(temp.Path, "out/report.md");
        Write(temp.Path, "node_modules/pkg/index.js");
        Write(temp.Path, "docs/.gitignore", "draft.md\n");
        Write(temp.Path, "docs/draft.md");
        Write(temp.Path, "docs/final.md");
        Write(temp.Path, ".github/workflow.md");
        var lister = new WorkspaceTreeLister(temp.Path);
        WorkspaceTreeOptions[] variants =
        [
            new WorkspaceTreeOptions(),
            new WorkspaceTreeOptions { ShowIgnored = false },
            new WorkspaceTreeOptions { ShowHidden = true, ShowIgnored = false },
            new WorkspaceTreeOptions { FileFilter = name => name.EndsWith(".md", StringComparison.OrdinalIgnoreCase) },
        ];

        foreach (WorkspaceTreeOptions options in variants)
        {
            var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var folders = new Queue<string>([temp.Path]);
            while (folders.TryDequeue(out string? folder))
            {
                foreach (WorkspaceTreeEntry entry in ListIn(lister, folder, options))
                {
                    listed.Add(entry.FullPath);
                    if (entry.IsDirectory)
                    {
                        folders.Enqueue(entry.FullPath);
                    }
                }
            }

            foreach (string file in Directory.EnumerateFiles(temp.Path, "*", SearchOption.AllDirectories))
            {
                Assert.True(listed.Contains(file) == lister.IsShown(file, isDirectory: false, options), file);
            }
        }

        Assert.False(lister.IsShown(temp.Path, isDirectory: true));
        Assert.False(lister.IsShown(Path.Combine(Path.GetDirectoryName(temp.Path)!, "elsewhere.md"), isDirectory: false));
    }

    [Fact]
    public void Ignored_RulesFromARepositoryAboveTheWorkspace_Apply()
    {
        using var temp = new TempDirectory();
        Folder(temp.Path, ".git");
        Write(temp.Path, ".gitignore", "*.tmp\n");
        Write(temp.Path, "sub/a.tmp");
        Write(temp.Path, "sub/a.md");
        var lister = new WorkspaceTreeLister(Path.Combine(temp.Path, "sub"));

        IReadOnlyList<WorkspaceTreeEntry> entries = ListIn(lister, lister.Root);

        Assert.True(entries.Single(e => e.Name == "a.tmp").IsIgnored);
        Assert.False(entries.Single(e => e.Name == "a.md").IsIgnored);
    }

    [Fact]
    public void InvalidateIgnoreRules_ReadsAChangedGitignore()
    {
        using var temp = new TempDirectory();
        string ignoreFile = Write(temp.Path, ".gitignore", "a.md\n");
        Write(temp.Path, "a.md");
        Write(temp.Path, "b.md");
        var lister = new WorkspaceTreeLister(temp.Path);
        Assert.True(ListIn(lister, temp.Path).Single(e => e.Name == "a.md").IsIgnored);

        File.WriteAllText(ignoreFile, "b.md\n");
        bool cachedStillA = ListIn(lister, temp.Path).Single(e => e.Name == "a.md").IsIgnored;
        lister.InvalidateIgnoreRules();
        IReadOnlyList<WorkspaceTreeEntry> after = ListIn(lister, temp.Path);

        Assert.True(cachedStillA); // cached until invalidated
        Assert.False(after.Single(e => e.Name == "a.md").IsIgnored);
        Assert.True(after.Single(e => e.Name == "b.md").IsIgnored);
    }

    [Fact]
    public void List_DoesNotReadTheFilesItLists()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md");
        Write(temp.Path, "sub/b.md");
        var fs = new CountingFileSystem();
        var lister = new WorkspaceTreeLister(temp.Path, fs);

        ListIn(lister, temp.Path);
        ListIn(lister, Path.Combine(temp.Path, "sub"));

        Assert.All(fs.Read, p => Assert.Equal(".gitignore", Path.GetFileName(p))); // only ignore files are read
    }

    [Fact]
    public void List_RefusesAFolderOutsideTheWorkspace_AndThrowsForAMissingFolder()
    {
        using var temp = new TempDirectory();
        string root = Folder(temp.Path, "ws");
        Folder(temp.Path, "wsx"); // shares a prefix, but is not inside
        var lister = new WorkspaceTreeLister(root);

        Assert.Throws<ArgumentException>(() => ListIn(lister, Path.Combine(temp.Path, "wsx")));
        Assert.ThrowsAny<IOException>(() => ListIn(lister, Path.Combine(root, "gone")));
        Assert.Equal("sub/x.md", lister.RelativeOf(Path.Combine(root, "sub", "x.md")));
        Assert.Equal(string.Empty, lister.RelativeOf(root + Path.DirectorySeparatorChar));
        Assert.Null(lister.RelativeOf(Path.Combine(temp.Path, "wsx", "a.md")));
    }
}
