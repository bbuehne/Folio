using System.Net;
using Folio.Core.Issues.Eponine;
using Folio.Core.Secrets;
using Folio.Core.Settings;
using Folio.ViewModels.Issues;
using Folio.ViewModels.Settings;
using Folio.ViewModels.Tests.Editor;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>When Folio asks an Eponine server, what a document gets, and the card in Settings (ADR 0882). The server is a handler in this process.</summary>
public sealed class EponineIssuesTests : IDisposable
{
    private readonly TempDir _temp = new();
    private readonly FakeTimeProvider _time = new();
    private readonly SettingsHarness _settings = new();
    private readonly FakeServer _server = new();
    private readonly FakeSecrets _secrets = new();
    private readonly EponineIssues _issues;
    private readonly string _document;
    private int _changes;

    public EponineIssuesTests()
    {
        _issues = Create();
        _issues.Changed += () => Interlocked.Increment(ref _changes);
        _document = _temp.Write("plan.md", "See p-1.\n");
        Directory.CreateDirectory(_temp.File(".beads"));
        File.WriteAllText(_temp.File(Path.Combine(".beads", "metadata.json")), """{"project_id":"mine"}""");
        _server.Lists["mine"] = List("Mine", "Build it", _time.GetUtcNow());
    }

    private string Copies => _temp.File("copies");

    private static CancellationToken Ct => TestToken.Ct;

    public void Dispose()
    {
        _issues.Dispose();
        _settings.Dispose();
        _temp.Dispose();
    }

    private EponineIssues Create() => new(_secrets, Copies, new EponineClient(_server), _time, () => _settings.Store.Current.Issues.OtherDocuments);

