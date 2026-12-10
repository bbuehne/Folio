# 0332. The map scope allowlist

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.9

## Context

Every async-block kind has its own scope allowlist, enforced in the worker (`sanitizeScopedTree`), in `patch.ts`
(`buildScoped`) and by the scoped DOMPurify pass (`purify.ts`) (ADR 0260). Maps add the kind `map`.

## Decision

`src/render/mapPolicy.ts`, wired into `blockPolicy.ts` (`BLOCK_KINDS` now ends with `map`):

- **Tags:** `div` (scope root), `pre` (source holder), and the SVG elements `svg`, `g`, `rect`, `path`, `circle`,
  `title`. No `a`, `image`, `use`, `style`, `text`, `foreignObject`, `script`, `animate`, `set`, `filter`.
- **Attributes, by element:** `svg`: `viewBox` (`0 0 W H`), `width`, `height`, `role="img"`, `aria-label` (4096
  characters at most); `rect`: `x`, `y`, `width`, `height`; `path`: `d` (only `M`, `L`, `Z`, digits, `.`, `-`, spaces,
  4 MB at most), `fill-rule="evenodd"`; `circle`: `cx`, `cy`, `r`. Numbers have at most 6 integer digits and one
  decimal. `class` keeps the `folio-map*` and error-box tokens only. The root keeps `data-folio-block="map"`,
  `data-folio-lang` (`geojson` or `topojson`), `data-folio-error` and the source positions. No `style`, no `id`, no
  colour attribute, no event handler, no URL anywhere.
- Colours live in `map.css` (`--folio-md-*`, plus `forced-colors` rules), so the scope never needs a colour grammar.
- A document cannot open the scope: raw HTML with `data-folio-block="map"` loses the `data-*` attribute in the worker's
  sanitizer (a test and the XSS corpus check that a forged map scope, forged source or forged SVG produces no map,
  no `svg`, `a` or `image`).

## Consequences

The drawing code (`mapDraw.ts`) writes only values in these grammars; a unit test checks every value of real drawings
against the policy unchanged, and a hostile drawing passed to `buildMapSvg` loses each bad attribute.
