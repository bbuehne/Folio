using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text.Json;
using Folio.Core.Ipc;
using Folio.Core.SessionBridge;
using Folio.Core.Tests.SessionBridge;
using Xunit;
using static Folio.Core.Tests.Ipc.IpcTestSupport;
using Codes = Folio.Core.SessionBridge.SessionBridgeProtocol.ErrorCodes;

namespace Folio.Core.Tests.Ipc;

/// <summary>The <c>inbox</c> capability over the real instance pipe (ADR 0840): negotiation, the session conversation, the
/// endpoint's own validation, routing of answers to their session only, and how a session ends.</summary>
public sealed class InboxProtocolTests : IAsyncLifetime
{
    private static readonly SessionHello Hello = new("s-1", "Folio work", @"C:\src\folio", "test/1");

    private readonly FakeInboxHost _host = new();
    private readonly ConcurrentQueue<Exception> _connectionErrors = new();
    private InstanceIdentity? _identity;
    private InstanceServer? _server;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private InstanceIdentity Identity => _identity!;

    public ValueTask InitializeAsync()
    {
        _identity = NewIdentity();
        _server = StartServer(_identity, new InboxEndpoint(_host));
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await _server!.DisposeAsync();

    private InstanceServer StartServer(InstanceIdentity identity, InboxEndpoint? inbox, DisplayEndpoint? display = null) =>
        InstanceServer.Start(
            identity.PipeName,
            new FakeShell().HandleAsync,
            new InstanceServerOptions
            {
                HandshakeTimeout = TimeSpan.FromSeconds(5),
                ConnectionError = _connectionErrors.Enqueue,
                Inbox = inbox,
                Display = display,
            });

    private Task<InboxClient> ConnectAsync(SessionHello? hello = null) =>
        InboxClient.ConnectAsync(Identity.PipeName, hello ?? Hello, Guard, Guard, Ct);

    private static async Task<SessionMessage> ReceiveAsync(InboxClient client) =>
        await client.ReceiveAsync(Ct).WaitAsync(Guard, Ct) ?? throw new Xunit.Sdk.XunitException("Folio closed the connection.");

    private static string Inbox(string payload) => $$"""{"v":1,"type":"inbox","payload":{{payload}}}""";

    private static async Task<JsonElement> ReceiveInboxPayloadAsync(Stream pipe)
    {
        (string type, JsonElement payload) = (await IpcTestSupport.ReceiveAsync(pipe))!.Value;
        Assert.Equal("inbox", type);
        return payload;
    }

    [Fact]
    public async Task Welcome_AnnouncesInbox_AfterTheOtherCapabilities()
    {
        await using InstanceClient client = await IpcTestSupport.ConnectAsync(Identity);
        Assert.Equal([IpcProtocol.OpenCapability, InboxProtocol.Capability], client.ServerCapabilities);

        InstanceIdentity both = NewIdentity();
        await using InstanceServer server = StartServer(both, new InboxEndpoint(_host), new DisplayEndpoint(new Mcp.FakeDisplay()));
        await using InstanceClient bothClient = await IpcTestSupport.ConnectAsync(both);
        Assert.Equal([IpcProtocol.OpenCapability, DisplayProtocol.Capability, InboxProtocol.Capability], bothClient.ServerCapabilities);
    }

    [Fact]
    public async Task WithoutTheEndpoint_TheClientReportsInboxUnavailable_AndTheTypeIsUnknown()
    {
        InstanceIdentity identity = NewIdentity();
        await using InstanceServer server = StartServer(identity, inbox: null);

        await Assert.ThrowsAsync<InboxUnavailableException>(() => InboxClient.ConnectAsync(identity.PipeName, Hello, Guard, Guard, Ct));

        await using NamedPipeClientStream pipe = await ConnectRawAfterHelloAsync(identity);
        await SendJsonAsync(pipe, Inbox(SessionBridgeCodec.Serialize(Hello)));
        Assert.Equal(IpcProtocol.ErrorCodes.UnknownType, await ReceiveErrorCodeAsync(pipe));
    }

    [Fact]
    public async Task Hello_IsWelcomed_AndTheHostSeesTheSession()
    {
        await using InboxClient client = await ConnectAsync();

        FakeSession session = await _host.NextSessionAsync();
        Assert.Equal(new SessionWelcome(SessionBridgeProtocol.MinVersion), client.Welcome); // a hello without protocol speaks 1
        Assert.Equal(Hello, session.Hello);
    }

    [Fact]
    public async Task Items_ReachTheHost_InOrder()
    {
        await using InboxClient client = await ConnectAsync();
        FakeSession session = await _host.NextSessionAsync();
        var add = new SessionItemAdd("s-1", "q1", InboxItemKind.Question, "Port?", "Body", ["80", "8080"], "8080", "free", InboxPriority.High, false);

        await client.SendAsync(add, Ct);
        await client.SendAsync(new SessionItemUpdate("s-1", "q1", Title: "Which port?"), Ct);
        await client.SendAsync(new SessionItemRemove("s-1", "q1", "assumed"), Ct);
        await client.SendAsync(new SessionAnswerDelivered("q0"), Ct);
        await client.SendAsync(new SessionAnswerFailed("q0", "busy", "s-1"), Ct);

        Assert.Equal("q1", Assert.IsType<SessionItemAdd>(await session.NextMessageAsync()).Id);
        Assert.Equal("Which port?", Assert.IsType<SessionItemUpdate>(await session.NextMessageAsync()).Title);
        Assert.IsType<SessionItemRemove>(await session.NextMessageAsync());
        Assert.IsType<SessionAnswerDelivered>(await session.NextMessageAsync());
        Assert.Equal("busy", Assert.IsType<SessionAnswerFailed>(await session.NextMessageAsync()).Reason);
    }

    [Fact]
    public async Task AMessageForAnotherSession_IsRefused_AndNeverReachesTheHost()
    {
        await using InboxClient client = await ConnectAsync();
        FakeSession session = await _host.NextSessionAsync();

        await client.SendAsync(new SessionItemAdd("s-2", "q1", InboxItemKind.Note, "Spoof", null, [], null, null, InboxPriority.High, false), Ct);
        await client.SendAsync(new SessionAnswerDelivered("q9", "s-2"), Ct);
        await client.SendAsync(new SessionItemAdd("s-1", "q2", InboxItemKind.Note, "Real", null, [], null, null, InboxPriority.Low, false), Ct);

        SessionError first = Assert.IsType<SessionError>(await ReceiveAsync(client));
        SessionError second = Assert.IsType<SessionError>(await ReceiveAsync(client));
        Assert.Equal((Codes.WrongSession, "q1"), (first.Code, first.Id));
        Assert.Equal((Codes.WrongSession, "q9"), (second.Code, second.Id));
        Assert.Equal("q2", Assert.IsType<SessionItemAdd>(await session.NextMessageAsync()).Id);
        Assert.False(session.TryGetMessage(out _));
    }

    [Fact]
    public async Task ASecondHello_IsRefused_AndTheConnectionGoesOn()
    {
        await using InboxClient client = await ConnectAsync();
        FakeSession session = await _host.NextSessionAsync();

        await client.SendAsync(Hello with { Session = "s-2" }, Ct);
        await client.SendAsync(new SessionItemAdd("s-1", "q1", InboxItemKind.Note, "n", null, [], null, null, InboxPriority.Low, false), Ct);

        Assert.Equal(Codes.HelloFirst, Assert.IsType<SessionError>(await ReceiveAsync(client)).Code);
        Assert.IsType<SessionItemAdd>(await session.NextMessageAsync());
        Assert.Single(_host.Hellos);
    }

    [Fact]
    public async Task InvalidPayloads_AreAnsweredWithAnError_AndTheConnectionGoesOn()
    {
        await using NamedPipeClientStream pipe = await ConnectRawAfterHelloAsync(Identity);
        await SendJsonAsync(pipe, Inbox(SessionBridgeCodec.Serialize(Hello)));
        Assert.Equal("welcome", (await ReceiveInboxPayloadAsync(pipe)).GetProperty("type").GetString());
        FakeSession session = await _host.NextSessionAsync();

        await SendJsonAsync(pipe, Inbox("""{"type":"approve","session":"s-1"}"""));
        await SendJsonAsync(pipe, Inbox("""{"type":"item.add","session":"s-1","id":"q1","kind":"note","title":"\u202Eevil"}"""));
        await SendJsonAsync(pipe, Inbox("""{"type":"answer","session":"s-1","id":"q1","text":"self-answer"}"""));
        await SendJsonAsync(pipe, Inbox("\"just a string\""));
        await SendJsonAsync(pipe, Inbox("""{"type":"item.add","session":"s-1","id":"q2","kind":"note","title":"ok"}"""));

        string[] codes = new string[4];
        for (int i = 0; i < codes.Length; i++)
        {
            JsonElement error = await ReceiveInboxPayloadAsync(pipe);
            Assert.Equal("error", error.GetProperty("type").GetString());
            codes[i] = error.GetProperty("code").GetString()!;
        }

        Assert.Equal([Codes.UnknownType, Codes.Invalid, Codes.UnknownType, Codes.Malformed], codes);
        Assert.Equal("q2", Assert.IsType<SessionItemAdd>(await session.NextMessageAsync()).Id);
        Assert.False(session.HasEnded);
    }

    [Fact]
    public async Task AFirstMessageThatIsNotHello_IsRefused_AndTheConnectionEnds()
    {
        await using NamedPipeClientStream pipe = await ConnectRawAfterHelloAsync(Identity);

        await SendJsonAsync(pipe, Inbox("""{"type":"item.add","session":"s-1","id":"q1","kind":"note","title":"t"}"""));

        Assert.Equal(Codes.HelloFirst, (await ReceiveInboxPayloadAsync(pipe)).GetProperty("code").GetString());
        Assert.Null(await IpcTestSupport.ReceiveAsync(pipe));
        Assert.Empty(_host.Hellos);
    }

    [Fact]
    public async Task AProtocol2Hello_IsWelcomedAtVersion2()
    {
        await using InboxClient client = await ConnectAsync(Hello with { Protocol = 2 });

        Assert.Equal(new SessionWelcome(2), client.Welcome);
        Assert.Equal(2, (await _host.NextSessionAsync()).Hello.Protocol);
    }

    [Fact]
    public async Task AnUnsupportedProtocol_IsRefused()
    {
        SessionRefusedException refused = await Assert.ThrowsAsync<SessionRefusedException>(() => ConnectAsync(Hello with { Protocol = SessionBridgeProtocol.Version + 1 }));

        Assert.Equal(Codes.UnsupportedProtocol, refused.Error.Code);
        Assert.Empty(_host.Hellos);
    }

    [Fact]
    public async Task TheHostsRefusal_ReachesTheBridge()
    {
        _host.Refusal = SessionBridgeCodec.Error(Codes.TooManySessions, "full");

        SessionRefusedException refused = await Assert.ThrowsAsync<SessionRefusedException>(() => ConnectAsync());

        Assert.Equal(Codes.TooManySessions, refused.Error.Code);
    }

    [Fact]
    public async Task AnAnswer_GoesToItsSessionOnly()
    {
        await using InboxClient one = await ConnectAsync();
        FakeSession sessionOne = await _host.NextSessionAsync();
        await using InboxClient two = await ConnectAsync(Hello with { Session = "s-2", Name = "Other" });
        FakeSession sessionTwo = await _host.NextSessionAsync();

        // The pipe has no buffer: a send completes when the bridge has read it, as the real bridge always does.
        Task toTwo = sessionTwo.Peer.SendAnswerAsync(new SessionAnswer("s-2", "q1", "for two", []), Ct);
        Task toOne = sessionOne.Peer.SendAnswerAsync(new SessionAnswer("s-1", "q1", null, ["yes"]), Ct);

        // A refused send must fail the test with its own exception, not as a 30 s receive timeout that hides the cause.
        Task<SessionMessage> receiveTwo = ReceiveAsync(two);
        await Task.WhenAny(receiveTwo, toTwo, toOne);
        await Task.WhenAll(new[] { toTwo, toOne }.Where(t => t.IsFaulted));
        Assert.Equal("for two", Assert.IsType<SessionAnswer>(await receiveTwo).Text);
        Assert.Equal(["yes"], Assert.IsType<SessionAnswer>(await ReceiveAsync(one)).Choices);
        await Task.WhenAll(toTwo, toOne).WaitAsync(Guard, Ct);

        // A peer refuses an answer addressed to any other session, so one session's answer can never travel on another's pipe.
        await Assert.ThrowsAsync<ArgumentException>(() => sessionOne.Peer.SendAnswerAsync(new SessionAnswer("s-2", "q1", "cross", []), Ct));
    }

    [Fact]
    public async Task ABridgeThatStopsReading_DoesNotStopFolioFromReadingIt()
    {
        await using InboxClient client = await ConnectAsync();
        FakeSession session = await _host.NextSessionAsync();

        // Three refusals queue up unread while the session keeps sending; the next valid item still arrives.
        for (int i = 0; i < 3; i++)
        {
            await client.SendAsync(new SessionItemAdd("s-2", $"x{i}", InboxItemKind.Note, "n", null, [], null, null, InboxPriority.Low, false), Ct);
        }

        await client.SendAsync(new SessionItemAdd("s-1", "ok", InboxItemKind.Note, "n", null, [], null, null, InboxPriority.Low, false), Ct);

        Assert.Equal("ok", Assert.IsType<SessionItemAdd>(await session.NextMessageAsync()).Id);
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(Codes.WrongSession, Assert.IsType<SessionError>(await ReceiveAsync(client)).Code);
        }
    }

