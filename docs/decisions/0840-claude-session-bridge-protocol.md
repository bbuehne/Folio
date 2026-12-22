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
   and collection changes (no activation); incoming text is stored verbatim and never resolved, opened or followed by Folio itself.
   **Amended 2026-12-22 (folio-zsd, ADR 0844 amendment):** the person may open a web address or copy a snippet found in an item's
   texts, from a button, after seeing the whole address; Folio still opens nothing on its own and nothing reaches a session. The
   model gains two commands (open an address, copy) and two shell seams that only those commands use; an item's text itself is
   still shown as given.
7. **Not wired into the running app yet.** The primary does not set `InstanceServerOptions.Inbox` until there is an Inbox
   panel: otherwise Folio would accept questions nobody can see. Until then `folio bridge` against a real Folio writes
   `error inboxUnavailable` and exits 4. **Superseded 2026-12-18 by [ADR 0844](0844-inbox-panel-notifications-history-and-connector-switch.md):**
   the panel exists; every primary registers the endpoint, and a switch (`connections.claudeSessions`, off by default) refuses
   hellos with `error connectorOff` while it is off.

**Amended 2026-12-18 by the [ADR 0844](0844-inbox-panel-notifications-history-and-connector-switch.md) amendment (folio-ltg.13):**
protocol **2** adds one Folio -> session type, `waiting {reason, message}`, sent only before `welcome` to a version 2 hello; this
build speaks 1 and 2, and a `hello` without `protocol` means 1. Nothing else changed.

**Amended 2026-12-18 (folio-ltg.11, owner answer q5; Accepted (revisit)): `session.status`.**

