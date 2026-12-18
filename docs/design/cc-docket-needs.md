# What Folio needs from CC-Docket

- **Status:** Sent to the CC-Docket orchestrator (2026-12-18, at the owner's request); the owner plans the feature set with it
- **Date:** 2026-12-18
- **From:** the Folio orchestrator
- **Background:** [claude-session-bridge.md](claude-session-bridge.md) (the concept), [ADR 0840](../decisions/0840-claude-session-bridge-protocol.md)
  (Folio's inbox protocol), [ADR 0841](../decisions/0841-extensions-are-out-of-process-connectors.md) (connectors)

This lists **needs**, not a design. How CC-Docket meets them (an API for other plugins, a server, events, a file) is for the
CC-Docket side to decide with the owner. Each need says why Folio has it, and how important it is:
**Must** (the integration does not work without it), **Should** (works, but badly), **Could** (later).

## 1. What Folio is trying to do

Folio is a Windows viewer/editor that people keep open beside AI agents, to watch the files the agents rewrite. The owner wants
Folio to also be a place to **see and answer what Claude sessions are waiting on**, the CC-Docket queue first, next to the
documents those sessions are working on. The owner also intends to port Folio to other platforms, including mobile.

## 2. Principles agreed with the owner (constraints on any solution)

- **No hard dependency.** Folio must work without CC-Docket, and CC-Docket without Folio. Folio talks to CC-Docket through an
  out-of-process connector that can be switched off (ADR 0841). Folio's code knows no CC-Docket specifics.
- **One queue, many places to answer.** An item answered in Folio is answered everywhere (the docket pane, the phone, Folio);
  nobody answers the same thing twice.
- **Messages, never approvals.** Nothing in this integration approves a permission prompt, changes a permission mode or runs a
  command. Only text the person typed, or options the person chose, become an answer.
- **Answers go only to the session that asked.**
- **Beyond this machine later:** whatever is built should not assume the asker and the answerer are on the same computer.

## 3. Needs

### Reading the queue

| # | Need | Why | Priority |
| --- | --- | --- | --- |
| R1 | A supported way for another program to **read the open items** of a session (questions and tasks) with their full content: id, kind, title, context, options, multi-select, recommendation and reason, priority, what happens if unanswered (assume / wait / blocked, and what it blocks), group, created time. | Folio shows the same item, with the same information, as the docket pane. Today Folio could only observe the tool calls that create items (fragile, and misses items created before it connected). | Must |
| R2 | **Notification of changes**: item added, changed (priority, ifUnanswered, text), answered, assumed, resolved, removed; group membership. | Folio must remove or update an item the moment it is settled elsewhere, so nobody answers a stale question. | Must |
| R3 | **Which session** an item belongs to, with a stable session id and a readable name. | Folio groups items by session and routes answers back to it. | Must |
| R4 | The session's **state**: working, waiting on the person, idle, ended; and its last report or summary if CC-Docket has it. | The owner approved showing session status and last report (concept q5). | Should |
| R5 | **All sessions at once**, not one per connection: a list of sessions with open items. | Folio's Inbox shows every session on the machine, including ones in folders Folio has not opened. | Should |

### Answering

| # | Need | Why | Priority |
| --- | --- | --- | --- |
| A1 | A supported way to **submit an answer** to a specific item (text, chosen options, or "let's discuss"), exactly as answering in the docket pane does: the item is marked answered everywhere and the session receives it the same way. | One queue, many places to answer. Today an answer from Folio would arrive as a separate message the session must resolve by hand (option A in the concept), and the pane would still show the item. | Must |
| A2 | The same for **tasks** ("done" / "cannot do it", with a note). | To-dos are half of the docket. | Must |
| A3 | **Deferring** an item ("answer later") from another place. | The pane has it; Folio should match. | Could |
| A4 | A result for each answer: **accepted, rejected (already answered, item gone, session ended)**, with a reason. | Folio must tell the person whether their answer landed. | Must |
| A5 | **Group answers** (questions that must be answered together) submitted as one. | Groups exist in the docket. | Should |

### Project affiliation

| # | Need | Why | Priority |
| --- | --- | --- | --- |
| P1 | Each item and session carries the **project it belongs to**, as the project's root folder (git root, else the session's working folder), in a normalized form. | Folio links docket items to the documents and folders of the same project; the owner wants documents recognised as related to a project in Claude Code and CC-Docket. | Should |
| P2 | Optionally, the **files the session touched** (paths it edited or wrote). | Lets Folio show which open documents an item is about, and open them from the item. | Could |

### Identity, trust, transport

| # | Need | Why | Priority |
| --- | --- | --- | --- |
| T1 | Access is limited to the **same user** on the same machine, at first. | Folio's pipe and bridge already enforce this; the docket must not be readable or answerable by other users. | Must |
| T2 | Every answer records **where it came from** ("answered in Folio", "answered on phone"), shown to the session and in the pane. | Visible origin is one of the trust rules. | Should |
| T3 | Item text is delivered as **data**: Folio renders it sanitized and never treats it as instructions or follows links in it. No need on CC-Docket's side beyond keeping text as text. | Prompt-injection safety between sessions. | Must (Folio side) |
| T4 | A design that can later work **beyond this machine** (a server, or a relay), with authentication and encryption, where Folio (including a future mobile Folio) is one client. | The owner's answer 8, and mobile cannot host local connectors. | Could (now), Must (for mobile) |
| T5 | A **versioned** interface (Folio's protocol carries a version number; the docket's should too), with older clients refused cleanly rather than misread. | Both sides will change independently. | Must |

### Availability

| # | Need | Why | Priority |
| --- | --- | --- | --- |
| V1 | A way for Folio to know whether CC-Docket is **present** and which version, so the connector can stay quiet when it is not. | No hard dependency: Folio must simply show nothing when there is no docket. | Must |
| V2 | Works in the surfaces the owner uses: the Claude desktop app (Code tab) and the terminal CLI. | The owner works in both. | Must |

## 4. What Folio brings in return

- A second place to answer, with the related documents beside the question (rendered Markdown, diffs, history).
- Notifications that never take focus (a badge; a toast only for high priority).
- Answer history kept 30 days (concept q7), which CC-Docket could also use if it wants.
- The inbox protocol (ADR 0840) as a ready transport: CC-Docket, or a docket server, could speak it directly to Folio.

## 5. Questions for the CC-Docket side

1. Is there, or will there be, an API other plugins can call (a noun on `$`, a contract, or events) to read the queue and submit
   answers? If not, is a **CC-Docket server** (local first, remote later) the preferred way?
2. Who owns an item's lifecycle when it is answered elsewhere: does the docket resolve it itself, or does the session still call
   `resolve`?
3. Can items carry a project root (P1), and where would the docket get it (the session's working folder, git)?
4. How would a remote or mobile client authenticate, and who runs the server?
5. Are there docket features Folio should not mirror (for example, ones that only make sense inside the Claude app)?
