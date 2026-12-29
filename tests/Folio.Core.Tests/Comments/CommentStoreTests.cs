using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Folio.Core.Comments;
using Folio.Core.History;
using Folio.Core.Latex;
using Folio.Core.Paths;
using Folio.Core.Tests.Documents;
using Microsoft.Extensions.Time.Testing;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.Comments;

/// <summary>The store of review comments (ADR 0869), in a temp data folder.</summary>
public sealed class CommentStoreTests : IDisposable
{
    private const string Text = "# Plan\n\nThe first step is to write everything down.\n\nThe second step is to do it.\n";
    private const string Passage = "write everything down";

    private static readonly DateTimeOffset Start = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private static readonly CommentAuthor Agent = CommentAuthor.Agent("claude-code 2.1.0");

    private readonly TempDirectory _temp = new();
    private readonly FakeTimeProvider _clock = new(Start);
    private readonly AppPaths _paths;
    private readonly string _doc;

    public CommentStoreTests()
    {
        _paths = AppPaths.Resolve(_temp.Path, _ => null, _ => throw new InvalidOperationException("no real folders in tests"));
        _doc = Path.Combine(_temp.Path, "work", "plan.md"); // never created: comments do not need the document
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static CommentAnchor Anchor { get; } = AnchorIn(Text);

    private string Folder => _paths.CommentsDirectory;

    public void Dispose() => _temp.Dispose();

    private static CommentAnchor AnchorIn(string text)
    {
        AnchorMatch place = CommentAnchors.Find(text, new CommentAnchor { Quote = Passage, Length = Passage.Length, Before = "", After = "", StartLine = 1, EndLine = 1 });
        return CommentAnchors.Create(text, place.Range!.Value)!;
    }

    private CommentStore Store(TimeSpan? timeout = null) => new(Folder, _clock) { LockTimeout = timeout ?? TimeSpan.FromSeconds(30) };

    private string FileOf(string path) => Path.Combine(Folder, CommentStore.FileNameFor(path)!);

    private static async Task<ReviewComment> Add(CommentStore store, string path, string text = "Say how.")
    {
        CommentChangeResult result = await store.AddAsync(path, Anchor, text, null, Ct);
        Assert.Equal((CommentStatus.Done, null), (result.Status, result.Reason));
        return result.Comment!;
    }

    // ---- the life of a comment ---------------------------------------------------------------------------------------

    /// <summary>What the comments folder holds, without the lock files that stay elsewhere than on Windows (deleting one there can split a lock).</summary>
    private string[] FolderEntries() =>
        [.. Directory.GetFileSystemEntries(Folder).Where(entry => OperatingSystem.IsWindows() || !entry.EndsWith(".lock", StringComparison.Ordinal))];

    [Fact]
    public async Task A_comment_is_added_answered_resolved_reopened_and_deleted()
    {
        Assert.Equal(Path.Combine(_temp.Path, "local", "Comments"), Folder);
        CommentStore store = CommentStore.For(_paths, _clock);
        CommentListResult nothing = await store.ListAsync(_doc, Ct);
        Assert.Equal((CommentStatus.Done, 0, ""), (nothing.Status, nothing.Comments.Count, nothing.Revision));
        Assert.False(Directory.Exists(Folder)); // looking creates nothing

        ReviewComment added = await Add(store, _doc, "Say\r\nhow. 日本");
        Assert.Matches("^[0-9a-f]{12}$", added.Id);
        Assert.Equal(("Say\nhow. 日本", Start, true), (added.Text, added.Time, added.IsOpen));

        _clock.Advance(TimeSpan.FromMinutes(5));
        ReviewComment answered = (await store.ReplyAsync(_doc, added.Id, "Which\r\npart?", Agent, cancellationToken: Ct)).Comment!;
        Assert.True(answered.IsOpen);
        ReviewComment resolved = (await store.ReplyAsync(_doc, added.Id, "Done.", Agent, resolve: true, Ct)).Comment!;
        Assert.Equal(new CommentResolution(Agent, Start.AddMinutes(5)), resolved.Resolution);

        // Another resolve keeps who did it first; another store reads the same.
        await store.ResolveAsync(_doc, added.Id, CommentAuthor.You, Ct);
        CommentListResult listed = await Store().ListAsync(_doc.ToUpperInvariant(), Ct);
        ReviewComment read = Assert.Single(listed.Comments);
        Assert.Equal(resolved.Resolution, read.Resolution);
        Assert.Equal([new CommentReply(Agent, "Which\npart?", Start.AddMinutes(5)), new CommentReply(Agent, "Done.", Start.AddMinutes(5))], read.Replies);
        Assert.Equal(Anchor, read.Anchor);

        Assert.True((await store.ReopenAsync(_doc, added.Id, Ct)).Comment!.IsOpen);
        Assert.Equal(CommentAuthor.You, (await store.ResolveAsync(_doc, added.Id, CommentAuthor.You, Ct)).Comment!.Resolution!.By);

        Assert.Equal(added.Id, (await store.DeleteAsync(_doc, added.Id, Ct)).Comment!.Id);
        Assert.Empty((await store.ListAsync(_doc, Ct)).Comments);
        Assert.Empty(FolderEntries()); // the last comment takes its file along, on Windows also its lock
    }

    [Fact]
    public async Task Every_change_asks_for_a_comment_that_exists()
    {
        CommentStore store = Store();
        await Add(store, _doc);
        const string id = "000000000000";
        Assert.Equal(CommentStatus.NotFound, (await store.ReplyAsync(_doc, id, "x", CommentAuthor.You, cancellationToken: Ct)).Status);
        Assert.Equal(CommentStatus.NotFound, (await store.ResolveAsync(_doc, id, CommentAuthor.You, Ct)).Status);
        Assert.Equal(CommentStatus.NotFound, (await store.ReopenAsync(_doc, id, Ct)).Status);
        Assert.Equal(CommentStatus.NotFound, (await store.DeleteAsync(_doc, id, Ct)).Status);
        Assert.Equal(CommentStatus.NotFound, (await store.DeleteAsync(_doc + "x", id, Ct)).Status);
        Assert.Equal(CommentStatus.Invalid, (await store.DeleteAsync("plan.md", id, Ct)).Status);
        Assert.Equal(CommentStatus.Invalid, (await store.ListAsync("plan.md", Ct)).Status);
        Assert.Single(Directory.GetFiles(Folder, "*.json"));
    }

    [Fact]
    public async Task The_revision_changes_with_the_comments_and_only_then()
    {
        CommentStore store = Store();
        ReviewComment comment = await Add(store, _doc);
        string first = (await store.ListAsync(_doc, Ct)).Revision;
        await store.ReopenAsync(_doc, comment.Id, Ct); // it is open: nothing to write
        Assert.Equal(first, (await store.ListAsync(_doc, Ct)).Revision);
        await store.ResolveAsync(_doc, comment.Id, CommentAuthor.You, Ct);
        Assert.NotEqual(first, (await store.ListAsync(_doc, Ct)).Revision);
    }

    // ---- what is refused ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Files_that_hold_secrets_take_no_comments()
    {
        CommentStore store = Store();
        foreach (string name in (string[])[".env", "server.KEY", "credentials.json"])
        {
            CommentChangeResult result = await store.AddAsync(Path.Combine(_temp.Path, name), Anchor, "x", null, Ct);
            Assert.Equal(CommentStatus.Excluded, result.Status);
            Assert.Contains("secrets", result.Reason, StringComparison.Ordinal);
        }

        CommentChangeResult own = await store.AddAsync(_doc, Anchor, "x", ["plan.*"], Ct);
        Assert.Equal(CommentStatus.Excluded, own.Status);
        Assert.Contains("plan.*", own.Reason, StringComparison.Ordinal);
        Assert.Null(CommentStore.WhyExcluded(_doc, []));
        Assert.False(Directory.Exists(Folder));
    }

    [Fact]
    public async Task Text_names_and_anchors_are_checked()
    {
        CommentStore store = Store();
        ReviewComment comment = await Add(store, _doc);
        Assert.Equal(CommentStatus.Invalid, (await store.AddAsync(_doc, Anchor, " ", null, Ct)).Status);
        Assert.Equal(CommentStatus.Invalid, (await store.AddAsync(_doc, Anchor, new string('x', 4001), null, Ct)).Status);
        Assert.Equal(CommentStatus.Invalid, (await store.AddAsync(_doc, Anchor with { Length = 3 }, "x", null, Ct)).Status);
        Assert.Equal(CommentStatus.Invalid, (await store.AddAsync(_doc, Anchor with { Before = new string('x', 201) }, "x", null, Ct)).Status);
        Assert.Equal(CommentStatus.Invalid, (await store.ReplyAsync(_doc, comment.Id, "a\u202Eb", Agent, cancellationToken: Ct)).Status);
        Assert.Equal(CommentStatus.Invalid, (await store.ReplyAsync(_doc, comment.Id, "a", CommentAuthor.Agent("x\u202Ey"), cancellationToken: Ct)).Status);
        Assert.Equal(CommentStatus.Done, (await store.ReplyAsync(_doc, comment.Id, "a\u200Eb", CommentAuthor.You, cancellationToken: Ct)).Status);
        Assert.Single((await store.ListAsync(_doc, Ct)).Comments);
    }

    [Fact]
    public async Task Limits_stop_adding_but_not_resolving()
    {
        CommentStore store = Store();
        ReviewComment first = await Add(store, _doc);
        for (int i = 1; i < CommentLimits.MaxRepliesPerComment + 1; i++)
        {
            await store.ReplyAsync(_doc, first.Id, "r", Agent, cancellationToken: Ct);
        }

        CommentChangeResult reply = await store.ReplyAsync(_doc, first.Id, "one too many", Agent, resolve: true, Ct);
        Assert.Equal(CommentStatus.LimitReached, reply.Status);
        ReviewComment stored = Assert.Single((await store.ListAsync(_doc, Ct)).Comments);
        Assert.Equal((CommentLimits.MaxRepliesPerComment, true), (stored.Replies.Count, stored.IsOpen));
        Assert.Equal(CommentStatus.Done, (await store.ResolveAsync(_doc, first.Id, Agent, Ct)).Status);

        for (int i = 1; i < CommentLimits.MaxCommentsPerFile; i++)
        {
            await Add(store, _doc);
        }

        Assert.Equal(CommentStatus.LimitReached, (await store.AddAsync(_doc, Anchor, "x", null, Ct)).Status);
        Assert.Equal(CommentLimits.MaxCommentsPerFile, (await store.ListAsync(_doc, Ct)).Comments.Select(c => c.Id).Distinct().Count());
    }

    // ---- files that are not usable -----------------------------------------------------------------------------------

    [Theory]
    [InlineData("torn", CommentStatus.Unreadable)]
    [InlineData("empty", CommentStatus.Unreadable)]
    [InlineData("newer", CommentStatus.NewerVersion)]
    [InlineData("unknown field", CommentStatus.Unreadable)]
    [InlineData("null list", CommentStatus.Unreadable)]
    [InlineData("null comment", CommentStatus.Unreadable)]
    [InlineData("null replies", CommentStatus.Unreadable)]
    [InlineData("twice the same id", CommentStatus.Unreadable)]
    [InlineData("no version", CommentStatus.Unreadable)]
    [InlineData("another document", CommentStatus.Unreadable)]
    [InlineData("broken unicode", CommentStatus.Unreadable)]
    [InlineData("not json", CommentStatus.Unreadable)]
    public async Task A_file_that_cannot_be_used_is_left_byte_for_byte(string damage, CommentStatus expected)
    {
        CommentStore store = Store();
        ReviewComment comment = await Add(store, _doc);
        byte[] good = File.ReadAllBytes(FileOf(_doc));
        byte[] bad = damage switch
        {
            "torn" => good[..^20],
            "empty" => [],
            "newer" => Edit(good, r => (r["version"], r["shape"]) = (2, new JsonObject { ["any"] = "thing" })),
            "unknown field" => Edit(good, r => r["comments"]![0]!["color"] = "red"),
            "null list" => Edit(good, r => r["comments"] = null),
            "null comment" => Edit(good, r => r["comments"] = new JsonArray((JsonNode?)null)),
            "null replies" => Edit(good, r => r["comments"]![0]!["replies"] = null),
            "twice the same id" => Edit(good, r => r["comments"]!.AsArray().Add(r["comments"]![0]!.DeepClone())),
            "no version" => Edit(good, r => r.Remove("version")),
            "another document" => Edit(good, r => r["path"] = @"C:\other\file.md"),
            "broken unicode" => Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(good).Replace("Say how.", @"\ud800", StringComparison.Ordinal)),
            _ => "hello"u8.ToArray(),
        };
        File.WriteAllBytes(FileOf(_doc), bad);

        CommentListResult listed = await store.ListAsync(_doc, Ct);
        Assert.Equal(expected, listed.Status);
        Assert.Empty(listed.Comments);
        Assert.False(string.IsNullOrEmpty(listed.Reason));
        Assert.Equal(expected, (await store.AddAsync(_doc, Anchor, "x", null, Ct)).Status);
        Assert.Equal(expected, (await store.ReplyAsync(_doc, comment.Id, "x", Agent, cancellationToken: Ct)).Status);
        Assert.Equal(expected, (await store.ResolveAsync(_doc, comment.Id, Agent, Ct)).Status);
        Assert.Equal(expected, (await store.DeleteAsync(_doc, comment.Id, Ct)).Status);
        Assert.Equal(expected, (await store.RefreshAnchorsAsync(_doc, "x " + Text, Ct)).Status);
        CommentFolderResult folder = await store.ListFolderAsync(_temp.Path, cancellationToken: Ct);
        Assert.Equal((CommentStatus.Done, 0, 1), (folder.Status, folder.Files.Count, folder.Unreadable));

        Assert.Equal(bad, File.ReadAllBytes(FileOf(_doc)));
    }

