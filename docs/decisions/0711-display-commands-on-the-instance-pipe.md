# 0711. Display commands on the instance pipe: an additive "display" capability on protocol v1

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-8mi (SPEC 5.9); amends ADR 0041 (protocol extensions)

## Context

`folio mcp` (ADR 0710) needs to ask the running Folio to open, list, report on, reveal and close files. The pipe
protocol v1 (ADR 0041) carries `open` (with `--wait`) and, with an overridden data dir, the Snap automation channel
(ADR 0110). It is extended by new `type` values announced in `welcome.capabilities`; unknown types get
`error unknownType`.

## Decision

- **Capability `display`**, announced in `welcome.capabilities` (after `open` and `automation`) only when
  `InstanceServerOptions.Display` is set. The real app always sets it (`Program.Run` passes `DisplayHost.Endpoint`);
  without it the types are unknown, as before. No version bump: the protocol version stays 1.
- **Requests and replies** (one request per connection, like every v1 request):
  - `displayOpen {path, line?, viewMode?, timeoutMs}` -> `displayOpened {tab, alreadyOpen, renderWait}`
  - `displayListTabs {}` -> `displayTabs {tabs[]}`
  - `displayRenderReport {path, timeoutMs}` -> `displayReport {tab, renderWait, report}`
  - `displayClose {path}` -> `displayClosed {path}`
  - `displayReveal {path, line}` -> `displayRevealed {tab}`
  - `tab` is `{path?, title, windowId, windowNumber, isActive, viewMode, availableViewModes[], format, hasUnsavedChanges,
    isReadOnly}`; `renderWait` is `complete`, `timeout` or `not_waited`; `report` is ADR 0713's.
- **New error codes** (additive): `notOpen`, `unsavedChanges`, `unsupported`, `notFound`. Existing codes keep their
  meaning (`invalidRequest`, `malformed`, `timeout`, `rejected`, ...).
- **Validation before the shell.** `DisplayEndpoint` validates every field (path by `DisplayPaths`, line 1..100 000 000,
  timeout 0..120 000 ms, view mode by name) and answers `invalidRequest` without calling the handler. The shell's
  `DisplayHost` validates again (exists, not a folder, known extension, a read-only `DocumentFile.LoadAsync` probe that
  refuses binary or too-large files) so no modal error dialog can appear. Report text is cut to 2000 characters and at
  most 200 problems are sent (the rest counted).
- **Real profile.** Unlike automation, the display commands serve the real profile: `folio mcp` is a user feature. Any
  process of the same user at the same elevation could already drive Folio with `open`; `displayListTabs` adds read
  access to the open file names and titles for that same user. This is not a new privilege boundary. The handler never
  edits, saves or discards anything.

## Consequences

- Older clients see nothing new; an older Folio without the capability makes `DisplayClient` throw
  `DisplayUnavailableException` (the MCP tools report `folio_too_old`).
- `graphify affected "InstanceServer"` listed the Core IPC tests, `SingleInstance`, `Program` and `PrimaryShell`; all of
  those suites were re-run.
