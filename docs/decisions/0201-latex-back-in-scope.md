# 0201. LaTeX is back in scope

- **Status:** Accepted
- **Date:** 2026-12-16
- **Supersedes:** the scope decision of ADR 0200 ("LaTeX is out of the initial release"). ADR 0200's record of what the
  1.0 `.tex` handling was stays true until the LaTeX epic replaces it.

## Context

ADR 0200 (2026-12-10) moved LaTeX document support to a post-1.0 epic (folio-06s). On 2026-12-16, after 0.9.6, the
owner brought it back: "let's bring latex back into scope as well." Two choices changed what gets built, and the owner
took the recommended option for both (CC-Docket q35 and q36, 2026-12-16).

## Decision

- LaTeX document support (SPEC 5.5, the LaTeX parts of 5.7 and 5.8) is in scope again, as epic folio-06s, before 1.0.
- **Tectonic (q35):** downloaded on first use, as ADR 0013 proposes: a pinned release from the official GitHub release,
  size and SHA-256 checked against constants compiled into Folio before extracting, into Folio's cache folder. Not
  bundled in the installer. ADR 0013 becomes Accepted; its pin is re-checked against the newest release when the work
  starts.
- **PDF view (q36):** pdf.js (Mozilla, Apache-2.0), drawn by Folio's own page, not the WebView2 built-in PDF viewer.
  Reasons: keep the reading position when an agent's edit rebuilds the PDF (Folio's main job), SyncTeX in both
  directions, Folio's theme and find. The exact pdf.js version, where it runs (user-content WebView2 vs app page), and
  its security settings are decided in the PDF view task (folio-7kw.4) with its own ADR.

## Consequences

- SPEC.md, ARCHITECTURE.md and EXECUTION_PLAN.md drop their "post-1.0" notes for LaTeX as the tasks land.
- The `.tex` file-association toggle and the Rendered/Split views for `.tex` return with the PDF view (ADR 0200 removed
  them; the legacy `fileAssociations.latex` key was preserved for exactly this). The toggle: ADR 0828.
- First LaTeX use needs network twice (the binary, then TeX packages); both need progress and clear failure messages.
- pdf.js is a new shipped dependency: THIRD_PARTY_NOTICES entry when it is added.

## References

- ADR 0013, ADR 0200; SPEC 5.5, 5.7, 5.8; Beads folio-06s, folio-7kw.1-5
