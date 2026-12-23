using System.Text.Json;
using Folio.Core.CommandLine;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// <c>folio mcp</c> end to end (folio-8mi, ADR 0710 to 0714): the official SDK's stdio client starts the real Folio.exe in
/// mcp mode, which starts a real background Folio (no Folio runs for this private data directory yet) and drives it over the
/// pipe. Every Folio started here runs in no-activate mode with a private data directory (ADR 0114), and the assembly's
/// foreground guard fails the test if any Folio window takes the foreground. The files are copies of fixtures or written
/// here, in a temporary folder; their bytes are compared afterwards (display only, SPEC 5.3).
/// </summary>
public class McpServerTests
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(90);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonElement> CallAsync(McpClient client, string tool, Dictionary<string, object?> arguments)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(CallTimeout);
        CallToolResult result = await client.CallToolAsync(tool, arguments, cancellationToken: limit.Token);
        Assert.NotNull(result.StructuredContent);
        Assert.True(result.IsError != true, $"{tool} failed: {result.StructuredContent.Value.GetRawText()}");
        return result.StructuredContent.Value;
    }

    [Fact]
    public async Task Folio_mcp_opens_reports_lists_reveals_and_closes_without_changing_the_files()
    {
        using var workspace = new TestWorkspace();
        string fixture = workspace.CopyFixture("markdown", "relative-links-images.md");
        string broken = Path.Combine(workspace.Root, "broken math.md");
        await File.WriteAllBytesAsync(broken, "# Broken\r\n\r\n$$\r\n\\frac{1}{\r\n$$\r\n\r\nEnd without newline"u8.ToArray(), Ct);
        byte[] fixtureBefore = await File.ReadAllBytesAsync(fixture, Ct);
        byte[] brokenBefore = await File.ReadAllBytesAsync(broken, Ct);
        DateTime fixtureWritten = File.GetLastWriteTimeUtc(fixture);
        DateTime brokenWritten = File.GetLastWriteTimeUtc(broken);

        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "folio",
            Command = FolioApp.LocateExe(),
            Arguments = ["mcp", "--data-dir", workspace.DataDir],
            WorkingDirectory = workspace.Root,
            EnvironmentVariables = new Dictionary<string, string?>
            {
                ["FOLIO_NO_ACTIVATE"] = "1",
                [TestMonitor.EnvironmentVariable] = FolioApp.TestMonitorValue,
            },
            ShutdownTimeout = TimeSpan.FromSeconds(10),
        });

        FolioApp? primary = null;
        try
        {
            McpClient client = await McpClient.CreateAsync(transport, cancellationToken: Ct);
            await using (client)
            {
                Assert.Equal("folio", client.ServerInfo?.Name);
                IList<McpClientTool> tools = await client.ListToolsAsync(cancellationToken: Ct);
                Assert.Equal(["open", "render_report", "list_tabs", "close", "reveal", "screenshot", "list_comments", "reply_to_comment"], tools.Select(t => t.Name));

                // Nothing runs for this data directory yet: list_tabs says so and does not start Folio.
                JsonElement before = await CallAsync(client, "list_tabs", []);
                Assert.False(before.GetProperty("folio_running").GetBoolean());

                // Comments come from the store in this data directory, which holds none, and need no running Folio (ADR 0869).
                JsonElement comments = await CallAsync(client, "list_comments", new() { ["path"] = fixture });
                Assert.Equal(0, comments.GetProperty("files").GetArrayLength());

                // open starts a background Folio and returns once the document has rendered.
                JsonElement opened = await CallAsync(client, "open", new() { ["path"] = fixture, ["view"] = "rendered", ["wait_for_render_ms"] = 60000 });
                Assert.Equal(fixture, opened.GetProperty("tab").GetProperty("path").GetString());
                Assert.Equal("rendered", opened.GetProperty("tab").GetProperty("view").GetString());
                Assert.False(opened.GetProperty("already_open").GetBoolean());
                Assert.Equal("complete", opened.GetProperty("render").GetString());
                int primaryId = FolioApp.WaitForPrimaryProcessId(workspace.DataDir);
                primary = FolioApp.Attach(primaryId);
                FolioApp.WaitForTabs(primary.WaitForWindow(), "relative-links-images.md");

                // The remote image is reported, blocked, with its source line (line 13 of the fixture).
                JsonElement report = await CallAsync(client, "render_report", new() { ["path"] = fixture });
                Assert.Equal("complete", report.GetProperty("state").GetString());
                Assert.True(report.GetProperty("remote_images_blocked").GetInt32() >= 1);
                JsonElement remote = report.GetProperty("problems").EnumerateArray()
                    .Single(p => p.TryGetProperty("source", out JsonElement s) && s.GetString() == "https://example.com/remote-image.png");
                Assert.Equal("image", remote.GetProperty("kind").GetString());
                Assert.Equal(13, remote.GetProperty("line").GetInt32());

                // A second file in split view: the KaTeX error comes back with the line of its block.
                JsonElement second = await CallAsync(client, "open", new() { ["path"] = broken, ["view"] = "split", ["line"] = 4 });
                Assert.Equal("complete", second.GetProperty("render").GetString());
                JsonElement mathReport = await CallAsync(client, "render_report", new() { ["path"] = broken });
                JsonElement math = Assert.Single(mathReport.GetProperty("problems").EnumerateArray());
                Assert.Equal("math", math.GetProperty("kind").GetString());
                Assert.Equal(3, math.GetProperty("line").GetInt32());
                Assert.Contains("\\frac{1}{", math.GetProperty("source").GetString(), StringComparison.Ordinal);
                Assert.Equal(1, mathReport.GetProperty("block_errors").GetInt32());

                // Opening it again selects the tab instead of opening a second one.
                JsonElement again = await CallAsync(client, "open", new() { ["path"] = fixture });
                Assert.True(again.GetProperty("already_open").GetBoolean());

                JsonElement tabs = await CallAsync(client, "list_tabs", []);
                Assert.True(tabs.GetProperty("folio_running").GetBoolean());
                Assert.Equal([fixture, broken], tabs.GetProperty("tabs").EnumerateArray().Select(t => t.GetProperty("path").GetString()));
                Assert.All(tabs.GetProperty("tabs").EnumerateArray(), t => Assert.False(t.GetProperty("unsaved_changes").GetBoolean()));

                JsonElement revealed = await CallAsync(client, "reveal", new() { ["path"] = broken, ["line"] = 1 });
                Assert.True(revealed.GetProperty("tab").GetProperty("selected").GetBoolean());

                await CallAsync(client, "close", new() { ["path"] = fixture });
                JsonElement after = await CallAsync(client, "list_tabs", []);
                Assert.Equal([broken], after.GetProperty("tabs").EnumerateArray().Select(t => t.GetProperty("path").GetString()));

                // Untrusted input is refused before Folio sees it.
                CallToolResult refused = await client.CallToolAsync("open", new Dictionary<string, object?> { ["path"] = @"\\localhost\c$\x.md" }, cancellationToken: Ct);
                Assert.True(refused.IsError);
                Assert.Equal("invalid_argument", refused.StructuredContent!.Value.GetProperty("error").GetProperty("code").GetString());
            }

            // The MCP session ended (as when Claude Code exits); the user's Folio keeps running.
            Assert.NotNull(primary);
            Assert.False(primary.Application.HasExited, "Ending the MCP session must not end Folio");
        }
        finally
        {
            primary?.Dispose();
        }

        Assert.Equal(fixtureBefore, await File.ReadAllBytesAsync(fixture, Ct));
        Assert.Equal(brokenBefore, await File.ReadAllBytesAsync(broken, Ct));
        Assert.Equal(fixtureWritten, File.GetLastWriteTimeUtc(fixture));
        Assert.Equal(brokenWritten, File.GetLastWriteTimeUtc(broken));
    }
}
