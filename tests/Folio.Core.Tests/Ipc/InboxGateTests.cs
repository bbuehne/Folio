using System.Collections.Concurrent;
using Folio.Core.Ipc;
using Folio.Core.SessionBridge;
using Folio.Core.Tests.SessionBridge;
using Microsoft.Extensions.Time.Testing;
using Xunit;
using static Folio.Core.Tests.Ipc.IpcTestSupport;
using Codes = Folio.Core.SessionBridge.SessionBridgeProtocol.ErrorCodes;

namespace Folio.Core.Tests.Ipc;

/// <summary>
/// The connector switch at the real instance pipe (folio-ltg.3, ADR 0844) and its amendment (owner answer q52, folio-ltg.13): while
/// <see cref="InboxGate"/> is off a session's hello <b>waits</b> while Folio asks the person, and a protocol 2 session is told so
/// (<c>waiting</c>); Allow this session admits only that connection, Always allow (the gate opening) admits every waiting one, Deny
/// and two minutes without an answer refuse it with <c>connectorOff</c>; the Inbox sees nothing until it is admitted. An undecided
/// gate holds the hello instead of guessing; switching off ends the live sessions, each told why. The pipe's own checks are not
/// touched. The time limit runs on a fake clock.
/// </summary>
public sealed class InboxGateTests
{
    private static readonly SessionHello Hello = new("s-1", "Folio work", @"C:\src\folio", "test/1");
    private static readonly SessionHello Hello2 = Hello with { Protocol = 2 };

    private readonly FakeInboxHost _host = new();
    private readonly ConcurrentQueue<Exception> _connectionErrors = new();
    private readonly FakeTimeProvider _time = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private InstanceServer Start(InstanceIdentity identity, InboxGate gate) =>
        InstanceServer.Start(
            identity.PipeName,
            new FakeShell().HandleAsync,
            new InstanceServerOptions
            {
                HandshakeTimeout = TimeSpan.FromSeconds(5),
                ConnectionError = _connectionErrors.Enqueue,
                Inbox = new InboxEndpoint(_host, gate),
            });

    private static Task<InboxClient> Connect(InstanceIdentity identity, SessionHello hello, ConcurrentQueue<SessionWaiting>? heard = null) =>
        InboxClient.ConnectAsync(
            identity.PipeName,
            hello,
            Guard,
            Guard,
            (waiting, _) =>
            {
                heard?.Enqueue(waiting);
                return Task.CompletedTask;
            },
            Ct);

    /// <summary>Waits until the gate holds <paramref name="count"/> hellos, and returns them.</summary>
    private static async Task<IReadOnlyList<InboxConnectRequest>> WaitingAsync(InboxGate gate, int count)
    {
        var reached = new TaskCompletionSource<IReadOnlyList<InboxConnectRequest>>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Check(object? sender, EventArgs e)
        {
            IReadOnlyList<InboxConnectRequest> waiting = gate.Waiting;
            if (waiting.Count == count)
            {
                reached.TrySetResult(waiting);
            }
        }

        gate.WaitingChanged += Check;
        try
        {
            Check(null, EventArgs.Empty);
            return await reached.Task.WaitAsync(Guard, Ct);
        }
        finally
        {
            gate.WaitingChanged -= Check;
        }
    }

    // ---- At the pipe -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Off_HoldsTheHello_TellsAProtocol2SessionItWaits_AndTheInboxDoesNotSeeIt()
    {
        InstanceIdentity identity = NewIdentity();
        var gate = new InboxGate(isOpen: false, _time);
        await using InstanceServer server = Start(identity, gate);
        var heard = new ConcurrentQueue<SessionWaiting>();

        Task<InboxClient> connecting = Connect(identity, Hello2, heard);
        InboxConnectRequest request = Assert.Single(await WaitingAsync(gate, 1));

        Assert.Equal(("s-1", "Folio work", @"C:\src\folio", "test/1"), (request.Session, request.Name, request.Cwd, request.Client));
        Assert.Equal(request.AskedAt + TimeSpan.FromMinutes(2), request.ExpiresAt);
        Assert.False(connecting.IsCompleted); // neither welcomed nor refused
        Assert.Empty(_host.Hellos);

        Assert.True(gate.Deny(request.Id));
        SessionRefusedException refused = await Assert.ThrowsAsync<SessionRefusedException>(() => connecting.WaitAsync(Guard, Ct));
        Assert.Equal(Codes.ConnectorOff, refused.Error.Code);
        Assert.Equal(InboxEndpoint.DeniedMessage, refused.Error.Message);
        Assert.Equal(new SessionWaiting(SessionBridgeProtocol.WaitReasons.Permission, InboxEndpoint.WaitingMessage), Assert.Single(heard));
        Assert.Empty(_host.Hellos);
        Assert.Empty(gate.Waiting);
        Assert.Empty(_connectionErrors);
    }

