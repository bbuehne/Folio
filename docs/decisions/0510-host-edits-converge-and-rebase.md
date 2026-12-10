# 0510. Host edits converge on the page and rebase past a racing keystroke

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-4mr
- **Amends:** ADR 0131 (the drop rule), ADR 0347

## Context

ADR 0131 dropped a user edit that reached the host while a host batch (`doc.applyEdits`) was in flight, then reopened the
page from Core. ADR 0347 fixed this for automatic reloads only. Every other host edit (Revert, Reopen with Encoding, the
explicit Reload, and a change Core makes on its own while a page is open) could still lose a keystroke.

## Decision

`BridgeSession` keeps one rule: **Core takes every user edit the page reports, in the page's order**. Monaco stays the
single ordering point. A host edit can only change Core after the page applied it.

- **Page first for replacements** (`ReplaceThroughPageAsync`, `PageReplacement`): the host diffs Core's text (the expected
  base) against the target (`LineDiff`), sends it on the page's version, and commits to Core only from the echo (or the
  reply, see below), and only if Core still holds the expected base. If the page answers `conflict`, or a keystroke reaches
  Core first, the outcome is `Overtaken` and the caller decides (ADR 0511). Nothing is committed.
- **Core-first pushes converge** (`Converge`): a change Core already made (for example `ApplyReload` on a tab whose page is
  open, or text Core received while the page was opening) is sent as one `LfText.Diff` edit against the page's version. If a
  keystroke arrives before the echo, `HostEditRebase.TryShiftPast` moves the user's edits past the pushed edit, Core applies
  them, and the loop sends whatever still differs. When the user's edit touches the text the push replaced, **the user's
  edit wins**: Core takes the page's text and an error dialog names the document and says the edit was kept.
- **A late echo:** when the reply arrives before its echo, the reply is taken as the echo (the version matches), and the
  echo that follows is ignored once. A keystroke between the two is then an ordinary in-step user edit.
- The page is reopened from Core only for real faults (`bad_request`, a failed send, an echo or `doc.changed` that does not
  fit). Those paths still drop a keystroke in flight; see ADR 0512 and `folio-ea2`.

## Consequences

- No new bridge message; the protocol stays v1. The page is unchanged.
- The user-wins rule can undo part of a Core-first change; the dialog says so. Explicit actions do not use this path (ADR 0511).
- Tests: `BridgeSessionHostEditRaceTests` (every kind, both orders, late echo), `HostEditRebaseTests` (including 3,000
  random cases checked against applying both edits at once), Playwright `hostEditRace.spec.ts`.
