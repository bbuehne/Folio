using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Xunit;
using static Folio.Core.Tests.Bridge.BridgeFixtures;

namespace Folio.Core.Tests.Bridge;

public sealed class BridgeEndpointTests : IAsyncLifetime
{
    private readonly RecordingTransport _transport = new();
    private readonly List<BridgeDiagnostic> _diagnostics = [];
    private readonly ManualTimeProvider _time = new();
    private readonly List<BridgeEndpoint> _endpoints = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        foreach (BridgeEndpoint endpoint in _endpoints) await endpoint.DisposeAsync();
    }

    private BridgeEndpoint Create(int chunkChars = (int)ProtocolConstants.ChunkChars, int maxMessageBytes = (int)ProtocolConstants.MaxMessageBytes,
        IReadOnlyDictionary<string, BridgeMessageType>? catalogue = null)
    {
        BridgeEndpoint endpoint = CreateEndpoint(_transport, _diagnostics, _time, chunkChars, maxMessageBytes, catalogue);
        _endpoints.Add(endpoint);
        return endpoint;
    }

    private async Task<BridgeEndpoint> Ready(int chunkChars = (int)ProtocolConstants.ChunkChars, int maxMessageBytes = (int)ProtocolConstants.MaxMessageBytes,
        IReadOnlyDictionary<string, BridgeMessageType>? catalogue = null)
    {
        BridgeEndpoint endpoint = await ReadyEndpointAsync(_transport, _diagnostics, _time, chunkChars, maxMessageBytes, catalogue);
        _endpoints.Add(endpoint);
        return endpoint;
    }

    private bool HasDiagnostic(BridgeDiagnosticLevel level, string text)
    {
        lock (_diagnostics) return _diagnostics.Any(d => d.Level == level && d.Message.Contains(text, StringComparison.Ordinal));
    }

    private static string Response(string correlationId, string type, string payloadJson, string id = "w-50") =>
        $$"""{"v":1,"id":"{{id}}","kind":"response","type":"{{type}}","correlationId":"{{correlationId}}","payload":{{payloadJson}}}""";

    private static string Event(string type, string payloadJson, string id = "w-60") =>
        $$"""{"v":1,"id":"{{id}}","kind":"event","type":"{{type}}","payload":{{payloadJson}}}""";

    // ---- Handshake and version negotiation ----------------------------------------------------

    [Fact]
    public async Task Hello_completes_the_handshake_with_host_version_and_build()
    {
        BridgeEndpoint endpoint = Create();
        HelloPayload? seen = null;
        endpoint.HandshakeCompleted += (_, hello) => seen = hello;
        Assert.False(endpoint.IsReady);

        await endpoint.ReceiveAsync(Source, Hello("w-1"));
        JsonObject response = await _transport.WaitForResponseAsync("w-1");

        Assert.Equal("bridge.hello", (string?)response["type"]);
        Assert.Null(response["error"]);
        Assert.Equal(1, (long)response["payload"]!["protocolVersion"]!);
        Assert.Equal(BuildId, (string?)response["payload"]!["buildId"]);
        Assert.Equal("dark", (string?)response["payload"]!["theme"]!["mode"]);
        await WaitUntilAsync(() => seen is not null);
        Assert.True(endpoint.IsReady);
        Assert.Equal(BuildId, seen!.BuildId);
    }

    [Fact]
    public async Task Hello_with_another_major_version_is_answered_with_version_mismatch()
    {
        BridgeEndpoint endpoint = Create();
        await endpoint.ReceiveAsync(Source, Hello("w-1", protocolVersion: 2));
        JsonObject response = await _transport.WaitForResponseAsync("w-1");

        Assert.Equal("version_mismatch", (string?)response["error"]!["code"]);
        Assert.Equal(1, (long)response["error"]!["details"]!["hostProtocolVersion"]!);
        Assert.False(endpoint.IsReady);
    }

    [Fact]
    public async Task A_page_that_is_gone_ends_requests_at_once_after_its_last_edit_was_handled()
    {
        BridgeEndpoint endpoint = await Ready();
        var order = new List<string>();
        endpoint.OnEvent(BridgeMessages.DocChanged, _ => order.Add("edit"));
        endpoint.PageGone += (_, _) => order.Add("gone");
        Task<DocFlushResult> flush = endpoint.RequestAsync(BridgeMessages.DocFlush, new DocFlushPayload { DocId = "d" }, Ct);

        _ = endpoint.ReceiveAsync(Source, Event("doc.changed",
            """{"docId":"d","baseVersion":1,"version":2,"altVersionId":2,"origin":"user","changes":[{"range":{"startLine":1,"startColumn":1,"endLine":1,"endColumn":1},"text":"x"}]}"""));
        await endpoint.NotePageGoneAsync().WaitAsync(TimeSpan.FromSeconds(10), Ct);

        Assert.Equal(["edit", "gone"], order);
        Assert.False(endpoint.IsReady);
        BridgeException e = await Assert.ThrowsAsync<BridgeException>(() => flush); // not after the request's timeout
        Assert.Equal(ErrorCode.Cancelled, e.Code);

        await endpoint.ReceiveAsync(Source, Hello("w-again")); // a new page starts over
        await _transport.WaitForResponseAsync("w-again");
        await WaitUntilAsync(() => endpoint.IsReady);
    }

    [Fact]
    public async Task A_transfer_the_gone_page_never_finished_does_not_hold_up_what_follows()
    {
        BridgeEndpoint endpoint = await Ready();
        _ = endpoint.ReceiveAsync(Source, """{"v":1,"id":"w-9","kind":"event","type":"doc.changed","transfer":{"transferId":"pt-1","chunks":2,"totalChars":300000}}""");
        await endpoint.NotePageGoneAsync().WaitAsync(TimeSpan.FromSeconds(10), Ct);

        await endpoint.ReceiveAsync(Source, Hello("w-again")).WaitAsync(TimeSpan.FromSeconds(10), Ct);
        await _transport.WaitForResponseAsync("w-again");
    }

    [Fact]
    public async Task Hello_from_another_build_is_accepted_with_a_warning()
    {
        BridgeEndpoint endpoint = Create();
        await endpoint.ReceiveAsync(Source, Hello("w-1", buildId: "stale-cache"));
        JsonObject response = await _transport.WaitForResponseAsync("w-1");

        Assert.Null(response["error"]);
        await WaitUntilAsync(() => endpoint.IsReady);
        Assert.True(HasDiagnostic(BridgeDiagnosticLevel.Warning, "stale-cache"));
    }

    [Fact]
    public async Task Envelope_of_another_major_version_is_answered_with_version_mismatch()
    {
        BridgeEndpoint endpoint = Create();
        await endpoint.ReceiveAsync(Source, """{"v":2,"id":"w-9","kind":"request","type":"bridge.hello","payload":{}}""");
        JsonObject response = await _transport.WaitForResponseAsync("w-9");
        Assert.Equal("version_mismatch", (string?)response["error"]!["code"]);
        Assert.Equal(1, (long)response["v"]!);
    }

    [Fact]
    public async Task Before_the_handshake_requests_are_refused_and_events_dropped()
    {
        var catalogue = WithEcho();
        BridgeEndpoint endpoint = Create(catalogue: catalogue);
        endpoint.HandleRequest(Echo, (p, _) => ValueTask.FromResult(new DocFlushResult { Version = 1, LfSha256 = p.DocId, Length = 0 }));
        int events = 0;
        endpoint.OnEvent(BridgeMessages.ViewReady, _ => events++);

        await endpoint.ReceiveAsync(Source, """{"v":1,"id":"w-2","kind":"request","type":"test.echo","payload":{"docId":"d"}}""");
        await endpoint.ReceiveAsync(Source, Event("view.ready", """{"docId":"d","surface":"editor","seq":1}"""));

        JsonObject response = await _transport.WaitForResponseAsync("w-2");
        Assert.Equal("bad_request", (string?)response["error"]!["code"]);
        Assert.Equal(0, events);
        Assert.True(HasDiagnostic(BridgeDiagnosticLevel.Warning, "before the handshake"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            endpoint.RequestAsync(BridgeMessages.DocFlush, new DocFlushPayload { DocId = "d" }, Ct));
    }

    [Fact]
    public async Task A_new_hello_cancels_requests_in_flight_to_the_old_page()
    {
        BridgeEndpoint endpoint = await Ready();
        Task<DocFlushResult> flush = endpoint.RequestAsync(BridgeMessages.DocFlush, new DocFlushPayload { DocId = "d" }, Ct);
        await _transport.WaitForTypeAsync("doc.flush", "request");

        await endpoint.ReceiveAsync(Source, Hello("w-77"));
        BridgeException error = await Assert.ThrowsAsync<BridgeException>(() => flush);
        Assert.Equal(ErrorCode.Cancelled, error.Code);
        await _transport.WaitForResponseAsync("w-77");
        await WaitUntilAsync(() => endpoint.IsReady);
    }

    // ---- Origin ---------------------------------------------------------------------------------

    [Theory]
    [InlineData("https://app.folio.invalid./editor.html")]
    [InlineData("https://0123456789abcdef.folio-user.invalid/report.html")]
    [InlineData("http://app.folio.invalid/editor.html")]
    [InlineData(null)]
    public async Task Messages_from_other_origins_are_dropped_without_reply(string? source)
    {
        BridgeEndpoint endpoint = Create();
        await endpoint.ReceiveAsync(source, Hello("w-1"));
        Assert.Empty(_transport.Sent);
        Assert.False(endpoint.IsReady);
        Assert.True(HasDiagnostic(BridgeDiagnosticLevel.Security, "unexpected source"));
    }

    // ---- Host requests: correlation, timeout, cancellation, errors ---------------------------

    [Fact]
    public async Task Request_is_correlated_with_its_response()
    {
        BridgeEndpoint endpoint = await Ready();
        Task<DocFlushResult> flush = endpoint.RequestAsync(BridgeMessages.DocFlush, new DocFlushPayload { DocId = "d-1" }, Ct);
        Task<DocApplyEditsResult> apply = endpoint.RequestAsync(BridgeMessages.DocApplyEdits, new DocApplyEditsPayload
        {
            DocId = "d-1", BaseVersion = 2, Edits = [], Reason = ApplyEditsReason.Revert, Highlight = false, KeepScroll = true,
        }, Ct);

        JsonObject flushRequest = await _transport.WaitForTypeAsync("doc.flush", "request");
        JsonObject applyRequest = await _transport.WaitForTypeAsync("doc.applyEdits", "request");
        Assert.Equal("d-1", (string?)flushRequest["payload"]!["docId"]);
        Assert.StartsWith("h-", (string?)flushRequest["id"], StringComparison.Ordinal);

        // Answer out of order.
        await endpoint.ReceiveAsync(Source, Response((string)applyRequest["id"]!, "doc.applyEdits", """{"version":3}""", "w-2"));
        await endpoint.ReceiveAsync(Source, Response((string)flushRequest["id"]!, "doc.flush",
            """{"version":2,"lfSha256":"e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855","length":0}""", "w-3"));

        Assert.Equal(3, (await apply).Version);
        DocFlushResult flushed = await flush;
        Assert.Equal(2, flushed.Version);
        Assert.Equal(0, flushed.Length);
    }

    [Fact]
    public async Task Request_times_out_and_a_late_response_is_dropped()
    {
        BridgeEndpoint endpoint = await Ready();
        Task<DocFlushResult> flush = endpoint.RequestAsync(BridgeMessages.DocFlush, new DocFlushPayload { DocId = "d" }, Ct);
        JsonObject request = await _transport.WaitForTypeAsync("doc.flush", "request");

        _time.Advance(TimeSpan.FromMilliseconds(4999));
        Assert.False(flush.IsCompleted);
        _time.Advance(TimeSpan.FromMilliseconds(1)); // doc.flush timeout is 5 s in the catalogue
        BridgeException error = await Assert.ThrowsAsync<BridgeException>(() => flush);
        Assert.Equal(ErrorCode.Timeout, error.Code);

        await endpoint.ReceiveAsync(Source, Response((string)request["id"]!, "doc.flush",
            """{"version":2,"lfSha256":"e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855","length":0}"""));
        Assert.True(HasDiagnostic(BridgeDiagnosticLevel.Warning, "late or unknown response"));
    }

    [Fact]
    public async Task Request_can_be_cancelled()
    {
        BridgeEndpoint endpoint = await Ready();
        using var cts = new CancellationTokenSource();
        Task<DocGetTextResult> getText = endpoint.RequestAsync(BridgeMessages.DocGetText, new DocGetTextPayload { DocId = "d" }, cts.Token);
        await _transport.WaitForTypeAsync("doc.getText", "request");
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => getText);
        Assert.Equal(0, _time.ActiveTimers);
    }

    [Fact]
    public async Task Conflict_reply_carries_the_current_version()
    {
        BridgeEndpoint endpoint = await Ready();
        Task<DocApplyEditsResult> apply = endpoint.RequestAsync(BridgeMessages.DocApplyEdits, new DocApplyEditsPayload
        {
            DocId = "d", BaseVersion = 2, Edits = [], Reason = ApplyEditsReason.Reload, Highlight = true, KeepScroll = true,
        }, Ct);
        JsonObject request = await _transport.WaitForTypeAsync("doc.applyEdits", "request");
        string conflict = File.ReadAllText(Path.Combine(ContractDir, "valid", "doc.applyEdits.response.conflict.json"))
            .Replace("\"h-6\"", $"\"{(string)request["id"]!}\"", StringComparison.Ordinal);
        await endpoint.ReceiveAsync(Source, conflict);

        BridgeException error = await Assert.ThrowsAsync<BridgeException>(() => apply);
        Assert.Equal(ErrorCode.Conflict, error.Code);
        Assert.True(error.TryGetCurrentVersion(out long current));
        Assert.Equal(4, current);
        Assert.True(error.Retryable);
    }

    [Fact]
    public async Task Response_with_wrong_type_or_invalid_result_fails_the_request()
    {
        BridgeEndpoint endpoint = await Ready();
        Task<DocFlushResult> wrongType = endpoint.RequestAsync(BridgeMessages.DocFlush, new DocFlushPayload { DocId = "a" }, Ct);
        JsonObject r1 = await _transport.WaitForTypeAsync("doc.flush", "request");
        await endpoint.ReceiveAsync(Source, Response((string)r1["id"]!, "doc.getText", """{"version":1,"content":""}"""));
        Assert.Equal(ErrorCode.BadRequest, (await Assert.ThrowsAsync<BridgeException>(() => wrongType)).Code);

        Task<DocFlushResult> invalid = endpoint.RequestAsync(BridgeMessages.DocFlush, new DocFlushPayload { DocId = "b" }, Ct);
        JsonObject r2 = await _transport.WaitForTypeAsync("doc.flush", "request", 2);
        await endpoint.ReceiveAsync(Source, Response((string)r2["id"]!, "doc.flush", """{"version":"x"}"""));
        Assert.Equal(ErrorCode.BadRequest, (await Assert.ThrowsAsync<BridgeException>(() => invalid)).Code);
    }

    [Fact]
    public async Task Direction_is_enforced_for_the_host_api()
    {
        BridgeEndpoint endpoint = await Ready();
        Assert.Throws<ArgumentException>(() => endpoint.OnEvent(BridgeMessages.DocSaved, _ => { }));
        Assert.Throws<ArgumentException>(() => endpoint.OnEvent(BridgeMessages.TransferChunk, _ => { }));
        Assert.Throws<ArgumentException>(() => endpoint.HandleRequest(BridgeMessages.DocFlush, (_, _) => ValueTask.FromResult(new DocFlushResult { Version = 1, LfSha256 = "", Length = 0 })));
        Assert.Throws<ArgumentException>(() => endpoint.HandleRequest(BridgeMessages.BridgeHello, (_, _) => ValueTask.FromResult(HelloResult())));
        await Assert.ThrowsAsync<ArgumentException>(() => endpoint.RequestAsync(BridgeMessages.BridgeHello, new HelloPayload { ProtocolVersion = 1, BuildId = "x", Page = PageKind.Editor }, Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => endpoint.SendEventAsync(BridgeMessages.ViewReady, new ViewReadyPayload { DocId = "d", Surface = Surface.Editor, Seq = 1 }, Ct));
    }

    // ---- Page requests and events --------------------------------------------------------------

    private static readonly BridgeRequestType<DocFlushPayload, DocFlushResult> Echo = new(
        "test.echo", Direction.PageToHost, Milestone.M1, TimeSpan.FromSeconds(5),
        BridgeJsonContext.Default.DocFlushPayload, BridgeJsonContext.Default.DocFlushResult);

    private static Dictionary<string, BridgeMessageType> WithEcho() =>
        new(BridgeMessages.All, StringComparer.Ordinal) { [Echo.Name] = Echo };

    [Fact]
    public async Task Page_request_is_dispatched_to_its_typed_handler()
    {
        BridgeEndpoint endpoint = await Ready(catalogue: WithEcho());
        endpoint.HandleRequest(Echo, (p, _) => ValueTask.FromResult(new DocFlushResult { Version = 9, LfSha256 = p.DocId, Length = 1 }));

        await endpoint.ReceiveAsync(Source, """{"v":1,"id":"w-5","kind":"request","type":"test.echo","payload":{"docId":"abc"}}""");
        JsonObject response = await _transport.WaitForResponseAsync("w-5");
        Assert.Equal("test.echo", (string?)response["type"]);
        Assert.Equal("abc", (string?)response["payload"]!["lfSha256"]);
    }

    [Fact]
    public async Task Handler_exceptions_become_error_responses()
    {
        BridgeEndpoint endpoint = await Ready(catalogue: WithEcho());
        endpoint.HandleRequest(Echo, (p, _) => p.DocId == "missing"
            ? throw new BridgeException(ErrorCode.NotFound, "no such document")
            : throw new InvalidOperationException("boom"));

        await endpoint.ReceiveAsync(Source, """{"v":1,"id":"w-5","kind":"request","type":"test.echo","payload":{"docId":"missing"}}""");
        await endpoint.ReceiveAsync(Source, """{"v":1,"id":"w-6","kind":"request","type":"test.echo","payload":{"docId":"other"}}""");

        Assert.Equal("not_found", (string?)(await _transport.WaitForResponseAsync("w-5"))["error"]!["code"]);
        JsonObject internalError = await _transport.WaitForResponseAsync("w-6");
        Assert.Equal("internal", (string?)internalError["error"]!["code"]);
        Assert.True(HasDiagnostic(BridgeDiagnosticLevel.Error, "boom"));
    }

    [Theory]
    [InlineData("""{"v":1,"id":"w-7","kind":"request","type":"fs.readRelative","payload":{}}""", "unknown_type")]
    [InlineData("""{"v":1,"id":"w-7","kind":"request","type":"doc.flush","payload":{"docId":"d"}}""", "unknown_type")] // host-to-page type
    [InlineData("""{"v":1,"id":"w-7","kind":"request","type":"view.ready","payload":{"docId":"d","surface":"editor","seq":1}}""", "unknown_type")] // an event type
    [InlineData("""{"v":1,"id":"w-7","kind":"request","type":"test.echo","payload":{}}""", "bad_request")]
    [InlineData("""{"v":1,"id":"w-7","kind":"request","type":"test.echo"}""", "bad_request")]
    [InlineData("""{"v":1,"id":"w-7","kind":"request","type":"test.echo","payload":{"docId":"d"},"correlationId":"x"}""", "bad_request")]
    public async Task Bad_page_requests_get_an_error_response(string message, string code)
    {
        BridgeEndpoint endpoint = await Ready(catalogue: WithEcho());
        endpoint.HandleRequest(Echo, (p, _) => ValueTask.FromResult(new DocFlushResult { Version = 1, LfSha256 = p.DocId, Length = 0 }));
        await endpoint.ReceiveAsync(Source, message);
        JsonObject response = await _transport.WaitForResponseAsync("w-7");
        Assert.Equal(code, (string?)response["error"]!["code"]);
    }

    [Fact]
    public async Task Request_without_a_handler_is_unknown_type()
    {
        BridgeEndpoint endpoint = await Ready(catalogue: WithEcho());
        await endpoint.ReceiveAsync(Source, """{"v":1,"id":"w-8","kind":"request","type":"test.echo","payload":{"docId":"d"}}""");
        Assert.Equal("unknown_type", (string?)(await _transport.WaitForResponseAsync("w-8"))["error"]!["code"]);
    }

    [Fact]
    public async Task Unparseable_messages_are_dropped_without_reply()
    {
        BridgeEndpoint endpoint = await Ready();
        int ready = 0;
        endpoint.OnEvent(BridgeMessages.ViewReady, _ => ready++);
        int before = _transport.Sent.Count;
        await endpoint.ReceiveAsync(Source, "not json");
        // Malformed JSON cannot be correlated, so even a request-looking message gets no reply.
        await endpoint.ReceiveAsync(Source, """{"v":1,"id":"w-7","kind":"request","type":"test.echo","payload":{"docId":"d"},"bogus":}""");
        await endpoint.ReceiveAsync(Source, """{"v":1,"id":"w-9","kind":"event","type":"view.ready","payload":{"docId":"d"}}""");
        await endpoint.ReceiveAsync(Source, "[1,2,3]");
        Assert.Equal(before, _transport.Sent.Count);
        Assert.Equal(0, ready);
        Assert.True(HasDiagnostic(BridgeDiagnosticLevel.Warning, "Dropped invalid 'view.ready' event"));
    }

    // JSON.stringify writes a lone surrogate as a \udXXX escape. The page replaces lone
    // surrogates with U+FFFD before sending (ADR 0046), so one arriving here is a protocol violation.
    [Fact]
    public async Task Lone_surrogate_in_an_event_payload_is_dropped_as_invalid()
    {
        BridgeEndpoint endpoint = await Ready();
        int changed = 0;
        endpoint.OnEvent(BridgeMessages.DocChanged, _ => changed++);
        await endpoint.ReceiveAsync(Source, Event("doc.changed",
            """{"docId":"d","baseVersion":1,"version":2,"altVersionId":2,"origin":"user","changes":[{"range":{"startLine":1,"startColumn":1,"endLine":1,"endColumn":1},"text":"a\ud800b"}]}"""));
        Assert.Equal(0, changed);
        Assert.True(HasDiagnostic(BridgeDiagnosticLevel.Warning, "Dropped invalid 'doc.changed' event"));
    }

    [Fact]
    public async Task Lone_surrogate_in_a_request_payload_is_bad_request()
    {
        BridgeEndpoint endpoint = await Ready(catalogue: WithEcho());
        endpoint.HandleRequest(Echo, (p, _) => ValueTask.FromResult(new DocFlushResult { Version = 1, LfSha256 = p.DocId, Length = 0 }));
        await endpoint.ReceiveAsync(Source, """{"v":1,"id":"w-7","kind":"request","type":"test.echo","payload":{"docId":"\udc00"}}""");
        Assert.Equal("bad_request", (string?)(await _transport.WaitForResponseAsync("w-7"))["error"]!["code"]);
    }

    [Fact]
    public async Task Host_strings_with_lone_surrogates_are_sent_as_replacement_characters()
    {
        BridgeEndpoint endpoint = await Ready();
        await endpoint.SendEventAsync(BridgeMessages.ThemeChanged, new ThemeInfo { Mode = ThemeMode.Light, Accent = "a\ud800b", ReducedMotion = false }, Ct);
        JsonObject sent = await _transport.WaitForTypeAsync("theme.changed", "event");
        Assert.Equal("a�b", (string?)sent["payload"]!["accent"]);
    }

    [Fact]
    public async Task Events_are_dispatched_in_order_and_a_failing_handler_does_not_stop_the_loop()
    {
        BridgeEndpoint endpoint = await Ready();
        var seen = new List<long>();
        endpoint.OnEvent(BridgeMessages.ViewReady, p =>
        {
            seen.Add(p.Seq);
            if (p.Seq == 2) throw new InvalidOperationException("handler bug");
        });
        CommandInvokePayload? command = null;
        endpoint.OnEvent(BridgeMessages.CommandInvoke, p => command = p);

        for (int i = 1; i <= 4; i++)
        {
            _ = endpoint.ReceiveAsync(Source, Event("view.ready", $$"""{"docId":"d","surface":"editor","seq":{{i}}}""", $"w-{i + 10}"));
        }

        await endpoint.ReceiveAsync(Source, File.ReadAllText(Path.Combine(ContractDir, "valid", "command.invoke.event.json")));
        Assert.Equal([1, 2, 3, 4], seen);
        Assert.Equal("view.setMode", command!.CommandId);
        Assert.Equal("split", command.Args!["mode"]);
        Assert.True(HasDiagnostic(BridgeDiagnosticLevel.Error, "handler bug"));
    }

    [Fact]
    public async Task Doc_changed_maps_to_document_edits()
    {
        BridgeEndpoint endpoint = await Ready();
        DocChangedPayload? changed = null;
        endpoint.OnEvent(BridgeMessages.DocChanged, p => changed = p);
        await endpoint.ReceiveAsync(Source, File.ReadAllText(Path.Combine(ContractDir, "valid", "doc.changed.event.json")));

        Assert.NotNull(changed);
        IReadOnlyList<Folio.Core.Documents.TextEdit> edits = BridgeTextEdits.ToDocumentEdits(changed.Changes);
        Assert.Equal(new Folio.Core.Documents.TextEdit(3, 10, 3, 10, "\U0001F44D"), edits[0]);
        Assert.Equal(new Folio.Core.Documents.TextEdit(4, 1, 5, 1, "replaced\r\nlines\n"), edits[1]);
        Assert.Equal(ChangeOrigin.User, changed.Origin);
    }

    // ---- Size limit and chunking -------------------------------------------------------------

    private const int SmallChunk = 16;
    private const int SmallMax = 1200;

    [Fact]
    public async Task Oversized_unchunked_message_is_refused_with_too_large()
    {
        BridgeEndpoint endpoint = await Ready(catalogue: WithEcho(), chunkChars: SmallChunk, maxMessageBytes: SmallMax);
        endpoint.HandleRequest(Echo, (p, _) => ValueTask.FromResult(new DocFlushResult { Version = 1, LfSha256 = p.DocId, Length = 0 }));
        string big = new('x', SmallMax);
        await endpoint.ReceiveAsync(Source, $$$"""{"v":1,"id":"w-40","kind":"request","type":"test.echo","payload":{"docId":"{{{big}}}"}}""");
        Assert.Equal("too_large", (string?)(await _transport.WaitForResponseAsync("w-40"))["error"]!["code"]);

        int seq = 0;
        endpoint.OnEvent(BridgeMessages.ViewReady, p => seq = (int)p.Seq);
        await endpoint.ReceiveAsync(Source, Event("view.ready", $$"""{"docId":"{{big}}","surface":"editor","seq":1}"""));
        Assert.Equal(0, seq);
        Assert.True(HasDiagnostic(BridgeDiagnosticLevel.Warning, "exceeds"));
    }

    [Fact]
    public async Task Default_limit_is_one_MiB_of_UTF8()
    {
        BridgeEndpoint endpoint = await Ready();
        string payload = new('é', 600_000); // 600 000 UTF-16 units but 1 200 000 UTF-8 bytes
        await endpoint.ReceiveAsync(Source, Event("log.write", $$"""{"level":"info","message":"{{payload}}"}"""));
        Assert.True(HasDiagnostic(BridgeDiagnosticLevel.Warning, "exceeds 1048576 bytes"));
    }

    [Fact]
    public async Task Large_host_request_is_sent_as_a_carrier_plus_chunks_and_reassembles()
    {
        BridgeEndpoint endpoint = await Ready(chunkChars: SmallChunk, maxMessageBytes: SmallMax);
        string content = string.Concat(Enumerable.Repeat("line \U0001F600 \"q\" \\ é\r\n", 80));
        var payload = new DocOpenPayload
        {
            DocId = "d", DisplayName = "big.md", LanguageId = "markdown", NewLineEol = EolKind.Crlf,
            Content = content, Version = 1, ReadOnly = false,
        };
        Task<DocOpenResult> open = endpoint.RequestAsync(BridgeMessages.DocOpen, payload, Ct);
        JsonObject carrier = await _transport.WaitForTypeAsync("doc.open", "request");
        Assert.Null(carrier["payload"]);
        long chunkCount = (long)carrier["transfer"]!["chunkCount"]!;
        await _transport.WaitForAsync(m => (string?)m["type"] == "transfer.chunk", (int)chunkCount);

        Assert.All(_transport.Sent, s => Assert.True(Encoding.UTF8.GetByteCount(s) <= SmallMax));
        var assembler = new TransferAssembler(SmallChunk, 1 << 20, 1);
        Assert.Null(assembler.Begin(JsonSerializer.Deserialize(carrier["transfer"]!.ToJsonString(), BridgeJsonContext.Default.TransferRef)!));
        TransferUpdate? last = null;
        foreach (JsonObject chunk in _transport.SentObjects.Where(m => (string?)m["type"] == "transfer.chunk"))
        {
            last = assembler.Add(JsonSerializer.Deserialize(chunk["payload"]!.ToJsonString(), BridgeJsonContext.Default.TransferChunk)!);
        }

        Assert.Equal(TransferStatus.Completed, last!.Status);
        DocOpenPayload received = JsonSerializer.Deserialize(last.PayloadJson!, BridgeJsonContext.Default.DocOpenPayload)!;
        Assert.Equal(content, received.Content);

        await endpoint.ReceiveAsync(Source, Response((string)carrier["id"]!, "doc.open", """{"version":1}"""));
        Assert.Equal(1, (await open).Version);
    }

    /// <summary>Builds page-side frames for a chunked message, as the page's client would.</summary>
    internal static List<string> ChunkedFrames(string envelopeHead, string payloadJson, int chunkChars, string transferId = "wt-1", int firstId = 100)
    {
        (TransferRef reference, IReadOnlyList<TransferChunk> chunks) = TransferSplitter.Split(payloadJson, transferId, chunkChars);
        var frames = new List<string>
        {
            envelopeHead + ",\"transfer\":" + JsonSerializer.Serialize(reference, BridgeJsonContext.Default.TransferRef) + "}",
        };
        frames.AddRange(chunks.Select((c, i) => Event("transfer.chunk", JsonSerializer.Serialize(c, BridgeJsonContext.Default.TransferChunk), $"w-{firstId + i}")));
        return frames;
    }

    [Fact]
    public async Task Chunked_page_event_is_reassembled_and_later_messages_wait_for_it()
    {
        BridgeEndpoint endpoint = await Ready(chunkChars: SmallChunk, maxMessageBytes: SmallMax);
        var order = new List<string>();
        endpoint.OnEvent(BridgeMessages.DocChanged, p => order.Add($"changed:{p.Changes[0].Text.Length}"));
        endpoint.OnEvent(BridgeMessages.ViewReady, p => order.Add($"ready:{p.Seq}"));

        string pasted = string.Concat(Enumerable.Repeat("pasted \U0001F680 text\r\n", 120));
        string payloadJson = JsonSerializer.Serialize(new DocChangedPayload
        {
            DocId = "d", BaseVersion = 1, Version = 2, AltVersionId = 2, Origin = ChangeOrigin.User,
            Changes = [new Folio.Core.Bridge.Protocol.TextEdit { Range = new TextRange { StartLine = 1, StartColumn = 1, EndLine = 1, EndColumn = 1 }, Text = pasted }],
        }, BridgeJsonContext.Default.DocChangedPayload);
        List<string> frames = ChunkedFrames("""{"v":1,"id":"w-90","kind":"event","type":"doc.changed" """.TrimEnd(), payloadJson, SmallChunk);

        await endpoint.ReceiveAsync(Source, frames[0]); // carrier
        await endpoint.ReceiveAsync(Source, Event("view.ready", """{"docId":"d","surface":"editor","seq":7}""", "w-91"));
        Assert.Empty(order); // view.ready waits behind the incomplete transfer

        foreach (string frame in frames.Skip(1).Reverse()) await endpoint.ReceiveAsync(Source, frame); // reordered chunks
        Assert.Equal([$"changed:{pasted.Length}", "ready:7"], order);
    }

    [Fact]
    public async Task Chunked_page_response_completes_the_request()
    {
        BridgeEndpoint endpoint = await Ready(chunkChars: SmallChunk, maxMessageBytes: SmallMax);
        Task<DocGetTextResult> getText = endpoint.RequestAsync(BridgeMessages.DocGetText, new DocGetTextPayload { DocId = "d" }, Ct);
        JsonObject request = await _transport.WaitForTypeAsync("doc.getText", "request");

        string text = string.Concat(Enumerable.Repeat("résumé \U0001F600\n", 200));
        string payloadJson = JsonSerializer.Serialize(new DocGetTextResult { Version = 5, Content = text }, BridgeJsonContext.Default.DocGetTextResult);
        string head = $$"""{"v":1,"id":"w-95","kind":"response","type":"doc.getText","correlationId":"{{(string)request["id"]!}}" """.TrimEnd();
        foreach (string frame in ChunkedFrames(head, payloadJson, SmallChunk)) await endpoint.ReceiveAsync(Source, frame);

        DocGetTextResult result = await getText;
        Assert.Equal(text, result.Content);
        Assert.Equal(5, result.Version);
    }

    [Fact]
    public async Task Corrupted_chunked_response_fails_the_request()
    {
        BridgeEndpoint endpoint = await Ready(chunkChars: SmallChunk, maxMessageBytes: SmallMax);
        Task<DocGetTextResult> getText = endpoint.RequestAsync(BridgeMessages.DocGetText, new DocGetTextPayload { DocId = "d" }, Ct);
        JsonObject request = await _transport.WaitForTypeAsync("doc.getText", "request");

        string payloadJson = JsonSerializer.Serialize(new DocGetTextResult { Version = 5, Content = new string('a', 300) }, BridgeJsonContext.Default.DocGetTextResult);
        string head = $$"""{"v":1,"id":"w-95","kind":"response","type":"doc.getText","correlationId":"{{(string)request["id"]!}}" """.TrimEnd();
        List<string> frames = ChunkedFrames(head, payloadJson, SmallChunk);
        frames[5] = frames[5].Replace("aaaa", "aaab", StringComparison.Ordinal);
        foreach (string frame in frames) await endpoint.ReceiveAsync(Source, frame);

        BridgeException error = await Assert.ThrowsAsync<BridgeException>(() => getText);
        Assert.Equal(ErrorCode.BadRequest, error.Code);
        Assert.Contains("SHA-256", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{\"version\":5,\"content\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"", "Reassembled payload is not JSON")] // truncated
    [InlineData("{\"version\":5,\"content\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"} {}", "Reassembled payload is not JSON")] // two values
    [InlineData("[\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"]", "payload must be a JSON object")]
    public async Task A_chunked_response_that_is_not_one_JSON_object_fails_the_request(string payloadJson, string expected)
    {
        // folio-8gx.10: the reassembled bytes are checked without JsonDocument; the outcomes are those of the old path.
        BridgeEndpoint endpoint = await Ready(chunkChars: SmallChunk, maxMessageBytes: SmallMax);
        Task<DocGetTextResult> getText = endpoint.RequestAsync(BridgeMessages.DocGetText, new DocGetTextPayload { DocId = "d" }, Ct);
        JsonObject request = await _transport.WaitForTypeAsync("doc.getText", "request");
        string head = $$"""{"v":1,"id":"w-95","kind":"response","type":"doc.getText","correlationId":"{{(string)request["id"]!}}" """.TrimEnd();
        foreach (string frame in ChunkedFrames(head, payloadJson, SmallChunk)) await endpoint.ReceiveAsync(Source, frame);

        BridgeException error = await Assert.ThrowsAsync<BridgeException>(() => getText);
        Assert.Equal(ErrorCode.BadRequest, error.Code);
        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_chunked_response_with_a_long_escaped_text_reads_back_exactly()
    {
        // Long enough for the long-string reader at the default chunk size, with every escape JSON.stringify writes.
        BridgeEndpoint endpoint = await Ready();
        Task<DocGetTextResult> getText = endpoint.RequestAsync(BridgeMessages.DocGetText, new DocGetTextPayload { DocId = "d" }, Ct);
        JsonObject request = await _transport.WaitForTypeAsync("doc.getText", "request");
        string text = BridgeReceiveMemoryTests.Repeat(BridgeReceiveMemoryTests.Pattern, 3_000_000);
        string payloadJson = PayloadJson.Serialize(new DocGetTextResult { Version = 5, Content = text }, BridgeJsonContext.Default.DocGetTextResult);
        string head = $$"""{"v":1,"id":"w-95","kind":"response","type":"doc.getText","correlationId":"{{(string)request["id"]!}}" """.TrimEnd();
        foreach (string frame in ChunkedFrames(head, payloadJson, (int)ProtocolConstants.ChunkChars)) await endpoint.ReceiveAsync(Source, frame);

        DocGetTextResult result = await getText;
        Assert.True(string.Equals(text, result.Content, StringComparison.Ordinal), "content differs");
    }

    [Fact]
    public async Task Chunked_page_request_with_a_missing_chunk_times_out_and_unblocks_the_queue()
    {
        BridgeEndpoint endpoint = await Ready(catalogue: WithEcho(), chunkChars: SmallChunk, maxMessageBytes: SmallMax);
        endpoint.HandleRequest(Echo, (p, _) => ValueTask.FromResult(new DocFlushResult { Version = 1, LfSha256 = p.DocId, Length = 0 }));
        int ready = 0;
        endpoint.OnEvent(BridgeMessages.ViewReady, _ => ready++);

        string payloadJson = JsonSerializer.Serialize(new DocFlushPayload { DocId = new string('z', 200) }, BridgeJsonContext.Default.DocFlushPayload);
        List<string> frames = ChunkedFrames("""{"v":1,"id":"w-70","kind":"request","type":"test.echo" """.TrimEnd(), payloadJson, SmallChunk);
        frames.RemoveAt(3); // lose one chunk
        foreach (string frame in frames) await endpoint.ReceiveAsync(Source, frame);
        await endpoint.ReceiveAsync(Source, Event("view.ready", """{"docId":"d","surface":"editor","seq":1}"""));
        Assert.Equal(0, ready);

        _time.Advance(TimeSpan.FromMilliseconds(ProtocolConstants.TransferIdleTimeoutMs));
        JsonObject response = await _transport.WaitForResponseAsync("w-70");
        Assert.Equal("timeout", (string?)response["error"]!["code"]);
        await WaitUntilAsync(() => ready == 1);
    }

    [Fact]
    public async Task Chunked_page_request_is_answered_and_large_result_is_chunked_back()
    {
        BridgeEndpoint endpoint = await Ready(catalogue: WithEcho(), chunkChars: SmallChunk, maxMessageBytes: SmallMax);
        endpoint.HandleRequest(Echo, (p, _) => ValueTask.FromResult(new DocFlushResult { Version = 1, LfSha256 = p.DocId, Length = p.DocId.Length }));

        string docId = new('q', 2000);
        string payloadJson = JsonSerializer.Serialize(new DocFlushPayload { DocId = docId }, BridgeJsonContext.Default.DocFlushPayload);
        foreach (string frame in ChunkedFrames("""{"v":1,"id":"w-71","kind":"request","type":"test.echo" """.TrimEnd(), payloadJson, SmallChunk))
        {
            await endpoint.ReceiveAsync(Source, frame);
        }

        JsonObject carrier = await _transport.WaitForResponseAsync("w-71");
        Assert.NotNull(carrier["transfer"]);
        Assert.Null(carrier["payload"]);
    }

    [Fact]
    public async Task Chunks_of_unknown_transfers_are_dropped()
    {
        BridgeEndpoint endpoint = await Ready();
        await endpoint.ReceiveAsync(Source, File.ReadAllText(Path.Combine(ContractDir, "valid", "transfer.chunk.event.json")));
        Assert.True(HasDiagnostic(BridgeDiagnosticLevel.Warning, "unknown or closed transfer"));
    }

    [Fact]
    public async Task Disposal_cancels_pending_requests()
    {
        BridgeEndpoint endpoint = await Ready();
        Task<DocFlushResult> flush = endpoint.RequestAsync(BridgeMessages.DocFlush, new DocFlushPayload { DocId = "d" }, Ct);
        await _transport.WaitForTypeAsync("doc.flush", "request");
        await endpoint.DisposeAsync();

        Assert.Equal(ErrorCode.Cancelled, (await Assert.ThrowsAsync<BridgeException>(() => flush)).Code);
        Assert.False(endpoint.IsReady);
        await endpoint.ReceiveAsync(Source, Hello()); // ignored, does not throw
        await Assert.ThrowsAsync<ObjectDisposedException>(() => endpoint.RequestAsync(BridgeMessages.DocFlush, new DocFlushPayload { DocId = "d" }, Ct));
    }

    [Fact]
    public async Task Host_events_are_serialized_with_the_catalogue_names()
    {
        BridgeEndpoint endpoint = await Ready();
        await endpoint.SendEventAsync(BridgeMessages.ThemeChanged, new ThemeInfo { Mode = ThemeMode.HighContrast, Accent = "#fff", ReducedMotion = true }, Ct);
        JsonObject theme = await _transport.WaitForTypeAsync("theme.changed", "event");
        Assert.Equal("highContrast", (string?)theme["payload"]!["mode"]);
        Assert.Null(theme["correlationId"]);
        Assert.Throws<ArgumentException>(() => { _ = endpoint.SendEventAsync(BridgeMessages.TransferChunk, new TransferChunk { TransferId = "x", Index = 0, Data = "x" }, Ct); });
    }
}