    [Fact]
    public async Task AProtocol1Session_WaitsToo_ButIsNeverSentWaiting()
    {
        InstanceIdentity identity = NewIdentity();
        var gate = new InboxGate(isOpen: false, _time);
        await using InstanceServer server = Start(identity, gate);
        var heard = new ConcurrentQueue<SessionWaiting>();

        Task<InboxClient> connecting = Connect(identity, Hello, heard);
        InboxConnectRequest request = Assert.Single(await WaitingAsync(gate, 1));
        Assert.True(gate.AllowOnce(request.Id));

        await using InboxClient client = await connecting.WaitAsync(Guard, Ct);
        Assert.Equal(new SessionWelcome(1), client.Welcome);
        Assert.Empty(heard); // a version 1 session cannot read 'waiting'
    }

    [Fact]
    public async Task AllowThisSession_AdmitsOnlyThatConnection_AndTheSettingStaysOff()
    {
        InstanceIdentity identity = NewIdentity();
        var gate = new InboxGate(isOpen: false, _time);
        await using InstanceServer server = Start(identity, gate);

        Task<InboxClient> connecting = Connect(identity, Hello2);
        InboxConnectRequest request = Assert.Single(await WaitingAsync(gate, 1));
        Assert.True(gate.AllowOnce(request.Id));

        await using InboxClient client = await connecting.WaitAsync(Guard, Ct);
        Assert.Equal(new SessionWelcome(2), client.Welcome);
        Assert.Equal(Hello2, (await _host.NextSessionAsync()).Hello);
        Assert.False(gate.IsOpen);
        Assert.False(gate.AllowOnce(request.Id)); // answered already

        // The next session asks again.
        Task<InboxClient> next = Connect(identity, Hello2 with { Session = "s-2" });
        Assert.Equal("s-2", Assert.Single(await WaitingAsync(gate, 1)).Session);
        gate.Set(true);
        await using InboxClient second = await next.WaitAsync(Guard, Ct);
    }

    [Fact]
    public async Task AlwaysAllow_OpeningTheGate_AdmitsEveryWaitingSession()
    {
        InstanceIdentity identity = NewIdentity();
        var gate = new InboxGate(isOpen: false, _time);
        await using InstanceServer server = Start(identity, gate);

        Task<InboxClient> first = Connect(identity, Hello2);
        await WaitingAsync(gate, 1);
        Task<InboxClient> second = Connect(identity, Hello2 with { Session = "s-2", Name = "Other" });
        IReadOnlyList<InboxConnectRequest> queue = await WaitingAsync(gate, 2);
        Assert.Equal(new[] { "s-1", "s-2" }, queue.Select(r => r.Session)); // one at a time, in arrival order

        gate.Set(true);

        await using InboxClient a = await first.WaitAsync(Guard, Ct);
        await using InboxClient b = await second.WaitAsync(Guard, Ct);
        Assert.Empty(gate.Waiting);
        Assert.Equal(2, _host.Hellos.Count);
    }

    [Fact]
    public async Task NoAnswerWithinTwoMinutes_RefusesAsNotAnswered_AndThePromptGoes()
    {
        InstanceIdentity identity = NewIdentity();
        var gate = new InboxGate(isOpen: false, _time);
        await using InstanceServer server = Start(identity, gate);

        Task<InboxClient> connecting = Connect(identity, Hello2);
        await WaitingAsync(gate, 1);
        _time.Advance(TimeSpan.FromMinutes(2) - TimeSpan.FromSeconds(1));
        Assert.Single(gate.Waiting);
        _time.Advance(TimeSpan.FromSeconds(1));

        SessionRefusedException refused = await Assert.ThrowsAsync<SessionRefusedException>(() => connecting.WaitAsync(Guard, Ct));
        Assert.Equal(Codes.ConnectorOff, refused.Error.Code);
        Assert.Equal(InboxEndpoint.NotAnsweredMessage, refused.Error.Message);
        Assert.StartsWith("Not answered", refused.Error.Message, StringComparison.Ordinal);
        Assert.Empty(gate.Waiting);
        Assert.Empty(_host.Hellos);
    }