    private async Task ConnectAsync()
    {
        _issues.SetChosen(true);
        _issues.Connect(new EponineConnection(new Uri("https://eponine.example.com/"), "key"));
        await _issues.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(10), Ct);
        _changes = 0;
    }

    private async Task<DocumentIssues> ReadAsync(string? path = null)
    {
        _issues.Read(path ?? _document, "p-1");
        await _issues.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(10), Ct);
        return _issues.Read(path ?? _document, "p-1").Issues!;
    }

    [Fact]
    public async Task Nothing_is_asked_without_a_connection_or_while_another_source_is_chosen()
    {
        _issues.SetChosen(true);
        Assert.Empty((await ReadAsync()).Issues);
        await ConnectAsync();
        _issues.SetChosen(false);
        Assert.Empty((await ReadAsync()).Issues);
        Assert.Empty(_server.Requests);
    }

    [Fact]
    public async Task A_document_gets_the_list_of_its_project_and_the_server_is_told_only_the_project()
    {
        await ConnectAsync();
        Assert.Empty(_issues.Read(_document, "p-1").Issues!.Issues); // answered at once, before the server
        await _issues.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.Equal(1, _changes);

        DocumentIssues found = _issues.Read(_document, "p-1 and p-2").Issues!;
        Assert.Equal("Build it", Assert.Single(found.Issues).Title);
        Assert.StartsWith("From Mine on Eponine, as of ", found.Source, StringComparison.Ordinal);
        Assert.Equal(["GET /v1/issue-lists", "GET /v1/issue-lists/mine"], _server.Requests);
    }

    [Fact]
    public async Task A_project_the_server_has_no_list_for_is_not_named_to_it_and_gets_no_other_list()
    {
        _server.Lists.Clear();
        _server.Lists["other"] = List("Other", "Not this one", _time.GetUtcNow());
        ChooseOther("other");
        await ConnectAsync();
        Assert.Empty((await ReadAsync()).Issues);
        Assert.Equal(["GET /v1/issue-lists"], _server.Requests);
    }

    [Fact]
    public async Task A_document_in_no_project_gets_the_chosen_list_or_none()
    {
        using var elsewhere = new TempDir();
        string note = elsewhere.Write("note.md", "p-1");
        _server.Lists["other"] = List("Other", "Another", _time.GetUtcNow());
        await ConnectAsync();
        Assert.Empty((await ReadAsync(note)).Issues);
        Assert.Empty(_server.Requests);
        ChooseOther("other");
        Assert.Equal("Another", Assert.Single((await ReadAsync(note)).Issues).Title);
    }

    [Fact]
    public async Task The_server_is_asked_again_every_ten_minutes_and_an_unchanged_list_changes_nothing()
    {
        await ConnectAsync();
        await ReadAsync();
        int asked = _server.Requests.Count;
        _time.Advance(EponineIssues.Interval - TimeSpan.FromSeconds(1));
        await ReadAsync();
        Assert.Equal(asked, _server.Requests.Count);
        Assert.Equal(1, _changes);

        _time.Advance(TimeSpan.FromSeconds(1)); // the timer: what is shown is to be read again
        Assert.Equal(2, _changes);
        await ReadAsync();
        Assert.Equal(asked + 2, _server.Requests.Count);
        Assert.Equal(1, _server.Unchanged);
        Assert.Equal(2, _changes);

        _server.Lists["mine"] = List("Mine", "Built", _time.GetUtcNow());
        _time.Advance(EponineIssues.Interval);
        Assert.Equal("Built", Assert.Single((await ReadAsync()).Issues).Title);
        Assert.Equal(4, _changes);
    }

    [Fact]
    public async Task Offline_the_copy_is_used_also_after_a_restart_and_says_when_it_is_old()
    {
        await ConnectAsync();
        await ReadAsync();
        _server.IsDown = true;
        _time.Advance(TimeSpan.FromHours(3));
        using EponineIssues restarted = Create();
        restarted.SetChosen(true);
        DocumentIssues found = restarted.Read(_document, "p-1").Issues!;
        await restarted.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.Single(found.Issues);
        Assert.Contains("Not updated since ", found.Source, StringComparison.Ordinal);
        Assert.Equal(EponineProblem.Unreachable, restarted.Problem);
    }

    [Fact]
    public async Task Switching_the_source_off_deletes_the_copies_but_not_the_key_and_a_start_does_so_too()
    {
        await ConnectAsync();
        await ReadAsync();
        Assert.Single(Directory.GetFiles(Copies));
        _issues.SetChosen(false);
        await _issues.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.False(Directory.Exists(Copies));
        Assert.NotEmpty(_secrets.Kept);

        Directory.CreateDirectory(Copies);
        await File.WriteAllTextAsync(Path.Combine(Copies, "x.json"), "{}", Ct);
        using EponineIssues restarted = Create();
        restarted.SetChosen(false); // switched off in settings.json while Folio was closed
        await restarted.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.False(Directory.Exists(Copies));
    }

    [Fact]
    public async Task An_answer_that_comes_after_switching_off_leaves_no_copy()
    {
        await ConnectAsync();
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.Hold = held.Task;
        _issues.Read(_document, "p-1");
        await _server.Asked.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        _issues.SetChosen(false);
        held.SetResult();
        await _issues.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.False(Directory.Exists(Copies));
    }

    [Fact]
    public async Task A_list_that_is_gone_goes_here_too_and_disconnecting_deletes_everything()
    {
        await ConnectAsync();
        await ReadAsync();
        string mine = _server.Lists["mine"];
        _server.Lists.Clear();
        _time.Advance(EponineIssues.Interval);
        Assert.Empty((await ReadAsync()).Issues);
        Assert.Empty(Directory.GetFiles(Copies));

        _server.Lists["mine"] = mine;
        _time.Advance(EponineIssues.Interval);
        Assert.Single((await ReadAsync()).Issues);
        _issues.Disconnect();
        Assert.Empty(_secrets.Kept);
        Assert.False(Directory.Exists(Copies));
        Assert.Null(_issues.Connection);
        Assert.Empty((await ReadAsync()).Issues);
    }

    // ---- Settings ----

    [Fact]
    public async Task The_card_is_there_only_while_Eponine_is_chosen_and_shows_the_approved_text()
    {
        using SettingsViewModel vm = CreateSettings(null);
        Assert.False(vm.Rows["#eponine"].IsVisible);
        vm.IssueIdSource = IssueIdSource.Eponine;
        await vm.Eponine!.Loaded;
        Assert.True(vm.Rows["#eponine"].IsVisible);
        Assert.True(vm.Rows["issues.otherDocuments"].IsVisible);
        Assert.Equal(
            "Folio downloads the list of issue numbers, titles and states for your project from Eponine, over the internet, with a key that can only read these lists. "
            + "Folio tells Eponine which project it wants. It never sends your documents, their names, or which issues you look at. "
            + "A copy of the list stays on this computer so that ids also work offline; switching this off deletes it.",
            vm.Rows["#eponine"].Info.Description);
        Assert.True(vm.Eponine.IsDisconnected);
        Assert.Equal("Not connected.", vm.Eponine.StatusText);
        Assert.Empty(_server.Requests);
    }

    [Fact]
    public async Task Connecting_shows_a_code_opens_only_on_request_and_ends_connected()
    {
        var launcher = new RecordingLauncher();
        using SettingsViewModel vm = CreateSettings(launcher);
        _issues.SetChosen(true);
        vm.IssueIdSource = IssueIdSource.Eponine;
        EponineSettingsViewModel card = vm.Eponine!;
        await card.Loaded;

        card.Address = "http://eponine.example.com";
        await card.ConnectCommand.ExecuteAsync(null);
        Assert.Contains("https://", card.StatusText, StringComparison.Ordinal);
        Assert.Empty(_server.Requests);

        card.Address = "eponine.example.com";
        Task connecting = card.ConnectCommand.ExecuteAsync(null);
        await UntilAsync(() => card.IsWaiting);
        Assert.Equal("ABCD-EFGH", card.UserCode);
        Assert.Contains("eponine.example.com/docket/connect", card.StatusText, StringComparison.Ordinal);
        Assert.Empty(launcher.Opened);
        card.OpenPageCommand.Execute(null);
        Assert.Equal("https://eponine.example.com/docket/connect", Assert.Single(launcher.Opened).AbsoluteUri);

        _server.Approval = "approved";
        await UntilAsync(() => connecting.IsCompleted, advance: true);
        await connecting;
        Assert.True(card.IsConnected);
        Assert.Equal("Connected to eponine.example.com.", card.StatusText);
        Assert.Equal(["None", "Mine"], card.Lists.Select(l => l.Label));
        Assert.DoesNotContain("eponine.example.com", _settings.ReadFile() ?? string.Empty, StringComparison.Ordinal);

        card.OtherDocuments = "mine";
        Assert.Equal("mine", _settings.Store.Current.Issues.OtherDocuments);
        card.OtherDocuments = null!; // a box whose items are replaced
        Assert.Equal("mine", card.OtherDocuments);

        await card.DisconnectCommand.ExecuteAsync(null);
        Assert.True(card.IsDisconnected);
        Assert.Empty(_secrets.Kept);
        Assert.Contains("deleted from this computer", card.StatusText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("denied", "refused")]
    [InlineData("expired", "no longer valid")]
    public async Task A_refused_or_old_code_leaves_Folio_unconnected(string approval, string said)
    {
        using SettingsViewModel vm = CreateSettings(null);
        vm.IssueIdSource = IssueIdSource.Eponine;
        EponineSettingsViewModel card = vm.Eponine!;
        await card.Loaded;
        _server.Approval = approval;
        card.Address = "eponine.example.com";
        Task connecting = card.ConnectCommand.ExecuteAsync(null);
        await UntilAsync(() => connecting.IsCompleted, advance: true);
        Assert.True(card.IsDisconnected);
        Assert.Contains(said, card.StatusText, StringComparison.Ordinal);
        Assert.Empty(_secrets.Kept);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cancelling_or_choosing_another_source_stops_waiting(bool cancel)
    {
        using SettingsViewModel vm = CreateSettings(null);
        vm.IssueIdSource = IssueIdSource.Eponine;
        EponineSettingsViewModel card = vm.Eponine!;
        await card.Loaded;
        card.Address = "eponine.example.com";
        Task connecting = card.ConnectCommand.ExecuteAsync(null);
        await UntilAsync(() => card.IsWaiting);
        if (cancel)
        {
            card.CancelCommand.Execute(null);
        }
        else
        {
            vm.IssueIdSource = IssueIdSource.Off;
        }

        await connecting.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.False(card.IsWaiting);
        Assert.Empty(card.UserCode);
        Assert.Empty(_secrets.Kept);
    }

    private static string List(string name, string title, DateTimeOffset asOf) =>
        $$"""{"project":"x","format":1,"name":"{{name}}","asOf":"{{asOf.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}}","partial":false,"issues":[{"id":"p-1","title":"{{title}}","state":"open"}]}""";

    private SettingsViewModel CreateSettings(Shell.IExternalLauncher? launcher) => new(
        _settings.Store, new FakeDispatcher(), new FakeDialogs(), services: new SettingsWindowServices { EponineIssues = _issues, Launcher = launcher, Time = _time });

    private void ChooseOther(string project) => _settings.Store.Update(s => s with { Issues = s.Issues with { OtherDocuments = project } });

    private async Task UntilAsync(Func<bool> condition, bool advance = false)
    {
        for (int i = 0; i < 1000 && !condition(); i++)
        {
            if (advance)
            {
                _time.Advance(TimeSpan.FromSeconds(1));
            }

            await Task.Delay(5, Ct);
        }

        Assert.True(condition());
    }

    private sealed class FakeSecrets : ISecretStore
    {
        public Dictionary<string, byte[]> Kept { get; } = [];

        public byte[]? Read(string name) => Kept.TryGetValue(name, out byte[]? secret) ? [.. secret] : null;

        public void Write(string name, ReadOnlySpan<byte> secret) => Kept[name] = secret.ToArray();

        public void Delete(string name) => Kept.Remove(name);
    }

    private sealed class FakeServer : HttpMessageHandler
    {
        public Dictionary<string, string> Lists { get; } = [];

        public List<string> Requests { get; } = [];

        public string Approval { get; set; } = "pending";

        public bool IsDown { get; set; }

        public int Unchanged { get; private set; }

        public Task Hold { get; set; } = Task.CompletedTask;

        public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;
            Requests.Add($"{request.Method} {path}");
            Asked.TrySetResult();
            await Hold; // like a server that answers although nobody waits any more
            if (IsDown)
            {
                throw new HttpRequestException("down");
            }

            switch (path)
            {
                case "/v1/device":
                    return Ok("""{"deviceCode":"d","userCode":"ABCD-EFGH","verificationUri":"https://eponine.example.com/docket/connect","expiresIn":600,"interval":5}""");
                case "/v1/device/token":
                    return Ok(Approval == "approved" ? """{"status":"approved","key":"key"}""" : $$"""{"status":"{{Approval}}","key":null}""");
                case "/v1/issue-lists":
                    return Ok("{\"lists\":[" + string.Join(',', Lists.Select(l => $$"""{"project":"{{l.Key}}","name":"{{Name(l.Value)}}","asOf":"2026-12-23T10:00:00Z"}""")) + "]}");
                default:
                    if (!Lists.TryGetValue(path["/v1/issue-lists/".Length..], out string? list))
                    {
                        return new HttpResponseMessage(HttpStatusCode.NotFound);
                    }

                    string tag = $"\"{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(list)))[..16]}\"";
                    if (request.Headers.IfNoneMatch.Any(t => t.Tag == tag))
                    {
                        Unchanged++;
                        return new HttpResponseMessage(HttpStatusCode.NotModified);
                    }

                    HttpResponseMessage response = Ok(list);
                    response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue(tag);
                    return response;
            }
        }

        private static string Name(string list) => System.Text.Json.JsonDocument.Parse(list).RootElement.GetProperty("name").GetString()!;

        private static HttpResponseMessage Ok(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };
    }
}
