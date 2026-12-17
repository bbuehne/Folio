using System.Globalization;
using System.Text;
using Folio.Core.History;
using Folio.Core.Paths;
using Folio.Core.Tests.Documents;
using Folio.Core.Text;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Folio.Core.Tests.History;

/// <summary>
/// Store hardening (folio-d64.1.6, ADR 0833 addendum): an existing blob is checked before it is trusted and repaired from a new
/// copy of its content; a retention rewrite keeps index lines this Folio does not understand. Temp data dir, fake clock.
/// </summary>
public sealed class HistoryStoreRepairTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly TempDirectory _temp = new();
    private readonly FakeTimeProvider _clock = new(Start);
    private readonly AppPaths _paths;
    private readonly string _docA;
    private readonly string _docB;

    public HistoryStoreRepairTests()
    {
        _paths = AppPaths.Resolve(_temp.Path, _ => null, _ => throw new InvalidOperationException("no real folders in tests"));
        _docA = Path.Combine(_temp.Path, "work", "a.md");
        _docB = Path.Combine(_temp.Path, "work", "b.md");
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _temp.Dispose();

    private HistoryStore Store(HistoryOptions? options = null) => HistoryStore.For(_paths, options, _clock);

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private static Task<HistoryRecordResult> Record(HistoryStore store, string path, string text) =>
        store.RecordAsync(HistoryRecordRequest.WithBytes(path, HistoryVersionKind.External, Bytes(text)), Ct);

    private string IndexOf(string path) => Path.Combine(_paths.HistoryDirectory, "files", HistoryStore.FileKey(path) + ".jsonl");

    private string BlobOf(string hash) => Path.Combine(_paths.HistoryDirectory, "blobs", hash);

    private static string Time(DateTimeOffset time) => time.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    /// <summary>Overwrites a blob with other bytes of the same length; <paramref name="keepWriteTime"/> imitates bit rot.</summary>
    private void Damage(string hash, string sameLengthText, bool keepWriteTime)
    {
        string blob = BlobOf(hash);
        DateTime written = File.GetLastWriteTimeUtc(blob);
        byte[] damaged = Bytes(sameLengthText);
        Assert.Equal(new FileInfo(blob).Length, damaged.Length);
        File.WriteAllBytes(blob, damaged);
        File.SetLastWriteTimeUtc(blob, keepWriteTime ? written : written.AddMinutes(-5));
    }

    // ---- existing blob trust -----------------------------------------------------------------------------------------

    [Fact]
    public async Task A_damaged_blob_of_the_right_length_is_repaired_by_the_next_record_of_its_content()
    {
        string hash = (await Record(Store(), _docA, "original content")).Entry!.Hash!;
        Damage(hash, "ORIGINAL CONTENT", keepWriteTime: false); // e.g. a partial or wrong copy put back by the user
        HistoryStore later = Store(); // another Folio process: it has verified nothing yet

        HistoryReadResult before = await later.ReadAsync(hash, Ct);
        HistoryRecordResult again = await Record(later, _docB, "original content");
        HistoryReadResult after = await later.ReadAsync(hash, Ct);

        Assert.Equal(HistoryReadStatus.Corrupt, before.Status);
        Assert.Equal(HistoryRecordStatus.Stored, again.Status);
        Assert.True(again.BlobWritten);
        Assert.Equal(HistoryReadStatus.Ok, after.Status);
        Assert.Equal(Bytes("original content"), File.ReadAllBytes(BlobOf(hash)));
        Assert.Empty(Directory.GetFiles(Path.Combine(_paths.HistoryDirectory, "blobs"), "*.tmp"));
    }

    [Fact]
    public async Task A_damaged_blob_is_repaired_in_the_same_process_when_its_write_time_changed()
    {
        HistoryStore store = Store();
        string hash = (await Record(store, _docA, "original content")).Entry!.Hash!;
        Damage(hash, "0riginal content", keepWriteTime: false);

        HistoryRecordResult again = await Record(store, _docA, "original content");

        Assert.True(again.BlobWritten);
        Assert.Equal(1, store.BlobComparisons);
        Assert.Equal(HistoryReadStatus.Ok, (await store.ReadAsync(hash, Ct)).Status);
    }

    [Fact]
    public async Task Bit_rot_that_keeps_the_write_time_is_repaired_after_a_read_finds_it()
    {
        // The verified mark (length + last write time) cannot see a change that keeps both; a read always checks the
        // hash, and a damaged read clears the mark, so the next record of that content repairs the blob.
        HistoryStore store = Store();
        string hash = (await Record(store, _docA, "original content")).Entry!.Hash!;
        Damage(hash, "original c0ntent", keepWriteTime: true);

        HistoryRecordResult trusted = await Record(store, _docA, "original content");
        HistoryReadResult corrupt = await store.ReadAsync(hash, Ct);
        HistoryRecordResult repaired = await Record(store, _docA, "original content");
        HistoryReadResult ok = await store.ReadAsync(hash, Ct);

        Assert.False(trusted.BlobWritten);
        Assert.Equal(HistoryReadStatus.Corrupt, corrupt.Status);
        Assert.True(repaired.BlobWritten);
        Assert.Equal(HistoryReadStatus.Ok, ok.Status);
        Assert.Equal(1, store.BlobComparisons);
    }

    [Fact]
    public async Task A_correct_blob_is_compared_at_most_once_per_process_while_it_is_unchanged()
    {
        HistoryStore writer = Store();
        string hash = (await Record(writer, _docA, "same content")).Entry!.Hash!;
        for (int i = 0; i < 5; i++)
        {
            Assert.False((await Record(writer, _docB, "same content")).BlobWritten);
        }

        HistoryStore other = Store();
        for (int i = 0; i < 5; i++)
        {
            Assert.False((await Record(other, _docB, "same content")).BlobWritten);
        }

        long beforeTouch = other.BlobComparisons;
        File.SetLastWriteTimeUtc(BlobOf(hash), File.GetLastWriteTimeUtc(BlobOf(hash)).AddSeconds(-30));
        Assert.False((await Record(other, _docB, "same content")).BlobWritten);
        Assert.False((await Record(other, _docB, "same content")).BlobWritten);

        Assert.Equal(0, writer.BlobComparisons); // it wrote the blob, so it knows it
        Assert.Equal(1, beforeTouch); // the first duplicate record in a new process compares, the rest trust
        Assert.Equal(2, other.BlobComparisons); // a changed write time compares once more
    }

    [Fact]
    public async Task A_read_that_verifies_a_blob_spares_the_next_record_the_compare()
    {
        string hash = (await Record(Store(), _docA, "read first")).Entry!.Hash!;
        HistoryStore other = Store();

        Assert.Equal(HistoryReadStatus.Ok, (await other.ReadAsync(hash, Ct)).Status);
        Assert.False((await Record(other, _docB, "read first")).BlobWritten);
        Assert.Equal(0, other.BlobComparisons);
    }

    [Fact]
    public async Task Concurrent_records_of_damaged_content_all_succeed_and_leave_a_correct_blob()
    {
        string text = new('x', 300_000);
        string hash = (await Record(Store(), _docA, text)).Entry!.Hash!;
        Damage(hash, new string('y', 300_000), keepWriteTime: false);
        HistoryStore store = Store();

        HistoryRecordResult[] results = await Task.WhenAll(Enumerable.Range(0, 8).Select(i =>
            store.RecordAsync(HistoryRecordRequest.WithBytes(Path.Combine(_temp.Path, "work", $"c{i}.md"), HistoryVersionKind.External, Bytes(text)), Ct)));

        Assert.All(results, r => Assert.Equal(HistoryRecordStatus.Stored, r.Status));
        Assert.Equal(1, results.Count(r => r.BlobWritten)); // one repair; the others then trust the repaired blob
        Assert.Equal(HistoryReadStatus.Ok, (await store.ReadAsync(hash, Ct)).Status);
    }

    // ---- unknown index lines -----------------------------------------------------------------------------------------

    [Fact]
    public async Task Unknown_lines_survive_a_retention_rewrite_verbatim_and_in_order()
    {
        HistoryStore store = Store(new HistoryOptions { MaxVersionsPerFile = 2 });
        // A blob only a later Folio's line refers to: it must not be collected.
        byte[] theirs = Bytes("a later Folio's version");
        string theirHash = ContentHash.Compute(theirs);
        await Record(store, _docA, "v1");
        File.WriteAllBytes(BlobOf(theirHash), theirs);
        string unknownOne = $"{{\"time\":\"{Time(Start.AddSeconds(10))}\",\"kind\":\"merged\",\"hash\":\"{theirHash}\",\"length\":{theirs.Length},\"path\":\"C:\\\\a.md\",\"sources\":[1,2]}}\n";
        File.AppendAllText(IndexOf(_docA), unknownOne);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Record(store, _docA, "v2");
        // A known kind with a member this Folio does not know, and CR LF: kept byte for byte too.
        string v2Line = File.ReadAllLines(IndexOf(_docA))[^1];
        string unknownTwo = $"{{\"kind\":\"annotated\",\"note\":\"agent run 7\",\"time\":\"{Time(Start.AddSeconds(70))}\"}}\r\n";
        File.AppendAllText(IndexOf(_docA), unknownTwo);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Record(store, _docA, "v3");
        string v3Line = File.ReadAllLines(IndexOf(_docA))[^1];

        HistoryMaintenanceResult result = await store.MaintainAsync(Ct);
        string after = File.ReadAllText(IndexOf(_docA));

        Assert.Equal(1, result.LinesRemoved); // v1 only: unknown lines are not counted against the per-file cap
        Assert.Equal(1, result.IndexesRewritten);
        Assert.Equal(unknownOne + v2Line + "\n" + unknownTwo + v3Line + "\n", after);
        Assert.True(File.Exists(BlobOf(theirHash)));
        Assert.Equal(["v3", "v2"], await Texts(store, _docA));
        Assert.Equal(2, (await store.ListAsync(_docA, Ct)).SkippedLines);
    }

    [Fact]
    public async Task A_known_line_with_extra_members_is_rewritten_verbatim()
    {
        HistoryStore store = Store(new HistoryOptions { MaxVersionsPerFile = 1 });
        await Record(store, _docA, "old");
        _clock.Advance(TimeSpan.FromMinutes(1));
        byte[] bytes = Bytes("new");
        string hash = ContentHash.Compute(bytes);
        await Record(store, _docB, "new"); // its blob
        string extended = $"{{\"time\":\"{Time(_clock.GetUtcNow())}\",\"kind\":\"external\",\"hash\":\"{hash}\",\"length\":3,\"path\":\"C:\\\\a.md\",\"agent\":\"claude\"}}\n";
        File.AppendAllText(IndexOf(_docA), extended);

        await store.MaintainAsync(Ct);

        Assert.Equal(extended, File.ReadAllText(IndexOf(_docA)));
    }

    [Fact]
    public async Task A_rewrite_still_drops_a_torn_last_line_and_lines_that_are_not_objects_with_a_time()
    {
        HistoryStore store = Store(new HistoryOptions { MaxVersionsPerFile = 1 });
        await Record(store, _docA, "v1");
        File.AppendAllText(IndexOf(_docA), "not json\n[1,2]\n{\"kind\":\"no-time\"}\n{\"time\":\"yesterday\",\"kind\":\"x\"}\n");
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Record(store, _docA, "v2");
        string v2Line = File.ReadAllLines(IndexOf(_docA))[^1];
        string kept = $"{{\"time\":\"{Time(_clock.GetUtcNow())}\",\"kind\":\"future\"}}\n";
        File.AppendAllText(IndexOf(_docA), kept);
        File.AppendAllText(IndexOf(_docA), "{\"time\":\"2026-12-01T09:02:00.0000000+00:00\",\"kind\":\"ext"); // torn

        HistoryMaintenanceResult result = await store.MaintainAsync(Ct);

        Assert.Equal(1, result.LinesRemoved);
        Assert.Equal(v2Line + "\n" + kept, File.ReadAllText(IndexOf(_docA)));
        Assert.Equal(["v2"], await Texts(store, _docA));
    }

    [Fact]
    public async Task Unknown_lines_are_trimmed_by_their_age_and_then_release_their_blob()
    {
        HistoryStore store = Store();
        byte[] theirs = Bytes("only a later Folio knew this");
        string theirHash = ContentHash.Compute(theirs);
        await Record(store, _docA, "kept");
        File.WriteAllBytes(BlobOf(theirHash), theirs);
        string old = $"{{\"time\":\"{Time(Start)}\",\"kind\":\"merged\",\"hash\":\"{theirHash}\"}}\n";
        string young = $"{{\"time\":\"{Time(Start.AddDays(20))}\",\"kind\":\"merged\"}}\n";
        File.AppendAllText(IndexOf(_docA), old + young);
        _clock.Advance(TimeSpan.FromDays(20));
        await Record(store, _docA, "recent");
        _clock.Advance(TimeSpan.FromDays(11)); // "kept" and the old unknown line are 31 days old; the young one 11

        HistoryMaintenanceResult result = await store.MaintainAsync(Ct);
        string after = File.ReadAllText(IndexOf(_docA));

        Assert.Equal(2, result.LinesRemoved); // "kept" and the old unknown line
        Assert.False(File.Exists(BlobOf(theirHash)));
        Assert.DoesNotContain(theirHash, after, StringComparison.Ordinal);
        Assert.Contains(young, after, StringComparison.Ordinal);
        Assert.Equal(["recent"], await Texts(store, _docA));
    }

    [Fact]
    public async Task An_index_without_removals_is_left_byte_for_byte()
    {
        HistoryStore store = Store();
        await Record(store, _docA, "one");
        File.AppendAllText(IndexOf(_docA), "not json\n{\"time\":\"" + Time(Start) + "\",\"kind\":\"future\"}\n");
        byte[] before = File.ReadAllBytes(IndexOf(_docA));

        HistoryMaintenanceResult result = await store.MaintainAsync(Ct);

        Assert.Equal(0, result.IndexesRewritten);
        Assert.Equal(before, File.ReadAllBytes(IndexOf(_docA)));
    }

    // ---- helpers -----------------------------------------------------------------------------------------------------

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
}
