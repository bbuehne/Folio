# Concept: a two-way link between Folio and Claude sessions

- **Status:** concept, to be worked through with the owner (not a decision; no build planned yet)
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
   to-dos, updates) tagged with the session's id and a readable name; receives answers and submits them as prompts.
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

- `hello {session, name, cwd, client}` → `welcome {protocol}`; one per session connection.
- `item.add {session, id, kind: question|task|note, title, body?, options?[], recommend?, because?, priority?, multiSelect?}`
- `item.update {session, id, …}` / `item.remove {session, id, reason}` (resolved elsewhere, withdrawn, assumed).
- `answer {session, id, text?, choices?[]}` ← from Folio; the mod acknowledges with `answer.delivered {id}` after
  `$.prompt.submit` resolved, or `answer.failed {id, reason}`.
- `bye {session}` when the session ends; Folio marks its open items "session ended" (answerable only by copying the text).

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

## 8. A path to build it (when the concept is settled)

1. **Spike (small):** the mod spawns a bridge that echoes; an answer typed in a console reaches the session via
   `$.prompt.submit`. Proves the session side.
2. **Folio side:** the `inbox` pipe capability, `folio bridge`, a minimal Inbox panel; tests with a fake session.
   *Status 2026-12-18 (folio-ltg.1, [ADR 0840](../decisions/0840-claude-session-bridge-protocol.md), Proposed (revisit)):* the
   protocol (sections 5 and 6 as built: codec with strict validation), the `inbox` capability, `folio bridge` and a UI-free
   Inbox model are built and tested against fake sessions and the real current-user pipe. Not done: the Inbox panel, and wiring
   the endpoint into the running app (waits for q3/q4; until then `folio bridge` against a real Folio reports
   `inboxUnavailable`). Not verified: anything with a real Claude session (folio-ltg.2).
3. **Mirror CC-Docket (option A):** observe `ask`/`task`, mirror, answer, remove on resolve.
4. **Polish:** grouping by session, notifications, history, accessibility, screenshots; decision records for the protocol and
   the trust rules.

## 9. Not verified yet

- That a mod can observe another plugin's MCP tool calls in every surface (desktop app, terminal) — to be checked in the
  spike.
- How CC-Docket reacts to an item resolved from a message (it does today when answered in chat).
- `$.prompt.submit` behaviour while a turn is running and the person is typing in the Claude app at the same time.
