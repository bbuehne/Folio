using System.Diagnostics;
using Folio.Core.OpenRequests;
using Xunit;

namespace Folio.Core.Tests.OpenRequests;

/// <summary>
/// Which files a connector's request may name (ADR 0881 section 3, rules 4 to 6). The fake disk fails the test when anything outside
/// the local drives is looked at, so a link to another computer is proven not to be contacted.
/// </summary>
public sealed class ProjectFileCheckTests
{
    private readonly FakeDisk _disk = new FakeDisk()
        .Folder(@"C:\Dev\Folio\.git")
        .File(@"C:\Dev\Folio\.git\config.md")
        .File(@"C:\Dev\Folio\README.md")
        .File(@"C:\Dev\Folio\docs\Guide.md")
        .File(@"C:\Dev\Folio\docs\.env")
        .File(@"C:\Dev\Folio\docs\tool.exe")
        .File(@"C:\Dev\Other\secret.md")
        .Folder(@"C:\Users\me\.git")
        .File(@"C:\Users\me\notes.md");

    private ProjectFile? Check(string project, string path)
    {
        var check = new ProjectFileCheck(_disk, name => !name.EndsWith(".exe", StringComparison.Ordinal), name => name.StartsWith(".env", StringComparison.Ordinal));
        return check.Check(OpenFileRequestFormat.TryCreate("Minuit", project, path, null) ?? throw new InvalidOperationException("The test's request is malformed."));
    }

