/**
 * The `map` scope of the async-block seam (folio-7aq.9; ADR 0330 to 0333; the seam itself is ADR 0260).
 *
 * Two trees live in this scope, with one allowlist:
 *
 * 1. What the Markdown worker emits for a ```` ```geojson ```` or ```` ```topojson ```` fence: a `div` scope root
 *    (`data-folio-block="map"`, `data-folio-lang`) holding one `pre.folio-map-source` with the fence text.
 * 2. What the page puts in the root after drawing (`map.ts`): one SVG that Folio builds itself from the parsed
 *    shapes (`mapDraw.ts`), with element and attribute names it chose and numbers it computed. The only text that
 *    comes from the document is the text of `<title>` elements (a feature's `properties`, as plain text) and the
 *    svg's `aria-label`. It still goes through the scoped DOMPurify pass with these tables (ADR 0230's layers).
 *
 * Why this is safe: no tag here can run code or load a resource (no `a`, `image`, `use`, `style`, `foreignObject`,
 * `script`, `animate`, `set`, `filter`), no attribute is a URL or a reference, there is no `style` attribute and no
 * id, and every value is checked by a grammar of digits and a few letters: path data is `M`, `L`, `Z`, digits,
 * `.`, `-` and spaces only. Colours are not attributes at all: `map.css` paints the classes from `--folio-md-*`.
 *
 * DOM-free and dependency-free: used by the page, the worker's tree check and the tests.
 */

/** Classes the worker puts on the scope root and the source holder. */
export const MAP_ROOT_CLASS = 'folio-map';
export const MAP_SOURCE_CLASS = 'folio-map-source';

/** The fence languages that open this scope (GitHub's names). */
export type MapLanguage = 'geojson' | 'topojson';

export function isMapLanguage(language: string | null | undefined): language is MapLanguage {
  return language === 'geojson' || language === 'topojson';
}

/** SVG elements of a drawn map (canonical case; all lower case already). */
export const MAP_SVG_TAGS: readonly string[] = ['svg', 'g', 'rect', 'path', 'circle', 'title'];

/** Every tag of the scope (lower case): the root and its source holder plus the SVG elements. */
export const MAP_TAGS: ReadonlySet<string> = new Set(['div', 'pre', ...MAP_SVG_TAGS]);

/** Largest `d` attribute: 200,000 positions at about 16 characters each, with room to spare. */
export const MAX_MAP_PATH_DATA = 4_000_000;
const MAX_VALUE = 4096;

/** A number as `mapDraw.ts` writes it: at most one decimal, magnitude capped (the drawing is 640 px wide). */
const NUMBER = /^-?\d{1,6}(?:\.\d)?$/;
/** Path data as `mapDraw.ts` writes it: absolute moves, lines and closes only. */
const PATH_DATA = /^[MLZ0-9 .-]*$/;
const VIEW_BOX = /^0 0 \d{1,4} \d{1,4}$/;
const CLASS_TOKEN = /^(?:folio-map|folio-map-source|folio-map-svg|folio-map-bg|folio-map-land|folio-map-graticule|folio-map-features|folio-map-area|folio-map-line|folio-map-point|folio-block-error|folio-block-error-title|folio-block-error-source)$/;
const POSITION = /^\d{1,9}$/;
const POSITION_ATTRIBUTES = new Set(['data-source-start', 'data-source-end', 'data-source-offset-start', 'data-source-offset-end']);

type Check = (value: string) => boolean;
const matches =
  (re: RegExp): Check =>
  (v) =>
    re.test(v);
const NUM = matches(NUMBER);

/** The attributes (beyond class and the root's own) each element may carry, with the check of each value. */
const BY_TAG: Record<string, Record<string, Check>> = {
  svg: { viewbox: matches(VIEW_BOX), width: NUM, height: NUM, role: (v) => v === 'img', 'aria-label': (v) => v.length <= MAX_VALUE },
  g: {},
  rect: { x: NUM, y: NUM, width: NUM, height: NUM },
  path: { d: matches(PATH_DATA), 'fill-rule': (v) => v === 'evenodd' },
  circle: { cx: NUM, cy: NUM, r: NUM },
  title: {},
};

/** Every attribute name (lower case) some element of the scope may carry, for DOMPurify's `ALLOWED_ATTR`. */
export function mapAttributeNames(): string[] {
  const names = new Set<string>(['class', 'data-folio-block', 'data-folio-lang', 'data-folio-error', ...POSITION_ATTRIBUTES]);
  for (const table of Object.values(BY_TAG)) for (const name of Object.keys(table)) names.add(name);
  return [...names];
}

/**
 * The value to keep for attribute `name` of element `tag` in the map scope, or null to drop it.
 * `isRoot` is true for the element that carries `data-folio-block`.
 */
export function mapAttributeValue(tag: string, name: string, value: string, isRoot: boolean): string | null {
  const t = tag.toLowerCase();
  const n = name.toLowerCase();
  if (value.length > (n === 'd' ? MAX_MAP_PATH_DATA : MAX_VALUE)) return null;
  switch (n) {
    case 'class': {
      const kept = value.split(/\s+/).filter((c) => c.length > 0 && CLASS_TOKEN.test(c));
      return kept.length > 0 ? kept.join(' ') : null;
    }
    case 'data-folio-block':
      return isRoot && value === 'map' ? value : null;
    case 'data-folio-lang':
      return isRoot && isMapLanguage(value) ? value : null;
    case 'data-folio-error':
      return isRoot && value === 'true' ? value : null;
    default:
      break;
  }

  if (POSITION_ATTRIBUTES.has(n)) return isRoot && POSITION.test(value) ? value : null;
  if (isRoot) return null; // the root is a div: nothing below applies to it
  const check = BY_TAG[t]?.[n];
  if (check === undefined) return null;
  return check(value) ? value : null;
}