    [Fact]
    public async Task Bye_EndsTheSession_OnceAndAsBye()
    {
        InboxClient client = await ConnectAsync();
        FakeSession session = await _host.NextSessionAsync();

        await client.SendAsync(new SessionBye("s-1"), Ct);

        Assert.Equal(InboxSessionEnd.Bye, await session.Ended);
        await client.DisposeAsync();
        await Assert.ThrowsAsync<IpcConnectionLostException>(() => session.Peer.SendAnswerAsync(new SessionAnswer("s-1", "q1", "late", []), Ct));
        Assert.Equal(1, session.EndCalls);
    }

    [Fact]
    public async Task ClosingThePipe_EndsTheSession_AsConnectionLost()
    {
        InboxClient client = await ConnectAsync();
        FakeSession session = await _host.NextSessionAsync();

        await client.DisposeAsync();

        Assert.Equal(InboxSessionEnd.ConnectionLost, await session.Ended);
    }

    [Fact]
    public async Task FolioShuttingDown_EndsTheSession_AndTheBridgeHearsIt()
    {
        InstanceIdentity identity = NewIdentity();
        InstanceServer server = StartServer(identity, new InboxEndpoint(_host));
        await using InboxClient client = await InboxClient.ConnectAsync(identity.PipeName, Hello, Guard, Guard, Ct);
        FakeSession session = await _host.NextSessionAsync();
        Task<SessionMessage?> receive = client.ReceiveAsync(Ct); // the bridge always listens

        await server.DisposeAsync();

        Assert.Equal(InboxSessionEnd.FolioShuttingDown, await session.Ended);
        IpcRemoteErrorException error = await Assert.ThrowsAsync<IpcRemoteErrorException>(() => receive.WaitAsync(Guard, Ct));
        Assert.Equal(IpcProtocol.ErrorCodes.ShuttingDown, error.Code);
    }