    private static byte[] Edit(byte[] json, Action<JsonObject> change)
    {
        JsonObject root = JsonNode.Parse(json)!.AsObject();
        change(root);
        return Encoding.UTF8.GetBytes(root.ToJsonString());
    }

    [Fact]
    public async Task A_file_that_is_locked_by_another_program_is_a_failure_not_an_empty_list()
    {
        CommentStore store = Store();
        await Add(store, _doc);
        byte[] before = File.ReadAllBytes(FileOf(_doc));
        using (new FileStream(FileOf(_doc), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(CommentStatus.Failed, (await store.ListAsync(_doc, Ct)).Status);
            Assert.Equal(CommentStatus.Failed, (await store.AddAsync(_doc, Anchor, "x", null, Ct)).Status);
        }

        Assert.Equal(before, File.ReadAllBytes(FileOf(_doc)));
    }

    // ---- several writers ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Stores_that_write_one_document_at_the_same_time_lose_nothing()
    {
        ReviewComment shared = await Add(Store(), _doc, "shared");
        CommentStore[] stores = [Store(), Store(), Store(), Store()];
        Task[] writers = [.. stores.Select((store, s) => Task.Run(
            async () =>
            {
                for (int i = 0; i < 12; i++)
                {
                    CommentChangeResult result = i % 2 == 0
                        ? await store.AddAsync(_doc, Anchor, $"{s}-{i}", null, Ct)
                        : await store.ReplyAsync(_doc, shared.Id, $"{s}-{i}", Agent, cancellationToken: Ct);
                    Assert.Equal((CommentStatus.Done, null), (result.Status, result.Reason));
                }
            },
            Ct))];

        // A reader meanwhile sees whole files only, and never "no comments".
        Task all = Task.WhenAll(writers);
        while (!all.IsCompleted)
        {
            CommentListResult seen = await stores[0].ListAsync(_doc, Ct);
            Assert.Equal((CommentStatus.Done, null), (seen.Status, seen.Reason));
            Assert.NotEmpty(seen.Comments);
            await Task.Delay(5, Ct);
        }

        await all;
        IReadOnlyList<ReviewComment> comments = (await Store().ListAsync(_doc, Ct)).Comments;
        string[] expected(int parity) => [.. from s in Enumerable.Range(0, 4) from i in Enumerable.Range(0, 12) where i % 2 == parity select $"{s}-{i}"];
        Assert.Equal(expected(0).Order(), comments.Where(c => c.Id != shared.Id).Select(c => c.Text).Order());
        Assert.Equal(expected(1).Order(), comments.Single(c => c.Id == shared.Id).Replies.Select(r => r.Text).Order());
        Assert.Empty(Directory.GetFiles(Folder, "*.tmp"));
    }

    /// <summary>
    /// Holds the document's lock, as a change in another process does. It waits for it: on macOS a program that another test is
    /// starting can keep a released lock for a moment, and one attempt would leave the test without the lock and without a word.
    /// </summary>
    private static Task<CacheFileLock> HoldLock(string commentsFile) =>
        CacheFileLock.AcquireAsync(Path.ChangeExtension(commentsFile, ".lock"), TimeSpan.FromMilliseconds(10), TimeProvider.System, Ct);

    [Fact]
    public async Task A_file_that_is_gone_while_a_change_runs_is_waited_for()
    {
        await Add(Store(), _doc);
        string file = FileOf(_doc);
        Task<CommentListResult> reading;
        using (await HoldLock(file))
        {
            File.Move(file, file + ".away");
            reading = new CommentStore(Folder, _clock) { ReadTimeout = TimeSpan.FromMinutes(1) }.ListAsync(_doc, Ct); // not the limit's turn, however busy the machine is
            await Task.Delay(300, Ct); // far longer than a replace leaves the folder without the file
            Assert.False(reading.IsCompleted);
            File.Move(file + ".away", file);
        }

        Assert.Single((await reading).Comments);
    }

    [Fact]
    public async Task A_file_that_was_gone_for_a_moment_is_looked_for_again()
    {
        await Add(Store(), _doc);
        string file = FileOf(_doc);
        File.Delete(Path.ChangeExtension(file, ".lock"));
        File.Move(file, file + ".away");
        var store = new CommentStore(Folder, _clock) { OnMissing = () => File.Move(file + ".away", file) };
        Assert.Single((await store.ListAsync(_doc, Ct)).Comments);
    }

    [Fact]
    public async Task A_file_that_is_back_is_read_while_others_still_hold_the_lock()
    {
        await Add(Store(), _doc);
        string file = FileOf(_doc);
        File.Move(file, file + ".away");
        using (await HoldLock(file))
        {
            // Busy writers can keep the lock from a reader for longer than it waits, although the file is back at once.
            var store = new CommentStore(Folder, _clock) { OnMissing = () => File.Move(file + ".away", file) };
            CommentListResult seen = await store.ListAsync(_doc, Ct);
            Assert.Equal((CommentStatus.Done, null), (seen.Status, seen.Reason));
            Assert.Single(seen.Comments);
        }
    }

    [Fact]
    public async Task A_change_that_does_not_end_is_said_and_not_shown_as_no_comments()
    {
        await Add(Store(), _doc);
        string file = FileOf(_doc);
        using (await HoldLock(file))
        {
            File.Delete(file);
            var store = new CommentStore(Folder, _clock) { ReadTimeout = TimeSpan.FromMilliseconds(50) };
            CommentListResult seen = await store.ListAsync(_doc, Ct);
            Assert.Equal((CommentStatus.Failed, "The comments could not be read: another program is changing them."), (seen.Status, seen.Reason));
        }

        CommentListResult after = await Store().ListAsync(_doc, Ct);
        Assert.Equal((CommentStatus.Done, 0), (after.Status, after.Comments.Count));
    }

    [Fact]
    public async Task A_document_that_stays_locked_is_busy_and_unchanged()
    {
        await Add(Store(), _doc);
        byte[] before = File.ReadAllBytes(FileOf(_doc));
        using (await HoldLock(FileOf(_doc)))
        {
            CommentStore store = Store(TimeSpan.FromMilliseconds(100));
            Assert.Equal(CommentStatus.Busy, (await store.AddAsync(_doc, Anchor, "x", null, Ct)).Status);
            Assert.Equal(CommentStatus.Done, (await store.AddAsync(_doc + "2", Anchor, "x", null, Ct)).Status); // another document is free
            Assert.Single((await store.ListAsync(_doc, Ct)).Comments); // reading does not wait
            using var stop = new CancellationTokenSource(50);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Store().AddAsync(_doc, Anchor, "x", null, stop.Token));
        }

        Assert.Equal(before, File.ReadAllBytes(FileOf(_doc)));
    }

