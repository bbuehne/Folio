using System.Collections.Concurrent;
using System.IO.Pipes;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Xunit;
using static Folio.Core.Tests.Ipc.IpcTestSupport;

namespace Folio.Core.Tests.Ipc;

public sealed class InstanceServerTests : IAsyncLifetime
{
    private readonly InstanceIdentity _identity = NewIdentity();
    private readonly FakeShell _shell = new();
    private readonly ConcurrentQueue<Exception> _connectionErrors = new();
    private InstanceServer? _server;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private InstanceServer Server => _server!;

    public ValueTask InitializeAsync()
    {
        _server = InstanceServer.Start(
            _identity.PipeName,
            _shell.HandleAsync,
            new InstanceServerOptions { HandshakeTimeout = TimeSpan.FromSeconds(5), ConnectionError = _connectionErrors.Enqueue });
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await Server.DisposeAsync();
    }

    private async Task AssertServerStillServesAsync()
    {
        await using InstanceClient client = await ConnectAsync(_identity);
        Assert.Equal(ExitCodes.Success, await client.ForwardAsync(Launch(), Guard, Ct));
        await _shell.NextRequestAsync();
    }

    [Fact]
    public async Task OpenRequest_RoundTripsToTheShell_AndTheClientExitsWithZero()
    {
        await using InstanceClient client = await ConnectAsync(_identity);
        var options = new LaunchOptions(
            Native(@"C:\work"),
            [new OpenTarget(Native(@"C:\work\a.md"), 12), new OpenTarget(Native(@"D:\folder"), null)],
            newWindow: true,
            wait: false,
            dataDir: null);

        int exit = await client.ForwardAsync(options, Guard, Ct);
        OpenRequest request = await _shell.NextRequestAsync();

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Equal(1, client.ProtocolVersion);
        Assert.Equal(Environment.ProcessId, client.ServerProcessId);
        Assert.Contains(IpcProtocol.OpenCapability, client.ServerCapabilities);
        Assert.Equal(Native(@"C:\work"), request.WorkingDirectory);
        Assert.Equal([new OpenTarget(Native(@"C:\work\a.md"), 12), new OpenTarget(Native(@"D:\folder"), null)], request.Targets);
        Assert.True(request.NewWindow);
        Assert.False(request.Wait);
        Assert.Null(request.Completion);
        Assert.Equal(Environment.ProcessId, request.ClientProcessId);
        Assert.Equal(1, request.ProtocolVersion);
        Assert.Matches("^[0-9a-f]{32}$", request.RequestId);
    }

    [Fact]
    public async Task EmptyOpen_IsAcceptedAsBringToFront()
    {
        await using InstanceClient client = await ConnectAsync(_identity);

        int exit = await client.ForwardAsync(new LaunchOptions(Native(@"C:\work"), [], false, false, null), Guard, Ct);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Empty((await _shell.NextRequestAsync()).Targets);
    }

    [Fact]
    public async Task Wait_CompletesWhenTheShellSignals()
    {
        await using InstanceClient client = await ConnectAsync(_identity);
        Task<int> forward = client.ForwardAsync(Launch(wait: true), Guard, Ct);

        OpenRequest request = await _shell.NextRequestAsync();
        Assert.True(request.Wait);
        Assert.NotNull(request.Completion);
        Assert.False(forward.IsCompleted);

        request.Completion!.Complete();
        request.Completion.Complete(); // idempotent

        Assert.Equal(ExitCodes.Success, await forward.WaitAsync(Guard, Ct));
        Assert.True(request.Completion.IsCompleted);
    }

