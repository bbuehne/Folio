# Folio for AI agents: `folio mcp`

`folio mcp` runs a small [Model Context Protocol](https://modelcontextprotocol.io) server that lets an AI agent such as
Claude Code show files to you in Folio and find out what went wrong when they render. It only **displays** files: it
never edits, saves or deletes anything. To change a file the agent edits it on disk, and Folio shows the change live.

## Add Folio to Claude Code

```
claude mcp add folio -- folio mcp
```

`folio` must be on your `PATH` (or give the full path to `Folio.exe`). Claude Code starts `folio mcp` itself when it needs
it; you do not run it by hand. If you run it in a terminal it prints a one-line explanation and exits.

Other MCP clients: configure a stdio server with the command `folio` and the argument `mcp`. To use a separate data folder
(for example for testing) add `--data-dir <folder>` after `mcp`.

## The tools

| Tool | What it does |
|---|---|
| `open` | Shows a file in Folio and waits until it has rendered. Starts Folio in the background if it is not running. If the file is already open, its tab is selected instead. Optional: `line` (move the caret there), `view` (`raw`, `rendered` or `split`), `wait_for_render_ms` (default 30000, 0 to not wait). |
| `render_report` | Lists the problems in the rendered view of an open Markdown file: Mermaid diagrams, math (KaTeX), Vega charts and maps that failed, with their error and source line; images that were left out (remote content blocked, outside the document's folder, missing) and refused links. |
| `list_tabs` | Lists the open tabs: path, title, view, format, which tab is selected, and whether a tab has unsaved changes. Does not start Folio. |
| `reveal` | Selects the tab of an open file and moves the caret to a line. |
| `close` | Closes the tab of a file. A tab with unsaved changes is never closed and nothing is discarded: the call fails with `unsaved_changes` and the tab stays open for you. |

Errors come back as tool results the agent can read, for example `not_open: 'C:\docs\a.md' is not open in Folio. Use open
to show it first.`

## What it will not do

- **No editing or saving.** None of the tools writes to a file. Closing never discards unsaved edits.
- **No keyboard focus.** Folio does not take the foreground when an agent opens a file: a new window appears without
  activation, a minimized window is restored without activation, and a window behind others stays there. When `open`
  has to start Folio, the windows of your last session come back the same way, behind your work, and any notice about
  that session waits until you click a Folio window. Switch to Folio yourself when you want to look: the first click, the
  taskbar or launching Folio makes it behave as usual again.
- **Local files only.** Paths must be absolute paths on a local drive (`C:\...`). Network paths (`\\server\share\...`),
  device paths and alternate data streams are refused before Folio looks at them. Only file types Folio supports are
  opened (Markdown, HTML, CSV/TSV, LaTeX, plain text and common code files); binary and very large files are refused.
- **No network.** The server talks to the agent over standard input and output only, and to Folio over Folio's own
  named pipe, which only your Windows account at the same elevation can use.
- **HTML stays isolated.** HTML documents render in Folio's isolated view, which has no connection to Folio. Their
  `render_report` says `isolated` and lists no problems, rather than opening a channel into the page.

## Notes

- `render_report` reports what the tab shows now. A tab in raw view renders nothing (`state: hidden`); open it with
  `view: rendered` or `split` first. A tab that is not the selected tab of its window is reported without waiting.
- When an agent session ends, Folio keeps running with the files it showed.
- Screenshots and "wait until the user closes the tab" are not available yet (ADR 0715).

Design records: [ADR 0710](decisions/0710-built-in-mcp-server.md) to [ADR 0715](decisions/0715-screenshot-and-wait-for-close-deferred.md).
