using Xunit;
using System.Text;
using Folio.Core.Git;
using Folio.Core.Paths;

namespace Folio.Core.Tests.Git;

/// <summary>What the reader says, against repositories made by the real git and, where git can say it, against <c>git status</c>.</summary>
public sealed class GitReaderTests : IDisposable
{
    private readonly TempGit _git = new();

    public static TheoryData<string> Kinds => ["files", "sha256", "reftable", "packed", "index4", "worktree"];

    public void Dispose() => _git.Dispose();

    [Theory]
    [MemberData(nameof(Kinds))]
    public void The_reader_agrees_with_git_status(string kind)
    {
        string work = Build(kind);
        GitReader reader = new(GitRepository.Find(work)!, _git.Options);
        AssertAgrees(reader, work);

        // The same reader again after changes, so what it keeps between calls is tested too.
        File.WriteAllText(Path.Join(work, "clean.md"), "changed now\n");
        File.Delete(Path.Join(work, "sub", "deep", "one.md"));
        _git.GitIn(work, "add", "untracked.md");
        AssertAgrees(reader, work);
        _git.GitIn(work, "commit", "-q", "-m", "second");
        AssertAgrees(reader, work);
        _git.GitIn(work, "add", "-A");
        AssertAgrees(reader, work);
        _git.GitIn(work, "commit", "-q", "-m", "third");
        AssertAgrees(reader, work);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void The_last_commits_version_is_the_one_git_shows(string kind)
    {
        string work = Build(kind);
        GitReader reader = new(GitRepository.Find(work)!, _git.Options);
        foreach (string path in _git.GitIn(work, "ls-tree", "-r", "-z", "--name-only", "HEAD").Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            GitHeadVersion head = reader.ReadHead(Path.Join(work, path), 1 << 20, TestContext.Current.CancellationToken);
            Assert.Equal(GitHeadVersionStatus.Found, head.Status);
            Assert.Equal(_git.GitIn(work, "show", "HEAD:" + path), Encoding.UTF8.GetString(head.Bytes));
            Assert.StartsWith(head.Commit, _git.GitIn(work, "rev-parse", "HEAD"), StringComparison.Ordinal);
            Assert.Equal(7, head.Commit.Length);
        }
    }

    [Fact]
    public void Old_versions_stored_as_deltas_in_packs_are_read()
    {
        _git.Init();
        string big = string.Join('\n', Enumerable.Range(0, 5000).Select(i => $"line {i} {i * 7919 % 104729}")) + "\n";
        for (int i = 0; i < 12; i++)
        {
            _git.Write("a.md", big + $"end {i}\n");
            _git.Write("b.md", $"start {i}\n" + big);
            _git.Commit();
        }

        _git.Git("repack", "-adfq", "--depth=50", "--window=50");
        _git.Git("prune-packed");
        Assert.Contains("chain length", _git.Git("verify-pack", "-v", Directory.GetFiles(_git.P(".git/objects/pack"), "*.idx").Single()), StringComparison.Ordinal);
        for (int back = 0; back < 12; back++)
        {
            _git.Git("update-ref", "--no-deref", "HEAD", _git.Git("rev-parse", "main~" + back).Trim());
            Assert.Equal(big + $"end {11 - back}\n", Text(_git.Reader().ReadHead(_git.P("a.md"), 1 << 24, TestContext.Current.CancellationToken)));
            Assert.Equal($"start {11 - back}\n" + big, Text(_git.Reader().ReadHead(_git.P("b.md"), 1 << 24, TestContext.Current.CancellationToken)));
            _git.Git("symbolic-ref", "HEAD", "refs/heads/main");
        }
    }

    [Fact]
    public void A_file_that_was_only_staged_and_one_changed_again_are_told_apart()
    {
        _git.Init();
        _git.Write("staged.md", "one\n");
        _git.Write("both.md", "one\n");
        _git.Commit();
        _git.Write("staged.md", "two\n");
        _git.Write("both.md", "two\n");
        _git.Write("new.md", "new\n");
        _git.Git("add", "-A");
        _git.Write("both.md", "three\n");
        GitReader reader = _git.Reader();
        Assert.Equal(new GitFileStatus(GitFileState.Staged) { IsStaged = true }, Status(reader, "staged.md"));
        Assert.Equal(new GitFileStatus(GitFileState.Modified) { IsStaged = true }, Status(reader, "both.md"));
        Assert.Equal(new GitFileStatus(GitFileState.Staged) { IsStaged = true, IsNew = true }, Status(reader, "new.md"));
    }

    [Fact]
    public void A_file_with_the_same_size_written_when_the_index_was_is_still_seen_as_changed()
    {
        _git.Init();
        _git.Write("a.md", "one\n");
        _git.Commit();

        // Older than the index, or the refresh stores no size and the file is read for that reason.
        DateTime time = File.GetLastWriteTimeUtc(_git.P(".git/index")).AddSeconds(-10);
        File.SetLastWriteTimeUtc(_git.P("a.md"), time);
        _git.Git("update-index", "-q", "--refresh");
        File.SetLastWriteTimeUtc(_git.P(".git/index"), time);
        _git.Write("a.md", "two\n");
        File.SetLastWriteTimeUtc(_git.P("a.md"), time);
        Assert.Equal(GitFileState.Modified, Status(_git.Reader(), "a.md")!.State);
        Assert.Equal(GitFileState.Modified, Scan(_git.Reader()).StatusOf(_git.P("a.md"), isFolder: false)!.State);
    }

    [Fact]
    public void A_file_whose_stamp_is_the_one_in_the_index_is_not_read()
    {
        _git.Init();
        _git.Write("a.md", "one\n");
        _git.Commit();
        _git.Settle();
        using FileStream held = new(_git.P("a.md"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Equal(GitFileState.Clean, Status(_git.Reader(), "a.md")!.State);
    }

    [Fact]
    public void A_renamed_file_is_compared_with_the_name_it_had()
    {
        _git.Init();
        _git.Write("docs/old name.md", "some text\n");
        _git.Write("other.md", "other\n");
        _git.Commit();
        _git.Git("mv", "docs/old name.md", "new.md");
        GitReader reader = _git.Reader();
        Assert.Equal(new GitFileStatus(GitFileState.Staged) { IsStaged = true, RenamedFrom = "docs/old name.md" }, Status(reader, "new.md"));
        GitHeadVersion head = reader.ReadHead(_git.P("new.md"), 1 << 20, TestContext.Current.CancellationToken);
        Assert.Equal(("some text\n", "docs/old name.md"), (Text(head), head.RenamedFrom));

        // Not staged, git does not know it as a rename either.
        File.Move(_git.P("other.md"), _git.P("moved.md"));
        Assert.Equal(new GitFileStatus(GitFileState.Untracked) { IsNew = true }, Status(reader, "moved.md"));
        Assert.Equal(GitHeadVersionStatus.NotInCommit, reader.ReadHead(_git.P("moved.md"), 1 << 20, TestContext.Current.CancellationToken).Status);
    }

    [Fact]
    public void A_repository_without_a_commit_has_new_files_and_no_last_version()
    {
        _git.Init();
        _git.Write("staged.md", "x\n");
        _git.Git("add", "staged.md");
        _git.Write("new.md", "x\n");
        GitReader reader = _git.Reader();
        Assert.Equal(new GitFileStatus(GitFileState.Staged) { IsStaged = true, IsNew = true }, Status(reader, "staged.md"));
        Assert.Equal(new GitFileStatus(GitFileState.Untracked) { IsNew = true }, Status(reader, "new.md"));
        Assert.Equal(GitHeadVersionStatus.NoCommit, reader.ReadHead(_git.P("staged.md"), 1 << 20, TestContext.Current.CancellationToken).Status);
        Assert.Equal(2, Scan(reader).Changed.Count);
    }

    [Fact]
    public void A_conflict_is_a_conflict()
    {
        _git.Init();
        _git.Write("a.md", "base\n");
        _git.Commit();
        _git.Git("checkout", "-q", "-b", "side");
        _git.Write("a.md", "side\n");
        _git.Commit();
        _git.Git("checkout", "-q", "main");
        _git.Write("a.md", "main\n");
        _git.Commit();
        Assert.NotEqual(0, _git.Run(_git.Repo, "merge", "-q", "side").ExitCode);
        GitReader reader = _git.Reader();
        Assert.Equal(GitFileState.Conflict, Status(reader, "a.md")!.State);
        Assert.Equal(GitFileState.Conflict, Scan(reader).StatusOf(_git.P("a.md"), isFolder: false)!.State);
        Assert.Equal("main\n", Text(reader.ReadHead(_git.P("a.md"), 1 << 20, TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void Other_line_endings_alone_are_not_a_change()
    {
        _git.Init();
        _git.Write("a.md", "one\ntwo\n");
        _git.Write("b.md", "one\ntwo\n");
        _git.Commit();
        _git.Write("a.md", "one\r\ntwo\r\n");
        _git.Write("b.md", "one\r\ntwo more\r\n");
        GitReader reader = _git.Reader();
        Assert.Equal(new GitFileStatus(GitFileState.Clean) { OnlyLineEndingsDiffer = true }, Status(reader, "a.md"));
        Assert.Equal(GitFileState.Modified, Status(reader, "b.md")!.State);
        Assert.Equal(["b.md"], Scan(reader).Changed.Keys);
    }

    [Fact]
    public void A_checkout_with_autocrlf_is_clean()
    {
        _git.Init();
        _git.Write("a.md", "one\ntwo\n");
        _git.Commit();
        _git.Git("config", "core.autocrlf", "true");
        File.Delete(_git.P("a.md"));
        _git.Git("checkout", "-q", "--", "a.md");
        Assert.Contains("\r\n", File.ReadAllText(_git.P("a.md")), StringComparison.Ordinal);
        Assert.Equal(GitFileState.Clean, Status(_git.Reader(), "a.md")!.State);
        Assert.Empty(Scan(_git.Reader()).Changed);
    }

    [Fact]
    public void Ignored_files_are_ignored_by_every_file_of_rules()
    {
        _git.Init();
        _git.Write(".gitignore", "*.log\nout/\n");
        _git.Write("sub/.gitignore", "!keep.log\nlocal.md\n");
        _git.Write("tracked.log", "x\n");
        _git.Git("add", "-f", "tracked.log", ".gitignore", "sub/.gitignore");
        _git.Git("commit", "-q", "-m", "c");
        _git.Write(".git/info/exclude", "private.md\n");
        string user = Path.Join(_git.Home, "user-ignore");
        File.WriteAllText(user, "*.user\n");
        foreach (string path in new[] { "a.log", "out/deep/x.md", "sub/local.md", "private.md", "me.user", "sub/keep.log", "plain.md" })
        {
            _git.Write(path, "x\n");
        }

        GitReader reader = _git.Reader(_git.Options with { UserExcludesFile = () => user });
        GitTreeSnapshot scan = Scan(reader);
        foreach (string path in new[] { "a.log", "out/deep/x.md", "sub/local.md", "private.md", "me.user" })
        {
            Assert.Equal(GitFileState.Ignored, Status(reader, path)!.State);
            Assert.Equal(GitFileState.Ignored, scan.StatusOf(_git.P(path), isFolder: false)!.State);
        }

        foreach (string path in new[] { "sub/keep.log", "plain.md" })
        {
            Assert.Equal(GitFileState.Untracked, Status(reader, path)!.State);
            Assert.Equal(GitFileState.Untracked, scan.StatusOf(_git.P(path), isFolder: false)!.State);
        }

        Assert.Equal(GitFileState.Clean, Status(reader, "tracked.log")!.State);
        Assert.Equal(GitFileState.Ignored, scan.StatusOf(_git.P("out"), isFolder: true)!.State);
        Assert.Equal(GitFileState.ContainsChanges, scan.StatusOf(_git.P("sub"), isFolder: true)!.State);
    }

    [Fact]
    public void Names_with_spaces_dashes_quotes_and_other_scripts_work()
    {
        _git.Init();
        string[] names = ["-rf.md", "--help", "a b  c.md", "it's.md", "über/naïve 文件.md", "$(x).md", "%PATH%.md", "[a].md"];
        foreach (string name in names)
        {
            _git.Write(name, "one\n");
        }

        _git.Commit();
        GitReader reader = _git.Reader();
        foreach (string name in names)
        {
            Assert.Equal(GitFileState.Clean, Status(reader, name)!.State);
            _git.Write(name, "other\n");
            Assert.Equal(GitFileState.Modified, Status(reader, name)!.State);
            Assert.Equal("one\n", Text(reader.ReadHead(_git.P(name), 1 << 20, TestContext.Current.CancellationToken)));
        }

        Assert.Equal(names.Order(StringComparer.Ordinal), Scan(reader).Changed.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Folders_below_the_repository_can_be_scanned_alone()
    {
        _git.Init();
        _git.Write("in/a.md", "x\n");
        _git.Write("in2/b.md", "x\n");
        _git.Commit();
        _git.Write("in/a.md", "y\n");
        _git.Write("in2/b.md", "y\n");
        GitTreeSnapshot scan = _git.Reader().Scan(_git.P("in"), TestContext.Current.CancellationToken)!;
        Assert.Equal(["in/a.md"], scan.Changed.Keys);
        Assert.Null(scan.StatusOf(Path.Join(_git.Root, "elsewhere.md"), isFolder: false));
    }

    [Fact]
    public void A_folder_whose_letter_case_changed_since_the_commit_still_tells_its_deleted_files()
    {
        Assert.SkipUnless(PathIdentity.PlatformCase != PathCase.Sensitive, "Where letter case matters it is another folder.");
        _git.Init();
        _git.Write("Docs/a.md", "x\n");
        _git.Write("Docs/gone.md", "y\n");
        _git.Commit();
        File.Delete(_git.P("Docs/gone.md"));
        Directory.Move(_git.P("Docs"), _git.P("moving"));
        Directory.Move(_git.P("moving"), _git.P("docs"));
        GitTreeSnapshot scan = _git.Reader().Scan(_git.P("docs"), TestContext.Current.CancellationToken)!;
        Assert.Equal(["Docs/gone.md"], scan.Changed.Keys);
        Assert.Equal(GitFileState.Deleted, scan.StatusOf(_git.P("docs/gone.md"), isFolder: false)!.State);
    }

    // git on a Mac composes the names it reads from the disk (core.precomposeunicode), so the index has "é" as one character and the disk
    // may have it as two.
    [Fact]
    public void Names_with_accents_agree_with_git_however_the_disk_spells_them()
    {
        Assert.SkipUnless(PathIdentity.PlatformCase == PathCase.InsensitiveAnyForm, "Elsewhere the two spellings are two names.");
        _git.Init();
        foreach (string name in new[] { "clean.md", "changed.md", "gone.md", "untracked now.md" })
        {
            _git.Write("cafe\u0301/" + name, $"the text of {name}\n");
        }

        _git.Write(".gitignore", "caf\u00e9/not\u00e9s.md\nre\u0301sum\u00e9.md\n\u00fcber/\n*.\u00e9\n");
        _git.Commit();
        Assert.Contains("caf\u00e9/clean.md", _git.Git("ls-files", "-z"), StringComparison.Ordinal);
        _git.Write("cafe\u0301/changed.md", "other\n");
        _git.Write("cafe\u0301/new.md", "new\n");
        _git.Write("r\u00e9sum\u00e9.md", "x\n"); // git does not compose a pattern, so the one above does not match it
        File.Delete(_git.P("cafe\u0301/gone.md"));
        _git.Git("rm", "-q", "--cached", "caf\u00e9/untracked now.md");
        foreach (string ignored in new[] { "cafe\u0301/note\u0301s.md", "u\u0308ber/x.md", "a.e\u0301" })
        {
            _git.Write(ignored, "x\n");
        }

        GitReader reader = _git.Reader();
        GitTreeSnapshot scan = Scan(reader);
        static string Composed(string text) => text.Normalize(NormalizationForm.FormC);
        static string Told(GitTreeSnapshot from, string below) => Lines(from.Changed
            .Where(p => Composed(p.Key).StartsWith(below, StringComparison.Ordinal))
            .ToDictionary(p => Composed(p.Key), p => Describe(p.Value)));
        Assert.Equal(Lines(Expected(_git.Repo)), Told(scan, string.Empty));
        foreach (string folder in new[] { "cafe\u0301", "caf\u00e9" })
        {
            GitTreeSnapshot below = reader.Scan(_git.P(folder), TestContext.Current.CancellationToken)!;
            Assert.Equal(Told(scan, "caf\u00e9/"), Told(below, string.Empty));
        }

        Assert.False(scan.StatusOf(_git.P("caf\u00e9/untracked now.md"), isFolder: false)!.IsNew);
        Assert.False(Status(reader, "cafe\u0301/untracked now.md")!.IsNew);
        Assert.True(scan.StatusOf(_git.P("caf\u00e9/new.md"), isFolder: false)!.IsNew);
        foreach (string ignored in new[] { "cafe\u0301/note\u0301s.md", "u\u0308ber/x.md", "a.e\u0301" })
        {
            Assert.Equal(GitFileState.Ignored, Status(reader, ignored)!.State);
            Assert.Equal(GitFileState.Ignored, scan.StatusOf(_git.P(ignored), isFolder: false)!.State);
        }
    }

    [Fact]
    public void Submodules_and_nested_repositories_answer_for_their_own_files()
    {
        string library = Path.Join(_git.Root, "library");
        Directory.CreateDirectory(library);
        _git.GitIn(library, "init", "-q", "-b", "main", ".");
        File.WriteAllText(Path.Join(library, "lib.md"), "lib\n");
        _git.GitIn(library, "add", "-A");
        _git.GitIn(library, "commit", "-q", "-m", "lib");
        _git.Init();
        _git.Write("a.md", "x\n");
        _git.Git("submodule", "--quiet", "add", library, "mod");
        _git.Commit();
        string inside = _git.Write("mod/lib.md", "changed\n");

        GitRepository module = GitRepository.Find(inside)!;
        Assert.Equal(_git.P("mod"), module.WorkTree);
        Assert.Equal(_git.P(".git/modules/mod"), module.GitDirectory);
        Assert.Equal(GitFileState.Modified, new GitReader(module, _git.Options).StatusOf(inside, TestContext.Current.CancellationToken)!.State);

        GitTreeSnapshot scan = Scan(_git.Reader());
        Assert.Empty(scan.Changed);
        Assert.Null(scan.StatusOf(inside, isFolder: false));
        Assert.Null(scan.StatusOf(_git.P("mod"), isFolder: true));
    }

    [Fact]
    public void A_linked_worktree_has_its_own_head_and_index()
    {
        _git.Init();
        _git.Write("a.md", "main\n");
        _git.Commit();
        string other = Path.Join(_git.Root, "other");
        _git.Git("worktree", "add", "-q", "-b", "side", other);
        File.WriteAllText(Path.Join(other, "a.md"), "side\n");
        _git.GitIn(other, "commit", "-q", "-am", "side");
        GitRepository linked = GitRepository.Find(Path.Join(other, "a.md"))!;
        Assert.Equal(_git.P(".git"), linked.CommonDirectory);
        Assert.NotEqual(linked.CommonDirectory, linked.GitDirectory);
        Assert.Equal("side\n", Text(new GitReader(linked, _git.Options).ReadHead(Path.Join(other, "a.md"), 1 << 20, TestContext.Current.CancellationToken)));
        Assert.Equal("main\n", Text(_git.Reader().ReadHead(_git.P("a.md"), 1 << 20, TestContext.Current.CancellationToken)));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void A_commit_writes_in_the_folder_of_the_branch(string kind)
    {
        string work = Build(kind);
        GitRepository repository = GitRepository.Find(work)!;
        IReadOnlyList<string> folders = repository.StateFolders();
        Assert.Equal(repository.GitDirectory, folders[0]);
        string[] before = [.. folders.Skip(1).Select(Entries)];
        Assert.NotEmpty(before);

        _git.GitIn(work, "commit", "-q", "--allow-empty", "-m", "next");

        Assert.NotEqual(before, folders.Skip(1).Select(Entries));

        static string Entries(string folder) => string.Join('\n', new DirectoryInfo(folder).EnumerateFiles().OrderBy(f => f.Name, StringComparer.Ordinal).Select(f => $"{f.Name}|{f.LastWriteTimeUtc.Ticks}"));
    }

    [Fact]
    public void The_folder_of_the_branch_is_found_for_every_kind_of_head()
    {
        _git.Init();
        _git.Write("a.md", "a\n");
        string gitFolder = _git.P(".git");
        IReadOnlyList<string> Folders() => GitRepository.Find(_git.Repo)!.StateFolders();
        Assert.Equal([gitFolder, Path.Join(gitFolder, "refs", "heads")], Folders()); // no commit yet

        _git.Commit();
        _git.Git("switch", "-q", "-c", "team/topic");
        Assert.Equal([gitFolder, Path.Join(gitFolder, "refs", "heads", "team")], Folders());

        _git.Git("pack-refs", "--all"); // git removes the empty folder
        Assert.False(Directory.Exists(Path.Join(gitFolder, "refs", "heads", "team")));
        Assert.Equal([gitFolder, Path.Join(gitFolder, "refs", "heads")], Folders());

        _git.Git("switch", "-q", "--detach");
        Assert.Equal([gitFolder], Folders());

        File.WriteAllText(Path.Join(gitFolder, "HEAD"), "ref: refs/heads/../../../outside/x\n");
        Assert.Equal([gitFolder], new GitRepository(_git.Repo, gitFolder, gitFolder).StateFolders());
    }

    [Fact]
    public void Lfs_files_are_compared_by_the_pointer()
    {
        _git.Init();
        byte[] content = [1, 2, 3, 0, 4];
        string hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(content));
        _git.Write("a.bin", $"version https://git-lfs.github.com/spec/v1\noid sha256:{hash}\nsize 5\n");
        _git.Commit();
        _git.Write(".gitattributes", "*.bin filter=lfs diff=lfs merge=lfs -text\n");
        _git.Write("a.bin", content);
        GitReader reader = _git.Reader();
        Assert.Equal(GitFileState.Clean, Status(reader, "a.bin")!.State);
        Assert.True(reader.ReadHead(_git.P("a.bin"), 1 << 20, TestContext.Current.CancellationToken).IsLfsPointer);
        _git.Write("a.bin", [9, 9, 9, 0, 9]);
        Assert.Equal(GitFileState.Modified, Status(reader, "a.bin")!.State);
    }

    [Fact]
    public void Files_git_was_told_not_to_look_at_are_unchanged()
    {
        _git.Init();
        _git.Write("assumed.md", "x\n");
        _git.Write("skipped.md", "x\n");
        _git.Commit();
        _git.Git("update-index", "--assume-unchanged", "assumed.md");
        _git.Git("update-index", "--skip-worktree", "skipped.md");
        _git.Write("assumed.md", "y\n");
        File.Delete(_git.P("skipped.md"));
        Assert.Equal(GitFileState.Clean, Status(_git.Reader(), "assumed.md")!.State);
        Assert.Empty(Scan(_git.Reader()).Changed);
    }

    [Fact]
    public void An_object_that_is_not_on_this_computer_is_said_to_be_missing()
    {
        _git.Init();
        _git.Write("a.md", "x\n");
        _git.Commit();
        string id = _git.Git("rev-parse", "HEAD:a.md").Trim();
        string file = _git.P($".git/objects/{id[..2]}/{id[2..]}");
        File.SetAttributes(file, FileAttributes.Normal);
        File.Delete(file);
        Assert.Equal(GitHeadVersionStatus.NotOnThisComputer, _git.Reader().ReadHead(_git.P("a.md"), 1 << 20, TestContext.Current.CancellationToken).Status);
        Assert.Equal(GitFileState.Clean, Status(_git.Reader(), "a.md")!.State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_version_over_the_limit_is_not_read(bool packed)
    {
        _git.Init();
        _git.Write("a.md", new string('x', 5000));
        _git.Commit();
        if (packed)
        {
            _git.Git("gc", "-q");
        }

        Assert.Equal(GitHeadVersionStatus.TooLarge, _git.Reader().ReadHead(_git.P("a.md"), 4999, TestContext.Current.CancellationToken).Status);
        Assert.Equal(5000, _git.Reader().ReadHead(_git.P("a.md"), 5000, TestContext.Current.CancellationToken).Bytes.Length);
    }

    [Fact]
    public void Above_the_limits_there_is_no_answer()
    {
        _git.Init();
        for (int i = 0; i < 20; i++)
        {
            _git.Write($"f{i}.md", "0123456789\n");
        }

        _git.Commit();
        _git.Write("f1.md", "9876543210\n");
        Assert.Null(_git.Reader(_git.Options with { MaxScanEntries = 10 }).Scan(_git.Repo, TestContext.Current.CancellationToken));
        GitReader small = _git.Reader(_git.Options with { MaxCompareBytes = 5 });
        Assert.Null(Status(small, "f1.md"));
        Assert.Null(Scan(small).StatusOf(_git.P("f1.md"), isFolder: false));
    }

    [Fact]
    public void A_split_index_is_not_read()
    {
        _git.Init();
        _git.Write("a.md", "x\n");
        _git.Commit();
        _git.Git("update-index", "--split-index");
        Assert.Null(Status(_git.Reader(), "a.md"));
        Assert.Null(_git.Reader().Scan(_git.Repo, TestContext.Current.CancellationToken));
        Assert.Equal("x\n", Text(_git.Reader().ReadHead(_git.P("a.md"), 1 << 20, TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void A_cancelled_read_ends()
    {
        _git.Init();
        _git.Write("a.md", "x\n");
        _git.Commit();
        Assert.Throws<OperationCanceledException>(() => _git.Reader().Scan(_git.Repo, new CancellationToken(canceled: true)));
    }

    private static string Text(GitHeadVersion head)
    {
        Assert.Equal(GitHeadVersionStatus.Found, head.Status);
        return Encoding.UTF8.GetString(head.Bytes);
    }

    private static GitTreeSnapshot Scan(GitReader reader)
    {
        GitTreeSnapshot? scan = reader.Scan(reader.Repository.WorkTree, TestContext.Current.CancellationToken);
        Assert.NotNull(scan);
        return scan;
    }

    private GitFileStatus? Status(GitReader reader, string path) => reader.StatusOf(_git.P(path), TestContext.Current.CancellationToken);

    // A working tree with every state in it.
    private string Build(string kind)
    {
        string work = _git.Repo;
        _git.Init(kind switch { "sha256" => ["--object-format=sha256"], "reftable" => ["--ref-format=reftable"], _ => [] });
        if (kind == "worktree")
        {
            _git.Commit("start");
            work = Path.Join(_git.Root, "linked");
            _git.Git("worktree", "add", "-q", "-b", "side", work);
        }

        void Put(string path, string text)
        {
            string full = Path.Join(work, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, text);
        }

        for (int i = 0; i < 30; i++)
        {
            Put($"many/{i % 5}/file{i}.md", $"text {i}\n");
        }

        foreach (string path in new[] { "clean.md", "modified.md", "staged.md", "both.md", "deleted.md", "staged-delete.md", "old.md", "sub/deep/one.md", "sub/deep/two.md", "sub-a.md", "sub.md", "unstaged-only.md" })
        {
            Put(path, $"the text of {path}\n");
        }

        Put(".gitignore", "*.tmp\nbuild/\n");
        _git.GitIn(work, "add", "-A");
        _git.GitIn(work, "commit", "-q", "-m", "first");
        if (kind == "packed")
        {
            _git.Git("gc", "-q", "--aggressive");
        }

        if (kind == "index4")
        {
            _git.Git("update-index", "--index-version", "4");
        }

        Put("staged.md", "staged\n");
        Put("both.md", "staged\n");
        Put("sub/new/added.md", "added\n");
        _git.GitIn(work, "add", "staged.md", "both.md", "sub/new/added.md");
        _git.GitIn(work, "rm", "-q", "staged-delete.md");
        _git.GitIn(work, "rm", "-q", "--cached", "unstaged-only.md");
        _git.GitIn(work, "mv", "old.md", "sub/renamed.md");
        Put("both.md", "changed again\n");
        Put("modified.md", "modified\n");
        Put("many/3/file3.md", "modified\n");
        File.Delete(Path.Join(work, "deleted.md"));
        Put("untracked.md", "untracked\n");
        Put("new folder/x/untracked.md", "untracked\n");
        Put("a.tmp", "ignored\n");
        Put("build/x/y.md", "ignored\n");
        return work;
    }

    private void AssertAgrees(GitReader reader, string work)
    {
        Dictionary<string, string> expected = Expected(work);
        GitTreeSnapshot scan = Scan(reader);
        Assert.Equal(Lines(expected), Lines(scan.Changed.ToDictionary(p => p.Key, p => Describe(p.Value))));

        // And one file at a time.
        foreach (string file in Directory.EnumerateFiles(work, "*", SearchOption.AllDirectories))
        {
            string path = Path.GetRelativePath(work, file).Replace('\\', '/');
            if (path == ".git" || path.StartsWith(".git/", StringComparison.Ordinal))
            {
                continue;
            }

            GitFileStatus? one = reader.StatusOf(file, TestContext.Current.CancellationToken);
            Assert.Equal(expected.GetValueOrDefault(path, path.EndsWith(".tmp", StringComparison.Ordinal) || path.StartsWith("build/", StringComparison.Ordinal) ? "Ignored" : "Clean"), Describe(one!));
            Assert.Equal(one, scan.StatusOf(file, isFolder: false));
        }
    }

    private static string Lines(Dictionary<string, string> all) => string.Join('\n', all.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + ": " + p.Value));

    private static string Describe(GitFileStatus status) =>
        status.State + (status.IsStaged && status.State != GitFileState.Staged ? " and staged" : string.Empty) + (status.RenamedFrom is { } from ? " from " + from : string.Empty);

    // git status in the words of the reader. https://git-scm.com/docs/git-status, "Porcelain Format Version 1" with -z.
    private Dictionary<string, string> Expected(string work)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        string[] parts = _git.GitIn(work, "status", "--porcelain=v1", "-z", "--untracked-files=all", "--find-renames=100%").Split('\0', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            (char x, char y, string path) = (parts[i][0], parts[i][1], parts[i][3..]);
            string from = x == 'R' ? " from " + parts[++i] : string.Empty;
            bool staged = x is not (' ' or '?');
            string word = (x, y) switch
            {
                ('?', _) => "Untracked",
                (_, 'M') => "Modified" + (staged ? " and staged" : string.Empty),
                (_, 'D') => "Deleted" + (staged ? " and staged" : string.Empty),
                ('D', _) => "Deleted and staged",
                _ => "Staged",
            };
            if (!(word == "Deleted and staged" && result.GetValueOrDefault(path) == "Untracked"))
            {
                result[path] = word + from; // "removed from the index but still there" is listed twice; the file on disk counts
            }
        }

        return result;
    }
}
