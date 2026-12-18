using System.Text;
using Folio.Core.History;
using Folio.Core.Paths;
using Folio.Core.Tests.Documents;
using Folio.Core.Text;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Folio.Core.Tests.History;

/// <summary>
/// Files local history never records because they usually hold secrets (folio-a0n.2, ADR 0833 secret files addendum, ADR 0839
/// decision 6): the file-name matcher with Windows' rules, the store refusing such a record before anything is written, and the
/// recorder not even queueing it.
/// </summary>
public sealed class HistoryExclusionsTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));
    private readonly AppPaths _paths;

    public HistoryExclusionsTests()
    {
        _paths = AppPaths.Resolve(_temp.Path, _ => null, _ => throw new InvalidOperationException("no real folders in tests"));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _temp.Dispose();

    private string Doc(string name) => Path.Combine(_temp.Path, "work", name);

    // ---- the matcher ----------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(".env", ".env")]
    [InlineData(".env.local", ".env.*")]
    [InlineData(".env.production", ".env.*")]
    [InlineData(".env.development.local", ".env.*")]
    [InlineData("prod.env", "*.env")]
    [InlineData("server.pem", "*.pem")]
    [InlineData("tls.key", "*.key")]
    [InlineData("client.p12", "*.p12")]
    [InlineData("signing.pfx", "*.pfx")]
    [InlineData("putty.ppk", "*.ppk")]
    [InlineData("release.jks", "*.jks")]
    [InlineData("debug.keystore", "*.keystore")]
    [InlineData("id_rsa", "id_rsa")]
    [InlineData("id_dsa", "id_dsa")]
    [InlineData("id_ecdsa", "id_ecdsa")]
    [InlineData("id_ecdsa_sk", "id_ecdsa_sk")]
    [InlineData("id_ed25519", "id_ed25519")]
    [InlineData("id_ed25519_sk", "id_ed25519_sk")]
    [InlineData(".npmrc", ".npmrc")]
    [InlineData(".pypirc", ".pypirc")]
    [InlineData(".netrc", ".netrc")]
    [InlineData("_netrc", "_netrc")]
    [InlineData(".pgpass", ".pgpass")]
    [InlineData(".git-credentials", ".git-credentials")]
    [InlineData(".htpasswd", ".htpasswd")]
    [InlineData("credentials", "credentials")]
    [InlineData("credentials.json", "credentials.json")]
    [InlineData("secrets.json", "secrets.json")]
    [InlineData("vault.kdbx", "*.kdbx")]
    [InlineData("prod.tfvars", "*.tfvars")]
    [InlineData("prod.tfvars.json", "*.tfvars.json")]
    [InlineData("terraform.tfstate", "*.tfstate")]
    [InlineData("terraform.tfstate.backup", "*.tfstate.backup")]
    public void Secret_file_names_are_excluded_by_the_pattern_that_names_them(string name, string pattern)
    {
        HistoryExclusionPattern? match = HistoryExclusions.Match(Doc(name));

        Assert.NotNull(match);
        Assert.Equal(pattern, match.Pattern);
        Assert.True(HistoryExclusions.IsExcluded(Doc(name)));
    }

    [Theory]
    [InlineData("notes.md")]
    [InlineData("README.md")]
    [InlineData("id_rsa.pub")] // public keys are meant to be shared
    [InlineData("id_ed25519.pub")]
    [InlineData("id_rsa.md")]
    [InlineData("my_id_rsa")]
    [InlineData(".env.example")] // templates are committed for everyone to read and hold no secrets by convention
    [InlineData(".env.sample")]
    [InlineData(".env.template")]
    [InlineData(".env.dist")]
    [InlineData(".ENV.Example")]
    [InlineData("environment.md")]
    [InlineData("env")]
    [InlineData("envoy.yaml")]
    [InlineData("keys.md")]
    [InlineData("pem.md")]
    [InlineData("credentials.md")]
    [InlineData("credentials.json.md")]
    [InlineData("my-credentials.json")]
    [InlineData("secrets.yaml")]
    [InlineData("config.json")]
    [InlineData("main.tf")]
    [InlineData("variables.tf")]
    [InlineData(".npmrc.md")]
    public void Ordinary_file_names_keep_their_history(string name)
    {
        Assert.Null(HistoryExclusions.Match(Doc(name)));
        Assert.False(HistoryExclusions.IsExcluded(Doc(name)));
    }

    [Theory]
    [InlineData(@"C:\Work\.ENV")]
    [InlineData(@"C:\Work\.Env.Local")]
    [InlineData(@"C:\Work\Server.PEM")]
    [InlineData(@"C:\Users\me\.ssh\ID_RSA")]
    [InlineData(@"C:\Users\me\.aws\Credentials")]
    [InlineData(@"C:\Work\SECRETS.JSON")]
    public void Matching_ignores_case_as_Windows_does(string path) => Assert.True(HistoryExclusions.IsExcluded(path));

    [Theory]
    [InlineData(@"C:\Work\.env.")] // Windows drops trailing dots and spaces: this opens .env
    [InlineData(@"C:\Work\id_rsa ")]
    [InlineData(@"C:\Work\server.pem. . ")]
    [InlineData(@"C:\Work\secrets.json:Zone.Identifier")] // a stream of secrets.json
    [InlineData(@"C:\Work\.env::$DATA")]
    [InlineData("C:/Work/sub/.env")] // forward slashes
    [InlineData(@"\\server\share\deploy\.env")]
    [InlineData(@"\\?\C:\Work\.env")]
    [InlineData(@"C:.env")] // drive-relative
    [InlineData(".env")] // a bare name
    public void Matching_uses_the_name_Windows_would_open(string path) => Assert.True(HistoryExclusions.IsExcluded(path));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"C:\")]
    [InlineData(@"C:\Work\")]
    [InlineData("C:")]
    [InlineData(@"C:\Work\...")]
    public void Paths_without_a_file_name_are_not_excluded(string? path) => Assert.False(HistoryExclusions.IsExcluded(path));

    [Fact]
    public void Folder_names_do_not_matter_only_the_file_name()
    {
        Assert.False(HistoryExclusions.IsExcluded(@"C:\Users\me\.ssh\config.md"));
        Assert.False(HistoryExclusions.IsExcluded(@"C:\Work\.env\notes.md"));
        Assert.False(HistoryExclusions.IsExcluded(@"C:\Work\secrets.json\readme.md"));
    }

    [Theory]
    [InlineData("*.pem", "a.pem", true)]
    [InlineData("*.pem", ".pem", true)]
    [InlineData("*.pem", "a.pem.md", false)]
    [InlineData("*.pem", "a.PEM", true)]
    [InlineData(".env.*", ".env.", true)]
    [InlineData(".env.*", ".env", false)]
    [InlineData("id_?sa", "id_rsa", true)]
    [InlineData("id_?sa", "id_rrsa", false)]
    [InlineData("*.tfstate.backup", "x.tfstate.backup", true)]
    [InlineData("a*b*c", "aXbYc", true)]
    [InlineData("a*b*c", "aXbY", false)]
    [InlineData("**", "", true)]
    public void The_glob_matches_whole_names(string pattern, string name, bool expected) =>
        Assert.Equal(expected, HistoryExclusions.GlobMatches(pattern, name));

    [Fact]
    public void The_built_in_list_has_no_duplicates_and_no_public_key_pattern()
    {
        Assert.Equal(HistoryExclusions.BuiltIn.Count, HistoryExclusions.BuiltIn.Select(p => p.Pattern.ToUpperInvariant()).Distinct().Count());
        Assert.DoesNotContain(HistoryExclusions.BuiltIn, p => p.Pattern.EndsWith(".pub", StringComparison.OrdinalIgnoreCase));
        Assert.All(HistoryExclusions.EnvironmentTemplates, t => Assert.Null(HistoryExclusions.Match(t)));
    }

    // ---- the store and the recorder ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData(HistoryVersionKind.Opened)]
    [InlineData(HistoryVersionKind.External)]
    [InlineData(HistoryVersionKind.Saved)]
    [InlineData(HistoryVersionKind.Restored)]
    public async Task The_store_refuses_a_secret_file_and_writes_no_blob_and_no_index(HistoryVersionKind kind)
    {
        HistoryStore store = HistoryStore.For(_paths, clock: _clock);
        byte[] secret = Encoding.UTF8.GetBytes("API_KEY=sk-live-123\n");

        HistoryRecordResult result = await store.RecordAsync(HistoryRecordRequest.WithBytes(Doc(".env"), kind, secret), Ct);

        Assert.Equal(HistoryRecordStatus.Excluded, result.Status);
        Assert.Contains(".env", result.Reason, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_paths.HistoryDirectory, "blobs", ContentHash.Compute(secret))));
        Assert.Empty(await ListedFilesAsync());
        Assert.Empty((await store.ListAsync(Doc(".env"), Ct)).Entries);
    }

    [Fact]
    public async Task The_store_refuses_deleted_and_renamed_records_of_a_secret_file()
    {
        HistoryStore store = HistoryStore.For(_paths, clock: _clock);
        byte[] text = Encoding.UTF8.GetBytes("# notes\n");
        Assert.True((await store.RecordAsync(HistoryRecordRequest.WithBytes(Doc("notes.md"), HistoryVersionKind.Saved, text), Ct)).IsStored);
        string hash = ContentHash.Compute(text);

        HistoryRecordResult renamed = await store.RecordAsync(HistoryRecordRequest.WithStoredHash(Doc("id_rsa"), HistoryVersionKind.Renamed, hash), Ct);
        HistoryRecordResult deleted = await store.RecordAsync(HistoryRecordRequest.DeletedWithoutContent(Doc("server.pem")), Ct);

        Assert.Equal(HistoryRecordStatus.Excluded, renamed.Status);
        Assert.Equal(HistoryRecordStatus.Excluded, deleted.Status);
        Assert.Equal([HistoryStore.FileKey(Doc("notes.md")) + ".jsonl"], await ListedFilesAsync());
    }

    [Fact]
    public async Task A_template_is_recorded_like_any_other_file()
    {
        HistoryStore store = HistoryStore.For(_paths, clock: _clock);

        HistoryRecordResult result = await store.RecordAsync(
            HistoryRecordRequest.WithBytes(Doc(".env.example"), HistoryVersionKind.Opened, Encoding.UTF8.GetBytes("API_KEY=\n")), Ct);

        Assert.True(result.IsStored);
    }

    [Fact]
    public async Task The_recorder_does_not_queue_a_secret_file_and_counts_it()
    {
        HistoryStore store = HistoryStore.For(_paths, clock: _clock);
        var recorder = new HistoryRecorder(store, clock: _clock);
        try
        {
            Assert.False(recorder.Capture(HistoryRecordRequest.WithBytes(Doc(".env"), HistoryVersionKind.Opened, Encoding.UTF8.GetBytes("A=1\n"))));
            Assert.False(recorder.Capture(HistoryRecordRequest.WithBytes(Doc("id_ed25519"), HistoryVersionKind.External, Encoding.UTF8.GetBytes("key\n"))));
            Assert.True(recorder.Capture(HistoryRecordRequest.WithBytes(Doc("a.md"), HistoryVersionKind.Opened, Encoding.UTF8.GetBytes("a\n"))));
            await recorder.WhenIdleAsync(Ct);

            HistoryRecorderCounts counts = recorder.Counts;
            Assert.Equal(1, counts.Accepted);
            Assert.Equal(1, counts.Stored);
            Assert.Equal(2, counts.Excluded);
            Assert.Equal(0, counts.NotStored);
            Assert.Equal([HistoryStore.FileKey(Doc("a.md")) + ".jsonl"], await ListedFilesAsync());
        }
        finally
        {
            await recorder.ShutdownAsync(TimeSpan.FromSeconds(5));
        }
    }

    [Fact]
    public async Task History_recorded_before_a_name_was_excluded_stays_listed_and_can_be_cleared()
    {
        // Decision: an index the store already holds for a now-excluded name is not purged automatically (ADR 0833 secret files
        // addendum). Simulated by writing the index line directly, as an older Folio would have.
        HistoryStore store = HistoryStore.For(_paths, clock: _clock);
        Assert.True((await store.RecordAsync(HistoryRecordRequest.WithBytes(Doc("a.md"), HistoryVersionKind.Opened, Encoding.UTF8.GetBytes("x\n")), Ct)).IsStored);
        string files = Path.Combine(_paths.HistoryDirectory, "files");
        string oldIndex = Path.Combine(files, HistoryStore.FileKey(Doc("a.md")) + ".jsonl");
        string secretIndex = Path.Combine(files, HistoryStore.FileKey(Doc(".env"))! + ".jsonl");
        File.WriteAllText(secretIndex, File.ReadAllText(oldIndex).Replace(JsonPath(Doc("a.md")), JsonPath(Doc(".env")), StringComparison.Ordinal));

        Assert.Single((await store.ListAsync(Doc(".env"), Ct)).Entries);
        Assert.Equal(HistoryRecordStatus.Excluded, (await store.RecordAsync(
            HistoryRecordRequest.WithBytes(Doc(".env"), HistoryVersionKind.Saved, Encoding.UTF8.GetBytes("B=2\n")), Ct)).Status);
        Assert.Single((await store.ListAsync(Doc(".env"), Ct)).Entries); // the refusal did not touch it

        await store.ClearFileAsync(Doc(".env"), Ct);
        Assert.Empty((await store.ListAsync(Doc(".env"), Ct)).Entries);
        Assert.Single((await store.ListAsync(Doc("a.md"), Ct)).Entries);
    }

    private static string JsonPath(string path) => System.Text.Json.JsonSerializer.Serialize(path)[1..^1];

    private async Task<IReadOnlyList<string>> ListedFilesAsync()
    {
        await Task.Yield();
        string files = Path.Combine(_paths.HistoryDirectory, "files");
        return Directory.Exists(files)
            ? [.. Directory.EnumerateFiles(files, "*.jsonl").Select(Path.GetFileName).OfType<string>()]
            : [];
    }
}
