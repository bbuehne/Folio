# 0283. Task toggle tests: what is covered where

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.12.

## Decision

- Vitest (node): marker offsets for flat, nested, ordered, blockquote, loose, CRLF and CJK/emoji sources and for lookalikes (`tasks.node.test.ts`), the pure plan and its refusals (`markdown/tasks.test.ts`), the sanitizer corpus with forged markers (`xss*`), and the observer's read-only reports.
- Vitest (jsdom): enabling rules, click requests, stale refusal, offset shifting through keyed patching and focus restore (`previewTasks.test.ts`); `TaskToggler` against a minimal Monaco fake (`taskToggle.test.ts`).
- Playwright (Edge, real Monaco): click, one user `doc.changed`, one undo step per toggle, Space, CRLF and CJK/emoji, four cursors surviving, read-only (open and via `doc.setOptions`), Raw, raw `<input>` stripped or inert (`tasks.spec.ts`).
- App.Wpf (real WebView2 page in a tab, mixed-EOL fixture copy): the click makes the tab dirty, the file stays byte-identical until Save, Save changes one byte.
- FlaUI: the checkbox is driven with UIA's Toggle pattern (`CheckBox.Toggle()`), which Chromium maps to a click on the input; it works because the box is enabled. The test asserts the unsaved marker, an untouched file, and Save writing the one changed character with CRLF kept.

## Not covered

A click that races a keystroke inside the same browser task is not reproducible from outside the page; the refusal is unit tested at both layers (preview and toggler).
