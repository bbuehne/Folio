using System.IO.Pipelines;
using System.Text;
using System.Threading.Channels;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Folio.Core.SessionBridge;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static Folio.Core.Tests.Ipc.IpcTestSupport;
using Codes = Folio.Core.SessionBridge.SessionBridgeProtocol.ErrorCodes;

namespace Folio.Core.Tests.SessionBridge;

/// <summary>
/// <c>folio bridge</c>'s relay (ADR 0840) between fake standard input/output and a fake Folio connection: hello first, validation
/// without crashing, forwarding both ways, session isolation, end of input sending bye, Folio going away, and connection failures.
/// </summary>
public sealed class SessionBridgeRelayTests
{
    private const string HelloLine = """{"type":"hello","session":"s-1","name":"Work","cwd":"C:\\src","client":"test/1"}""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EndOfInputBeforeHello_ExitsZero_WithoutTouchingFolio()
    {
        await using var bridge = new Harness();

        await bridge.CloseInputAsync();

        Assert.Equal(ExitCodes.Success, await bridge.ExitCodeAsync());
        Assert.Equal(0, bridge.Connector.Connects);
    }

    [Fact]
    public async Task LinesBeforeHello_AreRefused_ThenHelloConnects_AndTheWelcomeIsWritten()
    {
        await using var bridge = new Harness();

        await bridge.WriteAsync("""{"type":"item.add","session":"s-1","id":"q1","kind":"note","title":"early"}""");
        await bridge.WriteAsync("not json");
        await bridge.WriteAsync("   ");
        await bridge.WriteAsync(HelloLine);

        Assert.Equal((Codes.HelloFirst, "q1"), Error(await bridge.ReadAsync()));
        Assert.Equal(Codes.Malformed, Error(await bridge.ReadAsync()).Code);
        Assert.Equal(new SessionWelcome(1), await bridge.ReadAsync());
        Assert.Equal(new SessionHello("s-1", "Work", @"C:\src", "test/1"), Assert.Single(bridge.Connector.Hellos));
    }

    [Fact]
    public async Task ValidLines_AreForwarded_BadOnesRefused_WithoutStoppingTheRelay()
    {
        await using var bridge = await Harness.ConnectedAsync();

        await bridge.WriteAsync("""{"type":"item.add","session":"s-1","id":"q1","kind":"question","title":"Port?","options":["80","8080"],"priority":"high"}""");
        await bridge.WriteAsync("""{"type":"item.add","session":"s-1","id":"q2","kind":"bogus","title":"t"}""");
        await bridge.WriteAsync("""{"type":"approve","session":"s-1"}""");
        await bridge.WriteAsync("{\"type\":\"bye\",\"session\":\"s-1\"" + new string(' ', SessionBridgeProtocol.MaxLineBytes) + "}");
        await bridge.WriteAsync([0x7B, 0xC3, 0x28, 0x7D]);
        await bridge.WriteAsync("""{"type":"item.update","session":"s-1","id":"q1","title":"Which port?"}""");

        Assert.Equal("q1", Assert.IsType<SessionItemAdd>(await bridge.Connection.SentAsync()).Id);
        Assert.Equal((Codes.Invalid, "q2"), Error(await bridge.ReadAsync()));
        Assert.Equal(Codes.UnknownType, Error(await bridge.ReadAsync()).Code);
        Assert.Equal(Codes.LineTooLong, Error(await bridge.ReadAsync()).Code);
        Assert.Equal(Codes.Malformed, Error(await bridge.ReadAsync()).Code);
        Assert.Equal("Which port?", Assert.IsType<SessionItemUpdate>(await bridge.Connection.SentAsync()).Title);
        Assert.False(bridge.Run.IsCompleted);
    }

    [Fact]
    public async Task OneBridgeServesOneSession()
    {
        await using var bridge = await Harness.ConnectedAsync();

        await bridge.WriteAsync("""{"type":"item.add","session":"s-2","id":"q1","kind":"note","title":"other"}""");
        await bridge.WriteAsync(HelloLine.Replace("s-1", "s-3", StringComparison.Ordinal));
        await bridge.WriteAsync("""{"type":"item.add","session":"s-1","id":"q2","kind":"note","title":"mine"}""");

        Assert.Equal((Codes.WrongSession, "q1"), Error(await bridge.ReadAsync()));
        Assert.Equal(Codes.HelloFirst, Error(await bridge.ReadAsync()).Code);
        Assert.Equal("q2", Assert.IsType<SessionItemAdd>(await bridge.Connection.SentAsync()).Id);
    }

    [Fact]
    public async Task AnswersAndErrorsFromFolio_AreWritten_ButNeverAnAnswerForAnotherSession()
    {
        await using var bridge = await Harness.ConnectedAsync();

        bridge.Connection.Incoming(new SessionAnswer("s-2", "q1", "not yours", []));
        bridge.Connection.Incoming(new SessionAnswer("s-1", "q1", "Use 8080", ["8080"]));
        bridge.Connection.Incoming(new SessionError(Codes.DuplicateItem, "dup", "q1"));

        SessionAnswer answer = Assert.IsType<SessionAnswer>(await bridge.ReadAsync());
        Assert.Equal(("s-1", "Use 8080"), (answer.Session, answer.Text));
        Assert.Equal(Codes.DuplicateItem, Error(await bridge.ReadAsync()).Code);
    }

    [Fact]
    public async Task EndOfInput_SendsBye_AndExitsZero()
    {
        await using var bridge = await Harness.ConnectedAsync();

        await bridge.CloseInputAsync();

        Assert.Equal(ExitCodes.Success, await bridge.ExitCodeAsync());
        Assert.Equal(new SessionBye("s-1"), await bridge.Connection.SentAsync());
        Assert.True(bridge.Connection.Disposed);
    }

    [Fact]
    public async Task AByeLine_IsForwarded_AndTheRelayEnds_WithoutASecondBye()
    {
        await using var bridge = await Harness.ConnectedAsync();

        await bridge.WriteAsync("""{"type":"bye","session":"s-1"}""");

        Assert.Equal(ExitCodes.Success, await bridge.ExitCodeAsync());
        Assert.Equal(new SessionBye("s-1"), await bridge.Connection.SentAsync());
        Assert.False(bridge.Connection.TryGetSent(out _));
    }

    [Fact]
    public async Task FolioGoingAway_WritesDisconnected_AndExitsThree()
    {
        await using var bridge = await Harness.ConnectedAsync();

        bridge.Connection.CloseFromFolio();

        Assert.Equal(Codes.Disconnected, Error(await bridge.ReadAsync()).Code);
        Assert.Equal(ExitCodes.InstanceUnavailable, await bridge.ExitCodeAsync());
    }

    [Fact]
    public async Task FolioUnreachable_WritesFolioUnavailable_AndExitsThree()
    {
        await using var bridge = new Harness(new FakeConnector { Failure = new InstanceUnavailableException("no Folio") });

        await bridge.WriteAsync(HelloLine);

        Assert.Equal(Codes.FolioUnavailable, Error(await bridge.ReadAsync()).Code);
        Assert.Equal(ExitCodes.InstanceUnavailable, await bridge.ExitCodeAsync());
    }

    [Fact]
    public async Task AFolioWithoutInbox_WritesInboxUnavailable_AndExitsFour()
    {
        await using var bridge = new Harness(new FakeConnector { Failure = new InboxUnavailableException() });

        await bridge.WriteAsync(HelloLine);

        Assert.Equal(Codes.InboxUnavailable, Error(await bridge.ReadAsync()).Code);
        Assert.Equal(ExitCodes.RequestRejected, await bridge.ExitCodeAsync());
    }

    [Fact]
    public async Task ARefusedSession_PassesFoliosReasonOn_AndExitsFour()
    {
        await using var bridge = new Harness(new FakeConnector { Failure = new SessionRefusedException(new SessionError(Codes.SessionInUse, "in use")) });

        await bridge.WriteAsync(HelloLine);

        Assert.Equal(Codes.SessionInUse, Error(await bridge.ReadAsync()).Code);
        Assert.Equal(ExitCodes.RequestRejected, await bridge.ExitCodeAsync());
    }

    [Fact]
    public async Task AnUnsupportedProtocolInHello_IsRefusedLocally()
    {
        await using var bridge = new Harness();

        await bridge.WriteAsync(HelloLine.Replace("}", ",\"protocol\":9}", StringComparison.Ordinal));
        await bridge.WriteAsync(HelloLine);

        Assert.Equal(Codes.UnsupportedProtocol, Error(await bridge.ReadAsync()).Code);
        Assert.IsType<SessionWelcome>(await bridge.ReadAsync());
        Assert.Single(bridge.Connector.Hellos);
    }

    private static (string Code, string? Id) Error(SessionMessage message)
    {
        SessionError error = Assert.IsType<SessionError>(message);
        return (error.Code, error.Id);
    }

    /// <summary>The relay running on in-memory standard input and output.</summary>
    private sealed class Harness : IAsyncDisposable
    {
        private readonly Pipe _input = new();
        private readonly Pipe _output = new();
        private readonly JsonLineReader _outputLines;

        public Harness(FakeConnector? connector = null)
        {
            Connector = connector ?? new FakeConnector();
            _outputLines = new JsonLineReader(_output.Reader.AsStream());
            Stream output = _output.Writer.AsStream();
            Run = Task.Run(async () =>
            {
                int code = await SessionBridgeRelay.RunAsync(_input.Reader.AsStream(), output, Connector, NullLogger.Instance, CancellationToken.None);
                await _output.Writer.CompleteAsync();
                return code;
            });
        }

        public FakeConnector Connector { get; }

        public FakeConnection Connection => Connector.Connection;

        public Task<int> Run { get; }

        public static async Task<Harness> ConnectedAsync()
        {
            var harness = new Harness();
            await harness.WriteAsync(HelloLine);
            Assert.IsType<SessionWelcome>(await harness.ReadAsync());
            return harness;
        }

        public Task WriteAsync(string line) => WriteAsync(Encoding.UTF8.GetBytes(line));

        public async Task WriteAsync(byte[] line)
        {
            await _input.Writer.WriteAsync(line.Append((byte)'\n').ToArray(), Ct);
        }

        public async Task CloseInputAsync() => await _input.Writer.CompleteAsync();

        public async Task<SessionMessage> ReadAsync()
        {
            LineRead line = await _outputLines.ReadLineAsync(Ct).AsTask().WaitAsync(Guard, Ct);
            Assert.Equal(LineReadKind.Line, line.Kind);
            SessionParseResult parsed = SessionBridgeCodec.Parse(line.Bytes.Span, SessionBridgeDirection.ToSession);
            Assert.Null(parsed.Error);
            return parsed.Message!;
        }

        public async Task<int> ExitCodeAsync() => await Run.WaitAsync(Guard, Ct);

        public async ValueTask DisposeAsync()
        {
            await _input.Writer.CompleteAsync();
            try
            {
                await Run.WaitAsync(Guard, CancellationToken.None);
            }
            catch (TimeoutException)
            {
                // A test that left Folio "gone" leaves the input pump behind by design; nothing else to wait for.
            }
        }
    }

    private sealed class FakeConnector : IInboxConnector
    {
        private int _connects;

        public Exception? Failure { get; init; }

        public List<SessionHello> Hellos { get; } = [];

        public int Connects => _connects;

        public FakeConnection Connection { get; } = new();

        public Task<IInboxConnection> ConnectAsync(SessionHello hello, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _connects);
            Hellos.Add(hello);
            return Failure is { } failure ? Task.FromException<IInboxConnection>(failure) : Task.FromResult<IInboxConnection>(Connection);
        }
    }

    private sealed class FakeConnection : IInboxConnection
    {
        private readonly Channel<SessionMessage> _sent = Channel.CreateUnbounded<SessionMessage>();
        private readonly Channel<SessionMessage?> _incoming = Channel.CreateUnbounded<SessionMessage?>();

        public SessionWelcome Welcome { get; } = new(1);

        public bool Disposed { get; private set; }

        public void Incoming(SessionMessage message) => _incoming.Writer.TryWrite(message);

        public void CloseFromFolio() => _incoming.Writer.TryWrite(null);

        public Task SendAsync(SessionMessage message, CancellationToken cancellationToken)
        {
            if (Disposed)
            {
                throw new IpcConnectionLostException();
            }

            _sent.Writer.TryWrite(message);
            return Task.CompletedTask;
        }

        public async Task<SessionMessage?> ReceiveAsync(CancellationToken cancellationToken) =>
            await _incoming.Reader.ReadAsync(cancellationToken);

        public async Task<SessionMessage> SentAsync() =>
            await _sent.Reader.ReadAsync(Ct).AsTask().WaitAsync(Guard, Ct);

        public bool TryGetSent(out SessionMessage? message) => _sent.Reader.TryRead(out message);

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