    [Fact]
    public async Task TheSessionConnection_OutlivesTheHandshakeTimeout()
    {
        // The session's own handshake must finish inside the timeout, so it cannot be tiny: under the full suite a whole inbox
        // connect was measured at up to ~0.8 s, which a 300 ms timeout refused now and then (folio-j45).
        InstanceIdentity identity = NewIdentity();
        await using InstanceServer server = InstanceServer.Start(
            identity.PipeName,
            new FakeShell().HandleAsync,
            new InstanceServerOptions { HandshakeTimeout = TimeSpan.FromSeconds(3), Inbox = new InboxEndpoint(_host) });
        await using InboxClient client = await InboxClient.ConnectAsync(identity.PipeName, Hello, Guard, Guard, Ct);
        FakeSession session = await _host.NextSessionAsync();

        // A signal, not a guessed sleep: a silent connection made after the session's has a later handshake deadline, so once
        // the server times it out, the session's deadline has passed as well.
        await using (NamedPipeClientStream silent = await ConnectRawAsync(identity))
        {
            Assert.Equal(IpcProtocol.ErrorCodes.Timeout, await ReceiveErrorCodeAsync(silent));
        }

        await client.SendAsync(new SessionItemAdd("s-1", "late", InboxItemKind.Note, "Still here", null, [], null, null, InboxPriority.Low, false), Ct);

        Assert.Equal("late", Assert.IsType<SessionItemAdd>(await session.NextMessageAsync()).Id);
        Assert.False(session.HasEnded);
    }

