# Concept: a two-way link between Folio and Claude sessions

- **Status:** concept, kept for the reasoning. Built: the protocol, `folio bridge` and the Inbox (ADR 0840, 0844), and the
  `folio-link` mod (ADR 0867, `connectors/folio-link/`). Where this page and an ADR differ, the ADR holds.
- **Started:** 2026-12-18
- **Tracking:** Beads epic "Claude session bridge (concept)"
- **Related:** [ADR 0710](../decisions/0710-built-in-mcp-server.md) to 0714 (`folio mcp`: Claude → Folio display commands),
  [ADR 0711](../decisions/0711-display-commands-on-the-instance-pipe.md) (the instance pipe), the agent-watching epic folio-d64
  (local history, change marks, activity feed; d64.6 "review comments the agent can read")

## 1. The idea

Folio already lets a Claude session **show** things in Folio: `folio mcp` opens documents, reports what rendered and reveals
lines. Nothing goes the other way. The owner's question (2026-12-18): could Folio also be a place where a person **answers**
a Claude session — for example the questions and to-dos that CC-Docket queues — and have the answer go back into the exact
session that asked?

The aim is a **conversation surface beside the documents**: while an agent rewrites files and Folio shows the changes, the
questions that agent has for you appear in the same window, and you answer them there.

## 2. What is known to be possible (checked 2026-12-18 against Claude Code 2.1.347's plugin API)

A Claude Code plugin ("mod") is a module loaded into each Claude session. Its API (types file `claude-code.d.ts` shipped with
the plugin-authoring skill) offers what the link needs:

| Need | API | Notes |
| --- | --- | --- |
| Put an answer into the session | `$.prompt.submit({ text })` | Same path as a typed prompt; its own turn when the session is idle, or into the running turn with `wait: false`. Marked as coming from the plugin (`origin { kind: 'plugin', name }`). This is how CC-Docket's answers arrive. |
| A live two-way channel to Folio | `$.process.spawn` / `$.process.open` | Starts a child process for the session's life and streams its output; `open` keeps the child's input open, so the mod can write to it too. No shell. |
| See what the session asks | `on('tool.call', …)` hooks | E.g. observe each CC-Docket `ask`/`task` call with its id, text and options. |
| Give the model tools of its own | `$.tool.register` | E.g. a `folio_ask` tool if Folio becomes its own channel. |
| Know which session it is | `$.session`, `$.process` env helper | To tag every item with its session. |
| Also available | `$.fs`, `$.clock`, `$.http.fetch`, `$.store`, panes, status line, toasts | Not needed for the core link. |

Not available, and deliberately so: approving a Claude permission prompt from outside the Claude app. The link carries
**messages only**, never approvals.

Unknown: whether CC-Docket exposes its queue to other plugins (an API noun on `$` or a contract). Without that, Folio can only
**mirror** docket items it observes, and answer them by a message the session then resolves (section 4, option A).

## 3. Shape of the system

```mermaid
flowchart LR
  subgraph Session["A Claude session (one per conversation)"]
    Model["Claude"] -- "tool calls (docket ask/task, folio_ask)" --> Mod["folio-link mod"]
    Mod -- "$.prompt.submit(answer)" --> Model
  end
  Mod <-- "stdin / stdout (JSON lines)" --> Bridge["folio bridge (child process)"]
  Bridge <-- "instance pipe (current user only)" --> Folio["Folio: Inbox panel"]
  Folio -. "folio mcp (existing): open, reveal, render_report" .- Model
```

Three parts:

1. **`folio-link` mod** (in each Claude session). Starts `folio bridge` when the session starts; sends it items (questions,
   to-dos, updates) tagged with the session's id and a readable name; receives answers. *As built (ADR 0867):* answers go to
   CC-Docket through `$.docket`, and Folio is started only when a question waits.
2. **`folio bridge`** (a new subcommand of the same `folio.exe`, like `folio mcp`). A thin relay between the mod's stdio and
   Folio's instance pipe; starts Folio quietly if needed (the existing `--wait`/quiet-start path); never shows UI itself.
