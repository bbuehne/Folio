# folio-link

A mod for Claude Code that shows a session's questions in [Folio](https://github.com/bbuehne/Folio) and brings your answers back.

Claude queues questions and tasks with the [CC-Docket](https://github.com/bbuehne/cc-docket) mod. folio-link copies that queue to Folio's Inbox panel, so you can answer several sessions in one place while you read their documents. You can still answer in CC-Docket. Whichever you answer first counts, and the item leaves the other.

## What you need

- Folio with the Inbox panel. The option `--no-start` of `folio bridge` arrived together with this mod; with an older Folio see [Troubleshooting](#troubleshooting).
- Claude Code with mods, and CC-Docket installed and turned on.

## Install

This mod is not on a marketplace. Install it from a copy of the Folio repository:

1. In Claude Code, add the `connectors` folder as a marketplace: `/plugin marketplace add <path to your copy>/connectors`
2. Install the mod: `/plugin install folio-link@folio-connectors`
3. In a session, type `/docket mods on`. CC-Docket then lets other mods read and answer its queue. Without it folio-link shows nothing.
4. In Folio, turn on Settings > Connections > **Claude sessions**. If you leave it off, Folio asks you about each session that connects.

Type `/folio-link` to see how the connection stands.

## How it works

- **Start.** When a session starts, folio-link connects to Folio if Folio is running. If it is not, folio-link starts Folio quietly the first time a question waits for you.
- **Closing Folio.** If you close Folio, it stays closed. folio-link looks for it again when a new question arrives or a turn ends, at most once a minute, and never starts it by itself in that session.
- **Tasks.** Choose **Done** or **I can't do this**. What you type goes along as a note. Text alone is not sent, because it does not say which of the two you mean.
- **Groups.** CC-Docket sends the answers of a group together. After you answer one, the Inbox shows it as answered, and the item says that it waits for the rest of the group.
- **Questions Claude moved on from** show what Claude assumed. Folio asks you to confirm before it sends a correction.
- **Status.** The Inbox shows whether the session is working, waiting or idle, and its last report (at most 2,000 characters).

## Command

| Command | What it does |
|---|---|
| `/folio-link` | Says how the connection stands, and what to do if it does not work |
| `/folio-link connect` | Connects now, and starts Folio if needed |
| `/folio-link off` | Stops for this session, until you type `connect` |

## Options

| Option | Default | Meaning |
|---|---|---|
| `folioPath` | empty | Windows: the full path of `folio.exe`. Empty: the installed Folio, else the `folio` command on `PATH`. Mac: the full path of `Folio.app`. Empty: Folio in the Applications folder, yours or everyone's |
| `startsFolio` | on | Start Folio when a question waits. Off: only connect to a Folio that is running |

## What it never does

- It never answers for you, and never sends an answer twice.
- It reads the queue only through CC-Docket's own interface, and only while you have opened it. It does not watch Claude's tool calls or read your prompts.
- It does not send your documents or the conversation to Folio. It sends the queue, the session's id and name, its folder and project folder, what it is doing, and its last report.
- It does not use the network. It starts `folio bridge` on this computer and talks to that.
- It never retries after Folio refused the session. You decide with `/folio-link connect`.

## Troubleshooting

| What it says | What to do |
|---|---|
| CC-Docket is not here | Install CC-Docket or turn it on |
| CC-Docket is shut to other mods | Type `/docket mods on` |
| waiting for your permission in Folio | Answer the bar in Folio, or turn on Settings > Connections > Claude sessions |
| not connected to Folio | Type `/folio-link` for the reason, then `/folio-link connect` |
| Folio was not found | Install Folio, or set `folioPath` |
| Claude Code refused to start Folio's bridge | A policy or another mod does not let mods start programs. folio-link cannot work there |
| This Folio is too old to be asked whether it is running | Update Folio. Until then folio-link connects only when a question waits, or with `/folio-link connect` |

The Inbox shows at most 200 items of a session. Very long texts are shortened, and the item says so. If the suggested answers cannot be shown exactly, they are listed in the text and not offered as buttons.

For more detail run Claude Code with `--debug` and look for lines from `folio-link`.

## Platforms

Windows. On a Mac it needs Folio for Mac, which is not released yet. The place that looks for Folio is one file (`hooks/lib/places.ts`).

## Development

- `node --test "connectors/**/*.test.mjs"` tests the rules (from the repository's root; CI runs it).
- `claude plugin validate connectors/folio-link` and `claude plugin test connectors/folio-link` check the mod inside Claude Code's test kit, with stand-ins for CC-Docket and Folio. CI does not run these.
- `tests/samples/to-folio.jsonl` holds the lines the mod really sends. A test of Folio.Core reads them. After a change on purpose, renew the file with `FOLIO_LINK_SAMPLES=write` set for `samples.test.mjs`.
- The design is in [ADR 0867](../../docs/decisions/0867-folio-link-relays-the-docket-queue.md).

MIT license, as Folio.
