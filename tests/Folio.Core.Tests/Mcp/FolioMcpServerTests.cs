using System.IO.Pipelines;
using System.Text.Json;
using Folio.Core.Ipc;
using Folio.Core.Tests.Ipc;
using Folio.Core.Mcp;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;
using static Folio.Core.Tests.Ipc.IpcTestSupport;

namespace Folio.Core.Tests.Mcp;

/// <summary>
/// The folio mcp server end to end in process (ADR 0710): the official SDK's client talks to <see cref="FolioMcpServer"/>
/// over in-memory streams, and in the last test the server forwards over the real instance pipe to a display endpoint.
/// </summary>
public sealed class FolioMcpServerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<T> WithServerAsync<T>(IFolioDisplay display, Func<McpClient, Task<T>> test, McpClientOptions? clientOptions = null)
    {
        var toServer = new Pipe();
        var toClient = new Pipe();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        Task server = FolioMcpServer.RunAsync(
            toServer.Reader.AsStream(), toClient.Writer.AsStream(), new FolioMcpTools(display, _ => true, _ => false), "1.2.3-test", null, stop.Token);
        try
        {
            McpClient client = await McpClient.CreateAsync(
                new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream()), clientOptions, cancellationToken: Ct);
            await using (client)
            {
                return await test(client);
            }
        }
        finally
        {
            await stop.CancelAsync();
            await toServer.Writer.CompleteAsync();
            try
            {
                await server.WaitAsync(Guard, Ct);
            }
            catch (OperationCanceledException)
            {
                // the server stops when its token is cancelled
            }
        }
    }

    [Fact]
    public async Task Initialize_NamesTheServer_AndGivesInstructions_AndOffersOnlyTools()
    {
        (Implementation? info, string? instructions, ServerCapabilities? caps) = await WithServerAsync(
            new FakeDisplay(), client => Task.FromResult((client.ServerInfo, client.ServerInstructions, client.ServerCapabilities)));

        Assert.NotNull(info);
        Assert.Equal(FolioMcpServer.Name, info.Name);
        Assert.Equal("1.2.3-test", info.Version);
        Assert.Equal(FolioMcpServer.Instructions, instructions);
        Assert.NotNull(caps);
        Assert.NotNull(caps.Tools);
        Assert.Null(caps.Resources);
        Assert.Null(caps.Prompts);
    }

    [Fact]
    public async Task ListTools_ReturnsTheDefinitionsWithTheirSchemas()
    {
        IList<McpClientTool> tools = await WithServerAsync(new FakeDisplay(), async client => await client.ListToolsAsync(cancellationToken: Ct));

        Assert.Equal(["open", "render_report", "list_tabs", "close", "reveal", "screenshot", "list_comments", "reply_to_comment"], tools.Select(t => t.Name));
        JsonElement openSchema = tools[0].ProtocolTool.InputSchema;
        Assert.Equal(["path"], openSchema.GetProperty("required").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(["raw", "rendered", "split"], openSchema.GetProperty("properties").GetProperty("view").GetProperty("enum").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task CallTool_RoundTripsResultsAndErrors()
    {
        var display = new FakeDisplay();
        (CallToolResult opened, CallToolResult refused, CallToolResult unknown) = await WithServerAsync(display, async client =>
        {
            CallToolResult ok = await client.CallToolAsync("open", new Dictionary<string, object?> { ["path"] = @"C:\docs\notes.md", ["line"] = 3 }, cancellationToken: Ct);
            CallToolResult bad = await client.CallToolAsync("open", new Dictionary<string, object?> { ["path"] = @"\\server\share\x.md" }, cancellationToken: Ct);
            CallToolResult none = await client.CallToolAsync("format_disk", new Dictionary<string, object?>(), cancellationToken: Ct);
            return (ok, bad, none);
        });

        Assert.NotEqual(true, opened.IsError);
        Assert.Equal(@"C:\docs\notes.md", opened.StructuredContent!.Value.GetProperty("tab").GetProperty("path").GetString());
        Assert.Equal(3, Assert.Single(display.Opens).Line);

        Assert.True(refused.IsError);
        Assert.Equal(FolioMcpTools.ErrorCodes.InvalidArgument, refused.StructuredContent!.Value.GetProperty("error").GetProperty("code").GetString());
        Assert.True(unknown.IsError);
        Assert.Equal(FolioMcpTools.ErrorCodes.UnknownTool, unknown.StructuredContent!.Value.GetProperty("error").GetProperty("code").GetString());
        Assert.Single(display.Opens); // the refused call never reached Folio
    }

    [Fact]
    public async Task Screenshot_ReturnsAnImageBlock_AndPassesTheClientsNameAndOneSessionId()
    {
        var display = new FakeDisplay();
        (CallToolResult first, CallToolResult second) = await WithServerAsync(
            display,
            async client =>
            {
                CallToolResult a = await client.CallToolAsync("screenshot", new Dictionary<string, object?> { ["path"] = @"C:\docs\notes.md" }, cancellationToken: Ct);
                CallToolResult b = await client.CallToolAsync("screenshot", new Dictionary<string, object?>(), cancellationToken: Ct);
                return (a, b);
            },
            new McpClientOptions { ClientInfo = new Implementation { Name = "test-client", Version = "9.9" } });

        Assert.NotEqual(true, first.IsError);
        ImageContentBlock image = Assert.IsType<ImageContentBlock>(first.Content[1]);
        Assert.Equal("image/png", image.MimeType);
        Assert.Equal(FakeDisplay.OnePixelPng, image.DecodedData.ToArray());
        Assert.Equal(1, first.StructuredContent!.Value.GetProperty("width").GetInt32());
        Assert.NotEqual(true, second.IsError);

        DisplayScreenshotCommand[] calls = [.. display.Screenshots];
        Assert.Equal(2, calls.Length);
        Assert.All(calls, c => Assert.Equal("test-client 9.9", c.Client));
        Assert.Equal(calls[0].Session, calls[1].Session); // one connection, one session
        Assert.True(DisplayEndpoint.IsSessionId(calls[0].Session));
    }

    [Fact]
    public async Task ThroughTheInstancePipe_ToolsReachTheDisplayEndpoint()
    {
        // A primary (mutex + pipe server with the display endpoint), as the shell runs it.
        InstanceIdentity identity = NewIdentity();
        var handler = new FakeDisplay();
        await using InstanceLaunch primary = await SingleInstance.StartAsync(
            identity,
            new FakeShell().HandleAsync,
            new SingleInstanceOptions { Server = new InstanceServerOptions { Display = new DisplayEndpoint(handler) } },
            Ct);
        Assert.True(primary.IsPrimary);
        int started = 0;
        var display = new PipeFolioDisplay(identity, () =>
        {
            started++;
            throw new InvalidOperationException("a primary already runs; nothing may be started");
        });

        (CallToolResult list, CallToolResult close) = await WithServerAsync(display, async client =>
        {
            CallToolResult tabs = await client.CallToolAsync("list_tabs", new Dictionary<string, object?>(), cancellationToken: Ct);
            handler.Failure = new DisplayException(DisplayProtocol.ErrorCodes.UnsavedChanges, "It has unsaved changes, so it was left open.");
            CallToolResult closed = await client.CallToolAsync("close", new Dictionary<string, object?> { ["path"] = @"C:\docs\notes.md" }, cancellationToken: Ct);
            return (tabs, closed);
        });

        Assert.True(list.StructuredContent!.Value.GetProperty("folio_running").GetBoolean());
        Assert.Equal(@"C:\docs\notes.md", list.StructuredContent.Value.GetProperty("tabs")[0].GetProperty("path").GetString());
        Assert.True(close.IsError);
        Assert.Equal(FolioMcpTools.ErrorCodes.UnsavedChanges, close.StructuredContent!.Value.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(0, started);
    }

    [Fact]
    public async Task PipeFolioDisplay_WithNoFolioRunning_ListsNothing_AndDoesNotStartOne()
    {
        int started = 0;
        var display = new PipeFolioDisplay(NewIdentity(), () =>
        {
            started++;
            throw new InvalidOperationException("must not start Folio for list_tabs");
        });

        CallToolResult result = await new FolioMcpTools(display).CallAsync("list_tabs", new Dictionary<string, JsonElement>(), Ct);
        CallToolResult report = await new FolioMcpTools(display).CallAsync(
            "render_report", new Dictionary<string, JsonElement> { ["path"] = JsonSerializer.SerializeToElement(@"C:\docs\notes.md") }, Ct);

        Assert.False(result.StructuredContent!.Value.GetProperty("folio_running").GetBoolean());
        Assert.Equal(FolioMcpTools.ErrorCodes.FolioNotRunning, report.StructuredContent!.Value.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(0, started);
    }
}
