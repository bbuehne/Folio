using System.IO.Pipelines;
using System.Text;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Folio.Core.SessionBridge;
using Folio.Core.Tests.Ipc;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static Folio.Core.Tests.Ipc.IpcTestSupport;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.SessionBridge;

/// <summary>
/// <see cref="PipeInboxConnector"/> and the whole relay over the real current-user pipe (ADR 0840): it connects to a running
/// primary without starting one, starts one through the quiet-start seam when none runs, and a session's lines travel to the
/// Inbox host and its answers back. The "started process" is an in-process primary; the real quiet background Folio.exe
/// (<c>--background-primary --quiet-start</c>) is the shell's, as for <c>folio mcp</c>.
/// </summary>
public sealed class PipeInboxConnectorTests
{
    private static readonly SessionHello Hello = new("s-1", "Work", Here(@"C:\src"), "test/1");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SingleInstanceOptions OptionsWith(FakeInboxHost host) =>
        new() { Server = new InstanceServerOptions { Inbox = new InboxEndpoint(host) } };

    [Fact]
    public async Task WithFolioRunning_ConnectsWithoutStartingIt()
    {
        InstanceIdentity identity = NewIdentity();
        var host = new FakeInboxHost();
        await using InstanceLaunch primary = await SingleInstance.StartAsync(identity, new FakeShell().HandleAsync, OptionsWith(host), Ct);
        int starts = 0;
        var connector = new PipeInboxConnector(identity, () => { starts++; throw new InvalidOperationException("must not start"); });

        await using IInboxConnection connection = await connector.ConnectAsync(Hello, null, Ct);

        Assert.Equal(0, starts);
        Assert.Equal(SessionBridgeProtocol.Version, connection.Welcome.Protocol); // on the pipe the bridge speaks the newest version
        Assert.Equal(Hello with { Protocol = SessionBridgeProtocol.Version }, (await host.NextSessionAsync()).Hello);
    }

