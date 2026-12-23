using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Folio.Core.Paths;
using Xunit;

namespace Folio.Core.Tests.Ipc;

/// <summary>Shared helpers. Every test uses its own data directory, hence its own identity, mutex and
/// pipe, so tests run in parallel without seeing each other or a real Folio.</summary>
internal static class IpcTestSupport
{
    /// <summary>Failure guard only: operations normally finish in milliseconds.</summary>
    public static readonly TimeSpan Guard = TimeSpan.FromSeconds(30);

    public static string NewDataDir() =>
        Path.Combine(Path.GetTempPath(), "folio-ipc-tests", Guid.NewGuid().ToString("N"));

    /// <summary>Why a test about the pipe rules of Windows is skipped elsewhere.</summary>
    public const string WindowsPipeSecurity =
        "Access control lists, tokens, impersonation and integrity levels are Windows features. MacInstanceTests covers the socket of a Mac.";

    /// <summary>On Windows <paramref name="text"/> itself. Elsewhere every Windows path in it (also in JSON, with doubled
    /// backslashes) becomes a full path there: <c>C:\work\a.md</c> is <c>/C/work/a.md</c>. The protocol only takes full paths.</summary>
    public static string Native(string text) => OperatingSystem.IsWindows()
        ? text
        : Regex.Replace(text, @"\b([A-Za-z]):(?=[\\/])", "/$1", RegexOptions.CultureInvariant).Replace(@"\\", "/", StringComparison.Ordinal).Replace('\\', '/');

    public static AppPaths PathsFor(string dataDir) =>
        AppPaths.Resolve(dataDir, _ => null, _ => throw new InvalidOperationException("Known folders are not used with an override."));

    public static InstanceIdentity NewIdentity() => InstanceIdentity.ForCurrentProcess(PathsFor(NewDataDir()));

    public static LaunchOptions Launch(bool wait = false, bool newWindow = false, params string[] paths) =>
        new(Native(@"C:\work"),
            [.. (paths.Length == 0 ? [Native(@"C:\work\a.md")] : paths).Select(p => new OpenTarget(p, null))],
            newWindow,
            wait,
            dataDir: null);

    public static Task<InstanceClient> ConnectAsync(InstanceIdentity identity) =>
        InstanceClient.ConnectAsync(identity.PipeName, Guard, Guard, TestContext.Current.CancellationToken);

    /// <summary>Connects without speaking the protocol, for malformed-input tests.</summary>
    public static async Task<NamedPipeClientStream> ConnectRawAsync(InstanceIdentity identity)
    {
        // The product's pipe check (owner = token user), so the helper also works in an elevated test run (folio-72m.33).
        NamedPipeClientStream pipe = CurrentUserPipe.CreateClient(identity.PipeName);
        await CurrentUserPipe.ConnectAsync(pipe, Guard, TestContext.Current.CancellationToken);
        return pipe;
    }

    public static async Task SendJsonAsync(Stream stream, string json)
    {
        await IpcFraming.WriteFrameAsync(stream, Encoding.UTF8.GetBytes(json), IpcProtocol.MaxMessageBytes, TestContext.Current.CancellationToken);
    }

    public static async Task SendRawAsync(Stream stream, byte[] bytes)
    {
        await stream.WriteAsync(bytes, TestContext.Current.CancellationToken);
        await stream.FlushAsync(TestContext.Current.CancellationToken);
    }

    public static byte[] Header(uint length)
    {
        byte[] header = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(header, length);
        return header;
    }

    /// <summary>Reads one frame and returns (type, payload) of its envelope, or null at end of stream.</summary>
    public static async Task<(string Type, JsonElement Payload)?> ReceiveAsync(Stream stream)
    {
        byte[]? body = await IpcFraming.ReadFrameAsync(stream, IpcProtocol.MaxMessageBytes, TestContext.Current.CancellationToken)
            .AsTask().WaitAsync(Guard, TestContext.Current.CancellationToken);
        if (body is null)
        {
            return null;
        }

        using JsonDocument doc = JsonDocument.Parse(body);
        return (doc.RootElement.GetProperty("type").GetString()!, doc.RootElement.GetProperty("payload").Clone());
    }

    public static async Task<string> ReceiveErrorCodeAsync(Stream stream)
    {
        (string type, JsonElement payload) = await ReceiveAsync(stream) ?? throw new Xunit.Sdk.XunitException("The server closed without replying.");
        Assert.Equal("error", type);
        return payload.GetProperty("code").GetString()!;
    }

    public const string HelloV1 = """{"v":1,"type":"hello","payload":{"minVersion":1,"maxVersion":1,"clientProcessId":4242}}""";

    /// <summary>Connects raw and completes the hello/welcome exchange.</summary>
    public static async Task<NamedPipeClientStream> ConnectRawAfterHelloAsync(InstanceIdentity identity)
    {
        NamedPipeClientStream pipe = await ConnectRawAsync(identity);
        await SendJsonAsync(pipe, HelloV1);
        (string type, _) = (await ReceiveAsync(pipe))!.Value;
        Assert.Equal("welcome", type);
        return pipe;
    }
}

/// <summary>A stand-in for the WPF shell: records requests; optionally completes waits itself.</summary>
internal sealed class FakeShell
{
    private readonly Channel<OpenRequest> _requests = Channel.CreateUnbounded<OpenRequest>();

    public Func<OpenRequest, Task>? OnOpen { get; set; }

    public Task HandleAsync(OpenRequest request, CancellationToken cancellationToken)
    {
        // Run the scripted behaviour first so a test that sees the request also sees its effects;
        // record the request even when the behaviour throws.
        try
        {
            return OnOpen?.Invoke(request) ?? Task.CompletedTask;
        }
        finally
        {
            _requests.Writer.TryWrite(request);
        }
    }

    public async Task<OpenRequest> NextRequestAsync() =>
        await _requests.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask()
            .WaitAsync(IpcTestSupport.Guard, TestContext.Current.CancellationToken);

    public bool TryGetRequest(out OpenRequest? request) => _requests.Reader.TryRead(out request);
}
