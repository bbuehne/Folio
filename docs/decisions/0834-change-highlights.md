# 0834. Lasting change marks: keep, navigate and count what an outside write changed

- **Status:** Accepted (2026-12-17; owner decision q42, the rest the orchestrator's, revisit)
- **Date:** 2026-12-17
- **Tasks:** folio-d64.2 (epic folio-d64)
- **Extends:** [ADR 0352](0352-reload-edit-contract-and-page-local-what-changed.md) (reload highlight contract, "What changed"),
  [ADR 0353](0353-change-highlight-look-fade-reduced-motion-themes.md) (look, 1.8 s fade, reduced motion, themes),
  [ADR 0355](0355-changed-lines-and-block-intersection.md) (changed line runs, block intersection in the rendered view),
  [ADR 0370](0370-csv-table-reload-highlight.md) (CSV rows); conventions of [ADR 0351](0351-diff-view-in-the-page.md) (F8)

## Context

Folio already marks what an outside write changed: after a `doc.applyEdits` with reason `reload` and `highlight: true`,
the raw view marks the changed lines and the rendered view the top-level blocks (and CSV rows) whose source lines intersect
the changed runs, with a tint that fades over 1.8 s; a "What changed" bar opens a diff of exactly that reload. (Issue
folio-d64.2 was filed without noticing this; this record narrows it to what is missing.)

What is missing for watching an agent:

1. The marks last 1.8 s. A user reading elsewhere, or in another window, never sees them.
2. There is no way to go from one marked change to the next.
3. A deletion between two blocks marks nothing in the rendered view (ADR 0355's stated limit).
4. Nothing says how many places changed, and there is no command to clear marks.

## Decision

### Decided (orchestrator)

- **Same pipeline.** The line runs (ADR 0355), the block intersection and the CSV row mapping (ADR 0370) are reused as they
  are. Only how long the marks stay, how they are navigated and the deletion marker are added. Raw and rendered views
  behave the same way.
- **Persistent marks** use the same classes and theme variables as ADR 0353, without the fade (a steady, lighter tint
  plus the margin bar); a new mark arriving still plays the existing 1.8 s fade first, then settles to the steady mark.
  Reduced motion: no fade, the steady mark at once.
- **Deletion marker.** In the rendered view, a run that falls between two blocks (a deletion) puts a thin dashed separator
  between them, labelled "Content removed here" for screen readers. The raw view already marks the line.
- **Navigation.** F8 / Shift+F8 go to the next / previous marked change in the view that has focus (raw lines or
  rendered blocks), wrapping; the target is scrolled into view with the reader's other positions unchanged. In the raw
  view F8 already belongs to nothing else outside the diff view; inside the diff view its existing meaning wins.
  Escape (when nothing else uses it) and "Clear change marks" (View menu, command palette) clear the marks.
- **Count.** A polite live announcement once per write ("4 places changed outside Folio") and the count in the status bar
  while marks are shown.
- **When marks are dropped regardless of the owner's choice:** the user edits the document (their own typing makes old
  line numbers wrong for raw marks; rendered marks of untouched blocks stay), the tab is reloaded from disk with Revert,
  or the document is replaced (`doc.open`).
- **Setting:** `editor.changeMarks` with the owner's choice as the default and the other options available, plus "Off"
  (only the existing 1.8 s flash).
- **Scope:** Markdown and CSV rendered views and the raw editor, as today. Not the isolated HTML view or the LaTeX PDF view
  (unchanged; noted in the docs).

### Owner decision (2026-12-17, q42)

**Marks stay until the next outside write.** The marks of a write replace those of the previous write; Escape or
"Clear change marks" remove them earlier. This is the default of `editor.changeMarks` (`untilNextWrite`); the setting also
offers `untilCleared` (marks add up) and `fade` (the 1.8 s flash only, as before this record).

## Consequences

- Marks that add up can cover much of a document an agent rewrites wholesale; the count says so, and Clear resets.
- With the default (`untilNextWrite`) a new write replaces all marks, so raw marks never outlive their own write. With
  `untilCleared` raw line marks are kept valid across later outside writes by mapping them through each reload's edits
  (the same line-diff edits ADR 0344 applies); a mark whose lines a later reload deleted is dropped.
- Tests: unit tests for mark mapping across reloads and for the deletion separator; Playwright for persistence, F8 in both
  views, Escape/Clear, the count, reduced motion and themes; a FlaUI smoke; screenshots.

## Alternatives considered

- **A second, block-level highlight system driven by the patch's "built" blocks** (this record's first draft): duplicates
  ADR 0355 and disagrees with it on moved blocks. Rejected.