    [Fact]
    public async Task WithFolioNotRunning_StartsItOnceThroughTheSeam_ThenConnects()
    {
        InstanceIdentity identity = NewIdentity();
        var host = new FakeInboxHost();
        int starts = 0;
        Task<InstanceLaunch>? started = null;
        var connector = new PipeInboxConnector(identity, () =>
        {
            starts++;
            started = Task.Run(() => SingleInstance.StartAsync(identity, new FakeShell().HandleAsync, OptionsWith(host), CancellationToken.None));
            return new StartedPrimary(started);
        });

        try
        {
            await using IInboxConnection connection = await connector.ConnectAsync(Hello, null, Ct);

            Assert.Equal(1, starts);
            Assert.Equal(Hello with { Protocol = SessionBridgeProtocol.Version }, (await host.NextSessionAsync()).Hello);
        }
        finally
        {
            if (started is not null)
            {
                await (await started).DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task NoStart_WithFolioRunning_Connects()
    {
        InstanceIdentity identity = NewIdentity();
        var host = new FakeInboxHost();
        await using InstanceLaunch primary = await SingleInstance.StartAsync(identity, new FakeShell().HandleAsync, OptionsWith(host), Ct);

        await using IInboxConnection connection = await PipeInboxConnector.ToRunningFolioOnly(identity).ConnectAsync(Hello, null, Ct);

        Assert.Equal(Hello.Session, (await host.NextSessionAsync()).Hello.Session);
    }

    [Fact]
    public async Task NoStart_WithFolioNotRunning_SaysFolioUnavailable_AndExitsThree()
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(SessionBridgeCodec.Serialize(Hello) + "\n"));
        var held = new Pipe(); // standard input stays open after the hello, as a mod keeps it
        await input.CopyToAsync(held.Writer.AsStream(), Ct);
        using var output = new MemoryStream();

        int exitCode = await SessionBridgeRelay.RunAsync(
            held.Reader.AsStream(), output, PipeInboxConnector.ToRunningFolioOnly(NewIdentity()), NullLogger.Instance, Ct).WaitAsync(Guard, Ct);

        Assert.Equal(ExitCodes.InstanceUnavailable, exitCode);
        SessionError error = Assert.IsType<SessionError>(
            SessionBridgeCodec.Parse(Encoding.UTF8.GetString(output.ToArray()).TrimEnd('\n'), SessionBridgeDirection.ToSession).Message);
        Assert.Equal(SessionBridgeProtocol.ErrorCodes.FolioUnavailable, error.Code);
        Assert.Contains("not running", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnOlderFolio_IsSentTheHelloAgain_AsItCanReadIt()
    {
        var unsupported = new SessionError(SessionBridgeProtocol.ErrorCodes.UnsupportedProtocol, "speaks 1 to 2");
        var invalid = new SessionError(SessionBridgeProtocol.ErrorCodes.Invalid, "The field 'root' is not allowed in 'hello'.");
        SessionHello v2 = Hello with { Protocol = 2 };
        SessionHello v3 = Hello with { Protocol = 3, Root = Here(@"C:\src") };
        static SessionHello Newest(SessionHello h) => h with { Protocol = SessionBridgeProtocol.Version };

        // A session without a root: its own hello, as before root existed.
        Assert.Equal(v2, PipeInboxConnector.RetryHello(v2, Newest(v2), unsupported));
        Assert.Equal(Hello, PipeInboxConnector.RetryHello(Hello, Newest(Hello), unsupported));

        // A session with a root: an older Folio refuses the field (invalid) or the version; it is sent at 2 without the root.
        Assert.Equal(Hello with { Protocol = 2 }, PipeInboxConnector.RetryHello(v3, Newest(v3), invalid));
        Assert.Equal(Hello with { Protocol = 2 }, PipeInboxConnector.RetryHello(v3, Newest(v3), unsupported));

        // Nothing older to try, or a refusal that is not about the version.
        Assert.Null(PipeInboxConnector.RetryHello(Hello with { Protocol = 2 }, Hello with { Protocol = 2 }, unsupported));
        Assert.Null(PipeInboxConnector.RetryHello(v2, Newest(v2), invalid)); // no root: a real refusal
        Assert.Null(PipeInboxConnector.RetryHello(v3, Newest(v3), new SessionError(SessionBridgeProtocol.ErrorCodes.SessionInUse, "in use")));
        Assert.Null(PipeInboxConnector.RetryHello(v3, Newest(v3), new SessionError(SessionBridgeProtocol.ErrorCodes.ConnectorOff, "off")));
    }

    [Fact]
    public void AQuietStart_IsAskedFor_WhenFolioIsStartedForABridge()
    {
        // What the shell's start function passes to the background primary (BackgroundPrimaryProcess.Start(options)).
        LaunchOptions options = CommandLineParser.Parse(["bridge"], Here(@"C:\work")).Options!;

        Assert.Equal([CommandLineParser.BackgroundPrimaryOption, CommandLineParser.QuietStartOption], BackgroundPrimaryLaunch.Arguments(options));
    }

    [Fact]
    public async Task EndToEnd_LinesReachTheInbox_AnswersComeBack_AndEndOfInputSaysBye()
    {
        InstanceIdentity identity = NewIdentity();
        var host = new FakeInboxHost();
        await using InstanceLaunch primary = await SingleInstance.StartAsync(identity, new FakeShell().HandleAsync, OptionsWith(host), Ct);
        var input = new Pipe();
        var output = new Pipe();
        var lines = new JsonLineReader(output.Reader.AsStream());
        Task<int> run = Task.Run(() => SessionBridgeRelay.RunAsync(
            input.Reader.AsStream(), output.Writer.AsStream(), new PipeInboxConnector(identity, () => throw new InvalidOperationException()),
            NullLogger.Instance, CancellationToken.None));

        async Task WriteAsync(string line) => await input.Writer.WriteAsync(Encoding.UTF8.GetBytes(line + "\r\n"), Ct);
        async Task<SessionMessage> ReadAsync()
        {
            LineRead read = await lines.ReadLineAsync(Ct).AsTask().WaitAsync(Guard, Ct);
            return SessionBridgeCodec.Parse(read.Bytes.Span, SessionBridgeDirection.ToSession).Message!;
        }

        await WriteAsync(SessionBridgeCodec.Serialize(Hello));
        Assert.IsType<SessionWelcome>(await ReadAsync());
        FakeSession session = await host.NextSessionAsync();

        await WriteAsync("""{"type":"item.add","session":"s-1","id":"q1","kind":"question","title":"Ship it?","options":["yes","no"]}""");
        Assert.Equal("q1", Assert.IsType<SessionItemAdd>(await session.NextMessageAsync()).Id);

        await session.Peer.SendAnswerAsync(new SessionAnswer("s-1", "q1", null, ["yes"]), Ct);
        Assert.Equal(["yes"], Assert.IsType<SessionAnswer>(await ReadAsync()).Choices);

        await WriteAsync("""{"type":"answer.delivered","id":"q1"}""");
        Assert.IsType<SessionAnswerDelivered>(await session.NextMessageAsync());

        await input.Writer.CompleteAsync();
        Assert.Equal(ExitCodes.Success, await run.WaitAsync(Guard, Ct));
        Assert.Equal(InboxSessionEnd.Bye, await session.Ended);
    }

    private sealed class StartedPrimary(Task<InstanceLaunch> launch) : IStartedPrimary
    {
        public int ProcessId => Environment.ProcessId;

        public bool HasExited => launch.IsCompleted && !launch.Result.IsPrimary;

        public int ExitCode => 0;

        public void Dispose()
        {
        }
    }
}
