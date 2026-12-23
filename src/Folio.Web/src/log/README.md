# log

The log view (folio-d64.8, ADR 0874). Shown in the preview pane by `LivePreview` (`../render/preview.ts`) for documents whose language is
`log` or `jsonl`.

| File | Role |
|---|---|
| `display.ts` | What a line looks like on screen: terminal codes left out, other control characters as pictures. DOM-free. |
| `levels.ts` | The rules that recognise a level in a line of text. DOM-free. |
| `jsonLine.ts` | One line of JSON: members, summary, pretty printing and the field filter, all cut from the source text. DOM-free. |
| `logIndex.ts` | Line starts and levels, reused for text added at the end; the filter; both as jobs that run in slices. DOM-free. |
| `rowLayout.ts` | Where each row stands, and how many rows fit in one list. DOM-free. |
| `logView.ts`, `log.css` | `LogView`: filter bar, the rows on screen (`textContent` only), following, keyboard, selection and copying. |

The DOM-free files are tested in the node Vitest project (`tests/unit/log/*.node.test.ts`), the view in `tests/unit/render/previewLog.test.ts`
and `tests/e2e/log.spec.ts`.