3. **Folio's Inbox panel.** A panel (like History and Activity) listing open items from all connected sessions, grouped by
   session; each item shows the question (rendered Markdown, sanitized like the preview), its context, option buttons, a text
   box, and what the asker would choose. Answering sends the reply back to that item's session only.

## 4. How it relates to CC-Docket

| Option | What it means | For | Against |
| --- | --- | --- | --- |
| **A. Mirror CC-Docket** | The mod observes docket `ask`/`task` calls and mirrors them into Folio. An answer in Folio goes to the session as "Answer to q42: …"; the session then resolves the docket item. | Works with the docket you use today; no change for Claude's habits. | The docket pane does not know Folio answered (it shows the item until resolved); two places to answer the same thing; relies on observing another plugin's tool. |
| **B. Folio is its own channel** | The mod registers its own tools (`folio_ask`, `folio_task`); Claude is told to use them when Folio is connected. | Clean ownership; Folio controls the protocol; works without CC-Docket. | A second queue beside the docket; Claude must be told which to use. |
| **C. CC-Docket gains an outlet** | The docket plugin exposes its queue (an API noun or an event other plugins can hear), and Folio is one more place to answer. | One queue, many surfaces (Claude app pane, Folio, phone). | Depends on the docket plugin's author. |

Leaning: **A for a first version** (it is the use case the owner named), designed so that **C** replaces its observing part
when available, and **B** only if A proves brittle.

## 5. The protocol (first sketch)

JSON lines over the mod ↔ bridge stdio, and the same messages framed on Folio's pipe (a new pipe capability, e.g. `inbox`,
announced like `display`).

- `hello {session, name, cwd, client}` → `welcome {protocol}`; one per session connection. (Protocol 3 adds an optional `root`, the
  session's project root per ADR 0847; see ADR 0840's folio-ltg.15 amendment.)
- `item.add {session, id, kind: question|task|note, title, body?, options?[], recommend?, because?, priority?, multiSelect?}`
- `item.update {session, id, …}` / `item.remove {session, id, reason}` (resolved elsewhere, withdrawn, assumed).
- `answer {session, id, text?, choices?[]}` ← from Folio; the mod acknowledges with `answer.delivered {id}` after
  `$.prompt.submit` resolved, or `answer.failed {id, reason}`.
- `bye {session}` when the session ends; Folio marks its open items "session ended" (answerable only by copying the text).
- `session.status {session, state: working|waitingOnYou|idle, report?, at?}` (protocol 2, folio-ltg.11, owner q5): the session's
  status and last report (at most 2000 characters), display text only, at most one per second reaches the Inbox (latest wins).
  See ADR 0840's amendment.

All text from a session is untrusted display data in Folio (rendered through the existing sanitizer, links not followed
without a click). All text into a session is only what the person typed or chose in Folio's Inbox.

## 6. Safety and trust rules (non-negotiable starting points)

- **Only the person's own input becomes a prompt.** Folio never forwards document text, file names from a folder, or anything
  an agent wrote into a session. Otherwise a file could inject instructions into another session.
- **Messages, never approvals.** No path approves a permission prompt, changes a session's permission mode or runs a command.
- **Current user only.** The instance pipe's existing checks (owner, elevation, same user) apply; the bridge refuses anything
  else.
- **No silent cross-talk.** An answer goes to the session that asked; sessions never see each other's items.
- **Folio never takes focus** to show an item (the no-activate rules); a quiet badge and an optional toast at most.
- **Visible origin.** The session sees the answer as coming from the `folio-link` plugin, the person sees which session an
  item came from (its name and folder).

## 7. Questions to work through

1. **Scope of a first version:** docket questions and to-dos only, or also free messages to a session ("tell session X …")?
2. **Docket relation:** option A, B or C (section 4)?
3. **Where the Inbox lives:** a panel in every Folio window, or one Inbox window; does it show sessions working in folders Folio
   has not opened?
4. **Notifications:** a badge only, a toast, a sound? How loud should a high-priority question be when Folio is in the
   background?
5. **More than questions:** status of each session (working, waiting on you, idle), its last report, links that open the files
   it touched in Folio (the activity feed already knows them)?
