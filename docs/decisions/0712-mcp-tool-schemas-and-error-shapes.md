# 0712. MCP tool schemas and error shapes

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-8mi (SPEC 5.9)

## Context

The tools of `folio mcp` are called by a model. Their arguments are untrusted and their results are read by a model,
so names, schemas and errors must be exact, small and predictable.

## Decision

**Tools** (all `inputSchema` objects have `additionalProperties: false`; argument names are snake_case):

| Tool | Arguments | Result (`structuredContent`) |
|---|---|---|
| `open` | `path` (required), `line` 1..100000000, `view` `raw`\|`rendered`\|`split`, `wait_for_render_ms` 0..120000 (default 30000) | `{tab, already_open, render}` |
| `render_report` | `path` (required), `wait_for_render_ms` (default 30000) | `{tab, render, state, version?, block_errors, remote_images_blocked, notice?, problems[{kind, line?, message, source?}], problems_omitted, note?}` |
| `list_tabs` | none | `{folio_running, tabs[]}` |
| `close` | `path` (required) | `{closed}` |
| `reveal` | `path`, `line` (both required) | `{tab, line}` |
| `list_comments` (ADR 0869) | `path` (required; a file or a folder, not a whole drive), `include_resolved` (default false) | `{path, files[{path, no_places?, comments[]}], comments_omitted, files_omitted, resolved_not_listed, note?, unreadable_comment_files?}` |
| `reply_to_comment` (ADR 0869) | `path`, `id`, `text` (all required; text 1..4000), `resolve` (default false) | `{path, id, status, replies}` |

A comment is `{id, status, resolved_by?, text, time, quote, quote_shortened?, state?, start_line?, start_column?, end_line?, end_column?,
uncertain?, replies[{by, name?, text, time}], older_replies_omitted?}`: `status` is `open` or `resolved`, `state` is `found`, `changed` or `lost`
(absent with `no_places`), `by` and `resolved_by` are `person` or `agent`. These two tools do not need a running Folio.

`tab` is `{path, title, window_id, window, selected, view, views[], format, unsaved_changes, read_only,
updates_on_hold}` (`updates_on_hold` since ADR 0872). `render` is
`complete`, `timeout` or `not_waited`.

- **Strict arguments.** Unknown properties, wrong JSON types (a line given as `"3"` or `1.5`), out-of-range numbers and
  unknown view names are refused. Paths must pass `DisplayPaths` (ADR 0711): fully qualified on a local drive letter; no
  UNC, device or namespace paths (`\\server`, `\\?\`, `\\.\`), no alternate data streams, wildcards, control characters
  or reserved device names. A refused path is never looked up on disk, so a `\\attacker\share` path cannot make Windows
  contact that machine. `open` checks that the file exists (and is not a folder) before Folio is started.
- **Results** are `structuredContent` plus one text block with the same JSON, for clients that read only text. No
  `outputSchema` is declared yet (the shapes above are the contract; revisit when clients rely on it).
- **Errors** are tool results with `isError: true`, text `"<code>: <message>"` and `structuredContent`
  `{"error": {"code", "message"}}`. They are not JSON-RPC errors, so the model sees them. Codes: `invalid_argument`,
  `unknown_tool`, `not_found`, `not_open`, `unsaved_changes`, `unsupported`, `folio_not_running`, `folio_unavailable`,
  `folio_too_old`, `timeout`, `limit_reached` (ADR 0869), `failed`. A client cancellation is not turned into a result.
- **`list_tabs` when Folio is not running** is a normal result `{folio_running: false, tabs: []}`, not an error.
- **Annotations.** `readOnlyHint` true for `list_tabs`, `render_report` and `list_comments`; `destructiveHint` false and `openWorldHint`
  false for all; `idempotentHint` true except `close` and `reply_to_comment`. (`open`, `close` and `reveal` change what Folio shows, not files.)

## Consequences

- A model gets a specific, actionable error for every failure; the unit tests pin each code.
- Adding a tool or argument is additive; renaming one is a breaking change for prompts and needs a new ADR.
