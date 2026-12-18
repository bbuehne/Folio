using System.Collections.Concurrent;
using Folio.Core.Ipc;
using Folio.Core.SessionBridge;
using Folio.Core.Tests.SessionBridge;
using Xunit;
using static Folio.Core.Tests.Ipc.IpcTestSupport;
using Codes = Folio.Core.SessionBridge.SessionBridgeProtocol.ErrorCodes;

namespace Folio.Core.Tests.Ipc;

/// <summary>
/// The connector switch at the real instance pipe (folio-ltg.3, ADR 0844): while <see cref="InboxGate"/> is off a session's hello
/// is refused with <c>connectorOff</c> and never reaches the Inbox; an undecided gate holds the hello instead of guessing; switching
/// off ends the live sessions, each told why. The pipe's own checks are not touched.
/// </summary>
public sealed class InboxGateTests
{
    private static readonly SessionHello Hello = new("s-1", "Folio work", @"C:\src\folio", "test/1");

    private readonly FakeInboxHost _host = new();
    private readonly ConcurrentQueue<Exception> _connectionErrors = new();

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

    [Fact]
    public async Task Off_RefusesTheHello_WithConnectorOff_AndTheInboxNeverSeesIt()
    {
        InstanceIdentity identity = NewIdentity();
        await using InstanceServer server = Start(identity, new InboxGate(isOpen: false));

        SessionRefusedException refused = await Assert.ThrowsAsync<SessionRefusedException>(
            () => InboxClient.ConnectAsync(identity.PipeName, Hello, Guard, Guard, Ct));

        Assert.Equal(Codes.ConnectorOff, refused.Error.Code);
        Assert.Equal(InboxEndpoint.ConnectorOffMessage, refused.Error.Message);
        Assert.Empty(_host.Hellos);
        Assert.Empty(_connectionErrors);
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

        gate.Set(true);
        await using InboxClient client = await connecting.WaitAsync(Guard, Ct);
        Assert.Equal(Hello, (await _host.NextSessionAsync()).Hello);
    }

    [Fact]
    public async Task AnUndecidedGate_ThatTurnsOutOff_Refuses()
    {
        InstanceIdentity identity = NewIdentity();
        var gate = new InboxGate();
        await using InstanceServer server = Start(identity, gate);

        Task<InboxClient> connecting = InboxClient.ConnectAsync(identity.PipeName, Hello, Guard, Guard, Ct);
        gate.Set(false);

        SessionRefusedException refused = await Assert.ThrowsAsync<SessionRefusedException>(() => connecting.WaitAsync(Guard, Ct));
        Assert.Equal(Codes.ConnectorOff, refused.Error.Code);
    }

    [Fact]
    public async Task SwitchingOff_TellsEveryLiveSession_AndEndsIt()
    {
        InstanceIdentity identity = NewIdentity();
        var gate = new InboxGate(isOpen: true);
        await using InstanceServer server = Start(identity, gate);
        await using InboxClient first = await InboxClient.ConnectAsync(identity.PipeName, Hello, Guard, Guard, Ct);
        await using InboxClient second = await InboxClient.ConnectAsync(identity.PipeName, Hello with { Session = "s-2" }, Guard, Guard, Ct);
        FakeSession a = await _host.NextSessionAsync();
        FakeSession b = await _host.NextSessionAsync();

        gate.Set(false);

        foreach (InboxClient client in new[] { first, second })
        {
            SessionError error = Assert.IsType<SessionError>(await client.ReceiveAsync(Ct).WaitAsync(Guard, Ct));
            Assert.Equal(Codes.ConnectorOff, error.Code);
            // Then Folio closes the connection: the end of the pipe, or a broken pipe if the close raced the read.
            try
            {
                Assert.Null(await client.ReceiveAsync(Ct).WaitAsync(Guard, Ct));
            }
            catch (IpcConnectionLostException)
            {
            }
        }

        Assert.Equal(InboxSessionEnd.SwitchedOff, await a.Ended);
        Assert.Equal(InboxSessionEnd.SwitchedOff, await b.Ended);
        Assert.Equal(1, a.EndCalls);

        // A new hello is refused while it is off; on again, the same session may come back.
        await Assert.ThrowsAsync<SessionRefusedException>(() => InboxClient.ConnectAsync(identity.PipeName, Hello, Guard, Guard, Ct));
        gate.Set(true);
        await using InboxClient again = await InboxClient.ConnectAsync(identity.PipeName, Hello, Guard, Guard, Ct);
        Assert.Equal(Hello, (await _host.NextSessionAsync()).Hello);
    }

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
}
