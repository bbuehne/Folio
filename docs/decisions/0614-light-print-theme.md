# 0614. Print theme: light by default; the page draws a light copy on request; HTML pages get their own light scheme

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11
- **Task:** folio-pq3 (SPEC 5.8)
- **Amends:** [ADR 0610](0610-print-and-pdf-settings-stylesheet-and-scope.md) ("dark documents print dark")

## Context

ADR 0610: the export document carries the app's theme at export time, so a document shown in the dark (or high-contrast)
theme prints dark, with forced backgrounds so its light text stays readable. On paper, and in most PDFs that are shared,
light is what people expect, and dark pages use a lot of toner. Light could not be asked for without a bridge change:
`export.html` had only `docId`. Mermaid and Vega bake their colours into the SVG when they draw, from the theme they find
(`data-folio-theme` on `<html>`) and the `--folio-md-*` values at the block, so recolouring text afterwards would leave
dark-theme diagrams on a light page.

## Decision

- **Setting** `print.theme` (`SettingsSchema`, `PrintSettings.Theme`, enum `PrintTheme`): `light` | `document`, **default
  `light`**. `light`: Export to PDF and Print are light whatever the app shows. `document`: as shown (ADR 0610 behaviour, a
  dark document prints dark with its backgrounds). Invalid values fall back to `light` and are reported like every other
  key. Export to HTML is not affected (an HTML file keeps the app's theme, ADR 0602). The Settings window controls are
  folio-fn1's; this task adds only the key.
- **Bridge (additive, backward compatible):** `ExportHtmlPayload` gains an optional `theme?: ThemeMode` (`light` | `dark` |
  `highContrast`, the existing enum). Absent: the page's theme now, exactly as before. Generated with `gen:bridge`
  (`ExportHtmlPayload.Theme`, `ThemeMode?`); new golden `tests/bridge-contract/valid/export.html.request.theme.json`; the
  old golden (no `theme`) still round-trips, so an older host keeps working. The host sends `theme: "light"` only for Print
  and PDF with `print.theme` light.
- **Page.** `HtmlExporter` puts `data-folio-theme="<theme>"` on its off-screen stage and writes the file's root and
  `color-scheme` meta in that theme. `preview.css` gives a stage that carries a theme that theme's variables: each theme block
  also matches `:root .folio-pane-preview[data-folio-theme=x]`, whose specificity (0,3,0) beats the page rule
  `html[data-folio-theme=y] .folio-pane-preview` (0,2,1) whatever the order. Mermaid (`paletteAt`) and Vega (`readCssTheme`)
  now read the theme at the block (`render/themeAt.ts`: nearest `data-folio-theme`, else the page's), so **diagrams and
  charts are drawn in the print theme**, not recoloured; their caches are keyed by palette and theme, so the live preview's
  dark drawings are neither reused nor replaced. Maps and KaTeX take their colours from CSS (`--folio-md-*`,
  `currentColor`) and follow the file's theme. The live preview, its theme and its scroll are never touched.
- **HTML documents.** Folio does not restyle user HTML (ADR 0400s), so "light" cannot mean Folio's light theme. It means
  the page's own light variant: the print view is laid out with `prefers-color-scheme: light`
  (`PrintDocumentRequest.PreferLightColorScheme`; `PrintDocumentView` calls DevTools `Emulation.setEmulatedMedia` before it
  navigates). That is per view: the profile's `PreferredColorScheme` was rejected because the isolated HTML views share the
  environment and would flip too. A page that only has dark colours prints them (with `print.backgrounds`); a page that
  follows `prefers-color-scheme` prints light even on a dark system. With `document`, the system's preference applies, as in
  the isolated view. Markdown print requests set the flag too (harmless: the export document declares its own scheme).
- Backgrounds: a light export is not forced to print backgrounds (`ExportedTheme.IsLight`); `print.backgrounds` decides.

## Consequences

- With the defaults, a dark-theme user's PDFs and printouts are light, diagrams included. Who wants the screen look sets
  `print.theme` to `document`.
- A user stylesheet (`preview.css`) rule scoped to the dark theme (`html[data-folio-theme=dark] ...`) still matches the
  stage while the page is dark, so a variable it overrides there can leak into the colours of a light diagram. The file's
  text is unaffected (its root is light). Not handled; rare (ADR 0271 tells users to override on `.folio-markdown`).
- An older page (before this field) ignores `theme`: the host would get a dark export and force its backgrounds (ADR
  0610). Host and page ship together, so this only matters for mixed builds.

## Tests

- Core `PrintSettingsTests` (+8): default light, `light`/`document` read (case-insensitive), unknown values fall back and are
  reported, written as `"theme": "document"`. `BridgeContractTests` (the new golden through the generated records, and the
  catalogue coverage check).
- ViewModels: `PrintExportTests` (+6): default light; the page is asked for `Light` for PDF and Print and the printer is told
  to prefer light; `document` sends no theme and a dark document keeps forced backgrounds; Export to HTML never asks for a
  theme; HTML documents prefer light only with `light` and the page is never asked. `HtmlExportTests` (+1, +1 assertion):
  `BridgeSession` puts the theme on the wire and leaves it out when null.
- Vitest: `themeAt.test.ts` (9: the nearest theme wins; Mermaid's palette and Vega's chart theme use it);
  `exporter.test.ts` (+3: a light export of a dark page has a light root and `color-scheme`, its blocks mount in a light
  stage, the chart is marked light, the page stays dark; no theme keeps the page's; a light export of a dark page draws the
  same chart SVG as an export of a light page and a different one from the dark export).
- Playwright `exportPrintTheme.spec.ts` (1, real Edge and the real stylesheet): a dark page's light export has a white page,
  light text, and Mermaid and Vega colours equal to an export made in the light theme and different from the dark one; the
  page stays dark. Negative check by hand: without the stage selectors in `preview.css` this test fails.
- WPF `DocumentPrintingTests` (+4): the print view emulates light and dark (computed background and the PDF's fill colours,
  independent of the machine's own preference); the printer asks for light only when the request says so, and a page with a
  dark variant then prints no dark fill; the PDF colour reader sees a dark export's page colour and not a light one's.
- FlaUI `ExportPdfTests` (+2 cases): in the real app in the dark theme, a Markdown document's PDF has no dark page fill by
  default, and has it with `print.theme` "document" (the control).

## Not verified

Printing to a physical printer; a user stylesheet's dark-scoped overrides in a light print (described above, not tested);
the system print dialog path (same request, not driven).

## References

SPEC 5.8; ADR 0270, 0271, 0293, 0400, 0602, 0610, 0611, 0613. Chrome DevTools Protocol `Emulation.setEmulatedMedia`.
