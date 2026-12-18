# 0840. Claude session bridge: protocol, `folio bridge` and the `inbox` pipe capability

- **Status:** Proposed (revisit)
- **Date:** 2026-12-18
- **Task:** folio-ltg.1 (epic folio-ltg); concept [docs/design/claude-session-bridge.md](../design/claude-session-bridge.md) sections 3, 5, 6.
  Extends ADR 0041 (pipe protocol) and ADR 0711 (additive capabilities); reuses ADR 0150 / 0714 (quiet background start).

## Context

The owner wants Folio to be a place where a person answers the questions and to-dos of Claude sessions, with each answer going
back to the session that asked (concept). The owner is still working through the concept's open questions (section 7:
scope, CC-Docket option A/B/C, where the Inbox lives, notifications, history, remote sessions, distribution). This task builds
only the parts every answer needs: the message protocol, the relay process and the pipe capability, and a UI-free Inbox model.
The session side (a `folio-link` Claude Code mod) is folio-ltg.2 and is not verified here.

## Decision

1. **Protocol v1: JSON lines, a closed set of types** (`Folio.Core.SessionBridge`). One object per line, UTF-8, `\n` or `\r\n`.
   Session -> Folio: `hello {session, name, cwd, client, protocol?}`, `item.add {session, id, kind: question|task|note, title,
   body?, options?[], recommend?, because?, priority?: low|medium|high, multiSelect?}`, `item.update {session, id, <fields>}`,
   `item.remove {session, id, reason}`, `answer.delivered {id, session?}`, `answer.failed {id, reason, session?}`, `bye {session}`.
   Folio -> session: `welcome {protocol}`, `answer {session, id, text?, choices?[]}`, `error {code, message, id?}`. Each
   direction accepts only its own types; anything else is `unknownType`. There is no type that approves, changes a mode or
   runs a command, so none can be sent.
2. **Strict validation** (`SessionBridgeCodec`), on both the bridge and the pipe endpoint: unknown, misplaced and duplicate
   fields are refused; a line is at most 64 KiB; `session`/`id` are 1-128 of `A-Z a-z 0-9 . _ : -`; single-line fields (name,
   title, options, reason) refuse control characters, multi-line ones (body, recommend, because, answer text) allow only `\n \r
   \t`; bidirectional embedding/override/isolate characters and broken surrogates are refused everywhere; caps: name 200, cwd
   1024, title 500, body and answer 20 000, options 12 of 300 (no duplicates), recommend/because 2000. An answer needs text or
   a choice. Bad input is answered with an `error` line; nothing crashes and the connection goes on.
3. **`inbox` pipe capability** (`InboxProtocol`, `InboxEndpoint`), announced like `display` when `InstanceServerOptions.Inbox`
   is set. After the pipe's hello/welcome, envelopes of type `inbox` carry one bridge message each, both ways, for as long as
   the session lives (the handshake timeout ends at the first request, as before). The first must be a valid `hello`; every
   later message must name that session (`wrongSession` otherwise) and is passed to `IInboxHost` in order. The pipe's checks
   (current user, owner, elevation; ADR 0041, folio-72m.33) are unchanged. The pipe has no buffer, so the endpoint writes
   through a single-writer queue (64 deep, 5 s per write) and its read loop never waits on a write; an answer is accepted only
   for the connection's own session, and only after `welcome`.
4. **`folio bridge [--data-dir PATH]`** (same exe; parsed like `folio mcp`). `SessionBridgeRelay` (Core) relays stdin/stdout to
   the capability; `Folio.App.Wpf/SessionBridge/SessionBridgeLaunch` only wires streams. Lines before `hello` get `helloFirst`;
   end of input before `hello` exits 0 without touching Folio. On `hello` it connects, starting Folio with
   `--background-primary --quiet-start` when none runs (nothing takes the foreground), and writes `welcome`. One bridge
   serves one session. End of input sends `bye`; a `bye` line ends it. Exit codes: 0 session ended; 3 Folio unreachable or
   lost (`error folioUnavailable` / `disconnected` written first); 4 Folio has no inbox or refused the session; 2 no stdio.
