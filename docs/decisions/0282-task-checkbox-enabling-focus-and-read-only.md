# 0282. When a task checkbox is clickable, and how it behaves

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.12.

## Decision

- The renderer keeps every checkbox `disabled` (the sanitizer requires it). `LivePreview` clears `disabled` only on `input[type=checkbox][data-task-marker]` and only while the pane is shown (Rendered or Split), the open document is writable (`ObservedDocument.readOnly`, from `doc.open` and `doc.setOptions`), a toggle handler exists and the pane shows Markdown. Anything else, including every raw HTML `<input>`, stays disabled. A read-only document therefore shows disabled boxes; switching read-only or the view mode re-applies this without a render (`DocumentObserver.readOnlyChanged`, `setMode`).
- The click is always cancelled: the preview never flips a box itself, it shows what the source says after the edit (the preview stays derived). The box changes after the next render, about 30 ms later in the measured fixtures.
- Space on a focused checkbox is the browser's own click, so keyboard users get the same path. Each marked checkbox gets an `aria-label` from its item text. Because a toggle re-renders and replaces the block, focus is put back on the checkbox with the same marker offset after the patch.
- A click while the preview lags the document (`#isCurrent()` false) is ignored and the render that is already due runs; the editor also checks the version (0281).
- `preview.css`: the pointer cursor only on enabled marked checkboxes.

## Consequence

Raw mode shows no preview, so nothing can toggle there; a forced `click()` on a hidden box in Raw is refused by the same enabled check (Playwright).
