using System.Text;
using Folio.Core.SessionBridge;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Folio.Core.Tests.SessionBridge;

/// <summary>The Inbox's answer history file (ADR 0844, owner answer q7): format, 30-day retention, cap, clear and damaged files.</summary>
public sealed class InboxHistoryStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "folio-inbox-history-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string FilePath => Path.Combine(_dir, "State", "inbox-history.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private InboxHistoryStore Store() => new(FilePath, _time);

    private InboxHistoryEntry Entry(string id, TimeSpan? age = null, string? text = "yes", string[]? choices = null) =>
        new(_time.GetUtcNow() - (age ?? TimeSpan.Zero), "s-1", "Work", @"C:\src\folio", id, InboxItemKind.Task, "Title " + id, text, choices ?? []);

    [Fact]
    public async Task Appended_answers_come_back_in_order_from_a_new_store()
    {
        await Store().AppendAsync(Entry("a", choices: ["80", "8080"]), Ct);
        _time.Advance(TimeSpan.FromMinutes(1));
        await Store().AppendAsync(Entry("b", text: null, choices: ["Done"]), Ct);

        IReadOnlyList<InboxHistoryEntry> kept = await Store().LoadAsync(Ct);

        Assert.Equal(["a", "b"], kept.Select(e => e.ItemId));
        Assert.Equal(["80", "8080"], kept[0].Choices);
        Assert.Null(kept[1].Text);
        Assert.Equal(InboxItemKind.Task, kept[0].Kind);
        Assert.Equal(new DateTimeOffset(2026, 12, 18, 12, 1, 0, TimeSpan.Zero), kept[1].AnsweredAt);
    }

    [Fact]
    public void The_format_is_plain_json_with_utc_times_and_lower_case_kinds()
    {
        string json = Encoding.UTF8.GetString(InboxHistoryStore.Serialize([Entry("a", choices: ["x"])]));

        Assert.Equal(
            """{"format":"folio.inboxHistory","version":1,"entries":[{"answeredAt":"2026-12-18T12:00:00.000Z","session":"s-1","sessionName":"Work","cwd":"C:\\src\\folio","item":"a","kind":"task","title":"Title a","text":"yes","choices":["x"]}]}""",
            json);
        InboxHistoryEntry parsed = Assert.Single(InboxHistoryStore.Parse(Encoding.UTF8.GetBytes(json))!);
        Assert.Equal(("a", "Title a", "yes", "x"), (parsed.ItemId, parsed.Title, parsed.Text, Assert.Single(parsed.Choices)));
        Assert.Equal(_time.GetUtcNow(), parsed.AnsweredAt);
    }

    [Fact]
    public async Task Answers_older_than_30_days_are_dropped_from_the_list_and_the_file()
    {
        await Store().AppendAsync(Entry("old", TimeSpan.FromDays(29)), Ct);
        await Store().AppendAsync(Entry("new"), Ct);
        _time.Advance(TimeSpan.FromDays(1) + TimeSpan.FromSeconds(1)); // "old" is now past 30 days

        Assert.Equal(["new"], (await Store().LoadAsync(Ct)).Select(e => e.ItemId));
        Assert.DoesNotContain("\"old\"", File.ReadAllText(FilePath), StringComparison.Ordinal);
    }

    [Fact]
    public async Task At_most_the_cap_is_kept_oldest_first_out()
    {
        File.WriteAllBytes(EnsureFolder(FilePath), InboxHistoryStore.Serialize(
            Enumerable.Range(0, InboxHistoryStore.MaxEntries).Select(i => Entry("e" + i, TimeSpan.FromSeconds(InboxHistoryStore.MaxEntries - i)))));

        await Store().AppendAsync(Entry("last"), Ct);

        IReadOnlyList<InboxHistoryEntry> kept = await Store().LoadAsync(Ct);
        Assert.Equal(InboxHistoryStore.MaxEntries, kept.Count);
        Assert.Equal("e1", kept[0].ItemId);
        Assert.Equal("last", kept[^1].ItemId);
    }

    [Fact]
    public async Task Clear_deletes_the_file()
    {
        InboxHistoryStore store = Store();
        await store.AppendAsync(Entry("a"), Ct);

        await store.ClearAsync(Ct);

        Assert.False(File.Exists(FilePath));
        Assert.Empty(await store.LoadAsync(Ct));
        Assert.Empty(await Store().LoadAsync(Ct));
    }

    [Fact]
    public async Task A_file_that_is_not_a_history_file_is_moved_aside_and_the_history_starts_empty()
    {
        File.WriteAllText(EnsureFolder(FilePath), "{ not json");

        Assert.Empty(await Store().LoadAsync(Ct));

        Assert.False(File.Exists(FilePath));
        Assert.Equal("{ not json", File.ReadAllText(FilePath + ".unreadable"));
    }

    [Theory]
    [InlineData("""{"format":"other","version":1,"entries":[]}""")]
    [InlineData("""{"format":"folio.inboxHistory","version":2,"entries":[]}""")]
    [InlineData("""{"format":"folio.inboxHistory","version":1}""")]
    [InlineData("""[]""")]
    public void Another_format_or_version_is_not_read(string json) =>
        Assert.Null(InboxHistoryStore.Parse(Encoding.UTF8.GetBytes(json)));

    [Fact]
    public void An_entry_with_a_missing_or_wrong_field_is_skipped()
    {
        const string json = """
            {"format":"folio.inboxHistory","version":1,"entries":[
              {"answeredAt":"2026-12-18T12:00:00.000Z","session":"s","sessionName":"n","cwd":"","item":"ok","kind":"note","title":"t","choices":[]},
              {"answeredAt":"2026-12-18T12:00:00.000Z","session":"s","sessionName":"n","cwd":"","item":"bad-kind","kind":"order","title":"t","choices":[]},
              {"answeredAt":"2026-12-18T12:00:00.000Z","session":"s","sessionName":"n","cwd":"","item":"bad-choice","kind":"note","title":"t","choices":[1]},
              {"session":"s","sessionName":"n","cwd":"","item":"no-time","kind":"note","title":"t","choices":[]}
            ]}
            """;

        Assert.Equal(["ok"], InboxHistoryStore.Parse(Encoding.UTF8.GetBytes(json))!.Select(e => e.ItemId));
    }

    private static string EnsureFolder(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        return file;
    }
}