    [Fact]
    public async Task ASessionThatGoesAway_WhileItWaits_LeavesTheQueue()
    {
        InstanceIdentity identity = NewIdentity();
        var gate = new InboxGate(isOpen: false, _time);
        await using InstanceServer server = Start(identity, gate);

        using var gone = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        Task<InboxClient> connecting = InboxClient.ConnectAsync(identity.PipeName, Hello2, Guard, Guard, null, gone.Token);
        await WaitingAsync(gate, 1);

        await gone.CancelAsync(); // the client gives up: its pipe closes
        await Assert.ThrowsAnyAsync<Exception>(() => connecting.WaitAsync(Guard, Ct));

        await WaitingAsync(gate, 0);
        Assert.Empty(_host.Hellos);
    }

    [Fact]
    public async Task On_AcceptsTheSession()
    {
        InstanceIdentity identity = NewIdentity();
        await using InstanceServer server = Start(identity, new InboxGate(isOpen: true));

        await using InboxClient client = await InboxClient.ConnectAsync(identity.PipeName, Hello, Guard, Guard, Ct);

        Assert.Equal(Hello, (await _host.NextSessionAsync()).Hello);
    }

    [Fact]
    public async Task AnUndecidedGate_HoldsTheHello_UntilTheSettingIsKnown()
    {
        InstanceIdentity identity = NewIdentity();
        var gate = new InboxGate();
        await using InstanceServer server = Start(identity, gate);

        Task<InboxClient> connecting = InboxClient.ConnectAsync(identity.PipeName, Hello, Guard, Guard, Ct);
        await Task.Delay(TimeSpan.FromMilliseconds(300), Ct);
        Assert.False(connecting.IsCompleted); // neither welcomed nor refused on a guess
        Assert.Empty(_host.Hellos);
        Assert.Empty(gate.Waiting); // nor asked about: the setting may be on

        gate.Set(true);
        await using InboxClient client = await connecting.WaitAsync(Guard, Ct);
        Assert.Equal(Hello, (await _host.NextSessionAsync()).Hello);
    }

    [Fact]
    public async Task AnUndecidedGate_ThatTurnsOutOff_Asks()
    {
        InstanceIdentity identity = NewIdentity();
        var gate = new InboxGate(_time);
        await using InstanceServer server = Start(identity, gate);

        Task<InboxClient> connecting = Connect(identity, Hello2);
        gate.Set(false);
        InboxConnectRequest request = Assert.Single(await WaitingAsync(gate, 1));
        gate.Deny(request.Id);

        SessionRefusedException refused = await Assert.ThrowsAsync<SessionRefusedException>(() => connecting.WaitAsync(Guard, Ct));
        Assert.Equal(Codes.ConnectorOff, refused.Error.Code);
    }

    [Fact]
    public async Task SwitchingOff_TellsEveryLiveSession_AndEndsIt()
    {
        InstanceIdentity identity = NewIdentity();
        var gate = new InboxGate(isOpen: true, _time);
        await using InstanceServer server = Start(identity, gate);
        await using InboxClient first = await InboxClient.ConnectAsync(identity.PipeName, Hello, Guard, Guard, Ct);
        await using InboxClient second = await InboxClient.ConnectAsync(identity.PipeName, Hello with { Session = "s-2" }, Guard, Guard, Ct);
        FakeSession a = await _host.NextSessionAsync();
        FakeSession b = await _host.NextSessionAsync();

        gate.Set(false);

        // Each session is read on its own, as each real bridge reads its own connection (folio-g8s). Reading them one after the
        // other made the second wait for the first's close (the server lingers 2 s for a client that has not hung up), while the
        // second's error may wait only 5 s for its reader (ADR 0840 decision 3): on a loaded CI runner it was dropped.
        await Task.WhenAll(ReadConnectorOffThenEndAsync(first), ReadConnectorOffThenEndAsync(second));

        Assert.Equal(InboxSessionEnd.SwitchedOff, await a.Ended);
        Assert.Equal(InboxSessionEnd.SwitchedOff, await b.Ended);
        Assert.Equal(1, a.EndCalls);

        // A new hello now waits for the person; on again, the same session comes back.
        Task<InboxClient> again = Connect(identity, Hello2);
        await WaitingAsync(gate, 1);
        gate.Set(true);
        await using InboxClient back = await again.WaitAsync(Guard, Ct);
        Assert.Equal(Hello2, (await _host.NextSessionAsync()).Hello);
    }

