using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Folio.Core.Mcp;

/// <summary>
/// The MCP server of <c>folio mcp</c> (ADR 0710): the official C# SDK's server over a pair of streams (standard input and
/// output in the real process, in-memory pipes in tests), with the tools of <see cref="FolioMcpTools"/> as low-level
/// <c>tools/list</c> and <c>tools/call</c> handlers, so the schemas are exactly the ones written there. Nothing else is
/// offered (no resources, prompts or sampling). The output stream carries only MCP messages; diagnostics go to the logger.
/// </summary>
public static class FolioMcpServer
{
    /// <summary>The server's name in <c>initialize</c>.</summary>
    public const string Name = "folio";

    /// <summary>Sent to the client in <c>initialize</c>: how the tools fit together.</summary>
    public static readonly string Instructions =
        $"Folio is the user's {(SystemWords.SystemName == "Windows" ? "Windows" : "Mac")} viewer for Markdown, HTML, CSV and other text files. Use open to show a file the user " +
        "should look at (it starts Folio if needed and returns once the file has rendered), render_report to find Mermaid, math, " +
        "chart and image problems in a rendered Markdown file with their source lines, list_tabs to see what is open, reveal to " +
        "point at a line, close to close a tab you opened, and screenshot to see a tab as the user sees it (the user is asked once per " +
        "session). These tools only display files: to change a file, edit it on disk; " +
        "Folio shows the change live. The person can comment on passages of a document in Folio: list_comments gives their open comments for a " +
        "file or folder (also when Folio is not running), and reply_to_comment answers one and can mark it as resolved. Look for " +
        "comments when the person mentions them or asks you to go through their remarks.";

    /// <summary>The server options with the Folio tools; used by <see cref="RunAsync"/> and by tests that host the server themselves.</summary>
    public static McpServerOptions CreateOptions(FolioMcpTools tools, string version)
    {
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(version);
        return new McpServerOptions
        {
            ServerInfo = new Implementation { Name = Name, Title = "Folio", Version = version },
            ServerInstructions = Instructions,
            Handlers = new McpServerHandlers
            {
                ListToolsHandler = (_, _) => ValueTask.FromResult(new ListToolsResult { Tools = FolioMcpTools.Definitions }),
                CallToolHandler = async (request, cancellationToken) =>
                    await tools.CallAsync(request.Params?.Name, request.Params?.Arguments, ClientName(request.Server.ClientInfo), cancellationToken)
                        .ConfigureAwait(false),
            },
        };
    }

    /// <summary>"claude-code 2.1.0": the client's name and version from <c>initialize</c>, or null when it sent none.</summary>
    internal static string? ClientName(Implementation? client) =>
        client is null ? null : string.IsNullOrWhiteSpace(client.Version) ? client.Name : client.Name + " " + client.Version;

    /// <summary>Serves MCP on <paramref name="input"/>/<paramref name="output"/> until the client closes the input or
    /// <paramref name="cancellationToken"/> is cancelled.</summary>
    public static async Task RunAsync(
        Stream input, Stream output, FolioMcpTools tools, string version, ILoggerFactory? loggerFactory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        var transport = new StreamServerTransport(input, output, Name, loggerFactory);
        await using (transport.ConfigureAwait(false))
        {
            McpServer server = McpServer.Create(transport, CreateOptions(tools, version), loggerFactory);
            await using (server.ConfigureAwait(false))
            {
                await server.RunAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
