# 0715. `screenshot` and `wait_for_close` tools deferred

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-8mi (SPEC 5.9: "screenshot and wait_for_close optional")

## Context

SPEC 5.9 lists `screenshot` (must never take focus) and `wait_for_close` as optional tools.

## Decision

Neither is built in this task.

- **`screenshot`.** Folio.Snap's capture (ADR 0111) restores, resizes and composes WebView2 captures; on the real profile
  that would change the user's window and could reveal content of other tabs. A safe design (capture only the visible
  page with `CapturePreviewAsync`, never resize or restore, return PNG as MCP image content, a size cap) needs its own
  tests and review of what leaves the machine through the agent.
- **`wait_for_close`.** `--wait` already offers this for editors. As an MCP tool it would hold a tool call open for
  minutes, which most MCP clients time out; it needs a progress-notification design.

Follow-up: Beads issue for both, discovered from folio-8mi.

## Consequences

The five display tools cover the SPEC's required set. An agent can poll `list_tabs` to see whether the user closed a tab.
