using System.Diagnostics;
using System.Text;
using Folio.Core.Paths;
using Folio.Core.Tests.Git;
using Xunit;

namespace Folio.Core.Tests.Paths;

/// <summary>
/// <see cref="ProjectIdentity"/> (ADR 0847) on small real folder trees in a temp folder, with git metadata written by hand (no git
/// process): plain repositories, linked worktrees (absolute and relative <c>gitdir</c>/<c>commondir</c>), submodules, bare
/// repositories, the <c>.beads</c> fallback, no project, broken metadata; then string normalization and the comparison rule. One
/// test compares the result with real <c>git rev-parse --git-common-dir</c>, only when git is installed.
/// </summary>
public sealed class ProjectIdentityTests : IDisposable
{
    private readonly string _temp;
    private readonly string _base;

    public ProjectIdentityTests()
    {
        _temp = Directory.CreateDirectory(Path.Join(TempGit.RealTempPath, "folio-root-" + Guid.NewGuid().ToString("N"))).FullName;
        _base = ProjectIdentity.WithDiskCase(ProjectIdentity.Normalize(Path.Join(_temp, "Tree")));
        Directory.CreateDirectory(_base);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_temp, recursive: true);
        }
        catch (IOException)
        {
            // Left for the system's temp cleanup.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private string P(params string[] parts) => Path.Join([_base, .. parts]);

    private string Dir(params string[] parts) => Directory.CreateDirectory(P(parts)).FullName;

    private void WriteFile(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }

    // A git dir as git writes it, reduced to what discovery looks at: HEAD, objects, refs.
    private string GitDir(params string[] parts)
    {
        string dir = Dir(parts);
        WriteFile(Path.Join(dir, "HEAD"), "ref: refs/heads/main\n");
        Directory.CreateDirectory(Path.Join(dir, "objects"));
        Directory.CreateDirectory(Path.Join(dir, "refs", "heads"));
        return dir;
    }

    // A linked worktree's private git dir: HEAD and a commondir file (objects and refs come from the common dir).
    private string WorktreeGitDir(string repoGitDir, string name, string commondir)
    {
        string dir = Directory.CreateDirectory(Path.Join(repoGitDir, "worktrees", name)).FullName;
        WriteFile(Path.Join(dir, "HEAD"), "ref: refs/heads/" + name + "\n");
        WriteFile(Path.Join(dir, "commondir"), commondir + "\n");
        return dir;
    }

    private static void AssertRoot(string expected, ProjectRootSource source, ProjectRootInfo? actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(source, actual.Source);
        Assert.Equal(expected, actual.Root);
        Assert.Equal(actual.Root, ProjectIdentity.Normalize(actual.Root)); // stored normalized
    }

    [Fact]
    public void PlainRepository_FromNestedFoldersAndFiles_IsItsTopLevelFolder()
    {
        GitDir("repo", ".git");
        string deep = Dir("repo", "src", "a", "b");
        WriteFile(Path.Join(deep, "notes.md"), "# notes");

        AssertRoot(P("repo"), ProjectRootSource.Git, ProjectIdentity.Find(P("repo")));
        AssertRoot(P("repo"), ProjectRootSource.Git, ProjectIdentity.Find(deep));
        AssertRoot(P("repo"), ProjectRootSource.Git, ProjectIdentity.Find(Path.Join(deep, "notes.md")));
        AssertRoot(P("repo"), ProjectRootSource.Git, ProjectIdentity.Find(Path.Join(deep, "not-yet-saved.md"))); // need not exist
        Assert.True(ProjectIdentity.TryCompute(deep + Path.DirectorySeparatorChar, out string? root));
        Assert.Equal(P("repo"), root);
    }

    [Fact]
    public void DotsAndTrailingSeparators_InTheInput_AreResolvedFirst()
    {
        GitDir("repo", ".git");
        Dir("repo", "src");
        Dir("other");

        string viaDots = P("other") + Path.DirectorySeparatorChar + ".." + Path.DirectorySeparatorChar + "repo"
            + Path.DirectorySeparatorChar + "." + Path.DirectorySeparatorChar + "src" + Path.DirectorySeparatorChar;
        AssertRoot(P("repo"), ProjectRootSource.Git, ProjectIdentity.Find(viaDots));
        Assert.Null(ProjectIdentity.Find(P("repo", "..", "other"))); // ".." leaves the repository
    }

    [Fact]
    public void LinkedWorktree_WithAbsolutePaths_MapsToTheMainRepository()
    {
        string gitDir = GitDir("repo", ".git");
        string wtGitDir = WorktreeGitDir(gitDir, "agent-1", gitDir); // absolute commondir
        string wt = Dir("repo", ".claude", "worktrees", "agent-1");
        WriteFile(Path.Join(wt, ".git"), "gitdir: " + wtGitDir.Replace('\\', '/') + "\n"); // git for Windows writes forward slashes
        Dir("repo", ".claude", "worktrees", "agent-1", "src");

        AssertRoot(P("repo"), ProjectRootSource.Git, ProjectIdentity.Find(wt));
        AssertRoot(P("repo"), ProjectRootSource.Git, ProjectIdentity.Find(Path.Join(wt, "src", "file.cs")));
    }

    [Fact]
    public void LinkedWorktree_WithRelativeGitdirAndCommondir_OutsideTheRepository_MapsToTheMainRepository()
    {
        string gitDir = GitDir("repo", ".git");
        WorktreeGitDir(gitDir, "side", "../..");
        string wt = Dir("side-worktree");
        WriteFile(Path.Join(wt, ".git"), "gitdir: ../repo/.git/worktrees/side\r\n");

        AssertRoot(P("repo"), ProjectRootSource.Git, ProjectIdentity.Find(Path.Join(wt, "README.md")));
    }

    [Fact]
    public void Submodule_IsItsOwnProject_AndTheSuperprojectStaysItself()
    {
        GitDir("super", ".git");
        GitDir("super", ".git", "modules", "lib");
        string sub = Dir("super", "lib");
        WriteFile(Path.Join(sub, ".git"), "gitdir: ../.git/modules/lib\n");
        Dir("super", "lib", "src");
        Dir("super", "docs");

        AssertRoot(P("super", "lib"), ProjectRootSource.Git, ProjectIdentity.Find(P("super", "lib", "src")));
        AssertRoot(P("super"), ProjectRootSource.Git, ProjectIdentity.Find(P("super", "docs")));
    }

    [Fact]
    public void SeparateGitDir_IsTheWorkingTreeWithTheGitFile()
    {
        GitDir("store", "work.git");
        string work = Dir("work");
        WriteFile(Path.Join(work, ".git"), "gitdir: " + P("store", "work.git") + "\n");

        AssertRoot(P("work"), ProjectRootSource.Git, ProjectIdentity.Find(Path.Join(work, "a.md")));
    }

    [Fact]
    public void BareRepository_HasNoGitRoot_AndTheSearchStopsThere()
    {
        GitDir("outer", ".git");
        GitDir("outer", "backup.git");
        Dir("outer", "backup.git", "hooks");
        GitDir("plain.git");

        Assert.Null(ProjectIdentity.Find(P("outer", "backup.git", "hooks"))); // not the outer working tree
        Assert.Null(ProjectIdentity.Find(P("plain.git")));
    }

    [Fact]
    public void BareRepository_FallsThroughToBeads()
    {
        GitDir("proj", "mirror.git");
        WriteFile(P("proj", ".beads", "metadata.json"), "{}");

        AssertRoot(P("proj"), ProjectRootSource.Beads, ProjectIdentity.Find(P("proj", "mirror.git")));
    }

    [Fact]
    public void InsideTheDotGitFolder_IsItsRepository()
    {
        string gitDir = GitDir("repo", ".git");
        Dir("repo", ".git", "hooks");

        AssertRoot(P("repo"), ProjectRootSource.Git, ProjectIdentity.Find(Path.Join(gitDir, "hooks")));
    }

    [Fact]
    public void ADotGitFolderThatIsNotARepository_IsSkipped()
    {
        GitDir("repo", ".git");
        Dir("repo", "inner", ".git"); // empty: git ignores it and searches on
        Dir("repo", "inner", "x");

        AssertRoot(P("repo"), ProjectRootSource.Git, ProjectIdentity.Find(P("repo", "inner", "x")));
    }

    [Theory]
    [InlineData("not a git file\n")]
    [InlineData("gitdir:\n")]
    [InlineData("gitdir: ../nowhere\n")]
    [InlineData("GITDIR: ../.git\n")]
    public void ABrokenDotGitFile_EndsTheSearch_WithoutAGitRoot(string text)
    {
        GitDir("repo", ".git");
        string inner = Dir("repo", "inner");
        WriteFile(Path.Join(inner, ".git"), text);

        Assert.Null(ProjectIdentity.Find(Path.Join(inner, "a.md"))); // as git: "not a git repository", not the outer one
    }

    [Fact]
    public void AnOversizedDotGitFile_IsNotRead()
    {
        string gitDir = GitDir("repo", ".git");
        string wt = Dir("wt");
        WriteFile(Path.Join(wt, ".git"), "gitdir: " + gitDir + "\n" + new string('\n', ProjectIdentity.MaxMetadataBytes));

        Assert.Null(ProjectIdentity.Find(wt));
    }

    [Fact]
    public void AnEmptyCommondir_IsNotARepository()
    {
        string gitDir = GitDir("repo", ".git");
        string wtGitDir = WorktreeGitDir(gitDir, "w", "");
        string wt = Dir("w");
        WriteFile(Path.Join(wt, ".git"), "gitdir: " + wtGitDir + "\n");

        Assert.Null(ProjectIdentity.Find(wt));
    }

    [Fact]
    public void Beads_IsTheFallback_NearestAncestorWithABeadsProject()
    {
        WriteFile(P("proj", ".beads", "config.yaml"), "issue-prefix: x\n");
        WriteFile(P("proj", "sub", ".beads", "issues.jsonl"), "");
        Dir("proj", "a", "b");
        Dir("proj", "sub", "c");

        AssertRoot(P("proj"), ProjectRootSource.Beads, ProjectIdentity.Find(P("proj", "a", "b")));
        AssertRoot(P("proj", "sub"), ProjectRootSource.Beads, ProjectIdentity.Find(P("proj", "sub", "c")));
    }

    [Fact]
    public void ABeadsFolderWithoutAProject_DoesNotCount()
    {
        // Like the per-user ~/.beads of the tool itself (only its own data, no project files).
        Dir("home", ".beads", "eventsData");
        WriteFile(P("home", "proj", ".beads", "metadata.json"), "{}");
        Dir("home", "docs");
        Dir("home", "proj", "x");

        Assert.Null(ProjectIdentity.Find(P("home", "docs")));
        AssertRoot(P("home", "proj"), ProjectRootSource.Beads, ProjectIdentity.Find(P("home", "proj", "x")));
    }

    [Fact]
    public void Git_WinsOverANearerBeadsFolder()
    {
        GitDir("repo", ".git");
        WriteFile(P("repo", "tools", ".beads", "metadata.json"), "{}");
        Dir("repo", "tools", "x");

        AssertRoot(P("repo"), ProjectRootSource.Git, ProjectIdentity.Find(P("repo", "tools", "x")));
    }

    [Fact]
    public void NoGitAndNoBeads_IsNoProject()
    {
        Assert.SkipWhen(ProjectIdentity.Find(_temp) is not null, "The temp folder itself is inside a project on this machine.");
        Dir("plain", "a");

        Assert.Null(ProjectIdentity.Find(P("plain", "a")));
        Assert.False(ProjectIdentity.TryCompute(P("plain", "a"), out string? root));
        Assert.Null(root);
        Assert.Null(ProjectIdentity.Find(""));
        Assert.Null(ProjectIdentity.Find("   "));
    }

    [Fact]
    public void Reading_NeverWrites_AndSharesFilesWithAWriter()
    {
        string gitDir = GitDir("repo", ".git");
        string wtGitDir = WorktreeGitDir(gitDir, "w", "../..");
        string wt = Dir("w");
        string gitFile = Path.Join(wt, ".git");
        WriteFile(gitFile, "gitdir: " + wtGitDir + "\n");
        WriteFile(P("b", ".beads", "metadata.json"), "{}");
        Dir("b", "c");
        Dictionary<string, DateTime> before = Snapshot();

        // Git (or an agent) holds the file open for writing meanwhile.
        using (new FileStream(gitFile, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
        {
            AssertRoot(P("repo"), ProjectRootSource.Git, ProjectIdentity.Find(wt));
        }

        AssertRoot(P("b"), ProjectRootSource.Beads, ProjectIdentity.Find(P("b", "c")));
        Assert.Equal(before, Snapshot());
    }

    private Dictionary<string, DateTime> Snapshot() =>
        Directory.EnumerateFileSystemEntries(_temp, "*", SearchOption.AllDirectories)
            .ToDictionary(p => p, p => File.GetLastWriteTimeUtc(p), StringComparer.Ordinal);

    [Fact]
    public void TheRoot_IsSpelledAsOnDisk_WhereThePlatformFoldsCase()
    {
        Assert.SkipUnless(PathIdentity.PlatformCase == PathCase.Insensitive, "Only where letter case is folded.");
        GitDir("MyRepo", ".git");
        Dir("MyRepo", "Src");

        string given = Path.Join(_base.ToLowerInvariant(), "myrepo", "SRC");
        AssertRoot(P("MyRepo"), ProjectRootSource.Git, ProjectIdentity.Find(given));
    }

    [Fact]
    public void ALowerCaseDriveLetter_IsUpperCase()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() && _base.Length > 1 && _base[1] == ':', "Needs a drive-letter temp folder.");
        GitDir("repo", ".git");

        string lower = char.ToLowerInvariant(_base[0]) + P("repo")[1..];
        Assert.Equal(P("repo"), ProjectIdentity.Find(lower)!.Root);
    }

    [Theory]
    [InlineData(@"c:\Users\me\..\you\.\x\", @"C:\Users\you\x")]
    [InlineData(@"C:\", @"C:\")]
    [InlineData(@"c:/", @"C:\")]
    [InlineData(@"c:\\", @"C:\")]
    [InlineData(@"C:\a\\b//c", @"C:\a\b\c")]
    [InlineData(@"C:\Repo\..", @"C:\")]
    [InlineData(@"C:\Mixed\Case", @"C:\Mixed\Case")]
    [InlineData(@"\\server\share\dir\", @"\\server\share\dir")]
    [InlineData(@"\\server\share\", @"\\server\share")]
    [InlineData(@"\\server\share", @"\\server\share")]
    [InlineData(@"\\server\share\a\..\b", @"\\server\share\b")]
    [InlineData(@"//server/share/x/", @"\\server\share\x")]
    [InlineData(@"\\?\C:\x\y\", @"C:\x\y")]
    [InlineData(@"\\?\d:\x", @"D:\x")]
    [InlineData(@"\\?\UNC\server\share\x", @"\\server\share\x")]
    public void Normalize_Windows(string input, string expected)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows path rules.");
        Assert.Equal(expected, ProjectIdentity.Normalize(input));
        Assert.Equal(expected, ProjectIdentity.Normalize(expected)); // stable
    }

    [Theory]
    [InlineData("/a/./b/../c/", "/a/c")]
    [InlineData("/", "/")]
    [InlineData("//a//b", "/a/b")]
    public void Normalize_Unix(string input, string expected)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix path rules.");
        Assert.Equal(expected, ProjectIdentity.Normalize(input));
    }

    [Theory]
    [InlineData(@"relative\x")]
    [InlineData(@"C:x")]
    [InlineData(@"\x")]
    [InlineData("")]
    [InlineData("  ")]
    public void Normalize_RefusesWhatIsNotFullyQualified(string input)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows path rules.");
        Assert.ThrowsAny<ArgumentException>(() => ProjectIdentity.Normalize(input));
        Assert.False(ProjectIdentity.TryNormalize(input, out string? normalized));
        Assert.Null(normalized);
    }

    [Fact]
    public void Comparison_FollowsThePlatformsCaseRule_InOnePlace()
    {
        Assert.Equal(
            OperatingSystem.IsWindows() ? PathCase.Insensitive : OperatingSystem.IsMacOS() ? PathCase.InsensitiveAnyForm : PathCase.Sensitive,
            PathIdentity.PlatformCase);

        // Windows and macOS (default APFS): case-insensitive; Linux: case-sensitive.
        Assert.True(PathIdentity.Equals(@"C:\Repo", @"c:\rEPO", PathCase.Insensitive));
        Assert.False(PathIdentity.Equals(@"C:\Repo", @"C:\repo", PathCase.Sensitive));
        Assert.True(PathIdentity.Equals("/home/me/Repo", "/home/me/Repo", PathCase.Sensitive));
        Assert.True(PathIdentity.Equals(null, null));
        Assert.False(PathIdentity.Equals(@"C:\a", null));
        Assert.Same(StringComparer.OrdinalIgnoreCase, PathIdentity.ComparerFor(PathCase.Insensitive));
        Assert.Same(StringComparer.Ordinal, PathIdentity.ComparerFor(PathCase.Sensitive));

        var groups = new Dictionary<string, int>(PathIdentity.ComparerFor(PathCase.Insensitive)) { [@"C:\Repo"] = 1 };
        Assert.True(groups.ContainsKey(@"C:\REPO"));
    }

    [Fact]
    public void ProjectRootEquals_NormalizesBothSides_ThenComparesByTheRule()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows path rules.");
        Assert.True(ProjectIdentity.Equals(@"C:\Repo", @"c:/repo/", PathCase.Insensitive));
        Assert.True(ProjectIdentity.Equals(@"C:\Repo", @"c:\Repo\", PathCase.Sensitive)); // only the drive letter differs: normalized away
        Assert.False(ProjectIdentity.Equals(@"C:\Repo", @"C:\repo", PathCase.Sensitive));
        Assert.True(ProjectIdentity.Equals(@"C:\Repo", @"C:\x\..\REPO"));
        Assert.True(ProjectIdentity.Equals(@"\\server\share\Repo", @"\\SERVER\share\repo\"));
        Assert.False(ProjectIdentity.Equals(@"\\server\share\Repo", @"S:\Repo")); // a mapped drive is not resolved
        Assert.False(ProjectIdentity.Equals(@"repo", @"repo")); // not fully qualified: equals nothing
        Assert.False(ProjectIdentity.Equals(null, null));
    }

    // Only when git is installed: the hand-read result matches git's own answer on a temp repository this test creates (git writes
    // only inside the temp folder).
    [Fact]
    public void MatchesGit_WhenGitIsInstalled()
    {
        string repo = Dir("real");
        if (Git(repo, "init", "-q", "-b", "main") is null)
        {
            Assert.Skip("git is not installed or did not run.");
        }

        Assert.NotNull(Git(repo, "-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false",
            "commit", "-q", "--allow-empty", "--no-verify", "-m", "start"));
        string wt = P("real-wt");
        Assert.NotNull(Git(repo, "worktree", "add", "-q", wt));
        Dir("real", "src", "deep");

        foreach (string where in new[] { repo, P("real", "src", "deep"), wt })
        {
            string common = Git(where, "rev-parse", "--path-format=absolute", "--git-common-dir")!.Trim();
            string fromGit = ProjectIdentity.Normalize(Path.GetDirectoryName(Path.GetFullPath(common))!);
            Assert.True(ProjectIdentity.TryCompute(where, out string? ours));
            Assert.True(ProjectIdentity.Equals(fromGit, ours), $"git: {fromGit}, ProjectRoot: {ours}, from {where}");
        }
    }

    private static string? Git(string workingDirectory, params string[] args)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        // No hook of the user's global configuration runs for this throwaway repository (the folder does not exist).
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("core.hooksPath=" + Path.Join(Path.GetTempPath(), "folio-root-tests-no-hooks-" + Guid.NewGuid().ToString("N")));
        foreach (string arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        try
        {
            using Process process = Process.Start(start)!;
            Task<string> output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            Task<string> error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            if (!process.WaitForExit(TimeSpan.FromSeconds(30)))
            {
                process.Kill(entireProcessTree: true);
                return null;
            }

            Task.WaitAll([output, error], TestContext.Current.CancellationToken);
            return process.ExitCode == 0 ? output.Result : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}
