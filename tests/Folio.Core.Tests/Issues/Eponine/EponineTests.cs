using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Folio.Core.Issues;
using Folio.Core.Issues.Eponine;
using Folio.Core.Secrets;
using Xunit;

namespace Folio.Core.Tests.Issues.Eponine;

/// <summary>What Folio sends to an Eponine server, what it takes from it and what it keeps (ADR 0882). No network: the server is a handler.</summary>
public sealed class EponineTests : IDisposable
{
    private const string Key = "key-for-tests";
    private static readonly Uri Server = new("https://eponine.example.com/");

    private readonly string _root = Path.Join(Path.GetTempPath(), "folio-eponine-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakeServer _server = new();
    private readonly EponineClient _client;
    private readonly Clock _time = new();

    public EponineTests()
    {
        Directory.CreateDirectory(_root);
        _client = new EponineClient(_server);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _client.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Theory]
    [InlineData("eponine.example.com", "https://eponine.example.com/")]
    [InlineData(" https://eponine.example.com:8443/ ", "https://eponine.example.com:8443/")]
    [InlineData("http://localhost:8000", "http://localhost:8000/")]
    [InlineData("http://127.0.0.1:8000", "http://127.0.0.1:8000/")]
    public void An_address_is_a_server_over_https_or_this_computer(string typed, string expected)
    {
        Assert.True(EponineAddress.TryParse(typed, out Uri? server, out _));
        Assert.Equal(expected, server.AbsoluteUri);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("http://eponine.example.com")]
    [InlineData("http://192.168.1.5:8000")]
    [InlineData("ftp://eponine.example.com")]
    [InlineData("file:///C:/x")]
    [InlineData("https://name:word@eponine.example.com")]
    [InlineData("https://eponine.example.com/docket")]
    [InlineData("https://eponine.example.com/?a=b")]
    [InlineData("https://")]
    public void Any_other_address_is_refused_with_a_reason(string? typed)
    {
        Assert.False(EponineAddress.TryParse(typed, out _, out string problem));
        Assert.NotEmpty(problem);
    }

    [Fact]
    public async Task Connecting_asks_for_a_key_that_only_reads_lists_and_names_nobody()
    {
        _server.Answer(HttpStatusCode.OK, Code("https://eponine.example.com/docket/connect"));
        EponineCode code = await _client.StartAsync(Server, Ct);
        Assert.Equal(("ABCD-EFGH", TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(5)), (code.UserCode, code.ExpiresIn, code.Interval));

        (string method, string url, string? authorization, string body, _) = Assert.Single(_server.Requests);
        Assert.Equal(("POST", "https://eponine.example.com/v1/device", null), (method, url, authorization));
        Assert.Equal("""{"label":"Folio","kind":"client","scopes":["lists:read"]}""", body);

        _server.Answer(HttpStatusCode.OK, """{"status":"pending","key":null}""");
        Assert.Equal((EponineApproval.Pending, null), await _client.CheckAsync(Server, code, Ct));
        _server.Answer(HttpStatusCode.OK, """{"status":"denied","key":null}""");
        Assert.Equal(EponineApproval.Denied, (await _client.CheckAsync(Server, code, Ct)).Approval);
        _server.Answer(HttpStatusCode.OK, """{"status":"expired","key":null}""");
        Assert.Equal(EponineApproval.Expired, (await _client.CheckAsync(Server, code, Ct)).Approval);
        _server.Answer(HttpStatusCode.OK, $$"""{"status":"approved","key":"{{Key}}"}""");
        (EponineApproval approval, EponineConnection? connection) = await _client.CheckAsync(Server, code, Ct);
        Assert.Equal(EponineApproval.Approved, approval);
        Assert.Equal(Server, connection!.Server);
        Assert.Equal("""{"deviceCode":"device-1"}""", _server.Requests[^1].Body);
    }

    [Theory]
    [InlineData("https://elsewhere.example.com/docket/connect")]
    [InlineData("http://eponine.example.com/docket/connect")]
    [InlineData("https://eponine.example.com:444/docket/connect")]
    [InlineData("https://eponine.example.com@elsewhere.example.com/docket/connect")]
    public async Task The_page_to_approve_on_must_be_on_the_same_server(string page)
    {
        _server.Answer(HttpStatusCode.OK, Code(page));
        Assert.Equal(EponineProblem.BadAnswer, (await Assert.ThrowsAsync<EponineException>(() => _client.StartAsync(Server, Ct))).Problem);
    }

    [Fact]
    public async Task A_list_is_asked_for_by_project_with_the_key_and_the_last_tag()
    {
        var connection = new EponineConnection(Server, Key);
        _server.Answer(HttpStatusCode.OK, List("A list"), "\"tag-1\"");
        EponineListAnswer first = await _client.GetListAsync(connection, "p:1", null, Ct);
        Assert.Equal("\"tag-1\"", first.Tag);
        Assert.NotNull(first.Content);

        _server.Answer(HttpStatusCode.NotModified, string.Empty);
        Assert.True((await _client.GetListAsync(connection, "p:1", first.Tag, Ct)).IsUnchanged);
        (string method, string url, string? authorization, _, string? tag) = _server.Requests[^1];
        Assert.Equal(("GET", "https://eponine.example.com/v1/issue-lists/p%3A1", "Bearer " + Key, "\"tag-1\""), (method, url, authorization, tag));

        _server.Answer(HttpStatusCode.NotFound, string.Empty);
        Assert.Equal(new EponineListAnswer(false, null, null), await _client.GetListAsync(connection, "p:1", first.Tag, Ct));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "", EponineProblem.KeyRefused)]
    [InlineData(HttpStatusCode.Forbidden, "", EponineProblem.KeyRefused)]
    [InlineData(HttpStatusCode.Found, "", EponineProblem.BadAnswer)]
    [InlineData(HttpStatusCode.NotModified, "", EponineProblem.BadAnswer)]
    [InlineData(HttpStatusCode.InternalServerError, "", EponineProblem.BadAnswer)]
    [InlineData(HttpStatusCode.OK, "<html>", EponineProblem.BadAnswer)]
    [InlineData(HttpStatusCode.OK, "[]", EponineProblem.BadAnswer)]
    [InlineData(HttpStatusCode.OK, "{}", EponineProblem.BadAnswer)]
    public async Task An_answer_Folio_cannot_use_says_why_and_never_names_the_key(HttpStatusCode status, string body, EponineProblem expected)
    {
        _server.Answer(status, body);
        EponineException ex = await Assert.ThrowsAsync<EponineException>(() => _client.GetNamesAsync(new EponineConnection(Server, Key), Ct));
        Assert.Equal(expected, ex.Problem);
        Assert.DoesNotContain(Key, ex.ToString(), StringComparison.Ordinal);
        Assert.Single(_server.Requests); // no redirect is followed
    }

