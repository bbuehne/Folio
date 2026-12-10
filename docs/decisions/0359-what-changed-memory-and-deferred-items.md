# 0359. What the reload highlight does not do yet: memory, tables, unverified surfaces

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.7.

## Decision (limits that are deliberate or deferred, with reasons)

- **Memory.** For a `reload` edit with `highlight: true` the page keeps one copy of the pre-reload text (a string reference to `model.getValue()`) until the bar hides (dismiss, user edit, another document, 30 s).
  A 50 MB document therefore holds up to two copies for at most 30 s after a reload. The host can send `highlight: false` for very large files to avoid it; the threshold is the state machine's choice (folio-e33.3), not made here.
- **CSV/TSV tables.** The rendered table is not highlighted: its rows are keyed by index, not by source range, and the table view has no per-row patch result to intersect. The raw pane and the bar work for CSV files.
  **Deferred**, reason: needs row identity in `TableView.apply`; tracked as Beads issue folio-2ep (discovered from folio-e33.7). **Done in ADR 0370** (rows carry their source lines).
- **Async blocks** (charts, diagrams, maps) are marked as whole blocks as soon as they are patched in, before they finish drawing.
- **Only the latest reload** is explained: a second reload within 30 s replaces the bar, and "What changed" shows the latest reload only, not the sum. Reasonable because each reload is a separate event the user may or may not have seen; revisit if agents write in many small bursts (the host rate-limits reloads to the final content, ARCHITECTURE 4.4).
- **Not verified:** the real WebView2 app (everything here ran in Chromium/Edge through Playwright against the fake host); screen-reader announcement of the bar; Windows high-contrast themes beyond the CSS rules and the Playwright forced-colours emulation that other specs use; the rendered highlight in Split mode while the editor drives the scroll (tested that both panes mark, not the timing of the scroll sync during the fade).
- **Not built:** a keyboard shortcut or command for "What changed" (the host owns chords, ADR 0136); the host-side banner that points at it (folio-e33.5).