    [Fact]
    public void AFileInAProject_IsFound_WithItsNamesAsOnTheDisk() =>
        Assert.Equal(new ProjectFile(@"C:\Dev\Folio", @"C:\Dev\Folio\docs\Guide.md"), Check(@"c:\dev\FOLIO\", "DOCS/guide.md"));

    [Theory]
    [InlineData(@"C:\Dev\Folio", "missing.md")]
    [InlineData(@"C:\Dev\Folio", "docs")]
    [InlineData(@"C:\Dev\Folio", "README.md/more.md")]
    [InlineData(@"C:\Dev\Folio", ".git/config.md")]
    [InlineData(@"C:\Dev\Folio", "docs/.env")]
    [InlineData(@"C:\Dev\Folio", "docs/tool.exe")]
    [InlineData(@"C:\Dev\Other", "secret.md")] // no project
    [InlineData(@"C:\Dev\Folio\docs", "Guide.md")] // inside a project, but not its folder
    [InlineData(@"C:\Dev\Missing", "a.md")]
    [InlineData(@"C:\Dev\Folio\README.md", "a.md")]
    [InlineData(@"C:\Users\me", "notes.md")] // the profile folder, even with a .git
    [InlineData(@"Z:\Share", "a.md")] // a mapped network drive
    public void AnythingElse_IsRefused(string project, string path) => Assert.Null(Check(project, path));

    [Fact]
    public void ADriveRootAndAFolderAboveTheProfile_AreNotProjects()
    {
        _disk.Folder(@"C:\.git").File(@"C:\a.md").Folder(@"C:\Users\.git").File(@"C:\Users\a.md");
        Assert.Null(Check(@"C:\", "a.md"));
        Assert.Null(Check(@"C:\Users", "a.md"));
    }

    [Fact]
    public void AWorktreesGitFile_AndABeadsFolder_MarkAProject()
    {
        _disk.File(@"C:\Dev\Tree\.git").File(@"C:\Dev\Tree\a.md").Folder(@"C:\Dev\Notes\.beads").File(@"C:\Dev\Notes\a.md");
        Assert.NotNull(Check(@"C:\Dev\Tree", "a.md"));
        Assert.NotNull(Check(@"C:\Dev\Notes", "a.md"));
    }

    [Theory]
    [InlineData(@"C:\Dev\Other\secret.md")]
    [InlineData(@"..\Other\secret.md")]
    [InlineData(@"\\server\share\a.md")]
    [InlineData(@"\\?\UNC\server\share\a.md")]
    [InlineData(@"Z:\Share\a.md")]
    [InlineData(@"docs\.env")]
    [InlineData(@".git\config.md")]
    [InlineData("link.md")] // itself
    public void ALinkThatLeadsAway_IsRefused_WithoutLookingThere(string target)
    {
        _disk.Link(@"C:\Dev\Folio\link.md", target, isFolder: false);
        Assert.Null(Check(@"C:\Dev\Folio", "link.md"));
    }

    [Fact]
    public void AFolderLinkOutOfTheProject_IsRefused_AndOneInsideIsFollowed()
    {
        _disk.Link(@"C:\Dev\Folio\out", @"C:\Dev\Other", isFolder: true).Link(@"C:\Dev\Folio\in", "docs", isFolder: true);
        Assert.Null(Check(@"C:\Dev\Folio", "out/secret.md"));
        Assert.Equal(@"C:\Dev\Folio\docs\Guide.md", Check(@"C:\Dev\Folio", "in/Guide.md")?.Path);
    }

    [Fact]
    public void ANameThatIsNotOpenable_IsRefused_EvenAsALinkToOneThatIs()
    {
        _disk.Link(@"C:\Dev\Folio\.env", "README.md", isFolder: false);
        Assert.Null(Check(@"C:\Dev\Folio", ".env"));
    }

    [Fact]
    public void AProjectReachedThroughALink_IsTheFolderTheLinkLeadsTo()
    {
        _disk.Link(@"C:\Links\F", @"C:\Dev\Folio", isFolder: true);
        Assert.Equal(new ProjectFile(@"C:\Dev\Folio", @"C:\Dev\Folio\README.md"), Check(@"C:\Links\F", "README.md"));
        _disk.Link(@"C:\Links\Home", @"C:\Users\me", isFolder: true);
        Assert.Null(Check(@"C:\Links\Home", "notes.md"));
    }

    [Fact]
    public void OnTheRealDisk_FilesAreFound_AndAJunctionOutOfTheProjectIsRefused()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Reads Windows folders and junctions.");

        // Not the temp folder: on some computers its path holds a short (8.3) name, which is not a name on the disk.
        string root = Path.Combine(AppContext.BaseDirectory, "open-requests-" + Guid.NewGuid().ToString("N"));
        string project = Path.Combine(root, "Project");
        Directory.CreateDirectory(Path.Combine(project, ".beads"));
        Directory.CreateDirectory(Path.Combine(project, "docs"));
        Directory.CreateDirectory(Path.Combine(root, "Other"));
        try
        {
            File.WriteAllText(Path.Combine(project, "docs", "Guide.md"), "# Guide");
            File.WriteAllText(Path.Combine(root, "Other", "secret.md"), "secret");
            CreateJunction(Path.Combine(project, "out"), Path.Combine(root, "Other"));
            CreateJunction(Path.Combine(root, "Way"), project);
            var check = new ProjectFileCheck(new WindowsProjectDisk(), _ => true, _ => false);
            ProjectFile? Ask(string folder, string path) => check.Check(OpenFileRequestFormat.TryCreate("Test", folder, path, null)!);

            string guide = Path.Combine(project, "docs", "Guide.md");
            Assert.Equal(guide, Ask(project, "docs/GUIDE.md")?.Path, ignoreCase: true);
            Assert.EndsWith(@"docs\Guide.md", Ask(project, "docs/GUIDE.md")?.Path, StringComparison.Ordinal);
            Assert.Equal(guide, Ask(Path.Combine(root, "Way"), "docs/Guide.md")?.Path, ignoreCase: true);
            Assert.Null(Ask(project, "out/secret.md"));
            Assert.Null(Ask(project, "docs"));
            Assert.Null(Ask(project, "docs/missing.md"));
        }
        finally
        {
            Directory.Delete(Path.Combine(project, "out"));
            Directory.Delete(Path.Combine(root, "Way"));
            Directory.Delete(root, recursive: true);
        }
    }

    private static void CreateJunction(string link, string target)
    {
        var start = new ProcessStartInfo("cmd.exe") { CreateNoWindow = true, UseShellExecute = false };
        foreach (string argument in (string[])["/c", "mklink", "/J", link, target])
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start)!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    private sealed class FakeDisk : IProjectDisk
    {
        private readonly Dictionary<string, FolderEntry> _entries = new(StringComparer.OrdinalIgnoreCase);

        public string? UserProfile => @"C:\Users\me";

        public bool IsLocalDrive(string root) => string.Equals(root, @"C:\", StringComparison.OrdinalIgnoreCase);

        public FolderEntry? Find(string folder, string name)
        {
            Assert.StartsWith(@"C:\", folder, StringComparison.OrdinalIgnoreCase);
            Assert.False(_entries.TryGetValue(folder, out FolderEntry? parent) && parent.LinkTarget is not null, "Looked through a link.");
            return _entries.GetValueOrDefault(Path.Join(folder, name));
        }

        public FakeDisk Folder(string path) => Add(path, isFolder: true, null);

        public FakeDisk File(string path) => Add(path, isFolder: false, null);

        public FakeDisk Link(string path, string target, bool isFolder) => Add(path, isFolder, target);

        private FakeDisk Add(string path, bool isFolder, string? target)
        {
            for (string? parent = Path.GetDirectoryName(path); parent is { Length: > 3 }; parent = Path.GetDirectoryName(parent))
            {
                _entries.TryAdd(parent, new FolderEntry(Path.GetFileName(parent), true, null));
            }

            _entries[path] = new FolderEntry(Path.GetFileName(path), isFolder, target);
            return this;
        }
    }
}
