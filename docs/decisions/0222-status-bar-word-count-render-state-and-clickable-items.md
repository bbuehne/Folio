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
