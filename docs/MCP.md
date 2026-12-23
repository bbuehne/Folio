# Folio for AI agents: `folio mcp`

`folio mcp` runs a small [Model Context Protocol](https://modelcontextprotocol.io) server that lets an AI agent such as
Claude Code show files to you in Folio and find out what went wrong when they render. It only **displays** files: it
never edits, saves or deletes your documents. To change a file the agent edits it on disk, and Folio shows the change live.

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
| `render_report` | Lists the problems in the rendered view of an open Markdown file: Mermaid diagrams, math (KaTeX), Vega charts and maps that failed, with their error and source line; images that were left out (remote content blocked, outside the document's folder, missing) and refused links. A note says so when the tab shows an older version than the file on disk. |
| `list_tabs` | Lists the open tabs: path, title, view, format, which tab is selected, whether a tab has unsaved changes, and whether the user put its updates on hold (`updates_on_hold`: the tab may then show an older version than the file). Does not start Folio. |
| `reveal` | Selects the tab of an open file and moves the caret to a line. |
| `close` | Closes the tab of a file. A tab with unsaved changes is never closed and nothing is discarded: the call fails with `unsaved_changes` and the tab stays open for you. |
| `screenshot` | Returns a PNG picture of what a tab shows now: the page of the tab (rendered view, editor, or both in split view; an HTML document's isolated view as shown). Choose the tab by `path`, by `window` (its selected tab), or neither (the selected tab of the most recently active window). Optional `view` (`raw`, `rendered` or `split`) only checks what the tab shows; it never switches it. **Folio asks you first** (see below). |
| `list_comments` | Lists the open comments you wrote on passages of a document, or of every document below a folder, with where each passage is in the file now. Optional: `include_resolved`. Works when Folio is not running. |
| `reply_to_comment` | Adds the agent's answer to one of your comments and, with `resolve`, marks it as resolved. It cannot create, change, delete or reopen comments. |

You write the comments in Folio with Edit > Add Comment; see [Review comments](USER_GUIDE.md#review-comments) in the user guide. What an agent
reads through `list_comments`, the commented passages included, usually goes to its model service.

Errors come back as tool results the agent can read, for example `not_open: 'C:\docs\a.md' is not open in Folio. Use open
to show it first.`

## Screenshots: Folio asks you once per session

The first time an agent session asks for a screenshot, a bar appears in your most recently active Folio window:
"Claude session *client name* asks to see screenshots of Folio's pages", with **Allow screenshots for this session** and
**Deny**. The window's taskbar button flashes and the Inbox badge counts the question; Folio does not come to the front
and does not take your keyboard focus.

- **Allow** holds for that agent session (one MCP connection) until it disconnects. A new session, or Folio after a
  restart, asks again.
- **Deny** refuses that session's screenshots from now on, without asking again, until it reconnects.
- **No answer within 60 seconds** refuses the screenshot. Nothing is remembered, so the next screenshot asks again.
- Several sessions that ask at once wait in turn ("Request 1 of 3"). Several screenshots from one session share one
  question.
- Nothing is captured while the question is open.

What leaves your computer: the PNG goes to the agent session, which normally sends it to its model service (for Claude
Code, Anthropic's API) as part of the conversation. It shows only the page of one Folio tab as it is on screen, never
the rest of your screen, other windows or other tabs. It can show anything in that page, including text you have not
saved. The picture is at most 1568 pixels on its long side, about 1.15 megapixels in all, and at most 700 KB; a larger
page is scaled down.

Folio never restores, resizes, focuses or brings forward a window for a screenshot. A minimized or hidden window, or a
tab that is not the selected tab of its window, fails with `not_visible`; the agent can select the tab with `open`,
but restoring a minimized window is up to you.

## What it will not do

- **No editing or saving.** None of the tools writes to a document; replies to comments go into Folio's own data folder. Closing never discards unsaved edits.
- **No keyboard focus.** Folio does not take the foreground when an agent opens a file: a new window appears without
  activation, a minimized window is restored without activation, and a window behind others stays there. When `open`
  has to start Folio, the windows of your last session come back the same way, behind your work, and any notice about
  that session waits until you click a Folio window. Switch to Folio yourself when you want to look: the first click, the
  taskbar or launching Folio makes it behave as usual again.
- **Local files only.** Paths must be absolute paths on a local drive (`C:\...`). Network paths (`\\server\share\...`),
  device paths and alternate data streams are refused before Folio looks at them. Only file types Folio supports are
  opened (Markdown, HTML, CSV/TSV, LaTeX, logs, Jupyter notebooks, images (PNG, JPEG, GIF, WebP,
  SVG), plain text and common code files); other binary files and very large files are refused.
- **No network.** The server talks to the agent over standard input and output only, and to Folio over Folio's own
  named pipe, which only your Windows account at the same elevation can use.
- **HTML stays isolated.** HTML documents render in Folio's isolated view, which has no connection to Folio. Their
  `render_report` says `isolated` and lists no problems, rather than opening a channel into the page.

## Notes

- `render_report` reports what the tab shows now. A tab in raw view renders nothing (`state: hidden`); open it with
  `view: rendered` or `split` first. A tab that is not the selected tab of its window is reported without waiting.
- When an agent session ends, Folio keeps running with the files it showed.
- "Wait until the user closes the tab" is not available (ADR 0715); an agent can poll `list_tabs` instead.

Design records: [ADR 0710](decisions/0710-built-in-mcp-server.md) to [ADR 0715](decisions/0715-screenshot-and-wait-for-close-deferred.md) (its
amendment covers screenshots).
