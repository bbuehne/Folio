# 0200. LaTeX is out of the initial release

- **Status:** Accepted; scope superseded by ADR 0201 (2026-12-16)
- **Date:** 2026-12-10

## Context

SPEC 1, 2, 4, 5.5, 5.7 and 5.8 put LaTeX (Tectonic compile to PDF, PDF rendered view, log-parsed
error panel, multi-file projects with `.bib`, background package downloads, SyncTeX stretch) in
milestone M4 alongside the isolated HTML preview. On 2026-12-10, during M1, the owner decided:
"Pull LaTeX from our initial release."

## Decision

LaTeX document support is not part of Folio 1.0. It moves to a post-1.0 epic in Beads
("LaTeX rendering (post-1.0)"), with the M4 LaTeX tasks moved there and deferred, not deleted.

Out of 1.0:
- Tectonic acquisition (ADR 0013 is kept for when the work resumes; its status becomes "Proposed").
- The LaTeX compile service in Folio.Core, the PDF rendered view, the error panel and log parser,
  multi-file root detection and `.bib` watching, first-use package downloads, SyncTeX.
- LaTeX sections in the outline panel (SPEC 5.7) and "the compiled PDF is the export" (SPEC 5.8).
- The Tectonic cache folder (ARCHITECTURE 11) is not created.

Unaffected:
- Math in Markdown (KaTeX, SPEC 4.1) is part of the Markdown pipeline, not LaTeX document
  support, and stays in M2.
- M4 becomes "HTML": the isolated HTML preview (SPEC 5.6).
- Fixtures under `fixtures/` that are LaTeX files stay as they are (never modify originals).

`.tex` in 1.0 (owner's answer to CC-Docket q7, 2026-12-10): a `.tex` file opens as text in Monaco
with LaTeX highlighting (already built in M1), with no rendered view, and the "LaTeX (.tex)"
file-association toggle is removed from Settings so 1.0 never offers to become the default `.tex`
app. Implemented by Beads folio-72m.31.

## Consequences

- SPEC.md carries a dated scope note in each affected section; ARCHITECTURE.md and
  EXECUTION_PLAN.md mark LaTeX items as post-1.0.
- M4 shrinks to the isolated HTML WebView2 and its gate.
- When LaTeX returns, the deferred tasks and ADR 0013 are the starting point; the architecture
  keeps room for it (Core service behind a seam, PDF shown in the user-content WebView2).

## Implementation of the `.tex` decision (folio-72m.31)

- `FormatInfo.HasRenderedView` is false for `FormatKind.LaTeX` as well as plain text. A `.tex` tab offers only
  `ViewMode.Raw`, so Rendered, Split and Cycle are disabled in the View menu, the command palette and the
  shortcuts, and a saved session that recorded another mode for a `.tex` tab falls back to Raw. The format keeps
  `FormatKind.LaTeX` and the `latex` Monaco language id, so highlighting is unchanged.
- The "LaTeX (.tex)" toggle is gone from Settings: `FileAssociationSettings.Latex`, the
  `fileAssociations.latex` schema descriptor, `SettingsViewModel.AssociateLatex` and the Settings window checkbox
  are removed.
- A settings file that still has `fileAssociations.latex` loads with no diagnostic and keeps the key on write.
  The store reads only keys that have a descriptor and edits the parsed JSON tree in place, so an unknown key is
  ignored and preserved exactly as ADR 0050 describes (and a file that cannot be parsed is still never
  overwritten, ADR 0162). No migration and no schema version bump: the key is simply no longer known. If LaTeX
  returns after 1.0, re-adding the descriptor makes the old value take effect again.
- Tests: `.tex` offers Raw only (format, tab and command level); the legacy key loads clean and survives a write;
  the Settings window control lists no longer include `Setting_AssociateLatex`.
- 2026-12-16: the toggle is back (ADR 0828, folio-06s.3): the descriptor, `FileAssociationSettings.Latex`, `AssociateLatex` and
  the Settings and Welcome controls return, and an old `fileAssociations.latex` value applies again.