6. **Reviews:** should "review comments the agent can read" (folio-d64.6) travel over the same link — comment on a passage in
   Folio, the session receives it?
7. **Answer history:** keep answered items (and where: Folio's data folder), or forget them when answered?
8. **Several machines / remote sessions:** out of scope at first (the pipe is local), or later?
9. **Distribution:** the mod ships from a GitHub marketplace (`/plugin install folio-link --marketplace bbuehne/…`); does Folio
   offer to install it, or only document it?

### Owner answers (2026-12-18)

1. **Docket first**, but **no hard dependency between CC-Docket and Folio**; at worst a toggle. The owner asked whether these
   tool-to-tool bridges should be plugins for Folio (see section 10).
2. **Option A**, try it and see where it leads.
3. **Inbox placement:** a panel is fine. Bigger idea: a **CC-Docket server** (to discuss with the CC-Docket orchestrator) would let
   Folio, and others, work with the docket more broadly. For Folio: work out **project affiliation**, so a document is
   recognised as belonging to the same project as a Claude Code session and its docket items (section 10).
4. **Notifications:** as proposed (badge, toast for high priority only, no sound, never takes focus).
5. **Session status and last report:** approved.
6. **Review comments over the same link:** agreed (protocol leaves room).
7. **Answer history 30 days:** agreed.
8. **Beyond the local machine:** to be considered, tied to the docket-server idea (section 10).
9. **Distribution:** document only for now; open to discussion.

## 8. A path to build it (when the concept is settled)

1. **Spike (small):** the mod spawns a bridge that echoes; an answer typed in a console reaches the session via
   `$.prompt.submit`. Proves the session side.
2. **Folio side:** the `inbox` pipe capability, `folio bridge`, a minimal Inbox panel; tests with a fake session.
   *Status 2026-12-18 (folio-ltg.1, [ADR 0840](../decisions/0840-claude-session-bridge-protocol.md), Proposed (revisit)):* the
   protocol (sections 5 and 6 as built: codec with strict validation), the `inbox` capability, `folio bridge` and a UI-free
   Inbox model are built and tested against fake sessions and the real current-user pipe. Not done: the Inbox panel, and wiring
   the endpoint into the running app (waits for q3/q4; until then `folio bridge` against a real Folio reports
   `inboxUnavailable`). Not verified: anything with a real Claude session (folio-ltg.2).
3. **Mirror CC-Docket.** *Status 2026-12-22 (folio-ltg.7, [ADR 0867](../decisions/0867-folio-link-relays-the-docket-queue.md)):* built
   as shape c of section 11 (`$.docket`), not by observing tool calls. Tested with stand-ins and in real sessions (section 9).
4. **Polish:** grouping by session, notifications, history, accessibility, screenshots; decision records for the protocol and
   the trust rules.

## 9. Verification status

### Spike findings (folio-ltg.2, 2026-12-22, Claude Code 2.1.354, Claude desktop app on Windows)

Set-up: a dev mod `folio-link` (local dev-mods folder, not published) and a small Node relay in place of `folio bridge`. The relay
logged every line with a time; "typed" answers went into it from a console script over a named pipe. The agent running the spike
typed the test answers, not a person. One session, one run of each case.

| Step | Result | Evidence |
| --- | --- | --- |
| 1. Child held open by `$.process.open`, both directions | **Yes** | `hello` arrived 4 ms after the relay started; the same child then carried lines both ways across several turns. |
| 2. Observe CC-Docket `ask` / `task` without altering them | **Yes, in the desktop app** | Both calls ran normally (q1, t1) and arrived as `item.add`; `resolve` arrived as `item.remove`. |
| 2. CC-Docket exposes its queue to other mods | **Yes** | `$.docket.about({})`, called with no `dependencies` entry, answered `api: 1`, `isOpen: true`, version 0.7.8-dev. Only `about` was called. |
| 3. Typed answer reaches the asking session | **Yes** | Three answers arrived as prompts; one for an unknown item (`q99`) was refused by the mod with `answer.failed`. |

**How an answer shows and when it arrives.** The origin is `{ kind: 'plugin', name: 'folio-link' }`, and Claude reads "The folio-link
plugin sent a message: ...". `$.prompt.submit` resolves when the prompt *enters* the session, so `answer.delivered` means "Claude has
it", not "queued".

| Case | What happened | Submit to delivered |
| --- | --- | --- |
| Busy, `wait: false` | Entered the running turn when the current tool call ended ("... while you were working") | 12.2 s (the tool call was a 12 s sleep) |
| Busy, `wait` left out | Held until the turn ended, then started a turn of its own | 49.4 s, of which 22.7 s came after the turn ended |
| Idle, `wait: false` | Started a turn of its own | 14.4 s |

The cause of the 14 to 23 s before a turn started from idle was not established. Folio's Inbox must treat "sent, not yet delivered"
as normal for tens of seconds, and for as long as a tool call runs. Use `wait: false`: it works in both states.

**Observing tool calls is not enough: use `$.docket` (shape c).** During the spike q1 was answered in the CC-Docket pane. That makes
no tool call, so the mod saw nothing, kept q1 open, and later delivered a second, conflicting answer ("Blue" from the pane, "Green"
from the relay). Option A as built here therefore goes stale and permits double answers. `$.docket.changes` reports every change, and
`$.docket.answer` is documented to refuse an item that is gone. Recommendation for folio-ltg.7: read and answer through `$.docket`;
where it is absent or shut, say so rather than fall back to observing.

**Message shapes used**

- Mod to child: `hello {session, name, cwd, client}`, `item.add {session, id, kind, title, body?, options?, recommend?, because?,
  priority?, multiSelect?}`, `item.remove {session, id, reason}`, `answer.delivered {id}`, `answer.failed {id, reason}`, `bye {session}`.
- Child to mod: `welcome {protocol: 1}`, `answer {session, id, text}`.
- A task's `why` and numbered steps went into `body`. The item id is not in the tool's input: it was parsed from the result's text.
- Spike-only additions that ADR 0840's strict codec would refuse, so folio-ltg.7 must not send them: `at` and `origin` on
  `answer.delivered`, `at` on `answer.failed`, `why` on `bye`, `when` on `answer`, and the `spike.*` lines.

**API limits found**

- `$.session.surfaces()` was empty and `isInteractive` false at `session.start` in the desktop app: do not use either to decide
  whether a person is present.
- The working folder's name is a poor session name in a worktree (`amazing-hopper-601a44`). `$.docket`'s `session.project` is
  documented to give the main repository.
- From the types file, not run: a reload or unload ends the child and clears the module's variables (the spike's list of open items
  included); `/clear` changes the session id and raises `session.end` but no `session.start`, so the mod must send `bye` and a new
  `hello` itself; `session.end` hooks share about 1.5 s; `$.prompt.read()` returns an empty box where the session draws none.