    // ---- folders -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_folder_lists_what_is_below_it_and_not_its_namesakes()
    {
        CommentStore store = Store();
        foreach (string path in (string[])[Here(@"C:\a\two.md"), Here(@"C:\a\sub\one.md"), Here(@"C:\ab\three.md"), Here(@"C:\a.md"), Here(@"D:\a\four.md")])
        {
            await Add(store, path);
        }

        async Task<string[]> Below(string folder) => [.. (await store.ListFolderAsync(folder, cancellationToken: Ct)).Files.Select(f => f.Path)];
        Assert.Equal([Here(@"C:\a\sub\one.md"), Here(@"C:\a\two.md")], await Below(Here(@"C:\a")));
        Assert.Equal([Here(@"C:\a\sub\one.md"), Here(@"C:\a\two.md")], await Below(Here(@"c:/A/")));
        Assert.Equal([Here(@"C:\a\sub\one.md")], await Below(Here(@"C:\a\sub")));
        Assert.Equal(OperatingSystem.IsWindows() ? 4 : 5, (await Below(Here(@"C:\"))).Length); // elsewhere the other drive is below the root too
        Assert.Empty(await Below(Here(@"C:\nothing")));

        CommentFolderResult two = await store.ListFolderAsync(Here(@"C:\"), maxFiles: 3, Ct);
        Assert.Equal((3, OperatingSystem.IsWindows() ? 1 : 2), (two.Files.Count, two.Omitted));
        Assert.Equal(CommentStatus.Invalid, (await store.ListFolderAsync("a", cancellationToken: Ct)).Status);
        Assert.Equal(CommentStatus.Done, (await new CommentStore(Path.Combine(_temp.Path, "none")).ListFolderAsync(Here(@"C:\a"), cancellationToken: Ct)).Status);
    }

    // ---- places ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Refresh_follows_a_found_passage_and_leaves_a_changed_or_lost_one_alone()
    {
        CommentStore store = Store();
        ReviewComment comment = await Add(store, _doc);
        string revision = (await store.ListAsync(_doc, Ct)).Revision;
        async Task<CommentAnchor> Stored() => Assert.Single((await store.ListAsync(_doc, Ct)).Comments).Anchor;

        await store.RefreshAnchorsAsync(_doc, Text, Ct);
        Assert.Equal(revision, (await store.ListAsync(_doc, Ct)).Revision); // nothing moved: nothing written

        string above = "Intro.\r\n\r\n" + Text;
        Assert.Equal(CommentStatus.Done, (await store.RefreshAnchorsAsync(_doc, above, Ct)).Status);
        Assert.Equal(AnchorIn(above), await Stored());
        Assert.Equal(5, (await Stored()).StartLine);

        await store.RefreshAnchorsAsync(_doc, above.Replace(Passage, "make a list", StringComparison.Ordinal), Ct);
        await store.RefreshAnchorsAsync(_doc, "all gone", Ct);
        Assert.Equal(AnchorIn(above), await Stored()); // the original quote stays, so it is found when the text comes back
        Assert.Equal(comment.Id, Assert.Single((await store.ListAsync(_doc, Ct)).Comments).Id);
    }

    // ---- deleting and links ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Delete_all_removes_folios_own_files_only()
    {
        CommentStore store = Store();
        Assert.Equal(new CommentDeleteAllResult(CommentStatus.Done, 0, 0, null), await store.DeleteAllAsync(Ct));
        await Add(store, _doc);
        await Add(store, _doc + "2");
        string key = HistoryStore.FileKey(_doc)!;
        File.WriteAllText(FileOf(_doc), "damaged");
        File.SetAttributes(FileOf(_doc + "2"), FileAttributes.ReadOnly);
        File.WriteAllText(Path.Combine(Folder, $"{key}.json.{Guid.NewGuid():N}.tmp"), "left by a crash");
        string[] strangers = ["notes.txt", key + ".json.bak", "x" + key + ".json"];
        foreach (string name in strangers)
        {
            File.WriteAllText(Path.Combine(Folder, name), "not Folio's");
        }

        string[] keptFolder = [Path.Combine(Folder, HistoryStore.FileKey(Here(@"C:\folder.md")) + ".json")];
        Directory.CreateDirectory(keptFolder[0]);

        Assert.Equal(new CommentDeleteAllResult(CommentStatus.Done, 2, 0, null), await store.DeleteAllAsync(Ct));
        Assert.Equal(strangers.Select(n => Path.Combine(Folder, n)).Concat(keptFolder).Order(), FolderEntries().Order());
    }

    [Fact]
    public async Task A_comments_folder_that_is_a_junction_is_never_used()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Junctions are a Windows feature.");
        string elsewhere = Path.Combine(_temp.Path, "elsewhere");
        await Add(new CommentStore(elsewhere, _clock), _doc);
        string[] before = Directory.GetFileSystemEntries(elsewhere);
        Directory.CreateDirectory(Path.GetDirectoryName(Folder)!);
        CreateJunction(Folder, elsewhere);
        try
        {
            CommentStore store = Store();
            Assert.Equal(CommentStatus.Failed, (await store.ListAsync(_doc, Ct)).Status);
            Assert.Equal(CommentStatus.Failed, (await store.AddAsync(_doc, Anchor, "x", null, Ct)).Status);
            Assert.Equal(CommentStatus.Failed, (await store.ListFolderAsync(_temp.Path, cancellationToken: Ct)).Status);
            Assert.Equal(CommentStatus.Failed, (await store.DeleteAllAsync(Ct)).Status);
            Assert.Equal(before, Directory.GetFileSystemEntries(elsewhere));
        }
        finally
        {
            Directory.Delete(Folder); // the junction, not its target
        }
    }

    private static void CreateJunction(string link, string target)
    {
        var start = new System.Diagnostics.ProcessStartInfo("cmd.exe") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
        foreach (string argument in (string[])["/c", "mklink", "/J", link, target])
        {
            start.ArgumentList.Add(argument);
        }

        using var process = System.Diagnostics.Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    [Fact]
    public async Task The_stored_file_is_versioned_names_its_document_and_keeps_other_scripts_readable()
    {
        await Add(Store(), _doc, "Größe 日本");
        string json = File.ReadAllText(FileOf(_doc));
        using JsonDocument parsed = JsonDocument.Parse(json);
        Assert.Equal(1, parsed.RootElement.GetProperty("version").GetInt32());
        Assert.Equal(_doc, parsed.RootElement.GetProperty("path").GetString());
        Assert.Contains("Größe 日本", json, StringComparison.Ordinal);
    }
}
