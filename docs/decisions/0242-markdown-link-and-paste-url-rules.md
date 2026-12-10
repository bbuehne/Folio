# 0242. Markdown link and paste-URL rules

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.15.

## Decision

- `planLink`: a selection becomes `[selection](url)` with `url` selected; an empty selection inserts `[](url)` with the caret in the text part;
  a caret inside an existing link selects its URL; a selected URL becomes `[](url)`. Selections that cross a blank line are declined.
- `planPasteUrl`: pasting a single `http(s)` or `mailto` URL over a non-empty, single-line selection with no brackets makes `[selection](url)` as one undo step.
  Every selection must qualify; anything else (including a selection that is itself a URL) is a normal paste.
  Destinations with unbalanced parentheses are wrapped in `<>`.
- The paste listener is a capture-phase listener on the editor container: Monaco 0.58 uses an EditContext element, and `getDomNode()` is null before a model is set.