    /// <summary>folio-927.10: a suspended <c>folio --wait</c> does not read its pipe; its tab closes because Folio exits.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Wait_AClientThatDoesNotRead_DoesNotHoldUpShutdown(bool completed)
    {
        await using NamedPipeClientStream pipe = await ConnectRawAfterHelloAsync(_identity);
        await SendJsonAsync(pipe, Native("""{"v":1,"type":"open","payload":{"workingDirectory":"C:\\work","targets":[{"path":"C:\\work\\a.md"}],"newWindow":false,"wait":true}}"""));
        Assert.Equal("opened", (await ReceiveAsync(pipe))!.Value.Type);
        OpenRequest request = await _shell.NextRequestAsync();

        if (completed)
        {
            request.Completion!.Complete();
        }

        await Server.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(15), Ct);
    }

    [Fact]
    public async Task Wait_ShellCompletingBeforeTheHandlerReturns_StillDelivers()
    {
        _shell.OnOpen = request =>
        {
            request.Completion?.Complete();
            return Task.CompletedTask;
        };
        await using InstanceClient client = await ConnectAsync(_identity);

        Assert.Equal(ExitCodes.Success, await client.ForwardAsync(Launch(wait: true), Guard, Ct));
    }

    [Fact]
    public async Task Wait_ServerShutdown_ReturnsWaitAborted()
    {
        await using InstanceClient client = await ConnectAsync(_identity);
        Task<int> forward = client.ForwardAsync(Launch(wait: true), Guard, Ct);
        await _shell.NextRequestAsync();

        await Server.DisposeAsync();

        Assert.Equal(ExitCodes.WaitAborted, await forward.WaitAsync(Guard, Ct));
    }

    [Fact]
    public async Task ShutdownBeforeTheShellAccepted_ReturnsInstanceUnavailable()
    {
        _shell.OnOpen = _ => new TaskCompletionSource().Task; // a shell that never answers
        await using InstanceClient client = await ConnectAsync(_identity);
        Task<int> forward = client.ForwardAsync(Launch(wait: true), Guard, Ct);
        await _shell.NextRequestAsync();

        await Server.DisposeAsync().AsTask().WaitAsync(Guard, Ct);

        Assert.Equal(ExitCodes.InstanceUnavailable, await forward.WaitAsync(Guard, Ct));
    }

    [Fact]
    public async Task Wait_ClientGoingAwayBeforeTheAck_CancelsClientDisconnected()
    {
        // Ctrl+C on a waiting launch right after it sent the request (ADR 0150): the shell has accepted and may track
        // the wait, but the ack can no longer be delivered. The shell must still learn that the client is gone.
        var clientClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _shell.OnOpen = _ => clientClosed.Task.WaitAsync(Guard, Ct);
        System.IO.Pipes.NamedPipeClientStream pipe = await ConnectRawAfterHelloAsync(_identity);
        await SendJsonAsync(pipe, Native("""{"v":1,"type":"open","payload":{"workingDirectory":"C:\\w","targets":[{"path":"C:\\w\\a.md"}],"wait":true}}"""));
        OpenRequest request = await _shell.NextRequestAsync();
        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenRegistration registration = request.ClientDisconnected.Register(() => disconnected.TrySetResult());

        await pipe.DisposeAsync();
        clientClosed.SetResult(); // the handler returns now; the server's ack write meets a closed pipe

        await disconnected.Task.WaitAsync(Guard, Ct);
        await AssertServerStillServesAsync();
    }

    [Fact]
    public async Task Wait_ClientGoingAway_CancelsClientDisconnected()
    {
        using var clientCts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        InstanceClient client = await ConnectAsync(_identity);
        Task<int> forward = client.ForwardAsync(Launch(wait: true), Guard, clientCts.Token);
        OpenRequest request = await _shell.NextRequestAsync();
        Assert.False(request.ClientDisconnected.IsCancellationRequested);

        await clientCts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => forward.WaitAsync(Guard, Ct));
        await client.DisposeAsync();

        var disconnected = new TaskCompletionSource();
        using (request.ClientDisconnected.Register(() => disconnected.TrySetResult()))
        {
            await disconnected.Task.WaitAsync(Guard, Ct);
        }

        Assert.True(request.ClientDisconnected.IsCancellationRequested);

        // Completing after the client left is harmless.
        request.Completion!.Complete();
        await AssertServerStillServesAsync();
    }

    [Fact]
    public async Task HandlerFailure_IsReportedAsRejected()
    {
        _shell.OnOpen = _ => throw new InvalidOperationException("no window");
        await using InstanceClient client = await ConnectAsync(_identity);

        Assert.Equal(ExitCodes.RequestRejected, await client.ForwardAsync(Launch(), Guard, Ct));
        _shell.OnOpen = null;
        await _shell.NextRequestAsync();
        await AssertServerStillServesAsync();
    }

    [Fact]
    public async Task SequentialClients_AreAllServed()
    {
        for (int i = 0; i < 5; i++)
        {
            await using InstanceClient client = await ConnectAsync(_identity);
            Assert.Equal(ExitCodes.Success, await client.ForwardAsync(Launch(paths: Native($@"C:\work\{i}.md")), Guard, Ct));
            Assert.Equal(Native($@"C:\work\{i}.md"), (await _shell.NextRequestAsync()).Targets[0].Path);
        }
    }

    [Fact]
    public async Task ConcurrentClients_AreAllServed_AndWaitsCompleteIndependently()
    {
        const int count = 16;
        var requests = new ConcurrentDictionary<string, OpenRequest>();
        _shell.OnOpen = request =>
        {
            requests[request.Targets[0].Path] = request;
            return Task.CompletedTask;
        };

        Task<int>[] clients = Enumerable.Range(0, count).Select(i => Task.Run(async () =>
        {
            await using InstanceClient client = await ConnectAsync(_identity);
            return await client.ForwardAsync(Launch(wait: i % 2 == 0, paths: Native($@"C:\work\{i}.md")), Guard, Ct);
        }, Ct)).ToArray();

        for (int i = 0; i < count; i++)
        {
            await _shell.NextRequestAsync();
        }

        // Complete the waits in reverse order.
        foreach (OpenRequest request in requests.Values.Where(r => r.Wait).OrderByDescending(r => r.Targets[0].Path, StringComparer.Ordinal))
        {
            request.Completion!.Complete();
        }

        int[] exits = await Task.WhenAll(clients).WaitAsync(Guard, Ct);
        Assert.All(exits, exit => Assert.Equal(ExitCodes.Success, exit));
        Assert.Equal(count, requests.Count);
    }

    [Fact]
    public void SecondServerOnTheSamePipe_FailsBecauseOfFirstPipeInstance()
    {
        // Confirms the FirstPipeInstance semantics ADR 0027 left open: creating a first instance of an
        // existing pipe name fails.
        Exception ex = Assert.ThrowsAny<Exception>(() => InstanceServer.Start(_identity.PipeName, _shell.HandleAsync));
        Assert.True(ex is IOException or UnauthorizedAccessException, ex.GetType().FullName);
    }

    /// <summary>folio-927.10: Windows can refuse a further pipe instance for a moment (memory, handles).</summary>
    [Fact]
    public async Task APipeInstanceThatCannotBeCreated_IsTriedAgain_AndTheConnectedClientIsServed()
    {
        InstanceIdentity identity = NewIdentity();
        var shell = new FakeShell();
        var errors = new ConcurrentQueue<Exception>();
        int calls = 0;
        await using InstanceServer server = InstanceServer.Start(identity.PipeName, shell.HandleAsync, new InstanceServerOptions
        {
            ConnectionError = errors.Enqueue,
            CreatePipe = (name, first) => Interlocked.Increment(ref calls) is 2 or 3 or 4
                ? throw new IOException(@"No resources for C:\secret\place")
                : CurrentUserPipe.CreateServer(name, first),
        });

        for (int i = 0; i < 3; i++)
        {
            await using InstanceClient client = await ConnectAsALaunchAsync();
            Assert.Equal(ExitCodes.Success, await client.ForwardAsync(Launch(), Guard, Ct));
            await shell.NextRequestAsync();
        }

        Assert.False(server.Completion.IsCompleted);
        Assert.NotEmpty(errors);
        Assert.DoesNotContain(errors, e => e.ToString().Contains("secret", StringComparison.Ordinal)); // goes to the log: no paths

        // macOS: all instances share one socket. With no further instance it closes with the last connection, and drops a client
        // that was waiting on it. A launch then tries again (SingleInstance), so this does too. On Windows no client is dropped.
        async Task<InstanceClient> ConnectAsALaunchAsync()
        {
            while (true)
            {
                try
                {
                    return await ConnectAsync(identity);
                }
                catch (IpcConnectionLostException) when (CurrentUserPipe.IsMac)
                {
                    await Task.Delay(20, Ct);
                }
            }
        }
    }

    [Fact]
    public void RetryPause_Grows_AndIsCapped()
    {
        Assert.Equal([50, 100, 200, 400, 800, 1600, 2000, 2000], Enumerable.Range(1, 8).Select(i => InstanceServer.RetryPause(i).TotalMilliseconds));
        Assert.Equal(2000, InstanceServer.RetryPause(int.MaxValue).TotalMilliseconds);
    }

    [Fact]
    public async Task ShutdownWhileNoPipeInstanceCanBeCreated_EndsAtOnce()
    {
        InstanceIdentity identity = NewIdentity();
        var shell = new FakeShell();
        int calls = 0;
        InstanceServer server = InstanceServer.Start(identity.PipeName, shell.HandleAsync, new InstanceServerOptions
        {
            CreatePipe = (name, first) => Interlocked.Increment(ref calls) > 1 ? throw new UnauthorizedAccessException() : CurrentUserPipe.CreateServer(name, first),
        });
        await using (InstanceClient client = await ConnectAsync(identity))
        {
            Assert.Equal(ExitCodes.Success, await client.ForwardAsync(Launch(), Guard, Ct));
        }

        for (long t0 = Environment.TickCount64; Volatile.Read(ref calls) < 4 && Environment.TickCount64 - t0 < 15_000;)
        {
            await Task.Delay(20, Ct);
        }

        await server.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.True(server.Completion.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task PipeNameIsFreedOnDispose()
    {
        await Server.DisposeAsync();

        await using InstanceServer again = InstanceServer.Start(_identity.PipeName, _shell.HandleAsync);
        await using InstanceClient client = await ConnectAsync(_identity);
        Assert.Equal(ExitCodes.Success, await client.ForwardAsync(Launch(), Guard, Ct));
    }

    // ---- malformed and hostile input: never crashes the server ----

    [Fact]
    public async Task GarbageJson_GetsMalformed_AndTheServerKeepsServing()
    {
        await using (NamedPipeClientStream pipe = await ConnectRawAsync(_identity))
        {
            await SendJsonAsync(pipe, "{ this is not json");
            Assert.Equal(IpcProtocol.ErrorCodes.Malformed, await ReceiveErrorCodeAsync(pipe));
        }

        await AssertServerStillServesAsync();
        Assert.Contains(_connectionErrors, e => e is IpcProtocolException);
    }

    [Theory]
    [InlineData("""{"v":1,"type":"hello"}""")]
    [InlineData("""{"v":1,"type":"hello","payload":{"minVersion":1}}""")]
    [InlineData("""{"v":1,"type":"hello","payload":{"minVersion":"one","maxVersion":1,"clientProcessId":1}}""")]
    [InlineData("""{"type":"hello","payload":{}}""")]
    [InlineData("""{"v":0,"type":"hello","payload":{"minVersion":1,"maxVersion":1,"clientProcessId":1}}""")]
    [InlineData("""[1,2,3]""")]
    [InlineData("""null""")]
    [InlineData("\"just a string\"")]
    public async Task InvalidHello_GetsMalformed(string json)
    {
        await using (NamedPipeClientStream pipe = await ConnectRawAsync(_identity))
        {
            await SendJsonAsync(pipe, json);
            Assert.Equal(IpcProtocol.ErrorCodes.Malformed, await ReceiveErrorCodeAsync(pipe));
        }

        await AssertServerStillServesAsync();
    }

    [Fact]
    public async Task InvalidUtf8_GetsMalformed()
    {
        await using (NamedPipeClientStream pipe = await ConnectRawAsync(_identity))
        {
            await SendRawAsync(pipe, [.. Header(4), 0xFF, 0xFE, 0xC0, 0x80]);
            Assert.Equal(IpcProtocol.ErrorCodes.Malformed, await ReceiveErrorCodeAsync(pipe));
        }

        await AssertServerStillServesAsync();
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(IpcProtocol.MaxMessageBytes + 1u)]
    [InlineData(uint.MaxValue)]
    public async Task OversizedOrEmptyFrame_GetsMessageTooLarge(uint length)
    {
        await using (NamedPipeClientStream pipe = await ConnectRawAsync(_identity))
        {
            await SendRawAsync(pipe, Header(length));
            Assert.Equal(IpcProtocol.ErrorCodes.MessageTooLarge, await ReceiveErrorCodeAsync(pipe));
        }

        await AssertServerStillServesAsync();
    }

    [Fact]
    public async Task TruncatedFrameThenHangUp_DoesNotHurtTheServer()
    {
        await using (NamedPipeClientStream pipe = await ConnectRawAsync(_identity))
        {
            await SendRawAsync(pipe, [.. Header(100), 1, 2, 3]);
        }

        await AssertServerStillServesAsync();
    }

    [Fact]
    public async Task ConnectAndHangUp_DoesNotHurtTheServer()
    {
        await using (await ConnectRawAsync(_identity))
        {
        }

        await AssertServerStillServesAsync();
    }

    [Fact]
    public async Task FirstMessageNotHello_IsAProtocolViolation()
    {
        await using (NamedPipeClientStream pipe = await ConnectRawAsync(_identity))
        {
            await SendJsonAsync(pipe, Native("""{"v":1,"type":"open","payload":{"workingDirectory":"C:\\w","targets":[]}}"""));
            Assert.Equal(IpcProtocol.ErrorCodes.ProtocolViolation, await ReceiveErrorCodeAsync(pipe));
        }

        await AssertServerStillServesAsync();
    }

    [Fact]
    public async Task UnknownMessageType_IsRejectedCleanly()
    {
        await using (NamedPipeClientStream pipe = await ConnectRawAfterHelloAsync(_identity))
        {
            await SendJsonAsync(pipe, """{"v":1,"type":"automation.openFixture","payload":{"path":"x"}}""");
            Assert.Equal(IpcProtocol.ErrorCodes.UnknownType, await ReceiveErrorCodeAsync(pipe));
        }

        await AssertServerStillServesAsync();
    }

    [Fact]
    public async Task MessageWithTheWrongVersion_AfterNegotiation_IsAProtocolViolation()
    {
        await using (NamedPipeClientStream pipe = await ConnectRawAfterHelloAsync(_identity))
        {
            await SendJsonAsync(pipe, Native("""{"v":2,"type":"open","payload":{"workingDirectory":"C:\\w","targets":[]}}"""));
            Assert.Equal(IpcProtocol.ErrorCodes.ProtocolViolation, await ReceiveErrorCodeAsync(pipe));
        }

        await AssertServerStillServesAsync();
    }

    [Fact]
    public async Task NoCommonVersion_GetsUnsupportedVersionWithTheServersRange()
    {
        await using NamedPipeClientStream pipe = await ConnectRawAsync(_identity);
        await SendJsonAsync(pipe, """{"v":2,"type":"hello","payload":{"minVersion":2,"maxVersion":3,"clientProcessId":1}}""");

        (string type, System.Text.Json.JsonElement payload) = (await ReceiveAsync(pipe))!.Value;

        Assert.Equal("error", type);
        Assert.Equal(IpcProtocol.ErrorCodes.UnsupportedVersion, payload.GetProperty("code").GetString());
        Assert.Equal(1, payload.GetProperty("supportedMinVersion").GetInt32());
        Assert.Equal(1, payload.GetProperty("supportedMaxVersion").GetInt32());
    }

    [Fact]
    public async Task NewerClient_NegotiatesDownToTheHighestCommonVersion()
    {
        await using NamedPipeClientStream pipe = await ConnectRawAsync(_identity);
        await SendJsonAsync(pipe, """{"v":3,"type":"hello","payload":{"minVersion":1,"maxVersion":3,"clientProcessId":1,"futureField":true}}""");

        (string type, System.Text.Json.JsonElement payload) = (await ReceiveAsync(pipe))!.Value;

        Assert.Equal("welcome", type);
        Assert.Equal(1, payload.GetProperty("version").GetInt32());
    }

    [Theory]
    [InlineData("""{"workingDirectory":"relative\\dir","targets":[]}""")]
    [InlineData("""{"workingDirectory":"C:\\w","targets":[{"path":"a.md","line":0}]}""")]
    [InlineData("""{"workingDirectory":"C:\\w","targets":[],"wait":true}""")]
    [InlineData("""{"workingDirectory":"C:\\w","targets":[{"path":"bad|name.md"}]}""")]
    [InlineData("""{"workingDirectory":"C:\\w","targets":[{"path":"bad(control)name.md"}]}""")]
    [InlineData("""{"workingDirectory":"C:\\w","targets":[{"path":""}]}""")]
    public async Task InvalidOpenContent_GetsInvalidRequest(string payload)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() || !payload.Contains('|', StringComparison.Ordinal), "Only Windows refuses a | in a name.");
        await using (NamedPipeClientStream pipe = await ConnectRawAfterHelloAsync(_identity))
        {
            await SendJsonAsync(pipe, Native($$"""{"v":1,"type":"open","payload":{{payload}}}""").Replace("(control)", @"\u0001", StringComparison.Ordinal));
            Assert.Equal(IpcProtocol.ErrorCodes.InvalidRequest, await ReceiveErrorCodeAsync(pipe));
        }

        Assert.False(_shell.TryGetRequest(out _));
        await AssertServerStillServesAsync();
    }

    [Theory]
    [InlineData("""{"workingDirectory":"C:\\w"}""")]
    [InlineData("""{"workingDirectory":"C:\\w","targets":null}""")]
    [InlineData("""{"workingDirectory":"C:\\w","targets":[null]}""")]
    [InlineData("""{"workingDirectory":"C:\\w","targets":[{"line":3}]}""")]
    [InlineData("""{"workingDirectory":null,"targets":[]}""")]
    public async Task StructurallyInvalidOpen_GetsMalformedOrInvalid(string payload)
    {
        await using (NamedPipeClientStream pipe = await ConnectRawAfterHelloAsync(_identity))
        {
            await SendJsonAsync(pipe, Native($$"""{"v":1,"type":"open","payload":{{payload}}}"""));
            Assert.Contains(await ReceiveErrorCodeAsync(pipe), new[] { IpcProtocol.ErrorCodes.Malformed, IpcProtocol.ErrorCodes.InvalidRequest });
        }

        Assert.False(_shell.TryGetRequest(out _));
        await AssertServerStillServesAsync();
    }

    [Fact]
    public async Task RelativeTargetFromARawClient_ResolvesAgainstTheClientsWorkingDirectory()
    {
        await using (NamedPipeClientStream pipe = await ConnectRawAfterHelloAsync(_identity))
        {
            await SendJsonAsync(pipe, Native("""{"v":1,"type":"open","payload":{"workingDirectory":"C:\\client\\cwd","targets":[{"path":"..\\a.md","line":4}]}}"""));
            (string type, _) = (await ReceiveAsync(pipe))!.Value;
            Assert.Equal("opened", type);
        }

        Assert.Equal(new OpenTarget(Native(@"C:\client\a.md"), 4), Assert.Single((await _shell.NextRequestAsync()).Targets));
    }

    [Fact]
    public async Task SilentClient_TimesOut_AndTheServerKeepsServing()
    {
        string name = NewIdentity().PipeName;
        await using InstanceServer server = InstanceServer.Start(
            name,
            _shell.HandleAsync,
            // The same timeout applies to the real client below, which must finish its own handshake in time: 200 ms was shorter
            // than a connect takes under full-suite load (up to ~0.8 s measured in folio-j45), so the test failed for the wrong
            // reason (folio-dqj). The silent client still has to time out, so this costs the test 2 s.
            new InstanceServerOptions { HandshakeTimeout = TimeSpan.FromSeconds(2) });

        NamedPipeClientStream pipe = CurrentUserPipe.CreateClient(name);
        await using (pipe)
        {
            await CurrentUserPipe.ConnectAsync(pipe, Guard, Ct);
            Assert.Equal(IpcProtocol.ErrorCodes.Timeout, await ReceiveErrorCodeAsync(pipe));
        }

        await using InstanceClient client = await InstanceClient.ConnectAsync(name, Guard, Guard, Ct);
        Assert.Equal(ExitCodes.Success, await client.ForwardAsync(Launch(), Guard, Ct));
    }
}
