using System.Diagnostics;
using System.Text;
using Folio.Core.History;
using Folio.Core.Paths;
using Folio.Core.Tests.Documents;
using Folio.Core.Text;
using Microsoft.Extensions.Time.Testing;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.History;

/// <summary>The local history store (folio-d64.1.1, ADR 0833), in a temp data dir with a fake clock.</summary>
public sealed class HistoryStoreTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly TempDirectory _temp = new();
    private readonly FakeTimeProvider _clock = new(Start);
    private readonly AppPaths _paths;
    private readonly string _docA;
    private readonly string _docB;

    public HistoryStoreTests()
    {
        _paths = AppPaths.Resolve(_temp.Path, _ => null, _ => throw new InvalidOperationException("no real folders in tests"));
        _docA = Path.Combine(_temp.Path, "work", "a.md");
        _docB = Path.Combine(_temp.Path, "work", "b.md");
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _temp.Dispose();

    private HistoryStore Store(HistoryOptions? options = null) => HistoryStore.For(_paths, options, _clock);

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private static Task<HistoryRecordResult> Record(HistoryStore store, string path, string text, HistoryVersionKind kind = HistoryVersionKind.External, DateTimeOffset? time = null) =>
        store.RecordAsync(HistoryRecordRequest.WithBytes(path, kind, Bytes(text)) with { Time = time }, Ct);

    private string IndexOf(string path) => Path.Combine(_paths.HistoryDirectory, "files", HistoryStore.FileKey(path) + ".jsonl");

    private string BlobOf(string hash) => Path.Combine(_paths.HistoryDirectory, "blobs", hash);

    // ---- location and keys -------------------------------------------------------------------------------------------

    [Fact]
    public void History_lives_in_the_local_root_not_in_the_cache()
    {
        Assert.Equal(Path.Combine(_temp.Path, "local", "History"), _paths.HistoryDirectory);
        Assert.False(_paths.HistoryDirectory.StartsWith(_paths.CacheDirectory, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(_paths.HistoryDirectory, Store().RootDirectory);
    }

    [Fact]
    public void File_key_ignores_case_separators_and_dot_segments_and_refuses_relative_paths()
    {
        string key = HistoryStore.FileKey(Here(@"C:\Work\Notes\a.md"))!;
        Assert.Matches("^[0-9a-f]{64}$", key);
        Assert.Equal(key, HistoryStore.FileKey(Here("c:/work/notes/A.MD")));
        Assert.Equal(key, HistoryStore.FileKey(Here(@"C:\Work\Other\..\Notes\.\a.md")));
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(key, HistoryStore.FileKey(@"\\?\C:\Work\Notes\a.md"));
        }

        Assert.NotEqual(key, HistoryStore.FileKey(Here(@"C:\Work\Notes\b.md")));
        Assert.Null(HistoryStore.FileKey(@"notes\a.md"));
        Assert.Null(HistoryStore.FileKey(""));
        Assert.Null(HistoryStore.FileKey(null));
    }

    // ---- exact bytes -------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("utf8-bom-crlf.md")]
    [InlineData("utf8-nobom-lf.md")]
    [InlineData("no-trailing-newline-crlf.md")]
    [InlineData("no-trailing-newline-lf.md")]
    [InlineData("mixed-line-endings.md")]
    [InlineData("utf16le-bom-no-trailing-newline-crlf.md")]
    [InlineData("utf16be-bom-lf.md")]
    [InlineData("empty.md")]
    public async Task A_version_round_trips_the_exact_bytes(string fixture)
    {
        // A copy in the temp folder: fixtures are never touched.
        string copy = _temp.CopyFixture(Path.Combine(TestFiles.EncodingFixtures, fixture));
        byte[] original = File.ReadAllBytes(copy);
        HistoryStore store = Store();

        HistoryRecordResult recorded = await store.RecordAsync(HistoryRecordRequest.WithBytes(copy, HistoryVersionKind.Opened, original), Ct);
        HistoryListResult listed = await store.ListAsync(copy, Ct);
        HistoryReadResult read = await store.ReadAsync(listed.Entries.Single().Hash!, Ct);

        Assert.Equal(HistoryRecordStatus.Stored, recorded.Status);
        Assert.True(recorded.BlobWritten);
        Assert.Equal(original.Length, listed.Entries.Single().Length);
        Assert.Equal(HistoryReadStatus.Ok, read.Status);
        Assert.Equal(original, read.Bytes);
        Assert.Equal(original, File.ReadAllBytes(BlobOf(ContentHash.Compute(original))));
    }

    [Fact]
    public async Task The_monitors_hash_is_checked_against_the_bytes()
    {
        HistoryStore store = Store();
        byte[] bytes = Bytes("agent text\n");
        string hash = ContentHash.Compute(bytes);

        HistoryRecordResult matching = await store.RecordAsync(HistoryRecordRequest.WithBytes(_docA, HistoryVersionKind.External, bytes, hash.ToUpperInvariant()), Ct);
        HistoryRecordResult wrong = await store.RecordAsync(HistoryRecordRequest.WithBytes(_docA, HistoryVersionKind.External, bytes, new string('0', 64)), Ct);

        Assert.Equal(HistoryRecordStatus.Stored, matching.Status);
        Assert.Equal(hash, matching.Entry!.Hash);
        Assert.Equal(HistoryRecordStatus.HashMismatch, wrong.Status);
        Assert.Single((await store.ListAsync(_docA, Ct)).Entries);
    }

    // ---- dedupe and listing ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Equal_content_is_stored_once_across_versions_and_files()
    {
        HistoryStore store = Store();

        HistoryRecordResult first = await Record(store, _docA, "same");
        HistoryRecordResult again = await Record(store, _docA, "same", HistoryVersionKind.Saved);
        HistoryRecordResult other = await Record(store, _docB, "same");
        HistorySpaceUsed space = await store.GetSpaceUsedAsync(Ct);

        Assert.True(first.BlobWritten);
        Assert.False(again.BlobWritten);
        Assert.False(other.BlobWritten);
        Assert.Equal(1, space.BlobCount);
        Assert.Equal(4, space.BlobBytes);
        Assert.Equal(2, space.FileCount);
        Assert.Equal(new FileInfo(IndexOf(_docA)).Length + new FileInfo(IndexOf(_docB)).Length, space.IndexBytes);
        Assert.Equal(2, (await store.ListAsync(_docA, Ct)).Entries.Count);
    }

    [Fact]
    public async Task Versions_are_listed_newest_first_with_what_was_recorded()
    {
        HistoryStore store = Store();
        string previous = ContentHash.Compute(Bytes("one"));
        await Record(store, _docA, "one", HistoryVersionKind.Opened);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await store.RecordAsync(HistoryRecordRequest.WithBytes(_docA, HistoryVersionKind.External, Bytes("two!")) with { PreviousHash = previous }, Ct);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Record(store, _docA, "three", HistoryVersionKind.Saved);
        // Recorded later with an earlier time (a capture that was delayed): sorted by time.
        await Record(store, _docA, "zero", HistoryVersionKind.Renamed, Start.AddSeconds(-5));
        // Two with the same time: the later record first.
        await Record(store, _docA, "tie-1", HistoryVersionKind.Saved, Start.AddMinutes(5));
        await Record(store, _docA, "tie-2", HistoryVersionKind.Restored, Start.AddMinutes(5));

        HistoryListResult list = await store.ListAsync(_docA.ToUpperInvariant(), Ct);

        Assert.True(list.Succeeded);
        Assert.Equal(0, list.SkippedLines);
        Assert.Equal(
            [HistoryVersionKind.Restored, HistoryVersionKind.Saved, HistoryVersionKind.Saved, HistoryVersionKind.External, HistoryVersionKind.Opened, HistoryVersionKind.Renamed],
            list.Entries.Select(e => e.Kind));
        HistoryEntry external = list.Entries[3];
        Assert.Equal(Start.AddMinutes(1), external.Time);
        Assert.Equal(TimeSpan.Zero, external.Time.Offset);
        Assert.Equal(4, external.Length);
        Assert.Equal(_docA, external.Path); // as written, not normalized
        Assert.Equal(previous, external.PreviousHash);
        Assert.Null(list.Entries[4].PreviousHash);
    }

    [Fact]
    public async Task Opening_unchanged_content_again_adds_nothing()
    {
        HistoryStore store = Store();
        await Record(store, _docA, "v1", HistoryVersionKind.Opened);
        _clock.Advance(TimeSpan.FromHours(1));

        HistoryRecordResult reopened = await Record(store, _docA, "v1", HistoryVersionKind.Opened);
        HistoryRecordResult saved = await Record(store, _docA, "v1", HistoryVersionKind.Saved);

        Assert.Equal(HistoryRecordStatus.AlreadyCurrent, reopened.Status);
        Assert.Equal(Start, reopened.Entry!.Time);
        Assert.Equal(HistoryRecordStatus.Stored, saved.Status); // an explicit save is a version even with equal bytes
        Assert.Equal(2, (await store.ListAsync(_docA, Ct)).Entries.Count);
    }

    [Fact]
    public async Task A_file_without_history_lists_empty()
    {
        HistoryListResult before = await Store().ListAsync(_docA, Ct);
        await Record(Store(), _docB, "x");
        HistoryListResult after = await Store().ListAsync(_docA, Ct);

        Assert.True(before.Succeeded);
        Assert.Empty(before.Entries);
        Assert.True(after.Succeeded);
        Assert.Empty(after.Entries);
    }

    // ---- requests that are refused -----------------------------------------------------------------------------------

    [Fact]
    public async Task A_disabled_store_records_nothing_and_creates_no_folder()
    {
        HistoryStore store = Store(new HistoryOptions { Enabled = false });

        HistoryRecordResult result = await Record(store, _docA, "text");

        Assert.Equal(HistoryRecordStatus.Disabled, result.Status);
        Assert.False(result.IsStored);
        Assert.False(Directory.Exists(_paths.HistoryDirectory));
    }

    [Fact]
    public async Task Turning_history_off_stops_recording_but_keeps_what_is_there()
    {
        HistoryStore store = Store();
        await Record(store, _docA, "kept");
        store.Options = store.Options with { Enabled = false };

        HistoryRecordResult result = await Record(store, _docA, "not kept");

        Assert.Equal(HistoryRecordStatus.Disabled, result.Status);
        Assert.Single((await store.ListAsync(_docA, Ct)).Entries);
    }

    [Fact]
    public async Task Content_above_the_size_limit_is_refused_with_a_reason()
    {
        HistoryStore store = Store(new HistoryOptions { MaxVersionBytes = 8 });

        HistoryRecordResult atLimit = await Record(store, _docA, "12345678");
        HistoryRecordResult over = await Record(store, _docA, "123456789");

        Assert.Equal(HistoryRecordStatus.Stored, atLimit.Status);
        Assert.Equal(HistoryRecordStatus.TooLarge, over.Status);
        Assert.Contains("8", over.Reason, StringComparison.Ordinal);
        Assert.Equal(1, (await store.GetSpaceUsedAsync(Ct)).BlobCount);
    }

    [Fact]
    public void The_default_size_limit_is_the_monitors()
    {
        Assert.Equal(new Folio.Core.Watching.FileChangeMonitorOptions().MaxContentBytes, new HistoryOptions().MaxVersionBytes);
        Assert.Equal(TimeSpan.FromDays(30), new HistoryOptions().MaxAge);
        Assert.Equal(200, new HistoryOptions().MaxVersionsPerFile);
        Assert.Equal(1024L * 1024 * 1024, new HistoryOptions().MaxTotalBytes);
        Assert.True(new HistoryOptions().Enabled);
    }

    [Fact]
    public async Task Invalid_requests_are_refused_not_thrown()
    {
        HistoryStore store = Store();

        Assert.Equal(HistoryRecordStatus.Invalid, (await Record(store, @"relative\a.md", "x")).Status);
        Assert.Equal(HistoryRecordStatus.Invalid, (await store.RecordAsync(HistoryRecordRequest.WithStoredHash(_docA, HistoryVersionKind.Restored, "nothex"), Ct)).Status);
        Assert.Equal(HistoryRecordStatus.Invalid, (await store.RecordAsync(HistoryRecordRequest.WithBytes(_docA, HistoryVersionKind.External, Bytes("x")) with { PreviousHash = "zz" }, Ct)).Status);
        Assert.Equal(HistoryReadStatus.Invalid, (await store.ReadAsync("../../secret", Ct)).Status);
        Assert.False((await store.ListAsync("relative.md", Ct)).Succeeded);
        Assert.Equal(HistoryMaintenanceStatus.Refused, (await store.ClearFileAsync("relative.md", Ct)).Status);
    }

    [Fact]
    public async Task A_stored_hash_is_recorded_only_while_its_blob_exists()
    {
        HistoryStore store = Store();
        HistoryRecordResult original = await Record(store, _docA, "version to restore");
        _clock.Advance(TimeSpan.FromMinutes(1));

        HistoryRecordResult restored = await store.RecordAsync(HistoryRecordRequest.WithStoredHash(_docA, HistoryVersionKind.Restored, original.Entry!.Hash!), Ct);
        HistoryRecordResult missing = await store.RecordAsync(HistoryRecordRequest.WithStoredHash(_docA, HistoryVersionKind.Restored, new string('a', 64)), Ct);

        Assert.Equal(HistoryRecordStatus.Stored, restored.Status);
        Assert.False(restored.BlobWritten);
        Assert.Equal(original.Entry.Length, restored.Entry!.Length);
        Assert.Equal(HistoryRecordStatus.MissingBlob, missing.Status);
        Assert.Equal(2, (await store.ListAsync(_docA, Ct)).Entries.Count);
    }

    [Fact]
    public async Task A_deletion_can_be_recorded_without_content_but_nothing_else_can()
    {
        HistoryStore store = Store();
        HistoryRecordResult last = await Record(store, _docA, "last words");

        HistoryRecordResult deleted = await store.RecordAsync(HistoryRecordRequest.DeletedWithoutContent(_docA) with { PreviousHash = last.Entry!.Hash }, Ct);
        HistoryEntry listed = (await store.ListAsync(_docA, Ct)).Entries[0];

        Assert.Equal(HistoryRecordStatus.Stored, deleted.Status);
        Assert.Equal(HistoryVersionKind.Deleted, listed.Kind);
        Assert.Null(listed.Hash);
        Assert.Equal(0, listed.Length);
        Assert.Equal(last.Entry.Hash, listed.PreviousHash);
    }

    // ---- torn lines and damaged blobs --------------------------------------------------------------------------------

    [Fact]
    public async Task A_torn_last_line_is_skipped_and_cut_off_by_the_next_record()
    {
        HistoryStore store = Store();
        await Record(store, _docA, "one");
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Record(store, _docA, "two");
        // A crash in the middle of an append: half a line, no newline.
        using (var stream = new FileStream(IndexOf(_docA), FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
        {
            stream.Write(Bytes("{\"time\":\"2026-12-01T09:02:00.0000000+00:00\",\"kind\":\"ext"));
        }

        HistoryListResult torn = await store.ListAsync(_docA, Ct);
        _clock.Advance(TimeSpan.FromMinutes(1));
        HistoryRecordResult next = await Record(store, _docA, "three");
        HistoryListResult after = await store.ListAsync(_docA, Ct);

        Assert.True(torn.Succeeded);
        Assert.Equal(1, torn.SkippedLines);
        Assert.Equal(2, torn.Entries.Count);
        Assert.Equal(HistoryRecordStatus.Stored, next.Status);
        Assert.Equal(0, after.SkippedLines);
        Assert.Equal(3, after.Entries.Count);
        Assert.EndsWith("}\n", File.ReadAllText(IndexOf(_docA)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Lines_that_are_not_entries_are_skipped()
    {
        HistoryStore store = Store();
        await Record(store, _docA, "good");
        File.AppendAllText(IndexOf(_docA), "not json\n{\"time\":\"x\"}\n{\"time\":\"2026-12-01T09:00:00.0000000+00:00\",\"kind\":\"future-kind\",\"hash\":null,\"length\":0,\"path\":\"C:\\\\a.md\"}\n\n");
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Record(store, _docA, "also good");

        HistoryListResult list = await store.ListAsync(_docA, Ct);

        Assert.Equal(3, list.SkippedLines);
        Assert.Equal(["also good", "good"], await Task.WhenAll(list.Entries.Select(async e => Encoding.UTF8.GetString((await store.ReadAsync(e.Hash!, Ct)).Bytes!))));
    }

    [Fact]
    public async Task A_damaged_or_missing_blob_is_reported_not_thrown()
    {
        HistoryStore store = Store();
        string damaged = (await Record(store, _docA, "original")).Entry!.Hash!;
        string missing = (await Record(store, _docB, "gone")).Entry!.Hash!;
        File.WriteAllText(BlobOf(damaged), "tampered");
        File.Delete(BlobOf(missing));

        HistoryReadResult corrupt = await store.ReadAsync(damaged, Ct);
        HistoryReadResult gone = await store.ReadAsync(missing, Ct);
        HistoryReadResult neverStored = await Store().ReadAsync(new string('b', 64), Ct);

        Assert.Equal(HistoryReadStatus.Corrupt, corrupt.Status);
        Assert.Null(corrupt.Bytes);
        Assert.NotNull(corrupt.Reason);
        Assert.Equal(HistoryReadStatus.Missing, gone.Status);
        Assert.Equal(HistoryReadStatus.Missing, neverStored.Status);
    }

    [Fact]
    public async Task A_blob_of_the_wrong_length_is_written_again_when_its_content_comes_back()
    {
        HistoryStore store = Store();
        string hash = (await Record(store, _docA, "content")).Entry!.Hash!;
        File.WriteAllText(BlobOf(hash), "cut");

        HistoryRecordResult again = await Record(store, _docB, "content");

        Assert.True(again.BlobWritten);
        Assert.Equal(HistoryReadStatus.Ok, (await store.ReadAsync(hash, Ct)).Status);
    }

    // ---- failures ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_write_failure_is_returned_and_leaves_only_an_unreferenced_blob()
    {
        HistoryStore store = Store();
        await Record(store, _docB, "other file");
        // The index cannot be opened as a file: the append fails after the blob was written.
        Directory.CreateDirectory(IndexOf(_docA));

        HistoryRecordResult failed = await Record(store, _docA, "lost version");
        HistoryMaintenanceResult maintained = await store.MaintainAsync(Ct);

        Assert.Equal(HistoryRecordStatus.Failed, failed.Status);
        Assert.NotNull(failed.Reason);
        Assert.Equal(1, maintained.BlobsRemoved); // the orphan from the failed record
        Assert.Equal(1, maintained.Ignored); // the folder where an index should be
        Assert.True(Directory.Exists(IndexOf(_docA)));
        Assert.Equal(HistoryReadStatus.Ok, (await store.ReadAsync((await store.ListAsync(_docB, Ct)).Entries[0].Hash!, Ct)).Status);
    }

    [Fact]
    public async Task A_file_where_the_history_folder_should_be_fails_the_record()
    {
        Directory.CreateDirectory(_paths.LocalRoot);
        File.WriteAllText(_paths.HistoryDirectory, "not a folder");
        HistoryStore store = Store();

        HistoryRecordResult result = await Record(store, _docA, "x");

        Assert.Equal(HistoryRecordStatus.Failed, result.Status);
        Assert.Equal(HistoryMaintenanceStatus.Refused, (await store.MaintainAsync(Ct)).Status);
        Assert.Equal("not a folder", File.ReadAllText(_paths.HistoryDirectory));
    }

    [Fact]
    public async Task A_blob_written_before_a_crash_without_its_index_line_is_collected()
    {
        HistoryStore store = Store();
        await Record(store, _docA, "kept");
        // The state after a crash between the two steps of a record: blob, no line.
        byte[] orphan = Bytes("written, never referenced");
        File.WriteAllBytes(BlobOf(ContentHash.Compute(orphan)), orphan);

        HistoryMaintenanceResult result = await store.MaintainAsync(Ct);

        Assert.Equal(1, result.BlobsRemoved);
        Assert.Equal(orphan.Length, result.BytesFreed);
        Assert.Equal(1, (await store.GetSpaceUsedAsync(Ct)).BlobCount);
    }

    // ---- retention ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Versions_older_than_the_age_limit_go_with_blobs_only_they_used()
    {
        HistoryStore store = Store();
        string old = (await Record(store, _docA, "old")).Entry!.Hash!;
        string shared = (await Record(store, _docA, "shared")).Entry!.Hash!;
        _clock.Advance(TimeSpan.FromDays(29));
        await Record(store, _docB, "shared");
        await Record(store, _docA, "recent");
        _clock.Advance(TimeSpan.FromDays(2)); // the first two are now 31 days old

        HistoryMaintenanceResult result = await store.MaintainAsync(Ct);

        Assert.Equal(HistoryMaintenanceStatus.Done, result.Status);
        Assert.Equal(2, result.LinesRemoved);
        Assert.Equal(1, result.IndexesRewritten);
        Assert.Equal(1, result.BlobsRemoved);
        Assert.False(File.Exists(BlobOf(old)));
        Assert.True(File.Exists(BlobOf(shared))); // still used by b.md
        Assert.Equal(["recent"], await Texts(store, _docA));
        Assert.Equal(["shared"], await Texts(store, _docB));
    }

    [Fact]
    public async Task At_most_the_newest_versions_per_file_are_kept()
    {
        HistoryStore store = Store(new HistoryOptions { MaxVersionsPerFile = 3 });
        for (int i = 1; i <= 5; i++)
        {
            await Record(store, _docA, $"v{i}");
            _clock.Advance(TimeSpan.FromMinutes(1));
        }

        HistoryMaintenanceResult result = await store.MaintainAsync(Ct);

        Assert.Equal(2, result.LinesRemoved);
        Assert.Equal(2, result.BlobsRemoved);
        Assert.Equal(["v5", "v4", "v3"], await Texts(store, _docA));
    }

    [Fact]
    public async Task Over_the_total_the_oldest_versions_across_all_files_go_first()
    {
        HistoryStore store = Store(new HistoryOptions { MaxTotalBytes = 30 });
        await Record(store, _docA, new string('a', 10)); // t0
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Record(store, _docB, new string('b', 10)); // t1
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Record(store, _docA, new string('c', 10)); // t2
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Record(store, _docB, new string('a', 10)); // t3: same blob as t0, counted once
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Record(store, _docA, new string('d', 10)); // t4: 40 bytes of distinct content in all

        HistoryMaintenanceResult result = await store.MaintainAsync(Ct);
        HistorySpaceUsed space = await store.GetSpaceUsedAsync(Ct);

        // t0 goes but frees nothing ('a' is still used by t3); then t1 goes and frees 'b': 30 bytes left.
        Assert.Equal(2, result.LinesRemoved);
        Assert.Equal(1, result.BlobsRemoved);
        Assert.Equal(30, space.BlobBytes);
        Assert.Equal([new string('d', 10), new string('c', 10)], await Texts(store, _docA));
        Assert.Equal([new string('a', 10)], await Texts(store, _docB));
    }

    [Fact]
    public async Task Maintenance_within_the_limits_changes_nothing()
    {
        HistoryStore store = Store();
        await Record(store, _docA, "one");
        await Record(store, _docB, "two");
        string before = File.ReadAllText(IndexOf(_docA));

        HistoryMaintenanceResult result = await store.MaintainAsync(Ct);

        Assert.Equal(new HistoryMaintenanceResult(HistoryMaintenanceStatus.Done, 0, 0, 0, 0, 0, 0), result);
        Assert.Equal(before, File.ReadAllText(IndexOf(_docA)));
        Assert.Equal(2, (await store.GetSpaceUsedAsync(Ct)).BlobCount);
    }

    [Fact]
    public async Task Maintenance_of_a_store_that_was_never_used_does_nothing()
    {
        HistoryMaintenanceResult result = await Store().MaintainAsync(Ct);

        Assert.Equal(HistoryMaintenanceStatus.Done, result.Status);
        Assert.False(Directory.Exists(_paths.HistoryDirectory));
    }

    [Fact]
    public async Task Collection_removes_orphans_and_leftovers_and_ignores_names_that_are_not_ours()
    {
        HistoryStore store = Store();
        string kept = (await Record(store, _docA, "referenced")).Entry!.Hash!;
        string blobs = Path.Combine(_paths.HistoryDirectory, "blobs");
        string files = Path.Combine(_paths.HistoryDirectory, "files");
        File.WriteAllText(Path.Combine(blobs, new string('c', 64)), "orphan");
        File.WriteAllText(Path.Combine(blobs, new string('d', 64) + "." + new string('e', 32) + ".tmp"), "unfinished write");
        File.WriteAllText(Path.Combine(files, new string('f', 64) + ".lock"), ""); // lock of an index that is gone
        string[] foreign =
        [
            Path.Combine(blobs, "readme.txt"),
            Path.Combine(blobs, new string('A', 64)), // upper case: never a name the store writes
            Path.Combine(files, "notes.jsonl"),
        ];
        foreach (string file in foreign)
        {
            File.WriteAllText(file, "not ours");
        }

        HistoryMaintenanceResult result = await store.MaintainAsync(Ct);

        Assert.Equal(1, result.BlobsRemoved);
        Assert.Equal(0, result.Failures);
        Assert.Equal(3, result.Ignored);
        Assert.True(File.Exists(BlobOf(kept)));
        Assert.Equal(
            new[] { kept, new string('A', 64), "readme.txt" }.Order(StringComparer.Ordinal),
            Directory.GetFiles(blobs).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal));
        Assert.All(foreign, f => Assert.Equal("not ours", File.ReadAllText(f)));
        Assert.False(File.Exists(Path.Combine(files, new string('f', 64) + ".lock")));
    }

    // ---- clearing ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Clearing_one_file_removes_its_index_and_the_blobs_only_it_used()
    {
        HistoryStore store = Store();
        string own = (await Record(store, _docA, "only in a")).Entry!.Hash!;
        string shared = (await Record(store, _docA, "in both")).Entry!.Hash!;
        await Record(store, _docB, "in both");

        HistoryMaintenanceResult result = await store.ClearFileAsync(_docA, Ct);

        Assert.Equal(HistoryMaintenanceStatus.Done, result.Status);
        Assert.Equal(2, result.LinesRemoved);
        Assert.Equal(1, result.BlobsRemoved);
        Assert.False(File.Exists(IndexOf(_docA)));
        Assert.False(File.Exists(Path.ChangeExtension(IndexOf(_docA), ".lock")));
        Assert.False(File.Exists(BlobOf(own)));
        Assert.True(File.Exists(BlobOf(shared)));
        Assert.Empty((await store.ListAsync(_docA, Ct)).Entries);
        Assert.Equal(["in both"], await Texts(store, _docB));
    }

    [Fact]
    public async Task Clearing_all_removes_every_index_and_blob_and_recording_works_again()
    {
        HistoryStore store = Store();
        await Record(store, _docA, "a1");
        await Record(store, _docA, "a2");
        await Record(store, _docB, "b1");
        string foreign = Path.Combine(_paths.HistoryDirectory, "blobs", "keep.txt");
        File.WriteAllText(foreign, "not ours");

        HistoryMaintenanceResult result = await store.ClearAllAsync(Ct);
        HistorySpaceUsed space = await store.GetSpaceUsedAsync(Ct);

        Assert.Equal(3, result.LinesRemoved);
        Assert.Equal(2, result.IndexesRewritten);
        Assert.Equal(3, result.BlobsRemoved);
        Assert.Equal(1, result.Ignored);
        Assert.Equal(new HistorySpaceUsed(0, 0, 0, 0), space);
        Assert.True(File.Exists(foreign));
        Assert.Equal(HistoryRecordStatus.Stored, (await Record(store, _docA, "a3")).Status);
        Assert.Equal(["a3"], await Texts(store, _docA));
    }

    // ---- links -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_junction_inside_the_history_folders_is_neither_followed_nor_deleted()
    {
        HistoryStore store = Store();
        await Record(store, _docA, "x");
        string outside = Path.Combine(_temp.Path, "elsewhere");
        Directory.CreateDirectory(outside);
        string sentinel = Path.Combine(outside, new string('9', 64));
        File.WriteAllText(sentinel, "keep me");
        string blobLink = Path.Combine(_paths.HistoryDirectory, "blobs", new string('1', 64));
        string indexLink = Path.Combine(_paths.HistoryDirectory, "files", new string('2', 64) + ".jsonl");
        Assert.SkipUnless(TryCreateJunction(blobLink, outside) && TryCreateJunction(indexLink, outside), "mklink /J is not available here.");

        HistoryMaintenanceResult maintained = await store.MaintainAsync(Ct);
        HistoryReadResult read = await store.ReadAsync(new string('1', 64), Ct);
        HistoryMaintenanceResult cleared = await store.ClearAllAsync(Ct);

        Assert.Equal(2, maintained.Ignored);
        Assert.Equal(2, cleared.Ignored);
        Assert.NotEqual(HistoryReadStatus.Ok, read.Status);
        Assert.True(Directory.Exists(blobLink));
        Assert.True(Directory.Exists(indexLink));
        Assert.Equal("keep me", File.ReadAllText(sentinel));
    }

    [Fact]
    public async Task A_history_folder_that_is_a_junction_is_refused()
    {
        string outside = Path.Combine(_temp.Path, "elsewhere");
        Directory.CreateDirectory(Path.Combine(outside, "blobs"));
        string sentinel = Path.Combine(outside, "blobs", new string('9', 64));
        File.WriteAllText(sentinel, "keep me");
        Directory.CreateDirectory(_paths.LocalRoot);
        Assert.SkipUnless(TryCreateJunction(_paths.HistoryDirectory, outside), "mklink /J is not available here.");
        HistoryStore store = Store();

        HistoryRecordResult recorded = await Record(store, _docA, "x");
        HistoryMaintenanceResult maintained = await store.MaintainAsync(Ct);
        HistoryMaintenanceResult cleared = await store.ClearAllAsync(Ct);

        Assert.Equal(HistoryRecordStatus.Failed, recorded.Status);
        Assert.Equal(HistoryMaintenanceStatus.Refused, maintained.Status);
        Assert.Equal(HistoryMaintenanceStatus.Refused, cleared.Status);
        Assert.Equal("keep me", File.ReadAllText(sentinel));
        Assert.False(Directory.Exists(Path.Combine(outside, "files"))); // nothing was created through the link
    }

    // ---- concurrency -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Two_writers_to_one_files_index_never_lose_or_tear_a_line()
    {
        HistoryStore first = Store();
        HistoryStore second = Store(); // a second store on the same folder, like a second Folio process
        const int each = 60;

        HistoryRecordResult[] results = await Task.WhenAll(
            Enumerable.Range(0, each).Select(i => Record(first, _docA, $"first {i}", time: Start.AddSeconds(i)))
                .Concat(Enumerable.Range(0, each).Select(i => Record(second, _docA.ToUpperInvariant(), $"second {i}", time: Start.AddSeconds(i)))));
        HistoryListResult list = await first.ListAsync(_docA, Ct);

        Assert.All(results, r => Assert.Equal(HistoryRecordStatus.Stored, r.Status));
        Assert.Equal(0, list.SkippedLines);
        Assert.Equal(2 * each, list.Entries.Count);
        Assert.Equal(2 * each, list.Entries.Select(e => e.Hash).Distinct().Count());
        Assert.Equal(2 * each, File.ReadAllText(IndexOf(_docA)).Count(c => c == '\n'));
    }

    [Fact]
    public async Task Collection_during_records_never_removes_a_blob_a_line_refers_to()
    {
        // Each record re-uses one of a few contents that the trim keeps making unreferenced (one version per file is
        // kept), so collection keeps deleting exactly the blobs the next records are about to reference again.
        HistoryStore recorder = Store();
        HistoryStore collector = Store(new HistoryOptions { MaxVersionsPerFile = 1 });
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        // A pass starts as soon as a record is done, so it runs against the read and the next record. Without the wait the
        // collector takes its lock again at once: on a slow disk a record, which looks every 25 ms, may not get in for the 30 s
        // it waits at most (folio-304). Folio's own passes are far apart.
        using var newRecord = new SemaphoreSlim(1);
        int passes = 0;
        // Every anomaly is collected with its reason (folio-304: a one-off failure here left no message to go on).
        var failures = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Task collecting = Task.Run(
            async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    try
                    {
                        await newRecord.WaitAsync(stop.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }

                    while (newRecord.Wait(0, CancellationToken.None))
                    {
                        // One pass for all records since the last one.
                    }

                    HistoryMaintenanceResult pass = await collector.MaintainAsync(CancellationToken.None);
                    if (pass.Status != HistoryMaintenanceStatus.Done)
                    {
                        failures.Enqueue($"collection pass {passes}: {pass}");
                    }

                    Interlocked.Increment(ref passes);
                }
            },
            CancellationToken.None);

        for (int i = 0; i < 150; i++)
        {
            HistoryRecordResult recorded = await Record(recorder, _docA, $"content {i % 4}", time: Start.AddSeconds(i));
            newRecord.Release();
            if (recorded.Status != HistoryRecordStatus.Stored)
            {
                failures.Enqueue($"record {i}: {recorded.Status} ({recorded.Reason})");
                continue;
            }

            // The newest version is the one the trim keeps, so its blob must be there now and stay there.
            HistoryReadResult read = await recorder.ReadAsync(recorded.Entry!.Hash!, Ct);
            if (read.Status != HistoryReadStatus.Ok)
            {
                failures.Enqueue($"read of record {i}: {read.Status} ({read.Reason})");
            }
        }

        await stop.CancelAsync();
        await collecting;

        Assert.Empty(failures);
        TestContext.Current.TestOutputHelper?.WriteLine($"{passes} collection passes during 150 records");
        Assert.True(passes > 0, "the collector never ran");

        // The end state is checked after a pass that reported no failures. A pass may leave a file another program holds for a
        // moment (an antivirus scanning a blob or index just written: Failures > 0, retried by the next pass, ADR 0833 and
        // A_file_another_program_holds_is_left_for_the_next_pass), which says nothing about lost versions. A few passes at most.
        var tail = new List<HistoryMaintenanceResult> { await collector.MaintainAsync(Ct) };
        while (tail[^1].Status == HistoryMaintenanceStatus.Done && tail[^1].Failures > 0 && tail.Count < 10)
        {
            await Task.Delay(100, Ct);
            tail.Add(await collector.MaintainAsync(Ct));
        }

        HistoryMaintenanceResult last = tail[^1];
        Assert.True(last.Status == HistoryMaintenanceStatus.Done && last.Failures == 0, $"final passes: {string.Join("; ", tail)}");
        HistoryEntry survivor = Assert.Single((await recorder.ListAsync(_docA, Ct)).Entries);
        Assert.Equal(HistoryReadStatus.Ok, (await recorder.ReadAsync(survivor.Hash!, Ct)).Status);
        Assert.Equal(1, (await recorder.GetSpaceUsedAsync(Ct)).BlobCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_record_paused_between_settling_its_blob_and_appending_its_line_keeps_collection_out(bool byStoredHash)
    {
        // folio-304: the interleaving a lost version needs, forced. The record finds the blob of "kept" already stored (by its
        // bytes, trusted from this store's verified set, or by its hash) while no line refers to it any more, so a collection
        // in the window before its line is appended would delete it. A second store stands in for a second Folio process.
        HistoryStore recorder = Store();
        HistoryStore collector = Store(new HistoryOptions { MaxVersionsPerFile = 1, LockTimeout = TimeSpan.FromMilliseconds(200) });
        string kept = (await Record(recorder, _docA, "kept", time: Start)).Entry!.Hash!;
        await Record(recorder, _docA, "newer", time: Start.AddSeconds(1)); // "kept" is now the version the trim removes
        var paused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        recorder.BlobDecidedForTest = async ct =>
        {
            paused.TrySetResult();
            await resume.Task.WaitAsync(ct);
        };

        HistoryRecordRequest request = byStoredHash
            ? HistoryRecordRequest.WithStoredHash(_docA, HistoryVersionKind.Restored, kept)
            : HistoryRecordRequest.WithBytes(_docA, HistoryVersionKind.Restored, Bytes("kept"));
        Task<HistoryRecordResult> recording = recorder.RecordAsync(request with { Time = Start.AddSeconds(2) }, Ct);
        await paused.Task.WaitAsync(Ct);
        HistoryMaintenanceResult duringRecord = await collector.MaintainAsync(Ct);
        bool blobThereDuringRecord = File.Exists(BlobOf(kept));
        resume.SetResult();
        HistoryRecordResult recorded = await recording;
        recorder.BlobDecidedForTest = null;
        HistoryMaintenanceResult afterRecord = await collector.MaintainAsync(Ct);

        Assert.Equal(HistoryMaintenanceStatus.Busy, duringRecord.Status);
        Assert.True(blobThereDuringRecord);
        Assert.Equal(HistoryRecordStatus.Stored, recorded.Status);
        Assert.False(recorded.BlobWritten); // the record relied on the blob it found: the case collection must not break
        Assert.Equal(HistoryMaintenanceStatus.Done, afterRecord.Status);
        Assert.Equal(2, afterRecord.LinesRemoved); // the first "kept" and "newer" went; the restored "kept" is the newest and stays
        HistoryEntry survivor = Assert.Single((await recorder.ListAsync(_docA, Ct)).Entries);
        Assert.Equal(kept, survivor.Hash);
        Assert.Equal("kept", Encoding.UTF8.GetString((await recorder.ReadAsync(kept, Ct)).Bytes!));
    }

    [Fact]
    public async Task A_file_another_program_holds_is_left_for_the_next_pass()
    {
        // What the tail of Collection_during_records_never_removes_a_blob_a_line_refers_to allows for: a blob held open without
        // delete sharing (as an antivirus scan may) is not removed by one pass, which reports it as a failure; the next one does.
        HistoryStore store = Store(new HistoryOptions { MaxVersionsPerFile = 1 });
        string old = (await Record(store, _docA, "old", time: Start)).Entry!.Hash!;
        await Record(store, _docA, "new", time: Start.AddSeconds(1));

        HistoryMaintenanceResult held;
        using (HeldFile.AgainstReplacing(BlobOf(old), FileShare.ReadWrite))
        {
            held = await store.MaintainAsync(Ct);
        }

        HistoryMaintenanceResult next = await store.MaintainAsync(Ct);

        Assert.Equal(HistoryMaintenanceStatus.Done, held.Status);
        Assert.Equal(1, held.Failures);
        Assert.Equal(0, held.BlobsRemoved);
        Assert.Equal(0, next.Failures);
        Assert.Equal(1, next.BlobsRemoved);
        Assert.False(File.Exists(BlobOf(old)));
    }

    [Fact]
    public async Task A_record_in_flight_keeps_collection_out_and_collection_keeps_records_out()
    {
        HistoryStore store = Store(new HistoryOptions { LockTimeout = TimeSpan.FromMilliseconds(200) });
        await Record(store, _docA, "first");
        string lockPath = Path.Combine(_paths.HistoryDirectory, HistoryStore.StoreLockFileName);

        HistoryMaintenanceResult whileRecording;
        using (HistoryStoreLock? shared = HistoryStoreLock.TryAcquire(lockPath, exclusive: false))
        {
            Assert.NotNull(shared);
            using HistoryStoreLock? anotherShared = HistoryStoreLock.TryAcquire(lockPath, exclusive: false);
            Assert.NotNull(anotherShared); // records do not exclude each other
            whileRecording = await store.MaintainAsync(Ct);
        }

        HistoryRecordResult whileCollecting;
        using (HistoryStoreLock? exclusive = HistoryStoreLock.TryAcquire(lockPath, exclusive: true))
        {
            Assert.NotNull(exclusive);
            Assert.Null(HistoryStoreLock.TryAcquire(lockPath, exclusive: true));
            whileCollecting = await Record(store, _docA, "second");
        }

        Assert.Equal(HistoryMaintenanceStatus.Busy, whileRecording.Status);
        Assert.Equal(HistoryRecordStatus.Busy, whileCollecting.Status);
        Assert.Equal(HistoryMaintenanceStatus.Done, (await store.MaintainAsync(Ct)).Status);
        Assert.Equal(HistoryRecordStatus.Stored, (await Record(store, _docA, "third")).Status);
    }

    [Fact]
    public async Task A_record_waits_for_a_short_collection_instead_of_failing()
    {
        HistoryStore store = Store();
        await Record(store, _docA, "first");
        string lockPath = Path.Combine(_paths.HistoryDirectory, HistoryStore.StoreLockFileName);
        HistoryStoreLock exclusive = HistoryStoreLock.TryAcquire(lockPath, exclusive: true)!;

        Task<HistoryRecordResult> waiting = Record(store, _docA, "second");
        await Task.Delay(150, Ct);
        Assert.False(waiting.IsCompleted);
        exclusive.Dispose();

        Assert.Equal(HistoryRecordStatus.Stored, (await waiting).Status);
    }

    // ---- helpers -----------------------------------------------------------------------------------------------------

    /// <summary>folio-1s8x: a virus scanner opens a file just written, for a moment and without sharing it. A version must not be lost for it.</summary>
    [Fact]
    public async Task A_file_of_the_store_that_another_program_holds_for_a_moment_is_tried_again()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses a file that another program has open.");
        string path = _temp.File("held.md");
        HistoryStore store = Store();
        HistoryRecordResult first = await Record(store, path, "one", time: Start);
        int waits = 0;

        async Task<T> WhileHeld<T>(string file, Func<Task<T>> action)
        {
            var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
            store.HeldPauseForTest = _ =>
            {
                waits++;
                held.Dispose();
            };
            try
            {
                return await action();
            }
            finally
            {
                held.Dispose();
                store.HeldPauseForTest = null;
            }
        }

        HistoryRecordResult second = await WhileHeld(IndexOf(path), () => Record(store, path, "two", time: Start.AddMinutes(1)));
        HistoryListResult list = await WhileHeld(IndexOf(path), () => store.ListAsync(path, Ct));
        HistoryReadResult read = await WhileHeld(BlobOf(first.Entry!.Hash!), () => store.ReadAsync(first.Entry.Hash!, Ct));

        Assert.Equal(HistoryRecordStatus.Stored, second.Status);
        Assert.Null(list.Error);
        Assert.Equal(2, list.Entries.Count);
        Assert.Equal(HistoryReadStatus.Ok, read.Status);
        Assert.Equal("one", Encoding.UTF8.GetString(read.Bytes!));
        Assert.Equal(3, waits);
    }

    private static async Task<string[]> Texts(HistoryStore store, string path)
    {
        HistoryListResult list = await store.ListAsync(path, Ct);
        var texts = new List<string>();
        foreach (HistoryEntry entry in list.Entries)
        {
            HistoryReadResult read = await store.ReadAsync(entry.Hash!, Ct);
            Assert.Equal(HistoryReadStatus.Ok, read.Status);
            texts.Add(Encoding.UTF8.GetString(read.Bytes!));
        }

        return [.. texts];
    }

    private static bool TryCreateJunction(string link, string target)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("cmd.exe", ["/d", "/c", "mklink", "/J", link, target])
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;
            process.StandardOutput.ReadToEnd();
            process.WaitForExit(10_000);
            return process.ExitCode == 0 && Directory.Exists(link);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
