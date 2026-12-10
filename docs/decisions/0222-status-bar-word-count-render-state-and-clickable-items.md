# 0222. Status bar: word count, render status and clickable items

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.16.

## Decision

- **Word count** (`WordCounter`: tokens with at least one letter or digit) is computed synchronously for documents up to
  `SyncWordCountChars`; larger ones are counted off the edit path after a debounce and keep the previous figure meanwhile.
- **Render status** shows only what the host knows: `BridgeSession` reports None (no session or disposed), Rendering (document
  opened but `view.ready` not yet received for the newest open) and Complete. It covers the editor surface only and is not tied to
  the preview/renderer state of folio-7aq.14; connecting that is future work. The item is hidden when Complete.
- The encoding and line-ending items are buttons that run `encoding.change` and `lineEnding.change`, keeping AutomationIds
  `StatusEncoding` / `StatusLineEnding` and names "Encoding: ..." / "Line endings: ...". New items: `StatusWordCount`,
  `StatusRender`. Pickers use `IDialogService.PickChoiceAsync` (ShellDialog with stacked buttons `Choice_<id>`).

## Amendment (folio-7aq.14 merge, 2026-12-10)

With the live preview (ADR 0215) the render status also counts the preview: outside Raw mode it shows Rendering until the
preview has reported `render.completed` for the newest `doc.open`. It does not wait for later versions, so typing in Split
mode does not flash "Rendering…" on every keystroke. `BridgeSession.IsRenderComplete` (used by waiters, tests and
Folio.Snap) keeps the strict rule: the preview must match the current version. Test:
`BridgeSessionTests.In_rendered_mode_the_render_status_waits_for_the_first_preview_but_not_for_later_versions`.
