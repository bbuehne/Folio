# 0003. Bridge, WebView2 hosting and Monaco move into M1

- **Status:** Accepted
- **Date:** 2026-12-09

## Context

SPEC 7 lists the message bridge and Monaco integration under M2 and keeps M1
to the shell (windows, tabs, open/save, session, hot exit). M1 still needs a
way to show and edit text. The options were a temporary native WPF text editor
in M1, replaced by Monaco in M2, or bringing the bridge, WebView2 hosting and
the Monaco raw editor forward into M1. The agent queued the question as `q2`.

## Decision

The owner answered `q2` on 2026-12-09: the message bridge (protocol v1),
WebView2 hosting and the Monaco raw editor are built in **M1**. M1 edits through
Monaco from the start. There is **no native WPF text editor at any point**.

M2 keeps the Markdown pipeline, rendered and split views, scroll sync and the
remaining bridge messages marked "M2" in ARCHITECTURE 6.6.

## Consequences

- No throwaway editor code; the save, dirty-state and hot-exit paths are built
  once against the real editor and the real bridge (ARCHITECTURE 4).
- M1 is larger and carries the riskiest cross-layer work (bridge, WebView2
  lifetime, origin checks). Those tasks are Opus tasks (EXECUTION_PLAN 3).
- FlaUI smoke tests in M1 must drive a WebView2-hosted editor, so the
  render-complete signal (`view.ready`, ARCHITECTURE 10.1) is needed in M1.
- The bridge catalogue in ARCHITECTURE 6.6 marks which messages exist in M1.

## Alternatives considered

- **WPF `TextBox`/AvalonEdit-style editor in M1, Monaco in M2:** duplicate
  work, and exact-preservation and dirty tracking would be built twice.
- **Keep M1 read-only:** contradicts M1's open/save requirement.

## References

- SPEC 7 (M1, M2), 5.3
- ARCHITECTURE.md header note, sections 4, 6.6, 10.1, 11 item 21
- Owner answer to queued question q2, 2026-12-09
- Beads: folio-53h.5; M1 epic folio-72m. The moved tasks keep their original
  ids: folio-7aq.1 (message bridge v1), folio-7aq.2 (WebView2 hosting),
  folio-7aq.3 (Monaco raw editor).