    [Fact]
    public async Task SwitchingOff_ClosesEachConnectionOnlyAfterItsSessionTookTheError_EvenWhenItsBridgeReadsLate()
    {
        // The pipe has no buffer: a write that is still waiting for its reader when the server closes the pipe is lost, and the
        // reader sees the end of the pipe. So the server must close only after the error was taken. These bridges start reading
        // well after the switch-off (but within the 5 s a write may wait, ADR 0840), when a close that did not wait would be done.
        InstanceIdentity identity = NewIdentity();
        var gate = new InboxGate(isOpen: true, _time);
        await using InstanceServer server = Start(identity, gate);
        var clients = new List<InboxClient>();
        try
        {
            for (int i = 0; i < 3; i++)
            {
                clients.Add(await InboxClient.ConnectAsync(identity.PipeName, Hello with { Session = "s-" + i }, Guard, Guard, Ct));
            }

            var sessions = new List<FakeSession>();
            for (int i = 0; i < clients.Count; i++)
            {
                sessions.Add(await _host.NextSessionAsync());
            }

            gate.Set(false);
            await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);

            await Task.WhenAll(clients.Select(ReadConnectorOffThenEndAsync));
            foreach (FakeSession session in sessions)
            {
                Assert.Equal(InboxSessionEnd.SwitchedOff, await session.Ended);
            }

            Assert.Empty(_connectionErrors);
        }
        finally
        {
            foreach (InboxClient client in clients)
            {
                await client.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task SwitchingOff_AnIdleSession_HandsTheConnectionToTheCloseWithoutASecondRead()
    {
        // The session sent nothing after its welcome, so its read was still pending when it was switched off. The close (the
        // server's 2 s linger) must not start a second read beside it: the channel refuses that, which surfaced as a connection
        // error (folio-8dv). Disposing the server waits for every connection handler, so the errors are all in by then.
        InstanceIdentity identity = NewIdentity();
        var gate = new InboxGate(isOpen: true, _time);
        InstanceServer server = Start(identity, gate);
        await using (server)
        {
            await using InboxClient client = await InboxClient.ConnectAsync(identity.PipeName, Hello, Guard, Guard, Ct);
            FakeSession session = await _host.NextSessionAsync();

            gate.Set(false);
            await ReadConnectorOffThenEndAsync(client);
            Assert.Equal(InboxSessionEnd.SwitchedOff, await session.Ended);
        }

        Assert.Empty(_connectionErrors);
    }

    [Fact]
    public async Task ADeniedHello_HandsTheConnectionToTheCloseWithoutASecondRead()
    {
        // While a hello waits for the gate, the connection's first read is already pending (it notices the bridge going away);
        // after the refusal it must be finished before the close reads (folio-8dv).
        InstanceIdentity identity = NewIdentity();
        var gate = new InboxGate(isOpen: false, _time);
        InstanceServer server = Start(identity, gate);
        await using (server)
        {
            Task<InboxClient> connecting = Connect(identity, Hello2);
            InboxConnectRequest request = Assert.Single(await WaitingAsync(gate, 1));
            Assert.True(gate.Deny(request.Id));
            SessionRefusedException refused = await Assert.ThrowsAsync<SessionRefusedException>(() => connecting.WaitAsync(Guard, Ct));
            Assert.Equal(InboxEndpoint.DeniedMessage, refused.Error.Message);
        }

        Assert.Empty(_connectionErrors);
    }

    /// <summary>The session's next message is <c>connectorOff</c>, and then Folio closes the connection: the end of the pipe, or a
    /// broken pipe if the close raced the read.</summary>
    private static async Task ReadConnectorOffThenEndAsync(InboxClient client)
    {
        SessionError error = Assert.IsType<SessionError>(await client.ReceiveAsync(Ct).WaitAsync(Guard, Ct));
        Assert.Equal(Codes.ConnectorOff, error.Code);
        Assert.Equal(InboxEndpoint.ConnectorOffMessage, error.Message);
        try
        {
            Assert.Null(await client.ReceiveAsync(Ct).WaitAsync(Guard, Ct));
        }
        catch (IpcConnectionLostException)
        {
        }
    }

    // ---- The gate alone ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task TheGate_ReportsOnlyAClosingAfterOpen()
    {
        var gate = new InboxGate();
        int closed = 0;
        gate.Closed += (_, _) => closed++;
        Assert.False(gate.IsDecided);

        gate.Set(false);
        Assert.True(gate.IsDecided);
        Assert.False(await gate.IsOpenAsync(Ct));
        gate.Set(true);
        gate.Set(true);
        gate.Set(false);
        gate.Set(false);

        Assert.Equal(1, closed);
    }

    [Fact]
    public async Task TheGate_QueuesSeveral_AnswersEachOnItsOwn_AndTimesEachOutFromItsArrival()
    {
        var gate = new InboxGate(isOpen: false, _time);
        int changes = 0;
        gate.WaitingChanged += (_, _) => Interlocked.Increment(ref changes);
        int toldWaiting = 0;

        Task<InboxAdmission> a = gate.AdmitAsync(Hello, () => toldWaiting++, Ct);
        _time.Advance(TimeSpan.FromSeconds(30));
        Task<InboxAdmission> b = gate.AdmitAsync(Hello with { Session = "s-2" }, () => toldWaiting++, Ct);
        Task<InboxAdmission> c = gate.AdmitAsync(Hello with { Session = "s-3" }, null, Ct);

        IReadOnlyList<InboxConnectRequest> waiting = gate.Waiting;
        Assert.Equal(new[] { "s-1", "s-2", "s-3" }, waiting.Select(r => r.Session));
        Assert.Equal(3, waiting.Select(r => r.Id).Distinct().Count());
        Assert.Equal(2, toldWaiting);

        Assert.True(gate.Deny(waiting[1].Id));
        Assert.Equal(InboxAdmission.Denied, await b);
        Assert.False(a.IsCompleted);

        // The first asked 30 s before the third: it times out first.
        _time.Advance(TimeSpan.FromSeconds(90));
        Assert.Equal(InboxAdmission.NotAnswered, await a);
        Assert.False(c.IsCompleted);
        Assert.Equal("s-3", Assert.Single(gate.Waiting).Session);

        Assert.True(gate.AllowOnce(waiting[2].Id));
        Assert.Equal(InboxAdmission.Admitted, await c);
        Assert.False(gate.IsOpen);
        Assert.Empty(gate.Waiting);
        Assert.Equal(6, changes); // three arrived, three left
    }

    [Fact]
    public async Task TheGate_AdmitsAtOnceWhenOpen_AndRefusesWithoutAskingWhenTheQueueIsFull()
    {
        var gate = new InboxGate(isOpen: true, _time);
        Assert.Equal(InboxAdmission.Admitted, await gate.AdmitAsync(Hello, () => Assert.Fail("not asked"), Ct));

        gate.Set(false);
        var held = new List<Task<InboxAdmission>>();
        for (int i = 0; i < InboxGate.MaxWaiting; i++)
        {
            held.Add(gate.AdmitAsync(Hello with { Session = "s-" + i }, null, Ct));
        }

        Assert.Equal(InboxAdmission.TooManyWaiting, await gate.AdmitAsync(Hello with { Session = "late" }, () => Assert.Fail("not asked"), Ct));
        gate.Set(true);
        Assert.All(await Task.WhenAll(held), r => Assert.Equal(InboxAdmission.Admitted, r));
    }

    [Fact]
    public async Task TheGate_ForgetsAHelloWhoseConnectionWentAway()
    {
        var gate = new InboxGate(isOpen: false, _time);
        using var gone = new CancellationTokenSource();

        Task<InboxAdmission> admit = gate.AdmitAsync(Hello, null, gone.Token);
        long id = Assert.Single(gate.Waiting).Id;
        await gone.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => admit);
        Assert.Empty(gate.Waiting);
        Assert.False(gate.AllowOnce(id));
        _time.Advance(TimeSpan.FromMinutes(5)); // its timer is gone with it
    }
}
