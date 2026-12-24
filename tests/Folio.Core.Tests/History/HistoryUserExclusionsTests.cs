using System.Text;
using Folio.Core.History;
using Folio.Core.Paths;
using Folio.Core.Settings;
using Folio.Core.Tests.Documents;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Folio.Core.Tests.History;

/// <summary>
/// The user's own exclusion patterns (<c>history.exclude</c>, folio-a0n.4, ADR 0833 user patterns addendum): the pattern rules,
/// the matcher with them, the store and recorder skipping them, and the options carrying them from settings.
/// </summary>
public sealed class HistoryUserExclusionsTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));
    private readonly AppPaths _paths;

    public HistoryUserExclusionsTests()
    {
        _paths = AppPaths.Resolve(_temp.Path, _ => null, _ => throw new InvalidOperationException("no real folders in tests"));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _temp.Dispose();

    private string Doc(string name) => Path.Combine(_temp.Path, "work", name);

    [Theory]
    [InlineData("*.secret")]
    [InlineData("private-notes.md")]
    [InlineData("scratch?.txt")]
    [InlineData(".hidden")]
    [InlineData("*")]
    public void Valid_patterns_are_accepted(string pattern) => Assert.Null(HistoryExclusions.ValidatePattern(pattern));

    [Theory]
    [InlineData(null, "empty")]
    [InlineData("", "empty")]
    [InlineData("   ", "empty")]
    [InlineData("a/b", "separator")]
    [InlineData("a\\b", "separator")]
    [InlineData("name:stream", "cannot contain :")]
    [InlineData("a|b", "cannot contain |")]
    [InlineData("a<b", "cannot contain <")]
    [InlineData("a\tb", "control")]
    [InlineData("name.", "end")]
    [InlineData(" name", "end")]
    [InlineData("name ", "end")]
    public void Invalid_patterns_say_why(string? pattern, string reasonPart)
    {
        string? problem = HistoryExclusions.ValidatePattern(pattern);

        Assert.NotNull(problem);
        Assert.Contains(reasonPart, problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pattern_longer_than_the_limit_is_refused()
    {
        Assert.Null(HistoryExclusions.ValidatePattern(new string('a', HistorySettings.MaxExcludePatternLength)));
        Assert.NotNull(HistoryExclusions.ValidatePattern(new string('a', HistorySettings.MaxExcludePatternLength + 1)));
    }

    [Fact]
    public void A_user_pattern_matches_the_file_name_without_case_and_names_the_user_group()
    {
        string[] user = ["*.secret", "Private-Notes.md"];

        Assert.Equal(new HistoryExclusionPattern("*.secret", HistoryExclusionGroup.User), HistoryExclusions.Match(@"C:\work\Plan.SECRET", user));
        Assert.Equal(HistoryExclusionGroup.User, HistoryExclusions.Match(@"C:\work\private-notes.md", user)!.Group);
        Assert.Equal(HistoryExclusionGroup.User, HistoryExclusions.Match(@"C:\work\private-notes.md.", user)!.Group); // Windows drops the trailing dot
        Assert.Null(HistoryExclusions.Match(@"C:\work\notes.md", user));
        Assert.Null(HistoryExclusions.Match(@"C:\private-notes.md\readme.md", user)); // the name only, not a folder
        Assert.Null(HistoryExclusions.Match(@"C:\work\plan.secret", null));
        Assert.Null(HistoryExclusions.Match(@"C:\work\plan.secret", []));
    }

    [Theory]
    [InlineData("journal priv\u00e9.md", "journal prive\u0301.md")]
    [InlineData("journal prive\u0301.md", "journal priv\u00e9.md")]
    [InlineData("*priv\u00e9*", "Journal PRIVE\u0301.md")]
    [InlineData("priv?.md", "prive\u0301.md")]
    [InlineData("prive*", "prive\u0301.md")] // as the disk spells it: when in doubt a file stays out
    public void A_user_pattern_matches_a_name_with_accents_however_either_spells_them(string pattern, string name)
    {
        Assert.SkipUnless(PathIdentity.PlatformCase == PathCase.InsensitiveAnyForm, "Elsewhere the two spellings are two names.");
        Assert.True(HistoryExclusions.IsExcluded("/work/" + name, [pattern]));
        Assert.False(HistoryExclusions.IsExcluded("/work/other.md", [pattern]));
    }

    [Fact]
    public void The_built_in_list_still_applies_and_wins_the_label()
    {
        string[] user = ["*.env", "*.secret"];

        Assert.Equal(HistoryExclusionGroup.Environment, HistoryExclusions.Match(@"C:\work\prod.env", user)!.Group);
        Assert.Equal(HistoryExclusionGroup.Keys, HistoryExclusions.Match(@"C:\work\a.pem", user)!.Group);
    }

    [Fact]
    public void A_user_pattern_may_name_a_template_the_built_in_list_keeps()
    {
        Assert.Null(HistoryExclusions.Match(@"C:\work\.env.example", ["*.secret"]));
        Assert.Equal(HistoryExclusionGroup.User, HistoryExclusions.Match(@"C:\work\.env.example", [".env.example"])!.Group);
    }

    [Fact]
    public void An_invalid_entry_in_the_list_is_ignored_not_matched()
    {
        Assert.Null(HistoryExclusions.Match(@"C:\work\a.md", ["", "a/b", "x:y"]));
        Assert.Equal(HistoryExclusionGroup.User, HistoryExclusions.Match(@"C:\work\a.md", ["a/b", "a.md"])!.Group);
    }

    [Fact]
    public void Options_carry_the_patterns_from_settings_and_keep_the_rest()
    {
        var basis = new HistoryOptions { MaxVersionBytes = 123 };

        HistoryOptions options = HistoryOptions.FromSettings(new HistorySettings { Exclude = StringListSetting.From(["*.secret"]) }, basis);

        Assert.Equal(["*.secret"], options.ExcludedPatterns);
        Assert.Equal(123, options.MaxVersionBytes);
        Assert.Empty(HistoryOptions.FromSettings(new HistorySettings()).ExcludedPatterns);
    }

    [Fact]
    public async Task The_store_refuses_a_user_excluded_name_and_writes_nothing()
    {
        HistoryStore store = HistoryStore.For(_paths, new HistoryOptions { ExcludedPatterns = ["*.secret"] }, _clock);

        HistoryRecordResult result = await store.RecordAsync(
            HistoryRecordRequest.WithBytes(Doc("plan.secret"), HistoryVersionKind.Opened, Encoding.UTF8.GetBytes("x\n")), Ct);
        HistoryRecordResult other = await store.RecordAsync(
            HistoryRecordRequest.WithBytes(Doc("plan.md"), HistoryVersionKind.Opened, Encoding.UTF8.GetBytes("x\n")), Ct);

        Assert.Equal(HistoryRecordStatus.Excluded, result.Status);
        Assert.Contains("*.secret", result.Reason, StringComparison.Ordinal);
        Assert.Contains("Settings", result.Reason, StringComparison.Ordinal);
        Assert.True(other.IsStored);
        Assert.Empty((await store.ListAsync(Doc("plan.secret"), Ct)).Entries);
    }

    [Fact]
    public async Task The_recorder_does_not_queue_a_user_excluded_name_and_follows_option_changes()
    {
        HistoryStore store = HistoryStore.For(_paths, clock: _clock);
        var recorder = new HistoryRecorder(store, clock: _clock);
        try
        {
            byte[] bytes = Encoding.UTF8.GetBytes("x\n");
            Assert.True(recorder.Capture(HistoryRecordRequest.WithBytes(Doc("plan.secret"), HistoryVersionKind.Opened, bytes)));
            await recorder.WhenIdleAsync(Ct); // stored: no exclusion yet

            recorder.Options = recorder.Options with { ExcludedPatterns = ["*.secret"] };
            Assert.False(recorder.Capture(HistoryRecordRequest.WithBytes(Doc("plan2.secret"), HistoryVersionKind.Opened, bytes)));
            Assert.True(recorder.Capture(HistoryRecordRequest.WithBytes(Doc("plan.md"), HistoryVersionKind.Opened, bytes)));
            await recorder.WhenIdleAsync(Ct);

            Assert.Equal(1, recorder.Counts.Excluded);
            Assert.Empty((await store.ListAsync(Doc("plan2.secret"), Ct)).Entries);

            recorder.Options = recorder.Options with { ExcludedPatterns = [] };
            Assert.True(recorder.Capture(HistoryRecordRequest.WithBytes(Doc("plan3.secret"), HistoryVersionKind.Opened, bytes)));
        }
        finally
        {
            await recorder.ShutdownAsync(TimeSpan.FromSeconds(5));
        }
    }

    [Fact]
    public async Task History_kept_before_a_name_was_excluded_stays_until_cleared()
    {
        HistoryStore store = HistoryStore.For(_paths, clock: _clock);
        Assert.True((await store.RecordAsync(HistoryRecordRequest.WithBytes(Doc("plan.secret"), HistoryVersionKind.Opened, Encoding.UTF8.GetBytes("x\n")), Ct)).IsStored);

        store.Options = store.Options with { ExcludedPatterns = ["*.secret"] };

        Assert.Single((await store.ListAsync(Doc("plan.secret"), Ct)).Entries); // not purged automatically (ADR 0833 addendum)
        Assert.Equal(HistoryRecordStatus.Excluded, (await store.RecordAsync(
            HistoryRecordRequest.WithBytes(Doc("plan.secret"), HistoryVersionKind.External, Encoding.UTF8.GetBytes("y\n")), Ct)).Status);
        await store.ClearFileAsync(Doc("plan.secret"), Ct);
        Assert.Empty((await store.ListAsync(Doc("plan.secret"), Ct)).Entries);
    }
}