    // ---- session.status (protocol 2, folio-ltg.11) --------------------------------------------------------------------------

    private static SessionItemAdd Marker(string id) => new("s-1", id, InboxItemKind.Note, "marker", null, [], null, null, InboxPriority.Low, false);

    [Fact]
    public async Task AStatus_ReachesItsSessionsHost_Coalesced_AndOnlyForThatConnection()
    {
        var time = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        InstanceIdentity identity = NewIdentity();
        await using InstanceServer server = StartServer(identity, new InboxEndpoint(_host, time: time));
        await using InboxClient one = await InboxClient.ConnectAsync(identity.PipeName, Hello with { Protocol = 2 }, Guard, Guard, Ct);
        FakeSession sessionOne = await _host.NextSessionAsync();
        await using InboxClient two = await InboxClient.ConnectAsync(identity.PipeName, Hello with { Session = "s-2", Protocol = 2 }, Guard, Guard, Ct);
        FakeSession sessionTwo = await _host.NextSessionAsync();

        // A flood: the first passes at once, the rest wait for the interval and only the latest is passed on.
        for (int i = 0; i < 50; i++)
        {
            await one.SendAsync(new SessionStatus("s-1", SessionState.Working, "step " + i), Ct);
        }

        await one.SendAsync(Marker("after-flood"), Ct); // read after every status: they have all been handled

        Assert.Equal("step 0", Assert.IsType<SessionStatus>(await sessionOne.NextMessageAsync()).Report);
        Assert.Equal("after-flood", Assert.IsType<SessionItemAdd>(await sessionOne.NextMessageAsync()).Id);
        Assert.False(sessionOne.TryGetMessage(out _));

        time.Advance(SessionBridgeProtocol.StatusMinInterval);
        Assert.Equal("step 49", Assert.IsType<SessionStatus>(await sessionOne.NextMessageAsync()).Report);

        // A status naming another session is refused on this connection and never reaches either host session.
        await one.SendAsync(new SessionStatus("s-2", SessionState.Idle, "spoof"), Ct);
        Assert.Equal(Codes.WrongSession, Assert.IsType<SessionError>(await ReceiveAsync(one)).Code);
        await two.SendAsync(Marker("two") with { Session = "s-2" }, Ct);
        Assert.Equal("two", Assert.IsType<SessionItemAdd>(await sessionTwo.NextMessageAsync()).Id);
        Assert.False(sessionTwo.TryGetMessage(out _));
        Assert.False(sessionOne.TryGetMessage(out _));
    }