### Still not verified

- Everything above in the terminal, and `folio-link` in a session of the Claude app. (On 2026-12-22 the real mod ran in real
  `claude -p` stream-json sessions, Claude Code 2.1.356, with CC-Docket 0.7.8 and a Debug Folio: items, status, an answer, a task, a
  correction, `/clear`, session end and Folio closing all worked.)
- `$.prompt.submit` while the person is typing in the Claude app, or while a permission prompt is open.
- Reload, a relay crash, and questions asked by a subagent.
- How CC-Docket reacts to an item answered only by a message from another mod (here q1 had already left the queue, and t1 was
  closed with `resolve`).

## 10. Connectors, project affiliation, and beyond this machine (from the owner's answers)

### Connectors instead of a CC-Docket dependency

Folio already knows nothing about CC-Docket: the inbox protocol (ADR 0840) speaks of sessions and items (question, task, note),
and everything docket-specific lives on the Claude side, in the `folio-link` mod's adapter. So the dependency the owner wants to
avoid does not exist in Folio's code; what is missing is the **switch**.

Two ways to make "bridges" pluggable:

| | **A. Out-of-process connectors** (recommended) | **B. In-process Folio plugins** |
| --- | --- | --- |
| What | Any program that speaks the inbox protocol over the pipe (`folio bridge` is one, a docket server client could be another). Folio lists connected connectors in Settings > Connections, each with an on/off switch and what it may do. | .NET assemblies Folio loads at start-up, with an extension API. |
| Safety | A connector cannot touch Folio's memory, files or WebViews; the protocol's validation and trust rules apply to every one. | Plugin code runs with Folio's full rights; one bad plugin can read every open document. |
| Cost | Small: the protocol and pipe capability exist. | Large: a versioned extension API, loading, isolation, updates, a review story. |
| Limits | Only what the protocol carries. | Anything. |