    [Fact]
    public async Task An_answer_that_is_too_long_is_refused_and_no_answer_says_so()
    {
        var connection = new EponineConnection(Server, Key);
        _server.Answer(HttpStatusCode.OK, new string(' ', EponineClient.MaxBytes + 1));
        Assert.Equal(EponineProblem.BadAnswer, (await Assert.ThrowsAsync<EponineException>(() => _client.GetNamesAsync(connection, Ct))).Problem);
        _server.Fail = new HttpRequestException("no route");
        Assert.Equal(EponineProblem.Unreachable, (await Assert.ThrowsAsync<EponineException>(() => _client.GetNamesAsync(connection, Ct))).Problem);
    }

    [Fact]
    public void A_list_is_read_as_untrusted_text()
    {
        EponineList list = Parse("""
            {"format":1,"name":"A\u202elist\nof two","asOf":"2026-12-23T10:00:00Z","partial":true,"later":{"x":1},"project":"p","issues":[
              {"id":"p-1","title":"One\u0007\nline","state":"in_progress","url":"https://example.com"},
              {"id":"p-2","title":"Two","state":"waiting_for_somebody_who_never_answers"},
              {"id":"no hyphen","title":"x","state":"open"},
              {"id":"p-3","title":"\ud800","state":"open"},
              {"title":"no id","state":"open"},
              7]}
            """);
        Assert.Equal("A list of two", list.Name);
        Assert.Equal(new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero), list.Issues.AsOf);
        Assert.Equal(
            [new Issue("p-1", "One line", IssueState.InProgress), new Issue("p-2", "Two", IssueState.Other) { StateText = "waiting_for_somebody_who_never…" }],
            list.Issues.FindIn("p-1 p-2 p-3"));
    }

    [Theory]
    [InlineData("""{"format":2,"name":"x","asOf":"2026-12-23T10:00:00Z","issues":[]}""")]
    [InlineData("""{"format":1,"name":"x","asOf":"yesterday","issues":[]}""")]
    [InlineData("""{"format":1,"name":"x","asOf":"2026-12-23T10:00:00Z","issues":{}}""")]
    [InlineData("""{"format":1,"name":"x","asOf":"2026-12-23T10:00:00Z"}""")]
    [InlineData("[]")]
    public void Another_format_is_refused(string json) => Assert.Throws<JsonException>(() => Parse(json));

    [Theory]
    [InlineData("a1b2-c3", true)]
    [InlineData("a:b_c.d", true)]
    [InlineData("..", false)]
    [InlineData("a/b", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void A_project_id_can_stand_in_an_address(string? project, bool expected) => Assert.Equal(expected, EponineList.IsProject(project));

    [Fact]
    public void A_copy_outlives_a_restart_and_ends_after_30_days_without_a_check()
    {
        string folder = Path.Join(_root, "copies");
        new EponineCopies(folder, _time).Put("p", Encoding.UTF8.GetBytes(List("Name é 漢")), "\"t\"");

        var later = new EponineCopies(folder, _time);
        EponineCopy copy = later.Get("p")!;
        Assert.Equal(("Name é 漢", "\"t\""), (copy.List.Name, copy.Tag));
        Assert.Equal("Build it", Assert.Single(copy.List.Issues.FindIn("p-1")).Title);
        Assert.Null(later.Get("q"));

        _time.Now += TimeSpan.FromDays(20);
        later.Confirm("p");
        _time.Now += TimeSpan.FromDays(20);
        Assert.NotNull(new EponineCopies(folder, _time).Get("p"));
        _time.Now += TimeSpan.FromDays(11);
        Assert.Null(new EponineCopies(folder, _time).Get("p"));
        Assert.Empty(Directory.GetFiles(folder));
    }

    [Fact]
    public void Copies_nobody_asks_for_are_pruned_and_all_of_them_can_be_cleared()
    {
        string folder = Path.Join(_root, "copies");
        var copies = new EponineCopies(folder, _time);
        _time.Now = DateTimeOffset.UtcNow;
        copies.Put("p", Encoding.UTF8.GetBytes(List("x")), null);
        copies.Prune();
        Assert.Single(Directory.GetFiles(folder));
        _time.Now += TimeSpan.FromDays(31);
        copies.Prune();
        Assert.Empty(Directory.GetFiles(folder));

        copies.Put("q", Encoding.UTF8.GetBytes(List("x")), null);
        Assert.True(copies.Clear());
        Assert.False(Directory.Exists(folder));
        Assert.Null(copies.Get("q"));
        Assert.True(copies.Clear());
    }

    [Fact]
    public void A_damaged_copy_is_no_copy()
    {
        string folder = Path.Join(_root, "copies");
        var copies = new EponineCopies(folder, _time);
        copies.Put("p", Encoding.UTF8.GetBytes(List("x")), null);
        File.WriteAllText(copies.PathOf("p"), "{\"version\":1");
        Assert.Null(new EponineCopies(folder, _time).Get("p"));
        File.WriteAllText(copies.PathOf("p"), "{\"version\":2}");
        Assert.Null(new EponineCopies(folder, _time).Get("p"));
    }

    [Fact]
    public void The_key_is_kept_encrypted_with_its_server_and_can_be_deleted()
    {
        string folder = Path.Join(_root, "secrets");
        ISecretStore secrets = Secrets(folder, 0x5A);
        Assert.Null(EponineConnection.Load(secrets));
        new EponineConnection(Server, Key).Save(secrets);

        EponineConnection loaded = EponineConnection.Load(secrets)!;
        Assert.Equal((Server, Key), (loaded.Server, loaded.Key));
        Assert.Equal("eponine.example.com", loaded.ToString());
        Assert.DoesNotContain(Key, File.ReadAllText(Assert.Single(Directory.GetFiles(folder))), StringComparison.Ordinal);
        Assert.Null(EponineConnection.Load(Secrets(folder, 0x11))); // another account

        EponineConnection.Delete(secrets);
        Assert.Null(EponineConnection.Load(secrets));
        EponineConnection.Delete(secrets);
    }

    [Theory]
    [InlineData("""{"server":"http://eponine.example.com/","key":"k"}""")]
    [InlineData("""{"server":"https://eponine.example.com/","key":"a b"}""")]
    [InlineData("""{"server":"https://eponine.example.com/"}""")]
    [InlineData("nonsense")]
    public void A_kept_connection_that_is_not_allowed_is_none(string kept)
    {
        ISecretStore secrets = Secrets(Path.Join(_root, "secrets"), 1);
        secrets.Write(EponineConnection.SecretName, Encoding.UTF8.GetBytes(kept));
        Assert.Null(EponineConnection.Load(secrets));
    }

    [Fact]
    public void The_project_comes_from_the_nearest_tracker_folder_of_the_repository()
    {
        string docs = Directory.CreateDirectory(Path.Join(_root, "repo", "docs")).FullName;
        string document = Path.Join(docs, "plan.md");
        Assert.Null(BeadsProject.IdOf(document));
        string beads = Directory.CreateDirectory(Path.Join(_root, "repo", ".beads")).FullName;
        string metadata = Path.Join(beads, "metadata.json");
        File.WriteAllText(metadata, """{"database":"dolt","project_id":"0f3c-1"}""");
        Assert.Equal("0f3c-1", BeadsProject.IdOf(document));

        foreach (string damaged in new[] { "{\"project_id\":\"../x\"}", "{\"project_id\":7}", "{}", "[]", "{" })
        {
            File.WriteAllText(metadata, damaged);
            Assert.Null(BeadsProject.IdOf(document));
        }

        File.WriteAllText(metadata, """{"project_id":"0f3c-1"}""");
        Directory.CreateDirectory(Path.Join(docs, ".git"));
        Assert.Null(BeadsProject.IdOf(document)); // the folder above is not this repository's
    }

    private static EponineList Parse(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return EponineList.Parse(document.RootElement);
    }

    private static string Code(string page) => $$"""{"deviceCode":"device-1","userCode":"ABCD-EFGH","verificationUri":"{{page}}","expiresIn":600,"interval":5}""";

    private static string List(string name) =>
        $$"""{"project":"p","format":1,"name":"{{name}}","asOf":"2026-12-23T10:00:00Z","partial":false,"issues":[{"id":"p-1","title":"Build it","state":"open"}]}""";

    // Not encryption, only something the wrong account cannot undo.
    private static FileSecretStore Secrets(string folder, byte account) => new(
        folder,
        plain => [account, .. plain.Select(b => (byte)(b ^ account))],
        kept => kept.Length > 0 && kept[0] == account ? [.. kept.Skip(1).Select(b => (byte)(b ^ account))] : throw new CryptographicException());

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeServer : HttpMessageHandler
    {
        private (HttpStatusCode Status, string Body, string? Tag) _answer;

        public List<(string Method, string Url, string? Authorization, string Body, string? Tag)> Requests { get; } = [];

        public Exception? Fail { get; set; }

        public void Answer(HttpStatusCode status, string body, string? tag = null) => _answer = (status, body, tag);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((
                request.Method.Method,
                request.RequestUri!.AbsoluteUri,
                request.Headers.Authorization?.ToString(),
                request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken),
                request.Headers.IfNoneMatch.FirstOrDefault()?.ToString()));
            if (Fail is not null)
            {
                throw Fail;
            }

            var response = new HttpResponseMessage(_answer.Status) { Content = new StringContent(_answer.Body) };
            if (_answer.Tag is not null)
            {
                response.Headers.TryAddWithoutValidation("ETag", _answer.Tag);
            }

            return response;
        }
    }
}
