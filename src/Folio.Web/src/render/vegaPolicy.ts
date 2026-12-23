/**
 * The `vega` scope of the async-block seam (folio-7aq.8; ADR 0300 to 0302; the seam itself is ADR 0260).
 *
 * Two trees live in this scope, with one allowlist:
 *
 * 1. What the Markdown worker emits for a ```` ```vega ```` or ```` ```vega-lite ```` fence: a `div`
 *    scope root (`data-folio-block="vega"`, `data-folio-lang`) holding one `pre.folio-vega-source` with the
 *    spec text. Nothing else. The page keeps this source so it can re-render (theme change, a clone).
 * 2. What the page puts in the root after rendering: the SVG that Vega's headless view serialised in a
 *    dedicated worker. That string is untrusted (a spec is a program; its text, number formats and
 *    titles come from the document), so it is parsed in an inert document, links are unwrapped, and
 *    DOMPurify runs on it with the tables below (`vega.ts`, `purify.ts`).
 *
 * Why this is safe: no tag here can run code or load a resource (no `a`, `image`, `use`, `style`,
 * `foreignObject`, `script`, `animate`, `set`, `filter`), no attribute is a URL (the only references are
 * `url(#id)` to an element in the same chart, checked by grammar), and every value is checked by a strict
 * grammar: no `url()` with anything but `#id`, no `expression(`, no `javascript:`, no escapes, no `var()`,
 * no `style` attribute and no event handler at all.
 *
 * DOM-free and dependency-free: used by the page, the worker's tree check and the tests.
 */

/** SVG elements Vega's SVG renderer writes (canonical case), minus `a` and `image`, which are not allowed. */
export const VEGA_SVG_TAGS: readonly string[] = [
  'svg', 'g', 'defs', 'clipPath', 'rect', 'path', 'line', 'circle', 'text', 'tspan', 'linearGradient', 'radialGradient', 'stop',
];

/** Lower-case names, as DOMPurify and `node.nodeName.toLowerCase()` compare them. */
export const VEGA_SVG_TAGS_LOWER: ReadonlySet<string> = new Set(VEGA_SVG_TAGS.map((t) => t.toLowerCase()));

/** Every tag of the scope (lower case): the root and its source holder plus the SVG elements. */
export const VEGA_TAGS_LOWER: ReadonlySet<string> = new Set(['div', 'pre', ...VEGA_SVG_TAGS_LOWER]);

/** Largest `d` attribute (a line mark with tens of thousands of points); the whole SVG is capped separately. */
export const MAX_PATH_DATA = 2_000_000;
const MAX_VALUE = 4096;

