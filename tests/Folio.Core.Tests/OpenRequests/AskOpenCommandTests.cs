using System.Collections.Concurrent;
using System.IO.Pipelines;
using System.IO.Pipes;
using System.Text;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Folio.Core.OpenRequests;
using Folio.Core.Tests.Ipc;
using Xunit;
using static Folio.Core.Tests.Ipc.IpcTestSupport;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.OpenRequests;

/// <summary><c>folio --ask-open</c> over the real instance pipe (ADR 0881 sections 1 and 2).</summary>
public sealed class AskOpenCommandTests
{
    private const string Line = """{"type":"file.askOpen","protocol":1,"client":"Minuit","project":"C:\\Work\\Folio","path":"docs/a.md","line":7}""";
    private static readonly ProjectFileRequest Sent = new("Minuit", Here(@"C:\Work\Folio"), "docs/a.md", 7);

    private readonly InstanceIdentity _identity = NewIdentity();
    private readonly FakeHost _host = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private InstanceServer Start(OpenRequestEndpoint? endpoint) =>
        InstanceServer.Start(_identity.PipeName, new FakeShell().HandleAsync, new InstanceServerOptions { OpenRequests = endpoint });

    private async Task<(int ExitCode, string Output)> RunAsync(string input)
    {
        using var output = new MemoryStream();
        int exitCode = await AskOpenCommand.RunAsync(new MemoryStream(Encoding.UTF8.GetBytes(HereInJson(input))), output, _identity.PipeName, Ct).WaitAsync(Guard, Ct);
        return (exitCode, Encoding.UTF8.GetString(output.ToArray()));
    }

    [Theory]
    [InlineData(Line + "\n")]
    [InlineData(Line + "\r\n")]
    [InlineData(Line)]
    [InlineData(Line + "\nanything after it is ignored\n")]
    public async Task ATakenRequest_IsAnsweredAsAsked_AndHandledOnce(string input)
    {
        await using InstanceServer server = Start(new OpenRequestEndpoint(_host));

        Assert.Equal((ExitCodes.Success, "{\"type\":\"file.asked\",\"protocol\":1}\n"), await RunAsync(input));

        Assert.Equal(Sent, await _host.Handled.Task.WaitAsync(Guard, Ct));
        Assert.Equal(["admit", "handle"], _host.Calls);
    }

    [Theory]
    [InlineData(OpenFileRefusal.Off, "off", ExitCodes.RequestRejected)]
    [InlineData(OpenFileRefusal.Busy, "busy", ExitCodes.Busy)]
    [InlineData(OpenFileRefusal.NotRunning, "notRunning", ExitCodes.InstanceUnavailable)]
    public async Task ARefusedRequest_IsNeverHandled(OpenFileRefusal refusal, string code, int exitCode)
    {
        _host.Refusal = refusal;
        await using (InstanceServer server = Start(new OpenRequestEndpoint(_host)))
        {
            Assert.Equal((exitCode, $"{{\"type\":\"file.refused\",\"protocol\":1,\"code\":\"{code}\"}}\n"), await RunAsync(Line));
        }

        Assert.Equal(["admit"], _host.Calls);
    }

    [Fact]
    public async Task AMalformedLine_IsRefused_WithoutAskingFolio()
    {
        await using InstanceServer server = Start(new OpenRequestEndpoint(_host));
        (int exitCode, string output) = await RunAsync("{}\n");
        Assert.Equal(ExitCodes.UsageError, exitCode);
        Assert.Contains("\"invalid\"", output, StringComparison.Ordinal);
        Assert.Equal(ExitCodes.UsageError, (await RunAsync(new string(' ', 20_000) + Line)).ExitCode);
        Assert.Equal(ExitCodes.UsageError, (await RunAsync(string.Empty)).ExitCode);
        Assert.Empty(_host.Calls);
    }

    [Fact]
    public async Task ACallerThatNeverWritesItsLine_IsNotWaitedForForever()
    {
        var silent = new Pipe();
        using var output = new MemoryStream();
        int exitCode = await AskOpenCommand.RunAsync(silent.Reader.AsStream(), output, _identity.PipeName, Ct).WaitAsync(Guard, Ct);
        Assert.Equal(ExitCodes.UsageError, exitCode);
    }

    [Fact]
    public async Task WithoutARunningFolio_TheAnswerIsNotRunning()
    {
        (int exitCode, string output) = await RunAsync(Line);
        Assert.Equal(ExitCodes.InstanceUnavailable, exitCode);
        Assert.Contains("\"notRunning\"", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFolioWithoutTheCapability_CountsAsOff()
    {
        await using InstanceServer server = Start(null);
        (int exitCode, string output) = await RunAsync(Line);
        Assert.Equal(ExitCodes.RequestRejected, exitCode);
        Assert.Contains("\"off\"", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheRunningFolio_ChecksTheRequestAgain()
    {
        await using InstanceServer server = Start(new OpenRequestEndpoint(_host));
        await using NamedPipeClientStream pipe = await ConnectRawAfterHelloAsync(_identity);
        await SendJsonAsync(pipe, HereInJson("""{"v":1,"type":"fileAskOpen","payload":{"client":"X","project":"C:\\Work","path":"../a.md"}}"""));

        (string type, System.Text.Json.JsonElement payload) = (await ReceiveAsync(pipe))!.Value;
        Assert.Equal(OpenRequestProtocol.Answered, type);
        Assert.Equal("invalid", payload.GetProperty("code").GetString());
        Assert.Empty(_host.Calls);
    }

    private sealed class FakeHost : IOpenRequestHost
    {
        public OpenFileRefusal? Refusal { get; set; }

        public ConcurrentQueue<string> Calls { get; } = new();

        public TaskCompletionSource<ProjectFileRequest> Handled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public OpenFileRefusal? Admit(ProjectFileRequest request)
        {
            Calls.Enqueue("admit");
            return Refusal;
        }

        public void Handle(ProjectFileRequest request)
        {
            Calls.Enqueue("handle");
            Handled.TrySetResult(request);
        }
    }
}
