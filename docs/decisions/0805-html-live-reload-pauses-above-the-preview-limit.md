# 0805. The HTML view's live reload pauses above the preview limit

- **Status:** Accepted (revisit)
- **Date:** 2026-12-12
- **Task:** folio-8gx.9; amends ADR 0402 and 0804

## Context

ADR 0804 opens HTML above `largeFile.previewThresholdBytes` (default 5 MiB) in the raw view, but a page that grows past
the limit while its rendered view is shown (an agent rewriting it, or typing in Split) still reloaded after every change
from disk and 700 ms after every typing pause (ADR 0402). A 56 MiB page took 21.5 s and about 4 GB in WebView2 per load
(docs/PERFORMANCE.md).

The Markdown preview's large-file rule (preview.ts) is the model: the limit is checked on every update, above it the pane
shows a notice instead of rendering ("Live preview is off: ..."), and it renders again by itself once the text is at or
below the limit. The tab's view mode is never changed on an update; only the open path picks Raw (ADR 0733, 0804).

## Decision

`HtmlPreviewSession.Recompute` (ViewModels) gates automatic reloads:

- When **only the text** changed (typing, a change from disk, Revert), the tab shows the rendered view (Rendered or Split),
  the document can be served, and the new text's UTF-8 size is above the limit (`OpenViewMode.ExceedsPreviewLimit`, the
  page's rule), the view is **not** reloaded. The state keeps its revision and the served text (the page and any
  self-reload by its scripts get the text it showed) and sets `HtmlViewState.LiveReloadPaused`.
- The view's existing notice line, beside the Reload button, says: "Live reload is paused: this document is larger than
  5 MB (setting largeFile.previewThresholdBytes). The view shows an earlier version; Reload shows the current text." The
  size is formatted as the Markdown notice formats it.
- **Resumes by itself** when a later change brings the text to or below the limit, or when the limit is raised in
  settings (the session now also follows `EditorHostContext.SettingsChanged`), matching the Markdown preview.
- **Explicit requests still draw the current text at any size**, as ADR 0804's "choosing Rendered still draws it":
  Reload (F5 or the button), switching from Raw to Rendered or Split, the scripts toggle, "Load remote content", a
  settings change to `html.*`, and Save As to another folder.
- The view is not switched to Raw. Changing the user's view mode on an update would differ from Markdown and would move
  the user's focus while an agent writes; the notice plus Reload offers the same choice without it.
- The raw view is not gated: the HTML view only loads while it is shown, so keeping its state current costs nothing,
  and the next switch to the rendered view loads the newest text.

## Consequences

- A page above the limit is drawn only on request. While paused, the view shows an older text than the editor (stated
  in the notice).
- A background tab left in Rendered that grows past the limit before it was ever shown loads its last unpaused text when
  first shown, with the notice; Reload draws the current one.
- Tests: `HtmlPreviewSessionTests` (pause on typing and on a change from disk, UTF-8 measure, resume on shrink and on a
  raised limit, Raw not gated, Raw-to-Rendered and Reload and the scripts toggle load the current text, notice wording).
  The WPF view is unchanged (it binds `Notice` and loads only on a new revision); no window test was added or run for
  this change.