The protocol *is* the plugin API in option A; a new tool-to-tool bridge is a new program, not new Folio code.

### Project affiliation

Signals Folio can use, strongest first:

1. **What the session touched:** the mod observes the session's Edit/Write calls and can send `files.touched {session, paths}`;
   those files belong to that session's project.
2. **The session's working folder** (`hello.cwd`) and its **git root**: a document under it belongs to the project.
3. **Claude Code's own project key**: Claude stores sessions per working folder (`~/.claude/projects/<encoded path>`), so the
   same folder is the same project for Claude and Folio.
4. **Folio's open folder** (the workspace): already a project in Folio's sense.

Proposal: a project is identified by its **root folder** (git root, else the session's working folder); Folio matches documents
and workspaces to it by path, and the touched-files list adds precision. CC-Docket items would carry the same root.

### Beyond this machine

The inbox protocol is plain JSON messages and does not depend on the pipe, so the same messages could travel over a WebSocket to
a docket server. What changes is the trust model: authentication, encryption (TLS), which machines and people may answer which
sessions, and a server someone runs. Folio would be one client of that server. This is a design for the docket server's owner
first; Folio keeps the protocol transport-neutral meanwhile.

### Questions this raises

1. ~~Connectors: option A or B?~~ **Decided (owner, 2026-12-18): A, out-of-process connectors** ([ADR 0841](../decisions/0841-extensions-are-out-of-process-connectors.md)),
   partly because the owner intends to port Folio and this functionality to other platforms, including mobile.
2. Project identity: root folder (git root, else working folder) as proposed, or something explicit (a project file, a name)?
3. Docket server: talk to the CC-Docket orchestrator now, so its design includes Folio as a client and a project field on items?

## 11. Findings from the CC-Docket side (2026-12-18, Claude Code 2.1.352)

Reported by the CC-Docket orchestrator at the owner's request; facts, not decisions.

- **Mod-to-mod API works.** A mod can add a named interface to `$` (for example `$.docket`); another mod that lists it under
  `dependencies` calls it, typed. Tested in the desktop app with two installed throwaway mods: the consumer read the queue,
  answered an item (accepted), was refused a second answer with a reason ("already answered"), and the provider's own view showed
  the answer. Rules: each method takes exactly one object argument; the provider passes closures, not the engine itself.
- **A mod can reach a local server**: `$.http.fetch` to `127.0.0.1` (or a Unix socket) from a mod worked in the desktop app and the
  terminal, against a long-lived server the mod spawned. A mod **cannot listen** on a port or socket itself.
- **Child process stdin (corrected the same day by CC-Docket):** `$.process.spawn` writes the child's stdin once and closes it, but
  `$.process.open` holds the child open on both pipes, with `$.process.send({ token, text })` to write, `$.process.read({ token })`
  for the next output, `$.process.end` to close input, `$.process.signal` / `$.process.close`; the child ends on unload, reload or
  session exit (types of Claude Code 2.1.352). So section 2's stdin/stdout JSON-lines bridge **is supported by the API**; the earlier
  "contradicts" note is withdrawn. Not yet run: the spike (folio-ltg.2) confirms it.
- **Three possible shapes**, all workable in principle in both surfaces: (a) CC-Docket calls a server Folio runs; (b) CC-Docket
  starts a small helper server that Folio, or later a phone, talks to; (c) **Folio's own mod (`folio-link`) calls a `$.docket`
  interface and relays to Folio**. Shape (c) matches ADR 0841 (the CC-Docket knowledge lives in a connector, not in Folio) and
  replaces the fragile "observe tool calls" of option A with a supported API.
- **"All sessions at once" (R5) needs a collector outside the sessions:** each session runs its own copy of CC-Docket with its own
  queue. In shapes (a) and (c), Folio is that collector (every session's mod connects to it).
- **Privacy:** CC-Docket's README promises nothing leaves a session beyond counts unless the person turns sharing on, so full item
  text reaching Folio needs an **opt-in** in CC-Docket (and a README change). This fits the owner's "toggleable" rule.
- **Web-fetch policy (tested later the same day):** with a WebFetch deny rule and `CLAUDE_CODE_DISABLE_WEB_FETCH=1` in project
  settings, a mod's `$.http.fetch` to `127.0.0.1` still worked (terminal). Per the mods admin page
  (code.claude.com/docs/en/plugins/mods/admin.md), an **organisation** policy that turns WebFetch off (managed or server-managed
  settings, for example a HIPAA configuration) refuses every mod's `$.http.fetch`; an administrator can also allow only managed mods
  or refuse requests with a policy mod. Documented, not reproduced (needs an organisation). **Consequence for Folio:** the
  `folio-link` mod and any connector must detect a refused request and say so plainly (in the session's status line and in
  Folio's Settings > Connections as "blocked by your organisation's policy"), never fail silently.
- **Owner principle for CC-Docket: keep its core minimal** (owner: "I don't want to restrict functionality for companies that may
  use it, but I think the minimal impact CC-Docket is an important tool to offer"). As the CC-Docket orchestrator reads it, to be
  confirmed: the core keeps no network calls, no programs started and nothing leaving a session beyond counts; integration features
  are off by default, turned on deliberately and preferably separable; where a policy blocks a feature it says so and the core keeps
  working; CC-Docket's integration work stays on a local branch until the owner decides. Folio's side already matches this
  (ADR 0841: connectors are optional and switchable).

### Owner decision (2026-12-18): develop all three shapes

| Shape | Who builds it | Folio's part |
| --- | --- | --- |
| **(a) CC-Docket (or any mod) calls a server Folio runs** (lowest priority; deferred, owner 2026-12-18, folio-ltg.6) | Folio | A local endpoint speaking the inbox protocol, reachable by a mod's `$.http.fetch`. |
| **(b) CC-Docket starts a helper server; Folio and later a phone talk to it** | CC-Docket | A connector (ADR 0841) that is a client of that server. |
| **(c) Folio's `folio-link` mod calls `$.docket` and relays to Folio** | Folio (mod), CC-Docket (`$.docket`) | The mod; it reaches Folio through (a) or the bridge. |

All three carry the same versioned messages (ADR 0840), each can be switched off (ADR 0841), and the iOS companion later reaches
sessions through the desktop hub or a server (ADR 0842), which (a) and (b) are steps towards.

**Security rule for (a):** a server on `127.0.0.1` can be reached by every local process and, through the browser, by web pages
(cross-site requests, DNS rebinding). So Folio's endpoint must: prefer a **Unix domain socket** in the user's own folder (Windows 10+
supports them, and `$.http.fetch` can use one) over a TCP port; if TCP is ever used, bind to loopback only, require a per-user
secret from a file only the user can read, check the `Host` header, and send no CORS headers. The pipe's existing rule stays:
current user only. This needs its own ADR before it is built.

### Probe results from CC-Docket (2026-12-18, desktop app, Claude Code 2.1.352)

- **A `dependencies` entry is a hard dependency.** Installing a consumer mod installed its declared provider automatically, and
  Claude Code refused to disable the provider while the consumer was on. So **`folio-link` must not list CC-Docket under
  `dependencies`** (owner rule: no hard dependency).
- **Without the entry the link is optional and fails cleanly.** A mod may call another mod's interface undeclared (`claude plugin
  validate` accepts it). Provider present: calls work. Provider disabled: the consumer still loads and the call throws an ordinary
  catchable `TypeError`. So `folio-link` wraps every `$.docket` call in try/catch, detects presence by calling (validate refuses
  `typeof $.docket`), and shows nothing docket-related when it is absent. Cost: no type contract is laid into `folio-link`'s folder,
  so it keeps its own copy of the interface's types.
- **Change notices (R2) work two ways:** a streaming method on the provider (`async *changes(e, { signal })`: the consumer opens it
  once, gets the current queue, then each change pushed with no polling), or the consumer's `on('state.set')` hook on the provider's
  state writes (works, but couples to the provider's internal storage). The streaming method is the expected route if the owner
  approves it in CC-Docket's planning.

### CC-Docket offers `$.docket` (2026-12-18, CC-Docket local branch `folio-interface`, commit 7b7fdc4, 0.6.0-dev; not released)

Reference: `C:\Users\Barry\Development\cc-docket\docs\for-mods.md`; types `cc-docket\types\index.d.ts` (the `Docket*` types).
Shut until the person runs `/docket mods on` (off by default, owner's minimal-core principle).

| Call | Returns | Covers (cc-docket-needs.md) |
| --- | --- | --- |
| `about({})` | `{ api: 1, version, isOpen, session }`; presence check, throws TypeError when CC-Docket is absent | V1 |
| `items({})` | `{ api, revision, session: { id, name, cwd, root, repoRoot }, items }` | R1, R3, P1 (`repoRoot` = git root or null) |
| `changes({})` | a stream of the queue: at once, then on every change, ends when shut | R2 |
| `answer({ id, choices?, text?, from })`, `discuss`, `finish({ id, isDone, note?, from })`, `defer`, `send({ group, from })` | `{ isAccepted: true, outcome }` or `{ isAccepted: false, reason }` | A1-A5, A4 |
| `from` (<= 40 chars, e.g. "Folio") | shown to Claude: "(answered in Folio)" | T2 |

Item fields: id, kind, title, context, options, isMulti, recommend, because, priority, ifUnanswered, blocks, group, heldAnswer,
askedAt, status (open|assumed) and assumption, isDeferred, steps, check, askedBy. Answers go through CC-Docket's outbox and reach
the session when it can take a prompt (about 300 ms in tests). Rules for `folio-link` (tested by CC-Docket): no `dependencies`
entry; copy the Docket types into folio-link's own contract; one object argument per method; spell every `$.docket.*` call at its
call site (no passing `$` to helpers).

CC-Docket and the owner are also drafting a permanent **CC-Docket server** (`cc-docket/docs/design/docket-server.md` on that
branch) that Folio, a phone page, a native Folio phone app and Minuit would connect to, with ADR 0840's format as a candidate for
client connections. Not built; may change how Folio connects (shape b, folio-ltg.8).

**Update 2026-12-20:** that server now exists and is named **Eponine** (repository bbuehne/eponine, formerly docket-server). It relays
CC-Docket items to the owner's phone and browser. "The docket server" elsewhere in Folio's docs and ADRs means Eponine.

**Owner decision 2026-12-29 (q87):** shape (b) is not needed. Folio's Inbox gets CC-Docket's questions from the sessions themselves
(shape c, built) and not through Eponine. The list of issues from Eponine (Settings) is a separate feature and stays.

### Answers to questions Claude moved on from (2026-12-18, CC-Docket commit bf9f8d2, owner decision)

An answer to an item whose status is `assumed` (Claude went ahead on a guess and may have built on it) must be reviewed before it
goes. `$.docket.answer({ id, choices?, text?, from, asCorrection? })`: without `asCorrection: true` it is refused with a reason;
with it, Claude is told the answer corrects a guess it acted on and to reconcile. The item's `assumption` field carries what Claude
went with. CC-Docket's pane shows the assumption beside the answer with "Send as a correction" / "Not yet"; the planned docket server
holds such answers for review by default.

**Folio's side (folio-ltg.14):** the inbox protocol (2, unreleased) needs the item's status and assumption (`item.add`/`item.update`)
and a correction flag on `answer`; the Inbox panel shows "Claude went ahead assuming: ..." for such items and asks before sending
(the person's confirmation is the only way the flag is set: same trust rule as answers, never set by Folio on its own); folio-link
maps the flag to `asCorrection: true`.
