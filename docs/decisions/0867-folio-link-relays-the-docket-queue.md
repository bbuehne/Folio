# 0867. The folio-link mod relays the CC-Docket queue to the Inbox

- **Status:** Accepted (revisit)
- **Date:** 2026-12-22

## Context

ADR 0840 gave Folio a protocol, `folio bridge` and an Inbox. The Claude Code mod that uses them was missing (folio-ltg.7). The
spike (folio-ltg.2) showed that an answer reaches the session, and that watching tool calls goes stale: a question answered in the
CC-Docket pane stayed open on the other side. CC-Docket offers its queue to other mods as `$.docket` (version 1).

## Decision

**Place.** `connectors/folio-link/`, with a local marketplace file in `connectors/.claude-plugin/`. Documented only: nothing at the
repository root, nothing in the installer. The rules are in `hooks/lib/` without engine access; `hooks/register.ts` only wires them.

**The queue comes from `$.docket.changes` and nowhere else.** Successive queues become `item.add`, `item.update` and `item.remove`.
CC-Docket is not a dependency (it could then not be turned off); its types are copied. Absent, shut, or another `api`: the status
line and `/folio-link` say so, and no bridge runs. The mod looks again at the end of a main turn and at its command.

**Text is fitted, never refused.** Control and bidi characters, broken surrogates and lengths follow the codec's rules. `folio
bridge` writes each line again with non-ASCII escaped (six bytes a character), so the mod counts that size and shortens the body
first, saying so in it. An option whose label had to change maps back to CC-Docket's exact label. If options are more than 12, blank
or alike after fitting, none is offered: they are listed in the body. Ids the codec refuses get a stable stand-in.
*(2026-12-23, folio-0pk: after 0.11.0 the relay writes text towards Folio unescaped, except emoji and a few separators, and answers a
message that still grows past 64 KiB with `lineTooLong` for that item instead of ending. The mod keeps counting the escaped size, because
0.10.0 and 0.11.0 escape. Towards the session everything non-ASCII stays escaped.)*

**Answers.** Only an item now shown for this session can be answered. The docket's refusal or exception becomes `answer.failed`.

- *Tasks* offer "Done" and "I can't do this"; text is the note. Text without a choice fails with a message to choose, because
  "done" would send Claude on. The person's draft stays in Folio.
- *Held* (a group) counts as delivered: Folio shows the answer as sent, and the item stays, at low priority, with "Already answered
  ... goes to Claude once the rest of the group is answered". If the docket drops the held answer, the item is taken back and added
  again, so it can be answered again.
- `asCorrection` goes on only when Folio's answer has it. At protocol 1 an assumed item says to answer in CC-Docket.
- While an answer is on its way its item is not removed, and a second answer to it is ignored.

**Connection.** A session starts with `folio bridge --no-start` (ADR 0840 amendment). Folio is started only when an open item waits
(not assumed, set aside or held), at most once unasked, and never after a connection was lost in this process. New attempts
come with a new item or a turn's end, at most once a minute, with `--no-start`. Exit 2 to `--no-start` is an older Folio: as if none
ran. A refusal (exit 4, or `connectorOff`), a missing `folio.exe` or a process that may not start stops the mod until the
person types `/folio-link connect`, which may also start Folio. The bridge runs in the local application data folder: not in the
project's, which it would lock and where a program named `folio` could lie.

**Hello** is protocol 3 with `root` from the docket's `session.project`, then 2 without it on `invalid` or `unsupportedProtocol`.
The name is the project folder's. `/clear` and a resume say `bye` and `hello` again under the new id.
CC-Docket reads its settings a moment after a session begins and says "shut" until then (seen in a real session after `/clear`), so
a "shut" at the beginning is asked about again after 0.5, 2 and 5 seconds, and then at the end of a turn.

**The session comes first.** Nothing is awaited in a hook except at the session's end, where the mod waits at most 700 ms for
the bridge. Every failure goes to the debug log. One status line; a transcript line only for a permission wait and for a stop.

## Consequences

- A refusal to start a process has no code in the engine: the mod tells it from a system error by the message's text. If the
  wording changes, the reason is still shown, but the sentence before it may be the wrong one.
- `to-folio.jsonl` and `to-session.jsonl` are asserted by the mod's Node tests and by `FolioLinkSampleTests` in Folio.Core, so a
  change on one side fails on the other.
- CI has no `claude` command: the engine tests (`claude plugin test`) run by hand.
- The types copied from CC-Docket must follow by hand when it changes version 1.
- Verified in real `claude -p` sessions with the real CC-Docket (2026-12-22): items, status, answers, a task, a correction, `/clear`,
  session end, Folio closing. Not verified: the Claude app and the terminal, a plugin reload, a real policy refusal, and the mod
  starting Folio.

## Platforms

- **Logic:** the rules are TypeScript in the mod, without platform calls.
- **Platform services:** starting `folio bridge` through Claude Code. Where `folio.exe` is, is decided in `hooks/lib/places.ts` only.
- **macOS:** `places.ts` gets the app bundle's command; the rest is the same.
- **iOS companion (iPhone, iPad):** desktop only. It shows the same items through the hub (ADR 0842).
- **Data and protocol:** the protocol of ADR 0840, unchanged. Nothing is stored.
- **Web layer:** not touched.
- **Linux (later):** `folio` on `PATH` already works by name.

## Alternatives considered

- **Watching `ask` and `task` tool calls:** goes stale when an answer is given elsewhere, and allows double answers.
- **Always starting Folio (plain `folio bridge`):** Folio would open for every session, and come back after the person closed it.
- **Reading text such as "done" as a task's result:** a guess about the person's meaning.
- **Refusing an item that does not fit:** a question would be lost without anyone knowing.

## References

- ADR 0840, 0841, 0842, 0844, 0847; `docs/design/claude-session-bridge.md` sections 5, 6, 9 and 11; Beads folio-ltg.7, folio-ltg.2, folio-ltg.12.
- CC-Docket's interface: `docs/for-mods.md` and `types/index.d.ts` in https://github.com/bbuehne/cc-docket.
- The mod interface: the types file and reference that Claude Code 2.1.347 ships with its plugin-authoring skill.