// Vega writes doubles at full precision (`5.684341886080802e-14`), so the digit counts are generous; the grammar has no letters but `e`.
const NUM = String.raw`-?(?:\d{1,21}(?:\.\d{1,21})?|\.\d{1,21})(?:[eE][+-]?\d{1,3})?`;
const NUMBER = new RegExp(`^${NUM}$`);
const LENGTH = new RegExp(`^${NUM}(?:px|pt|em|%)?$`);
const OPACITY = /^(?:0|1|0?\.\d{1,21}|1\.0{1,21}|\d(?:\.\d{1,21})?e-\d{1,3})$/i;
const HEX = /^#(?:[0-9a-fA-F]{3,4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$/;
const COLOR_WORD = /^[a-zA-Z]{3,24}$/;
const COLOR_FUNCTION = /^(?:rgb|rgba|hsl|hsla)\(\s*[\d.%\s,/-]{1,80}\)$/i;
const ID = /^[A-Za-z][A-Za-z0-9_-]{0,63}$/;
const URL_REF = /^url\(#([A-Za-z][A-Za-z0-9_-]{0,63})\)$/;
const TRANSFORM = new RegExp(`^(?:\\s*(?:translate|rotate|scale|matrix|skewX|skewY)\\(\\s*${NUM}(?:[\\s,]+${NUM}){0,5}\\s*\\)\\s*){1,8}$`);
const DASH_ARRAY = /^(?:none|[\d.eE+\s,-]{1,200})$/;
const FONT_FAMILY = /^[A-Za-z0-9 ,'"_.-]{1,200}$/;
const FONT_SIZE = /^\d{1,4}(?:\.\d{1,4})?(?:px|pt|em)?$/;
const FONT_WEIGHT = /^(?:normal|bold|bolder|lighter|[1-9]00)$/;
const LETTER_SPACING = new RegExp(`^(?:normal|${NUM}(?:px|pt|em)?)$`);
const VIEW_BOX = new RegExp(`^${NUM}(?:[\\s,]+${NUM}){3}$`);
const CLASS_TOKEN = /^(?:mark-[a-z]{1,24}|role-[a-z]{1,24}(?:-[a-z]{1,24}){0,4}|background|foreground|marks|root|folio-vega|folio-vega-source|folio-block-error|folio-block-error-title|folio-block-error-source)$/;
const LANGUAGE = /^(?:vega|vega-lite)$/;
const POSITION = /^\d{1,9}$/;
const POSITION_ATTRIBUTES = new Set(['data-source-start', 'data-source-end', 'data-source-offset-start', 'data-source-offset-end']);
const ROLES = new Set(['graphics-object', 'graphics-symbol', 'graphics-document']);

type Check = (value: string) => boolean;

const oneOf =
  (...words: string[]): Check =>
  (v) =>
    words.includes(v);

/** A colour or `none`: keyword, hex, `rgb(...)`-style function with numbers only. Never `url()` or `var()`. */
const colour: Check = (v) => HEX.test(v) || COLOR_WORD.test(v) || COLOR_FUNCTION.test(v);
/** A `fill` or `stroke`: a colour, or a reference to a gradient of the same chart. */
const paint: Check = (v) => colour(v) || URL_REF.test(v);
const matches =
  (re: RegExp): Check =>
  (v) =>
    re.test(v);

const PRESENTATION: Record<string, Check> = {
  fill: paint,
  stroke: paint,
  'stroke-width': matches(LENGTH),
  'stroke-opacity': matches(OPACITY),
  'fill-opacity': matches(OPACITY),
  opacity: matches(OPACITY),
  'stroke-dasharray': matches(DASH_ARRAY),
  'stroke-dashoffset': matches(LENGTH),
  'stroke-linecap': oneOf('butt', 'round', 'square'),
  'stroke-linejoin': oneOf('miter', 'round', 'bevel'),
  'stroke-miterlimit': matches(NUMBER),
  'paint-order': oneOf('normal', 'stroke', 'fill', 'stroke fill', 'fill stroke'),
  'pointer-events': oneOf('none'),
  display: oneOf('none'),
  'clip-path': (v) => v === 'none' || URL_REF.test(v),
  transform: matches(TRANSFORM),
};

const TEXT: Record<string, Check> = {
  x: matches(LENGTH),
  y: matches(LENGTH),
  dx: matches(LENGTH),
  dy: matches(LENGTH),
  'text-anchor': oneOf('start', 'middle', 'end'),
  'font-family': matches(FONT_FAMILY),
  'font-size': matches(FONT_SIZE),
  'font-weight': matches(FONT_WEIGHT),
  'font-style': oneOf('normal', 'italic', 'oblique'),
  'font-variant': oneOf('normal', 'small-caps'),
  'text-decoration': oneOf('none', 'underline', 'line-through', 'overline'),
  'dominant-baseline': oneOf('auto', 'middle', 'central', 'hanging', 'alphabetic', 'text-before-edge', 'text-after-edge', 'ideographic', 'mathematical'),
  'letter-spacing': matches(LETTER_SPACING),
};

const LENGTHS = (...names: string[]): Record<string, Check> => Object.fromEntries(names.map((n) => [n, matches(LENGTH)]));

/** The attributes (beyond the shared aria ones) each element may carry, with the check of each value. */
const BY_TAG: Record<string, Record<string, Check>> = {
  svg: { width: matches(LENGTH), height: matches(LENGTH), viewbox: matches(VIEW_BOX) },
  g: { ...PRESENTATION },
  defs: {},
  clippath: { id: matches(ID) },
  rect: { ...PRESENTATION, ...LENGTHS('x', 'y', 'width', 'height', 'rx', 'ry') },
  path: { ...PRESENTATION, d: matches(/^[MmLlHhVvCcSsQqTtAaZz0-9\s,.eE+-]*$/) },
  line: { ...PRESENTATION, ...LENGTHS('x1', 'y1', 'x2', 'y2') },
  circle: { ...PRESENTATION, ...LENGTHS('cx', 'cy', 'r') },
  text: { ...PRESENTATION, ...TEXT },
  tspan: { ...PRESENTATION, ...TEXT },
  lineargradient: { id: matches(ID), ...LENGTHS('x1', 'y1', 'x2', 'y2'), gradientunits: oneOf('objectBoundingBox', 'userSpaceOnUse'), gradienttransform: matches(TRANSFORM) },
  radialgradient: { id: matches(ID), ...LENGTHS('cx', 'cy', 'r', 'fx', 'fy', 'fr'), gradientunits: oneOf('objectBoundingBox', 'userSpaceOnUse'), gradienttransform: matches(TRANSFORM) },
  stop: { offset: matches(LENGTH), 'stop-color': colour, 'stop-opacity': matches(OPACITY) },
};

/** Every attribute name (lower case) some element of the scope may carry, for DOMPurify's `ALLOWED_ATTR`. */
export function vegaAttributeNames(): string[] {
  const names = new Set<string>(['class', 'role', 'aria-hidden', 'aria-label', 'aria-roledescription', 'data-folio-block', 'data-folio-lang', 'data-folio-error', 'data-folio-vega-theme', ...POSITION_ATTRIBUTES]);
  for (const table of Object.values(BY_TAG)) for (const name of Object.keys(table)) names.add(name);
  return [...names];
}

/**
 * The value to keep for attribute `name` of element `tag` in the vega scope, or null to drop it.
 * `isRoot` is true for the element that carries `data-folio-block`.
 */
export function vegaAttributeValue(tag: string, name: string, value: string, isRoot: boolean): string | null {
  const t = tag.toLowerCase();
  const n = name.toLowerCase();
  if (value.length > (n === 'd' ? MAX_PATH_DATA : MAX_VALUE)) return null;
  switch (n) {
    case 'class': {
      if (t === 'svg' && !isRoot) {
        // Vega writes `class="marks"` on the svg element.
        const kept = value.split(/\s+/).filter((c) => c === 'marks');
        return kept.length > 0 ? 'marks' : null;
      }

      const kept = value.split(/\s+/).filter((c) => c.length > 0 && CLASS_TOKEN.test(c));
      return kept.length > 0 ? kept.join(' ') : null;
    }
    case 'aria-hidden':
      return value === 'true' ? value : null;
    case 'aria-label':
      return value.length <= MAX_VALUE ? value : null;
    case 'aria-roledescription':
      return value.length <= 200 ? value : null;
    case 'role':
      return ROLES.has(value) ? value : null;
    case 'data-folio-block':
      return isRoot && value === 'vega' ? value : null;
    case 'data-folio-lang':
      return isRoot && LANGUAGE.test(value) ? value : null;
    case 'data-folio-error':
      return isRoot && value === 'true' ? value : null;
    case 'data-folio-vega-theme':
      // The page's own bookkeeping on a rendered chart (`vega.ts`): the theme it was drawn for.
      return isRoot && (value === 'light' || value === 'dark' || value === 'highContrast' || value === 'highContrastLight') ? value : null;
    default:
      break;
  }

  if (POSITION_ATTRIBUTES.has(n)) return isRoot && POSITION.test(value) ? value : null;
  const check = BY_TAG[t]?.[n];
  if (check === undefined) return null;
  return check(value) ? value : null;
}

// ---- The worker's check of the tree it emits (root + source holder) ------------------------------------------------

/** Classes the worker puts on the scope root and the source holder. */
export const VEGA_ROOT_CLASS = 'folio-vega';
export const VEGA_SOURCE_CLASS = 'folio-vega-source';

/** The fence languages that open this scope. */
export function isVegaLanguage(language: string | null | undefined): language is 'vega' | 'vega-lite' {
  return language === 'vega' || language === 'vega-lite';
}