    [Fact]
    public async Task AStatus_FromAProtocol1Session_IsRefusedAsUnknown_AndTheConnectionGoesOn()
    {
        await using InboxClient client = await ConnectAsync(); // no protocol: version 1
        FakeSession session = await _host.NextSessionAsync();

        await client.SendAsync(new SessionStatus("s-1", SessionState.Working, "hi"), Ct);
        await client.SendAsync(Marker("still"), Ct);

        Assert.Equal(Codes.UnknownType, Assert.IsType<SessionError>(await ReceiveAsync(client)).Code);
        Assert.Equal("still", Assert.IsType<SessionItemAdd>(await session.NextMessageAsync()).Id);
        Assert.False(session.TryGetMessage(out _));
    }

    // ---- Assumed items and corrections (protocol 2, folio-ltg.14) ------------------------------------------------------------

    [Fact]
    public async Task AnAssumedItem_AndACorrection_TravelOnAProtocol2Connection()
    {
        await using InboxClient client = await ConnectAsync(Hello with { Protocol = 2 });
        FakeSession session = await _host.NextSessionAsync();

        await client.SendAsync(Marker("q1") with { Status = InboxItemStatus.Assumed, Assumption = "Port 8080" }, Ct);
        await client.SendAsync(new SessionItemUpdate("s-1", "q1", Status: InboxItemStatus.Open), Ct);
        SessionItemAdd add = Assert.IsType<SessionItemAdd>(await session.NextMessageAsync());
        Assert.Equal((InboxItemStatus.Assumed, "Port 8080"), (add.Status, add.Assumption));
        Assert.Equal(InboxItemStatus.Open, Assert.IsType<SessionItemUpdate>(await session.NextMessageAsync()).Status);

        // The pipe has no buffer: the write completes once the session reads it.
        Task sent = session.Peer.SendAnswerAsync(new SessionAnswer("s-1", "q1", "Use 9090", [], AsCorrection: true), Ct);
        Assert.True(Assert.IsType<SessionAnswer>(await ReceiveAsync(client)).AsCorrection);
        await sent;
    }

