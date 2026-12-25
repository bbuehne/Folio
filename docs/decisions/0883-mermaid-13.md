# 0883. Mermaid 13: diagrams without a style element, and Folio's own rules for its variables

- **Status:** Accepted (revisit)
- **Date:** 2026-12-25
- **Task:** folio-s4h
- **Amends:** ADR 0291 (scope), 0292 (document configuration), 0293 (theme), 0294 (labels), 0295 (bundle and licenses)

## Context

Mermaid 13.0.0 (2026-12-16) is a rewrite. It draws without the page, always writes labels as SVG text, writes no
`<style>` element, and gives only the root an id. Colours, font and line widths are variables on the root
(`--_l: var(--mermaid-lineColor, #888)`) that the shapes refer to (`stroke="var(--_l)"`). ELK, math in labels, icons,
HTML labels, click callbacks and the hand-drawn look are separate plugins.

Folio's filter dropped those variables, so diagrams came out black. A trial with the 24 recorded samples, the fixtures
in four themes and the hostile cases showed what else changed.

## Decision

- **Use 13.0.0**, pinned, with `@mermaid-js/plugin-hand-drawn` 13.0.0 (MIT, roughjs) so `look: handDrawn` keeps working.
- **Variables in the scope.** Only the diagram's root `svg` may define variables, only with Mermaid's own names (`--_x`),
  and only with values made of colours, words, numbers, known variables and a fixed list of colour and number functions.
  Never `url` or any function not listed. Shapes may use `var(--_x)` without a fallback, for colours, font and line
  width only. The page's own variables cannot be set or read. The `<style>` rebuild of ADR 0291 stays as a second layer.
- **Front matter.** Mermaid 13 also finds the block after a byte order mark, blank lines, comments and one-line
  directives. Folio steps over the same lines and refuses a block left over after its filter. A unit test runs the real
  Mermaid on both the raw and the prepared source, so a later version that reads more than Folio takes out fails there.
- **Screen readers.** Mermaid 13 marks a diagram as one image, which hides its labels. Folio keeps version 12's role
  (`graphics-document document`).
- **Gantt width.** Mermaid no longer looks at the page and assumes 1200 px. Folio passes the width of the block. The
  tick clean-up of ADR 0391 is still needed.
- **High contrast.** The arrow and connectors of a timeline take the label colour of the twelfth series, which was the
  page colour. In high contrast that series is now text on the page colour.
- **Licenses.** The build looks for Mermaid's entry file and now fails when it is missing, instead of shipping no
  licenses. It also ships each package's own THIRD_PARTY_NOTICES and the licenses of the four packages inside roughjs.
  The stand-ins for ELK and KaTeX and the texts for the old parser's inlined packages are gone: nothing imports them.

## Consequences

- The built web layer is about 2 MB smaller. The twelve diagrams of `mermaid.md` drew again in 25 ms with Mermaid loaded (one run).
- Diagrams look different: flowcharts, state and ER diagrams have right-angled connectors and boxed labels.
- `look: neo` has no effect any more: Mermaid made it part of its themes, and Folio sets the theme.
- `layout: cose-bilkent` applies to mindmaps only. `flowchart-elk` and `layout: elk` draw with the default layout.
- `$$...$$` in a label is shown as written. Before, the whole diagram was replaced by an error.
- Known in 12 and 13 alike: a line that holds `direction LR` inside a label is read as a direction (Mermaid issue 9460).

## Platforms

- **Logic:** web layer only (`src/render/mermaid*.ts`). No platform services, stored data or protocol.
- **macOS, iOS companion, Linux:** same code. Mermaid 13's default colours use relative colours (`color(from ...)`), which need
  a recent WebKit; Folio sets most colours itself. Checked on 2026-12-25 in WKWebView (macOS 27.2.1): the twelve
  diagrams of `fixtures/markdown/mermaid.md` draw correctly, light and dark. Not checked: older macOS, iOS, high contrast
  themes, export and print there.

## Alternatives considered

- **Stay on 12.4.1:** no known fault forces the change, but 12 will get no new diagram types, and it is larger and slower.
- **Allow any `var()`:** a diagram could then read or set the page's variables.
- **Resolve the variables to plain colours while filtering:** needs a second implementation of CSS colour functions.

## References

- Mermaid 13 migration guide; `scripts/record-mermaid.ts` (samples recorded from 13.0.0).
