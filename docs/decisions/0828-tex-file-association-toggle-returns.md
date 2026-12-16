# 0828. The .tex file-association toggle returns

- **Status:** Accepted (revisit)
- **Date:** 2026-12-16
- **Task:** folio-06s.3
- **Builds on:** [ADR 0201](0201-latex-back-in-scope.md) (LaTeX is back in scope), [ADR 0203](0203-pdf-view-pdfjs.md) (the PDF view),
  [ADR 0720](0720-per-user-file-associations-and-open-with-folio.md) (per-user associations), [ADR 0735](0735-make-folio-the-default-through-windows-own-ui.md)
  (capable application), [ADR 0730](0730-icons-and-product-art.md) (type icons)
- **Reverses:** the toggle removal in [ADR 0200](0200-latex-out-of-the-initial-release.md) (folio-72m.31)

## Context

ADR 0200 removed `FileAssociationSettings.Latex`, the `fileAssociations.latex` descriptor, `SettingsViewModel.AssociateLatex` and the
Settings checkbox, because 1.0 had no rendered view for `.tex` and should not offer to become the `.tex` app. It kept the settings key
on purpose: an unknown key is preserved on write. ADR 0201 brought LaTeX back and ADR 0203 gave `.tex` its PDF view, so the reason
for the removal is gone. Since ADR 0200 the file-association code grew: capable-app registration and "Make Folio the default" (ADR
0735), type icons (ADR 0730), catalog-worded Settings rows (ADR 0160-0164) and the first-run Welcome choices (ADR 0731).

## Decision

1. **`.tex` is a third file type, like Markdown and HTML.** `FileAssociations.Latex` = ProgID `Folio.Latex`, type name "LaTeX
   document", extension `.tex` only, icon `Latex.ico`. It registers exactly as the others: the ProgID with `DefaultIcon` and
   `shell\open\command`, `.tex\OpenWithProgids\Folio.Latex` (REG_NONE), the `SystemFileAssociations\.tex\shell\Folio.Open` verb, and
   the `.tex` entry in Folio's capabilities (so Folio is offered on Windows' Default apps page). Never the extension's default value,
   never `UserChoice`. Unregistering removes only Folio's values and prunes keys that became empty; another app's `.tex` keys stay
   byte for byte. The capable-app entries go with the last type. The capability description now reads "Markdown, HTML and LaTeX".
2. **Only `.tex`.** No `.ltx`, `.sty`, `.cls` or `.bib`: `.tex` is the one extension Folio's format detection treats as a LaTeX
   document to compile and show (the others are support files). More extensions are a one-line change in `FileAssociations.Latex`.
3. **Setting `fileAssociations.latex`, default false.** The removed property was also `false` by default, and every association is
   opt-in (ADR 0720). The descriptor is back, so a value saved before ADR 0200 applies again. It was never registered while the
   toggle was gone, so a user who had it on gets the registration the next time an installed Folio applies its settings (an update, or any change to an association or shell setting).
4. **Where it is offered.** Settings > Windows integration > "LaTeX files" (one `SettingsCatalog` row, tagged "Changes Windows",
   installed only), and the Welcome window (it offers Markdown and HTML, so it offers LaTeX). `ShellIntegrationFollower` watches the
   key. The "Make Folio the default" button counts `.tex` as an association (`HasAssociations`); the start-up notice and the status
   lines still speak about Markdown (and the Settings status lines about Markdown and HTML): a `.tex` status line is not added.
5. **Icon.** `Latex.ico` (a violet "TX" badge on the same page, hand-drawn SVG `assets/brand/folio-latex*.svg`, rendered by
   `tools/brand/render_icons.py`) ships beside the exe; `Pack-Folio.ps1` refuses to pack without it. Revisit the drawing with the
   others when the icons are redone.

## Consequences

- An installed Folio with the toggle on lists itself under Open with for `.tex` and in Default apps; a double-click opens Folio
  only after the user chooses Folio in Windows.
- Settings, Welcome and the registry code have one more row each. Tests: `FileAssociationsTests` (exact values, toggle on/off
  restores the hive, uninstall, other apps' `.tex` keys), a settings round trip with a legacy `latex` key, view model and window
  control lists.
- Not verified: real Explorer, the Default apps page and the icon in Explorer (the in-memory registry stands in, ADR 0723).
- Revisit: more extensions; a `.tex` status line in the default-app section.
