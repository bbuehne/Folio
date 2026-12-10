# 0240. Markdown emphasis toggle (Ctrl+B / Ctrl+I)

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.15.

## Decision

- Pure planner `planToggleEmphasis` in `src/markdown/editing.ts`. The Monaco glue (`editor/markdownHelpers.ts`) only applies the plan with
  `executeEdits` between `pushUndoStop` calls, so one key press is one undo step and an ordinary user edit (it returns to the host as `doc.changed`).
- Asterisk markers only (`**bold**`, `*italic*`). Runs of asterisks are capped at 3; italic is on when the surrounding run is odd, bold when it is at least 2,
  so `***x***` toggles each independently.
- A caret inside or touching a word affects that word; elsewhere it inserts an empty pair with the caret between.
- Multi-line selections are wrapped per non-blank line, skipping list, quote and heading prefixes; they unwrap only if every line is wrapped.
- Multi-cursor: each selection is planned independently; overlapping groups are dropped, and selections are mapped into post-edit coordinates.
- Active only when the model language is `markdown` and the editor is writable (`keybindingContext` plus `precondition`). Other languages keep Monaco's own keys.
- Ctrl+B and Ctrl+I stay editor-local and are not Folio commands (ADR 0025, 0064, 0165); the shell forwards only Alt keys, F10 and lone Alt (ADR 0136).