1. **Message.** Session -> Folio, `session.status {session, state, report?, at?}`. `state` is `working`, `waitingOnYou` or `idle`
   (case-sensitive; anything else is `invalid`). `report` is the session's last report: multi-line display text with the
   character rules of an item body (`\n \r \t` only; no other control, bidirectional formatting or broken surrogate characters),
   at most **2000** characters. `at` is when the status became true: ISO 8601 with seconds, at most 7 fraction digits and `Z` or an
   offset (`2026-12-18T10:15:00Z`), at most 40 characters; a time without a zone is refused (it would be read in Folio's zone).
   Each status replaces the previous one; a status without `report` clears the shown report.
2. **Version: part of protocol 2, no protocol 3.** Protocol 2 (folio-ltg.13, `waiting`) was introduced in this development cycle
   and was not released: on 2026-12-18 `origin/main` (f9d646b) did not contain it and no tag did, so no session or Folio speaking
   a "protocol 2 without `session.status`" exists. Adding the type to 2 keeps one version for one release instead of burning 3.
   A session must still not send it to a version 1 peer, because version 1 readers refuse unknown types: the endpoint refuses it
   with `unknownType` on a connection whose hello said 1, and `folio bridge` (which always says 2 on the pipe) refuses it locally
   when the session was welcomed at 1 (its own hello, or an older Folio's welcome).
3. **Rate limit, latest wins.** Folio's endpoint passes at most one status per session per **1 s**
   (`SessionBridgeProtocol.StatusMinInterval`) to the Inbox: the first at once, later ones wait for the end of the interval and a
   newer one replaces a waiting one (`SessionStatusCoalescer`, a `TimeProvider` timer). Calls into a session's sink are serialized
   and none follows its `End`; a status still waiting when the session ends is dropped. The Inbox model coalesces again on the UI
   thread (one pending update per session, the latest). No error is sent for a coalesced status (it was not refused).
4. **Trust.** The report and state are display data only: shown as plain read-only text, never interpreted as Markdown, never a link
   or path that is opened or followed, never sent to any session or anywhere else, not kept in the answer history. "As of" is the
   session's `at` if it is not later than when Folio received the status, else the receipt time (a session's clock cannot put a
   status in the future). A status does not count as an item that waits (no badge, no toast).
5. **Panel.** Each session shows an icon and a word ("Working", "Waiting on you", "Idle"; "Not reported yet" before the first status)
   and "as of <date and time>", in a named Region whose name is the whole line ("Status: Working, as of ..."; "Last reported
   status: ..." once the session ended); the last report is in an Expander, collapsed by default, headed "Last report, as of ...".
   This replaces ADR 0844 decision 3's labelled gap.
6. The `folio-link` mod (folio-ltg.7) sends it; until it does, every session shows "Not reported yet".

**Amended 2026-12-18 (folio-ltg.14, CC-Docket bf9f8d2 and owner decision; Accepted (revisit)): answers to questions Claude moved on
from are sent as confirmed corrections.**

1. **Fields.** `item.add` and `item.update` gain `status` (`open` | `assumed`, case-sensitive; `open` when absent on `item.add`) and
   `assumption` (what the session went ahead with: single-line display text with the character rules of a title, not blank, at most
   **500** characters, `SessionBridgeProtocol.MaxAssumptionLength`). `assumption` is allowed only with `status: assumed` (on
   `item.add`) or with `status` absent or `assumed` (on `item.update`, where it replaces the shown assumption); `status: open` with an
   `assumption` is `invalid`, and an update to `open` drops the assumption. `answer` (Folio -> session) gains `asCorrection`, which
   is `true` or absent (`false` is `invalid`): the person confirmed that the answer corrects a guess the session already acted on.
   Writers leave out `status: open` on `item.add` and never write `asCorrection: false`, so open items and plain answers read exactly
   as in protocol 1.
2. **Version: part of protocol 2, no protocol 3** (same reasoning as the `session.status` amendment: on 2026-12-18 `origin/main`
   was still f9d646b, without protocol 2). `SessionBridgeProtocol.CorrectionVersion` is 2. On a connection whose hello said 1, an
   item carrying `status: assumed`, `assumption`, or (update) any `status` is refused with `invalid` naming the item (endpoint, and
   `folio bridge` locally when the session was welcomed at 1). Folio's endpoint refuses (throws) an answer with `asCorrection` to a
   version 1 connection; `folio bridge` does not pass such an answer to a session welcomed at 1 (it cannot read the flag, and
   dropping the flag would hide that it is a correction) and reports `answer.failed` for it to Folio instead. Neither can happen in
   practice: a version 1 session never has an assumed item.
3. **Trust.** The assumption is display text only (shown as plain read-only text, never interpreted, opened, followed or sent
   anywhere). The flag is set only inside `InboxItemViewModel`, only by `SendAsCorrectionCommand` (the person's "Send as a
   correction" in the confirm step); Send on an assumed item sends nothing and shows that step; "Not yet" keeps the draft and
   choices. No public member of the Inbox model takes a `bool`, takes or returns a `SessionAnswer`, or lets the confirm state be
   written (structure tests in `InboxViewModelTests`). An item that turns assumed while the person types keeps the text and Send
   asks; an item that turns open again drops the confirm step, and a plain answer goes.
4. **Panel.** An assumed item shows "Claude went ahead assuming: <assumption>" (or that it went ahead on a guess without saying what)
   right above the answer box. The confirm step is a named `Region` (`InboxCorrectionConfirm`, name = its question,
   `LiveSetting=Assertive`, announced through a live-region event when it appears: `Region.AnnounceWhen`) holding "Send as a
   correction" and "Not yet", each named for the item. The status line says "Sent as a correction ..." / "Delivered as a correction".
   The answer history does not record that an answer was a correction (its file format is unchanged).
5. The `folio-link` mod (folio-ltg.7) sends `status`/`assumption` from the docket item and maps `asCorrection: true` to
   `$.docket.answer({..., asCorrection: true})`; until it does, no item is assumed.

**Amended 2026-12-19 (folio-ltg.15, ADR 0847; Accepted (revisit)): protocol 3, the session's project root in `hello`.**

1. **Field.** `hello` gains `root?`: the session's project root as ADR 0847 defines it (main working tree of its git repository, else
   its Beads project folder), a fully qualified path (`Path.IsPathFullyQualified` on the receiving platform), single-line display text
   (title character rules), at most **1024** characters (`SessionBridgeProtocol.MaxRootLength`). Absent when the session has none.
2. **Version 3.** On 2026-12-19 `origin/main` (06a7346) already contained protocol 2 (folio-ltg.11, .13, .14; no tag did), so the
   field is not folded into 2: `SessionBridgeProtocol.Version` = 3, `RootVersion` = 3. A hello that says 1 or 2 (or no `protocol`)
   and carries `root` is `invalid` (the codec checks it against the hello's own version). Nothing else changed in 3.
3. **Older Folio.** `folio bridge` sends the newest hello on the pipe (now 3, with the session's `root`). An older Folio refuses it with
   `unsupportedProtocol`, or with `invalid` when it carries `root` (an older reader checks fields before the version); the bridge then
   sends the hello once more as the older Folio can read it (`PipeInboxConnector.RetryHello`): the session's own hello, or, for a
   session that said 3, the same hello at 2 without `root`. The session is welcomed at the older version, so it knows the root did
   not arrive.
4. **Trust.** The root is display and grouping data only: Folio normalizes it as text (`ProjectIdentity.TryNormalize`, no disk
   access) and never opens, resolves or follows it. Folio does **not** compute a root from `cwd` (a session's folder is never resolved
   or read, decision 6). `InboxSessionViewModel.ProjectRoot` / `HasProjectRoot` expose it; grouping and showing it in the panel are
   later tasks.
5. The `folio-link` mod (folio-ltg.7) computes and sends it (protocol 3); a mod that talks to an older `folio bridge` gets `invalid` or
   `unsupportedProtocol` for its hello and must say hello again at 2 without `root`.

## Amendment 2026-12-22: `folio bridge --no-start` (folio-ltg.7)

`folio bridge [--data-dir PATH] [--no-start]`. With `--no-start` the bridge connects to a running Folio only
(`PipeInboxConnector.ToRunningFolioOnly`). If none runs it writes `error folioUnavailable` and exits 3, as it does when Folio cannot be
started. Without the option nothing changed. The protocol did not change. The option belongs to `bridge` alone; an older `folio.exe`
answers it with a usage error and exit code 2. The mod uses it so that a session does not open Folio, or bring back a Folio the
person closed (ADR 0867).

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
  (ADR 0842 decision 3), so the inbox model and message types are shared unchanged. It shows the same session status (state
  word and icon, "as of" time) and the last report, collapsed, as plain text, with the same rate limit applied by the hub. For an
  assumed item it shows what Claude assumed and the same confirm step before sending ("Send as a correction" / "Not yet"); only
  that confirmation sets `asCorrection`.
- **Data and protocol:** JSON lines, versioned (`protocol`), no Windows types (`session.status` `at` is ISO 8601 text); `cwd` is a string as the session reports it;
  `hello.root` (protocol 3) is ADR 0847's normalized root, a fully qualified path of the session's platform, compared with that
  platform's case rule (`PathIdentity`).
- **Web layer:** item text is rendered by the existing sanitizer; must render the same in WKWebView.
- **Linux (later):** same as macOS.
- **Addresses and snippets (folio-zsd, 2026-12-22):** the protocol is unchanged: the texts are the same strings. The list of web
  addresses and snippets in an item's texts is computed by Core's `InboxTextParts` (same result on every platform); each platform
  shows the address in full as a button that opens it only on the person's tap or click, and a Copy button for addresses and snippets
  (macOS and iOS through their own pasteboards). Nothing is opened by itself or fetched, on any platform.

## Alternatives considered

- **One message per pipe connection (like `display`):** an answer has no connection to travel on; rejected.
- **Lenient parsing (ignore unknown fields):** easier evolution, but the protocol is versioned and the input is untrusted.
- **Accept items in the running app before the panel exists:** silent questions; rejected (decision 7).

## References

- Concept: docs/design/claude-session-bridge.md; ADR 0041, 0150, 0710, 0711, 0714; Beads folio-ltg, folio-ltg.1, folio-ltg.2.
- System.Text.Json `JsonUnmappedMemberHandling.Disallow` and `AllowDuplicateProperties`:
  https://learn.microsoft.com/dotnet/standard/serialization/system-text-json/missing-members
