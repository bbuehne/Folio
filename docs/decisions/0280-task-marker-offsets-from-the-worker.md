# 0280. Task checkboxes carry the offset of their `[ ]` marker (`data-task-marker`)

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.12.

## Decision

- The render worker writes `data-task-marker="<offset>"` on the `<input type="checkbox">` of every task item: the UTF-16 offset of the `[` of `[ ]` / `[x]` / `[X]` in exactly the text the worker parsed (the Monaco model text, CRLF counting as two units). `markdown/tasks.ts` (`addTaskMarkers`, `taskMarkerOffset`) computes it.
- It is found from the list item's own start offset (its bullet or number) by an anchored pattern: bullet or number, blanks, `[`, space or `x` or `X`, `]`, then a blank or the end; and only when the marker's state equals the checkbox's `checked`. Nested lists, ordered lists, blockquotes and loose lists all work because the item's start is the mdast position of the list item; no arithmetic on the rendered text is involved.
- It is added by the same stage as `data-source-*`, after the sanitizer (`sanitizePreviewTree`), so it never comes from the document's HTML. The worker's schema does not allow it on any element; a raw `<input data-task-marker>` loses it. A raw `<li>` that looks like a task item carries no marker because its source does not start with a bullet.
- Narrow allowlist addition: the page's `checkedAttributeValue` accepts `data-task-marker` only on `input` and only as 1 to 10 digits (the xss checks, the corpus and `tasks.node.test.ts` cover raw forgeries). `data-*` was already allowed by name; this makes the value checked.
- Block keys and patching treat it like `data-source-offset-*`: `blockKey` serialises it relative to the block's start offset (a block that only moves keeps its key) and `shiftPositions` re-numbers it, so kept blocks stay correct after an edit above them.

## Not covered

An item whose source does not start with a recognisable marker (a task item produced by something other than Markdown task syntax) gets no marker: its checkbox stays disabled.