    [Fact]
    public async Task AProtocol1Session_CannotSendAnAssumedItem_AndIsNeverSentACorrection()
    {
        await using InboxClient client = await ConnectAsync(); // no protocol: version 1
        FakeSession session = await _host.NextSessionAsync();

        await client.SendAsync(Marker("q1") with { Status = InboxItemStatus.Assumed }, Ct);
        await client.SendAsync(new SessionItemUpdate("s-1", "q2", Assumption: "a guess"), Ct);
        await client.SendAsync(Marker("still") with { Status = InboxItemStatus.Open }, Ct); // "open" is the default, so it is allowed

        SessionError first = Assert.IsType<SessionError>(await ReceiveAsync(client));
        SessionError second = Assert.IsType<SessionError>(await ReceiveAsync(client));
        Assert.Equal([(Codes.Invalid, "q1"), (Codes.Invalid, "q2")], [(first.Code, first.Id), (second.Code, second.Id)]);
        Assert.Equal("still", Assert.IsType<SessionItemAdd>(await session.NextMessageAsync()).Id);
        Assert.False(session.TryGetMessage(out _));

        await Assert.ThrowsAsync<ArgumentException>(
            () => session.Peer.SendAnswerAsync(new SessionAnswer("s-1", "still", "x", [], AsCorrection: true), Ct));
        Task sent = session.Peer.SendAnswerAsync(new SessionAnswer("s-1", "still", "plain", []), Ct);
        SessionAnswer plain = Assert.IsType<SessionAnswer>(await ReceiveAsync(client));
        Assert.Equal(("plain", false), (plain.Text, plain.AsCorrection));
        await sent;
    }

    [Fact]
    public async Task AWaitingStatus_IsDropped_WhenTheSessionEnds_AndTheEndComesLast()
    {
        var time = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        InstanceIdentity identity = NewIdentity();
        await using InstanceServer server = StartServer(identity, new InboxEndpoint(_host, time: time));
        InboxClient client = await InboxClient.ConnectAsync(identity.PipeName, Hello with { Protocol = 2 }, Guard, Guard, Ct);
        FakeSession session = await _host.NextSessionAsync();

        await client.SendAsync(new SessionStatus("s-1", SessionState.Working), Ct);
        await client.SendAsync(new SessionStatus("s-1", SessionState.Idle), Ct); // waits for the interval
        await client.SendAsync(new SessionBye("s-1"), Ct);

        Assert.Equal(InboxSessionEnd.Bye, await session.Ended);
        time.Advance(SessionBridgeProtocol.StatusMinInterval * 2);
        Assert.Equal(SessionState.Working, Assert.IsType<SessionStatus>(await session.NextMessageAsync()).State);
        Assert.False(session.TryGetMessage(out _));
        await client.DisposeAsync();
    }
}
