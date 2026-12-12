using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Xunit;
using static Folio.Core.Tests.Bridge.BridgeFixtures;

namespace Folio.Core.Tests.Bridge;

/// <summary>
/// The host's receive path for a large page-to-host payload (folio-8gx.10): a <c>doc.getText</c> response of more than
/// 50 million characters arrives as a carrier plus <c>transfer.chunk</c> events, exactly as the page's client sends it, and
/// is reassembled, checked and deserialized by <see cref="BridgeEndpoint"/>. Runs alone (no parallel tests), so the process's
/// allocation and heap numbers are this test's own.
/// </summary>
[Collection(nameof(PayloadJsonMemoryTests))]
public sealed class BridgeReceiveMemoryTests : IAsyncLifetime
{
    /// <summary>Every awkward kind of text the editor can return: astral pairs, NUL, other C0, CR, LF, CRLF, quotes, backslash, BOM, U+2028.</summary>
    internal const string Pattern = "Ünïcödé äöü 漢字 🙂🙃 \"q\" \\ \0nul \u0001\u001f tab\t cr\r lf\n crlf\r\n \u2028 \uFEFF \uFFFD end\r\n";

    private readonly RecordingTransport _transport = new();
    private readonly List<BridgeDiagnostic> _diagnostics = [];
    private readonly ManualTimeProvider _time = new();
    private BridgeEndpoint? _endpoint;

    private readonly ITestOutputHelper _output;

    public BridgeReceiveMemoryTests(ITestOutputHelper output) => _output = output;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        if (_endpoint is not null) await _endpoint.DisposeAsync();
    }

    internal static string Repeat(string pattern, int chars)
    {
        var sb = new StringBuilder(chars + pattern.Length);
        while (sb.Length < chars) sb.Append(pattern);
        return sb.ToString();
    }

    /// <summary>
    /// The page's frames for a <c>doc.getText</c> response with <paramref name="content"/>. A separate method, so no temporary of
    /// the setup (the payload's JSON text, its chunks) is still on the test's stack when the heap is measured.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (List<string> Frames, long PayloadChars) BuildFrames(string head, string content)
    {
        // The page's JSON.stringify keeps non-ASCII raw and escapes C0 controls, quote and backslash: PayloadJson writes the same form.
        string payloadJson = PayloadJson.Serialize(new DocGetTextResult { Version = 7, Content = content }, BridgeJsonContext.Default.DocGetTextResult);
        return (BridgeEndpointTests.ChunkedFrames(head, payloadJson, (int)ProtocolConstants.ChunkChars), payloadJson.Length);
    }

    [Fact]
    public async Task A_50_MB_doc_getText_response_round_trips_exactly_and_leaves_no_large_buffer_behind()
    {
        _endpoint = await ReadyEndpointAsync(_transport, _diagnostics, _time,
            (int)ProtocolConstants.ChunkChars, (int)ProtocolConstants.MaxMessageBytes, catalogue: null);
        CancellationToken ct = TestContext.Current.CancellationToken;
        Task<DocGetTextResult> getText = _endpoint.RequestAsync(BridgeMessages.DocGetText, new DocGetTextPayload { DocId = "d" }, ct);
        JsonObject request = await _transport.WaitForTypeAsync("doc.getText", "request");

        string content = Repeat(Pattern, 52_000_000);
        string head = $$"""{"v":1,"id":"w-95","kind":"response","type":"doc.getText","correlationId":"{{(string)request["id"]!}}" """.TrimEnd();
        (List<string> frames, long payloadChars) = BuildFrames(head, content);

        long heapBefore = GC.GetTotalMemory(forceFullCollection: true);
        long allocatedBefore = GC.GetTotalAllocatedBytes(precise: true);
        foreach (string frame in frames) await _endpoint.ReceiveAsync(Source, frame);
        DocGetTextResult result = await getText;
        long allocated = GC.GetTotalAllocatedBytes(precise: true) - allocatedBefore;
        long heapAfter = GC.GetTotalMemory(forceFullCollection: true); // the frames are still alive, as before
        GC.KeepAlive(frames);

        Assert.Equal(7, result.Version);
        Assert.True(string.Equals(content, result.Content, StringComparison.Ordinal), "content differs after the round trip");
        long resultBytes = (long)result.Content.Length * 2;
        long retained = heapAfter - heapBefore - resultBytes;
        _output.WriteLine($"payload JSON {payloadChars:N0} chars, content {content.Length:N0} chars ({resultBytes / 1048576} MiB as UTF-16)");
        _output.WriteLine($"allocated during receive: {allocated / 1048576} MiB; heap retained beyond the result after a full GC: {retained / 1048576} MiB");
        if (Environment.GetEnvironmentVariable("FOLIO_MEASURE_OUT") is { Length: > 0 } measureOut)
        {
            // Measurement hook for docs/PERFORMANCE.md: set FOLIO_MEASURE_OUT to a file path to record the numbers.
            File.AppendAllText(measureOut, $"receive: allocated {allocated / 1048576} MiB, retained {retained / 1048576} MiB, payload {payloadChars} chars{Environment.NewLine}");
        }

        // Before folio-8gx.10 this receive allocated 1,090 MiB and left 260 MiB in the shared array pools (Debug, 24 processors);
        // after it, 474 MiB and 4 to 6 MiB. The limits leave room for GC and runtime differences, not for the old path.
        Assert.True(allocated < 640L * 1024 * 1024, $"{allocated / 1048576} MiB allocated while receiving.");
        Assert.True(retained < 64L * 1024 * 1024, $"{retained / 1048576} MiB stayed allocated after receiving.");
        GC.KeepAlive(content);
    }
}