5. **Inbox model** (`Folio.ViewModels.Inbox`): sessions in connection order, items by priority then arrival; per session at
   most 200 items, at most 32 sessions (the oldest ended one makes room); a live session id cannot connect twice
   (`sessionInUse`); a reconnect revives the group and re-sent items replace their ended copies. On `bye` or connection loss
   the items stay visible but cannot be answered. Answer states: none, sending, sent, delivered, failed (failed can be resent).
6. **Trust rules are structural.** An answer is built only inside `InboxItemViewModel` from `DraftText` (the text box) and the
   labels of the item's own options marked by the person; no public member takes text to send or exposes the peer; the only
   commands are Send answer and Dismiss (ended session); the model depends on `IUiDispatcher` only and raises only property
   and collection changes (no activation); incoming text is stored verbatim and never resolved, opened or followed.
7. **Not wired into the running app yet.** The primary does not set `InstanceServerOptions.Inbox` until there is an Inbox
   panel: otherwise Folio would accept questions nobody can see. Until then `folio bridge` against a real Folio writes
   `error inboxUnavailable` and exits 4. **Superseded 2026-12-18 by [ADR 0844](0844-inbox-panel-notifications-history-and-connector-switch.md):**
   the panel exists; every primary registers the endpoint, and a switch (`connections.claudeSessions`, off by default) refuses
   hellos with `error connectorOff` while it is off.

**Amended 2026-12-18 by the [ADR 0844](0844-inbox-panel-notifications-history-and-connector-switch.md) amendment (folio-ltg.13):**
protocol **2** adds one Folio -> session type, `waiting {reason, message}`, sent only before `welcome` to a version 2 hello; this
build speaks 1 and 2, and a `hello` without `protocol` means 1. Nothing else changed.

## Choices that depend on the owner's open questions (concept section 7)

- q1 scope: v1 has no Folio -> session message other than `answer`; "tell session X ..." would be a new type and a new trust
  review. q2 docket relation: the protocol fits option A (kinds and ids map to docket `ask`/`task`), B (mod tools) or C alike.
  q3 where the Inbox lives: the model is one app-level object, not per window; decision 7 waits for this. q4 notifications:
  only `OpenItemCount` for a badge. q7 history: nothing is stored; items live in memory only. q8 remote: local pipe only.

## Consequences

- The mod spike (folio-ltg.2) can target the line format above; whether a real Claude session can drive it is unverified.
- The panel task must bind `DraftText` only to a text box the person types in (no "insert selection" or document text), render
  bodies through the existing sanitizer, and set `InstanceServerOptions.Inbox` with one app-level `InboxViewModel`.

## Platforms

Added 2026-12-18 (ADR 0842).

- **Logic:** protocol, codec and relay in Core (`SessionBridge/`, `Ipc/Inbox*`); the inbox model in ViewModels; the shell only
  dispatches `folio bridge` and will draw the panel.
- **Platform services:** IPC (Windows named pipe today, behind the instance server); process start of a quiet Folio.
- **macOS:** Unix domain socket in place of the named pipe, same messages; the mod spawns `folio bridge` the same way.
- **iOS companion:** no local bridge (no child processes); it receives the same messages from the desktop hub or the server
  (ADR 0842 decision 3), so the inbox model and message types are shared unchanged.
- **Data and protocol:** JSON lines, versioned (`protocol`), no Windows types; `cwd` is a string as the session reports it (the
  project-root normalization is for P1 in `docs/design/cc-docket-needs.md`).
- **Web layer:** item text is rendered by the existing sanitizer; must render the same in WKWebView.
- **Linux (later):** same as macOS.

## Alternatives considered

- **One message per pipe connection (like `display`):** an answer has no connection to travel on; rejected.
- **Lenient parsing (ignore unknown fields):** easier evolution, but the protocol is versioned and the input is untrusted.
- **Accept items in the running app before the panel exists:** silent questions; rejected (decision 7).

## References

- Concept: docs/design/claude-session-bridge.md; ADR 0041, 0150, 0710, 0711, 0714; Beads folio-ltg, folio-ltg.1, folio-ltg.2.
- System.Text.Json `JsonUnmappedMemberHandling.Disallow` and `AllowDuplicateProperties`:
  https://learn.microsoft.com/dotnet/standard/serialization/system-text-json/missing-members
