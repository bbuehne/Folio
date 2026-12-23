using Xunit;
using System.Diagnostics;
using System.Text;
using Folio.Core.Git;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.Git;

/// <summary>Looking at a folder from anywhere runs nothing, writes nothing and goes nowhere (ADR 0873).</summary>
public sealed class GitSafetyTests : IDisposable
{
    private readonly TempGit _git = new();

    public void Dispose() => _git.Dispose();

    [Fact]
    public void Nothing_the_repository_names_is_run_and_nothing_is_written()
    {
        string marker = Path.Join(_git.Root, "ran.txt");
        string program = $"sh -c 'echo ran >> \"{marker.Replace('\\', '/')}\"; cat'";
        _git.Init();
        _git.Write("a.md", "one\n");
        _git.Write("b.txt", "one\n");
        _git.Write("sub/c.md", "one\n");
        _git.Commit();
        foreach (string hook in new[] { "post-index-change", "fsmonitor-watchman", "reference-transaction", "pre-commit", "post-checkout" })
        {
            _git.Write(".git/hooks/" + hook, "#!/bin/sh\necho ran >> \"" + marker.Replace('\\', '/') + "\"\n");
        }

        foreach (string key in new[]
        {
            "core.fsmonitor", "core.pager", "core.editor", "core.sshCommand", "core.askPass", "core.gitProxy", "core.alternateRefsCommand",
            "filter.evil.clean", "filter.evil.smudge", "filter.evil.process", "filter.lfs.clean", "filter.lfs.process", "diff.external",
            "diff.evil.textconv", "diff.evil.command", "merge.evil.driver", "credential.helper", "uploadpack.packObjectsHook", "gpg.program", "alias.status",
        })
        {
            _git.Git("config", key, program);
        }

        _git.Git("config", "filter.evil.required", "true");
        _git.Git("config", "extensions.partialClone", "origin");
        _git.Git("config", "remote.origin.promisor", "true");
        _git.Git("config", "remote.origin.url", "ext::" + program);
        _git.Git("config", "protocol.ext.allow", "always");
        _git.Git("config", "core.untrackedCache", "true");
        _git.Write(".gitattributes", "*.md filter=evil diff=evil merge=evil\n*.txt filter=lfs diff=evil\n");
        _git.Write("a.md", "two\n");
        _git.Write("b.txt", "two\n");
        _git.Write("new.md", "new\n");

        // The bait works: git itself does run it.
        _git.Run(_git.Repo, "status");
        Assert.True(File.Exists(marker), "The test's program was not run by git, so the test proves nothing.");
        File.Delete(marker);

        string before = TempGit.Fingerprint(_git.Repo);
        GitReader reader = _git.Reader();
        foreach (string path in new[] { "a.md", "b.txt", "sub/c.md", "new.md", ".gitattributes" })
        {
            _ = reader.StatusOf(_git.P(path), TestContext.Current.CancellationToken);
            _ = reader.ReadHead(_git.P(path), 1 << 20, TestContext.Current.CancellationToken);
        }

        Assert.NotNull(reader.Scan(_git.Repo, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(marker));
        Assert.Equal(before, TempGit.Fingerprint(_git.Repo));

        // What only the filter could tell is not guessed.
        Assert.Null(reader.StatusOf(_git.P("a.md"), TestContext.Current.CancellationToken));
        Assert.Equal("one\n", Encoding.UTF8.GetString(reader.ReadHead(_git.P("a.md"), 1 << 20, TestContext.Current.CancellationToken).Bytes));
    }

    [Fact]
    public void The_git_code_starts_no_process()
    {
        string source = Path.Join(FindRepositoryRoot(), "src", "Folio.Core", "Git");
        string[] files = Directory.GetFiles(source, "*.cs", SearchOption.AllDirectories);
        Assert.NotEmpty(files);
        foreach (string file in files)
        {
            string text = File.ReadAllText(file);
            foreach (string word in new[] { "System.Diagnostics.Process", "ProcessStartInfo", "Process.Start", "ExternalProcess", "DllImport", "LibraryImport", "FileAccess.Write", "FileAccess.ReadWrite", "File.Write", "File.Delete", "File.Move", "HttpClient", "System.Net" })
            {
                Assert.False(text.Contains(word, StringComparison.Ordinal), $"{Path.GetFileName(file)} uses {word}");
            }
        }
    }

    [Fact]
    public void Reading_does_not_keep_the_index_or_a_branch_from_being_replaced()
    {
        _git.Init();
        _git.Write("a.md", "one\n");
        _git.Commit();
        GitReader reader = _git.Reader();
        Assert.NotNull(reader.Scan(_git.Repo, TestContext.Current.CancellationToken));
        foreach (string path in new[] { ".git/index", ".git/HEAD", ".git/refs/heads/main" })
        {
            string copy = _git.P(path) + ".new";
            File.Copy(_git.P(path), copy);
            File.Move(copy, _git.P(path), overwrite: true); // fails while any handle is open
        }
    }

    [Theory]
    [InlineData("gitdir: \\\\server.invalid\\share\\repo\\.git")]
    [InlineData("gitdir: //server.invalid/share/repo/.git")]
    [InlineData("gitdir: \\\\?\\UNC\\server.invalid\\share\\.git")]
    [InlineData("gitdir: \\\\.\\pipe\\x")]
    [InlineData("gitdir: /repo/.git")]
    [InlineData("gitdir: C:repo")]
    [InlineData("gitdir: ")]
    [InlineData("something else")]
    [InlineData("")]
    public void A_git_file_that_leads_off_this_computer_or_nowhere_is_no_repository(string content)
    {
        string file = _git.Write("a.md", "x\n");
        _git.Write(".git", content);
        var watch = Stopwatch.StartNew();
        Assert.Null(GitRepository.Find(file));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), "Something was asked for over the network.");
    }

    [Fact]
    public void Shared_objects_and_common_folders_off_this_computer_are_not_touched()
    {
        _git.Init();
        string file = _git.Write("a.md", "x\n");
        _git.Commit();
        _git.Write(".git/objects/info/alternates", "//server.invalid/share/objects\n\\\\server.invalid\\share\\objects\n");
        var watch = Stopwatch.StartNew();
        Assert.Equal(GitFileState.Clean, _git.Reader().StatusOf(file, TestContext.Current.CancellationToken)!.State);
        Assert.Equal(GitHeadVersionStatus.NotInCommit, _git.Reader().ReadHead(_git.P("none.md"), 1 << 20, TestContext.Current.CancellationToken).Status);

        string linked = Path.Join(_git.Root, "linked");
        _git.Git("worktree", "add", "-q", linked);
        Assert.NotNull(GitRepository.Find(linked));
        File.WriteAllText(Directory.GetFiles(_git.P(".git/worktrees"), "commondir", SearchOption.AllDirectories).Single(), "//server.invalid/share/.git\n");
        Assert.Null(GitRepository.Find(linked));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), "Something was asked for over the network.");
    }

    [Theory]
    [InlineData(@"\\server\share\x", false)]
    [InlineData("//server/share/x", false)]
    [InlineData(@"\\?\C:\x", false)]
    [InlineData(@"\\.\C:\x", false)]
    [InlineData(@"\x", false)]
    [InlineData("C:x", false)]
    [InlineData("x", false)]
    public void Only_full_local_paths_are_followed(string path, bool local) => Assert.Equal(local, GitRepository.IsOnThisComputer(path));

    [Fact]
    public void A_drive_letter_that_stands_for_a_server_is_not_followed()
    {
        Assert.False(GitRepository.IsOnThisComputer(Here(@"Z:\repo"), path => path.StartsWith(Here(@"Z:\"), StringComparison.Ordinal)));
        Assert.True(GitRepository.IsOnThisComputer(Here(@"C:\repo"), path => path.StartsWith(Here(@"Z:\"), StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("core.bare", "true")]
    [InlineData("core.worktree", "../elsewhere")]
    [InlineData("core.repositoryformatversion", "2")]
    public void A_repository_of_a_kind_folio_does_not_read_gives_nothing(string key, string value)
    {
        _git.Init();
        string file = _git.Write("a.md", "x\n");
        Assert.NotNull(GitRepository.Find(file));
        _git.Git("config", key, value);
        Assert.Null(GitRepository.Find(file));
    }

    [Fact]
    public void An_unknown_extension_gives_nothing()
    {
        _git.Init();
        string file = _git.Write("a.md", "x\n");
        File.AppendAllText(_git.P(".git/config"), "[core]\n\trepositoryformatversion = 1\n[extensions]\n\tfuture = true\n");
        Assert.Null(GitRepository.Find(file));
    }

    [Fact]
    public void Without_a_repository_and_inside_a_git_folder_there_is_nothing()
    {
        string file = _git.Write("a.md", "x\n");
        Assert.Null(GitRepository.Find(file));
        _git.Init();
        Assert.Equal(_git.Repo, GitRepository.Find(file)!.WorkTree);
        Assert.Null(GitRepository.Find(_git.P(".git/config")));
        Assert.Null(GitRepository.Find(_git.P(".git/refs/heads")));
        Assert.Null(_git.Reader().StatusOf(_git.P(".git/config"), TestContext.Current.CancellationToken));
        Assert.Null(_git.Reader().StatusOf(Path.Join(_git.Root, "outside.md"), TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("ref: refs/heads/../../../secret")]
    [InlineData("ref: ../secret")]
    [InlineData("ref: refs/heads/C:x")]
    [InlineData("ref: refs//heads")]
    [InlineData("ref: HEAD")]
    [InlineData("nonsense")]
    public void A_head_that_names_no_branch_is_not_followed(string head)
    {
        _git.Init();
        string file = _git.Write("a.md", "x\n");
        _git.Commit();
        _git.Write(".git/HEAD", head + "\n");
        Assert.Null(_git.Reader().StatusOf(file, TestContext.Current.CancellationToken));
        Assert.Equal(GitHeadVersionStatus.Unreadable, _git.Reader().ReadHead(file, 1 << 20, TestContext.Current.CancellationToken).Status);
    }

    [Fact]
    public void Links_inside_the_git_folder_are_not_followed()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Junctions are a Windows feature.");
        _git.Init();
        string file = _git.Write("a.md", "x\n");
        _git.Commit();
        _git.Git("repack", "-adfq");
        _git.Git("prune-packed");
        foreach (string folder in new[] { ".git/objects/pack", ".git/refs/heads" })
        {
            string elsewhere = Path.Join(_git.Root, "elsewhere");
            Assert.Equal(GitHeadVersionStatus.Found, _git.Reader().ReadHead(file, 1 << 20, TestContext.Current.CancellationToken).Status);
            Directory.Move(_git.P(folder), elsewhere);
            CreateJunction(_git.P(folder), elsewhere);
            Assert.Equal(GitHeadVersionStatus.Unreadable, HeadStatus(file));
            Directory.Delete(_git.P(folder));
            Directory.Move(elsewhere, _git.P(folder));
        }
    }

    private GitHeadVersionStatus HeadStatus(string file)
    {
        try
        {
            return _git.Reader().ReadHead(file, 1 << 20, TestContext.Current.CancellationToken).Status;
        }
        catch (IOException)
        {
            return GitHeadVersionStatus.Unreadable; // refused when the packs are listed
        }
    }

    private static void CreateJunction(string link, string target)
    {
        var start = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        foreach (string argument in (string[])["/c", "mklink", "/J", link, target])
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start)!;
        _ = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    [Fact]
    public void Folders_noted_in_the_index_cannot_stand_for_endless_paths()
    {
        byte[] folder = "a\0-1 1\n"u8.ToArray(); // each one inside the one before
        byte[] data = [.. "DIRC"u8, 0, 0, 0, 2, 0, 0, 0, 0, .. "TREE"u8, .. BigEndian(folder.Length * 10_000), .. Enumerable.Repeat(folder, 10_000).SelectMany(f => f), .. new byte[20]];
        Assert.Throws<GitFormatException>(() => GitIndex.Parse(data, GitId.Sha1Length, DateTime.UtcNow));
    }

    [Fact]
    public void A_reftable_cannot_repeat_a_very_long_name()
    {
        byte[] name = Encoding.ASCII.GetBytes(new string('a', 5000));
        int suffix = name.Length << 3;
        byte[] record = [0, (byte)(0x80 | ((suffix >> 14) - 1)), (byte)(0x80 | (((suffix >> 7) - 1) & 0x7f)), (byte)(suffix & 0x7f), .. name, 0];
        int length = 24 + 4 + record.Length + 2;
        byte[] table = [.. "REFT"u8, 1, .. new byte[19], (byte)'r', 0, (byte)(length >> 8), (byte)length, .. record, .. new byte[2 + 68]];
        GitFormatException refused = Assert.Throws<GitFormatException>(() => GitHead.FindInTable(table, "refs/heads/main"u8.ToArray(), out _));
        Assert.Contains("record", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_delta_that_claims_an_enormous_size_reserves_no_memory()
    {
        _git.Init();
        var id = GitId.Read(Enumerable.Repeat((byte)7, 20).ToArray());
        using var one = new MemoryStream();
        using (var deflate = new System.IO.Compression.ZLibStream(one, System.IO.Compression.CompressionMode.Compress, leaveOpen: true))
        {
            deflate.WriteByte(0);
        }

        // At 12 an entry of the largest size there is; after it a delta of one byte that builds on it.
        byte[] huge = [0xEF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x7F, 1];
        byte[] pack = [.. "PACK"u8, 0, 0, 0, 2, 0, 0, 0, 2, .. huge, 0x61, (byte)huge.Length, .. one.ToArray(), .. new byte[20]];
        byte[] index = [.. Enumerable.Range(0, 256).SelectMany(b => BigEndian(b >= 7 ? 1 : 0)), .. BigEndian(12 + huge.Length), .. Enumerable.Repeat((byte)7, 20), .. new byte[40]];
        _git.Write(".git/objects/pack/pack-1.pack", pack);
        _git.Write(".git/objects/pack/pack-1.idx", index);
        GitObject found = new GitObjects(GitRepository.Find(_git.Repo)!).Read(id, 1 << 20, TestContext.Current.CancellationToken);
        Assert.True(found.IsTooLarge);
        Assert.Null(found.Content);
    }

    private static byte[] BigEndian(int value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    // Damaged files give no answer or the right one, and never an exception, a hang or a huge buffer.
    [Theory]
    [InlineData("files")]
    [InlineData("reftable")]
    public void Damaged_repositories_never_break_the_reader(string kind)
    {
        _git.Init(kind == "reftable" ? ["--ref-format=reftable"] : []);
        for (int i = 0; i < 8; i++)
        {
            _git.Write($"d{i % 3}/f{i}.md", string.Join('\n', Enumerable.Range(0, 200)) + i);
        }

        _git.Commit();
        _git.Write("d0/f0.md", string.Join('\n', Enumerable.Range(0, 200)) + "changed");
        _git.Commit();
        _git.Git("repack", "-adfq");
        _git.Git("prune-packed");
        _git.Write("loose.md", "loose\n");
        _git.Commit();
        string[] targets = [.. Directory.GetFiles(_git.P(".git"), "*", SearchOption.AllDirectories).Where(f => !f.Contains("hooks", StringComparison.Ordinal) && !f.Contains("logs", StringComparison.Ordinal))];
        var random = new Random(873);
        for (int round = 0; round < 400; round++)
        {
            string target = targets[round % targets.Length];
            File.SetAttributes(target, FileAttributes.Normal);
            byte[] original = File.ReadAllBytes(target);
            byte[] damaged = [.. original];
            if (damaged.Length == 0)
            {
                continue;
            }

            if (round % 5 == 0)
            {
                damaged = damaged[..random.Next(damaged.Length)];
            }
            else
            {
                for (int i = random.Next(1, 6); i > 0; i--)
                {
                    int limit = round % 2 == 0 ? damaged.Length : Math.Min(damaged.Length, 1200);
                    damaged[random.Next(limit)] = (byte)(random.Next(3) == 0 ? 255 : random.Next(256));
                }
            }

            File.WriteAllBytes(target, damaged);
            try
            {
                if (GitRepository.Find(_git.Repo) is { } repository)
                {
                    GitReader reader;
                    try
                    {
                        reader = new GitReader(repository, _git.Options);
                    }
                    catch (IOException)
                    {
                        continue;
                    }

                    _ = reader.StatusOf(_git.P("d0/f0.md"), TestContext.Current.CancellationToken);
                    GitHeadVersion head = reader.ReadHead(_git.P("d0/f0.md"), 1 << 20, TestContext.Current.CancellationToken);
                    Assert.True(head.Status != GitHeadVersionStatus.Found || head.Bytes.Length > 0);
                    _ = reader.Scan(_git.Repo, TestContext.Current.CancellationToken);
                }
            }
            finally
            {
                File.WriteAllBytes(target, original);
            }
        }

        Assert.NotNull(_git.Reader().Scan(_git.Repo, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void The_users_ignore_file_is_found_by_gits_rules()
    {
        string Home(params string[] parts) => Path.Join([_git.Home, .. parts]);
        string? Find(Dictionary<string, string>? environment = null) => GitUserSettings.FindExcludesFile(k => environment?.GetValueOrDefault(k), _git.Home);

        Assert.Null(Find());
        Directory.CreateDirectory(Home(".config", "git"));
        File.WriteAllText(Home(".config", "git", "ignore"), "x");
        Assert.Equal(Home(".config", "git", "ignore"), Find());
        File.WriteAllText(Home("mine.txt"), "x");
        File.WriteAllText(Home(".gitconfig"), "[core]\n\texcludesFile = ~/mine.txt\n");
        Assert.Equal(Home("mine.txt"), Find());
        Assert.Null(Find(new() { ["GIT_CONFIG_GLOBAL"] = Home("none"), ["XDG_CONFIG_HOME"] = Home("none") }));
        File.WriteAllText(Home(".gitconfig"), "[core]\n\texcludesFile = //server.invalid/share/ignore\n");
        Assert.Null(Find());
    }

    [Fact]
    public void Configuration_is_read_as_git_reads_it()
    {
        GitConfigFile file = GitConfigFile.Parse("""
            [Core]
                bare = false ; comment
                worktree = "a # b" # comment
                excludesFile = C:\\x\\y
                flag
            [core "sub"] bare = true
            [include] path = other
            [a] long = one \
            two
            [core] bare = yes
            broken
            """);
        Assert.True(file.IsTrue("core.bare"));
        Assert.True(file.IsTrue("core.flag"));
        Assert.Equal("a # b", file["core.worktree"]);
        Assert.Equal(@"C:\x\y", file["core.excludesfile"]);
        Assert.Equal("one two", file["a.long"]);
        Assert.Null(file["core.sub.bare"]);
    }

    private static string FindRepositoryRoot()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Join(folder.FullName, "Folio.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("The repository root was not found.");
    }
}
