# 0710. Built-in MCP server: `folio mcp` on stdio, official C# SDK, logic in Core

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-8mi (SPEC 5.9, owner decision q8)

## Context

SPEC 5.9 asks for `folio mcp`: a local stdio MCP server that an agent (Claude Code: `claude mcp add folio -- folio mcp`)
starts, which forwards to the running Folio over the existing current-user named pipe and starts Folio when it is not
running. Display only (SPEC 5.3), no network listener, user-HTML isolation unchanged. The questions were which MCP
implementation, where the code lives, how the process is started, and how stdout stays clean.

## Decision

- **SDK.** The official C# SDK, **`ModelContextProtocol.Core` 2.4.1** (Apache-2.0; checked with Context7 and the nuspec),
  pinned in `Directory.Packages.props`. Only the core package: no `ModelContextProtocol` hosting package, no generic host,
  no DI. Its net10.0 dependencies are `Microsoft.Extensions.AI.Abstractions` 10.11.0 (MIT) and the `Microsoft.Extensions.*`
  10.0.14 packages Folio already uses. Both shipped packages are listed in `THIRD_PARTY_NOTICES.md`.
- **Low-level handlers.** `FolioMcpServer` builds `McpServerOptions` with a `ListToolsHandler` and a `CallToolHandler`
  only, so each tool's JSON Schema is exactly the one written in `FolioMcpTools` (ADR 0712), not one derived by reflection.
  No resources, prompts, sampling or logging capability. The server sends `serverInfo` `{name: "folio", title: "Folio",
  version: <build>}` and short `instructions`.
- **Layers.** Protocol and tool logic are in `Folio.Core.Mcp` (net10.0, no WPF): `FolioMcpTools` (argument validation,
  results and errors), `FolioMcpServer` (SDK wiring over any pair of streams), `IFolioDisplay` and `PipeFolioDisplay`
  (the pipe client side, ADR 0711). Only the process entry is in the shell: `Folio.App.Wpf/Mcp/McpLaunch.cs`, called
  from `Program.Run` (one `if (options.Mcp)` branch before the `--wait` branch). The architecture tests are unchanged
  and pass.
- **Command line.** `folio mcp` is recognised only when `mcp` is the **first** argument, exactly that word; only
  `--data-dir` may follow (`--help` still shows the help). Anything else after it is a usage error (exit 2), so a typo
  cannot turn into "open a file called --wait". A file named `mcp` is opened with `folio .\mcp` or `folio -- mcp`. The
  help text documents it, with the `claude mcp add` line.
- **Process.** The same `Folio.exe` (WinExe). In mcp mode it checks that standard input and output are real handles; if
  not (started from Explorer or an interactive console) it writes one line to standard error and exits 2. Otherwise it
  takes the raw stdin/stdout streams, replaces `Console.Out` with a null writer so nothing else can write to the MCP
  channel, logs only to the log files, and serves until standard input closes (exit 0). It never becomes the primary.
- **Starting Folio.** Only the `open` tool starts Folio, through the `--wait` mechanism (ADR 0150): look at the mutex,
  start `--background-primary` (detached, no inherited handles, job breakaway) when none runs, connect to whichever
  primary wins. The other tools report "not running" instead of starting Folio to say nothing is open. Because the
  primary is detached and inherits no handles, ending the MCP session (the client closing stdin or killing the server)
  leaves Folio running; the end-to-end test checks this.
- **No network.** Stdio only. The pipe stays current-user, same elevation (ADR 0041).

## Consequences

- `folio mcp` works from any MCP client that starts a stdio server. Running it by hand shows a one-line explanation.
- The SDK ships an analyzer DLL; the build stays at zero warnings.
- A WinExe's standard handles are inherited, not attached: a client that does not redirect them gets the stderr message.
- Revisit if a later SDK version changes the low-level handler API, or if the MCP spec's structured output becomes
  required (then add `outputSchema`, ADR 0712).
