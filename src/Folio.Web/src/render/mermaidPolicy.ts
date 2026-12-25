/**
 * The `mermaid` async-block scope (folio-7aq.7; ADR 0290, 0291). DOM-free: used by `blockPolicy.ts` (the worker's
 * check of the placeholder, `patch.ts`, the scoped DOMPurify pass) and by the page's SVG builder (`mermaid.ts`).
 *
 * A Mermaid block is `div.folio-mermaid[data-folio-block=mermaid]` holding the source (`pre.folio-mermaid-source >
 * code`, from the worker) and, once rendered on the page, `div.folio-mermaid-diagram > svg`. What Mermaid 13.0.0
 * emits with Folio's configuration (`htmlLabels: false`, recorded in `tests/unit/render/mermaid-recorded/`) is SVG
 * shapes and text with inline `style` attributes, variables on the root (ADR 0883), and for links an `a` element. Markers,
 * gradients, clip paths, filters and a `<style>` element, which Mermaid 12 wrote, stay allowed. The scope lets through:
 *
 * - **Elements:** SVG shapes, text, structure, paint servers, markers, clip paths and the drop-shadow filter
 *   primitives ({@link MERMAID_SVG_TAGS}), and `a`. Never `foreignObject` (HTML labels), `script`, `image`, `use`,
 *   `feImage`, `animate*`, `set`, `iframe` or anything else; those are dropped with their content. A journey
 *   diagram's `switch` falls back to its `text` child once the `foreignObject` is gone.
 * - **Attributes:** geometry and presentation attributes, each checked by a value grammar (numbers, lengths,
 *   path data, transforms, colours, keywords); `id` only with the diagram's prefix; `url(#...)` only to ids of
 *   the same diagram; `href` on `a` only through the preview's link policy (`isSafeHref`: http, https, mailto,
 *   relative, fragment; a click asks the host, ADR 0232); `class` tokens that do not start with `folio-`;
 *   `style` declarations through {@link sanitizeMermaidDeclarations}. Never `on*`, `xlink:href`, `data-*` (but
 *   `data-look`), `name`, `target`.
 * - **Styles** (attributes and the `<style>` element): a property allowlist with a value grammar per property: no
 *   `url()` other than `url(#same-diagram-id)`, no functions but colour functions, `drop-shadow`, `brightness`,
 *   no escapes, no `@import`, `@font-face` or other at-rules, no animation, no `position`, `z-index` or CSS
 *   `transform`. Rules of the `<style>` element must select inside the diagram (`#<diagram id>` followed by
 *   descendant or child steps only) and are rebuilt from their parsed parts, never passed through as text.
 *
 * Ids: Mermaid prefixes most ids with the id Folio passes (`user-content-mermaid-<n>`, the `user-content-` rule of
 * ADR 0230); the others (`actor3`, `linearGradient-9`) are prefixed with `<diagram id>--` by the page's builder, and
 * references follow. So no id in a diagram can equal a page id, a global name or another diagram's id.
 */
import type { Element, Properties } from 'hast';
import { isSafeHref } from './urlPolicy';

/**
 * The worker's placeholder for a ```` ```mermaid ```` fence (ADR 0290): the scope root holding the source in a code
 * block, which the page shows until the diagram is drawn (and hides afterwards). `positions` are the fence's
 * `data-source-*` properties.
 */
export function mermaidPlaceholder(source: string, positions: Properties): Element {
  return {
    type: 'element',
    tagName: 'div',
    properties: { className: ['folio-mermaid'], ...positions, dataFolioBlock: 'mermaid' },
    children: [
      {
        type: 'element',
        tagName: 'pre',
        properties: { className: ['folio-mermaid-source'] },
        children: [{ type: 'element', tagName: 'code', properties: { className: ['language-mermaid'] }, children: [{ type: 'text', value: source }] }],
      },
    ],
  };
}

export const MERMAID_ID_PREFIX = 'user-content-mermaid-';
/** A diagram id: the prefix and a short counter. */
export const DIAGRAM_ID = /^user-content-mermaid-[a-z0-9]{1,16}$/;
/** An id inside a diagram (after the builder's prefixing): the diagram id, then `-`, `_` or `--` and a tail. */
const SCOPED_ID = /^user-content-mermaid-[a-z0-9]{1,16}(?:[-_][\p{L}\p{N}_.:-]{0,200})?$/u;
/** The characters an id from Mermaid may have before prefixing (node names can be any letters). */
const RAW_ID = /^[\p{L}\p{N}_.:-]{1,200}$/u;

/** SVG element names (lower case, as DOMPurify and the HTML parser report them) to their canonical spelling. */
export const MERMAID_SVG_TAGS: ReadonlyMap<string, string> = new Map(
  [
    'svg', 'g', 'path', 'rect', 'circle', 'ellipse', 'line', 'polyline', 'polygon', 'text', 'tspan', 'title', 'desc',
    'defs', 'marker', 'style', 'linearGradient', 'radialGradient', 'stop', 'clipPath', 'filter', 'feDropShadow',
    'feGaussianBlur', 'feOffset', 'feFlood', 'feComposite', 'feMerge', 'feMergeNode', 'feBlend', 'feColorMatrix',
    // `symbol`: Mermaid defines its sequence/C4 icons as symbols; with no `use` allowed they are inert definitions.
    'switch', 'a', 'symbol',
  ].map((t) => [t.toLowerCase(), t]),
);

/** The block's own HTML elements: the root, the source and the diagram wrapper (and the host's error title). */
const HTML_TAGS = new Set(['div', 'pre', 'code', 'span']);

/** Every element name the mermaid scope allows (lower case). */
export const MERMAID_SCOPE_TAGS: ReadonlySet<string> = new Set([...HTML_TAGS, ...MERMAID_SVG_TAGS.keys()]);

export function isMermaidSvgTag(tag: string): boolean {
  return MERMAID_SVG_TAGS.has(tag.toLowerCase());
}

export function isDiagramId(value: string): boolean {
  return DIAGRAM_ID.test(value);
}

/** `id` as it must appear in diagram `diagramId`: Mermaid's prefixed ids as they are, others prefixed; null if not an id. */
export function scopedId(id: string, diagramId: string): string | null {
  if (id === diagramId) return id;
  if (id.startsWith(diagramId) && (id[diagramId.length] === '-' || id[diagramId.length] === '_')) return SCOPED_ID.test(id) ? id : null;
  if (!RAW_ID.test(id)) return null;
  const out = `${diagramId}--${id}`;
  return SCOPED_ID.test(out) ? out : null;
}

/** True when `id` is a valid id of diagram `diagramId` (or of any diagram when `diagramId` is null). */
function idOf(id: string, diagramId: string | null): boolean {
  if (!SCOPED_ID.test(id)) return false;
  if (diagramId === null) return true;
  return id === diagramId || (id.startsWith(diagramId) && (id[diagramId.length] === '-' || id[diagramId.length] === '_'));
}

// ---- Value grammars --------------------------------------------------------------------------------

const NUMBER = String.raw`[-+]?(?:\d{1,12}(?:\.\d{0,20})?|\.\d{1,20})(?:[eE][-+]?\d{1,3})?`;
const UNIT = '(?:px|em|ex|rem|%|pt|pc|mm|cm|in|deg|rad|turn|ms|s|ch|vw|vh|fr)?';
const LENGTH = new RegExp(`^${NUMBER}${UNIT}$`);
const LENGTH_LIST = new RegExp(`^${NUMBER}${UNIT}(?:[\\s,]+${NUMBER}${UNIT}){0,63}$`);
const NUMBER_ONLY = new RegExp(`^${NUMBER}$`);
const NUMBER_LIST = new RegExp(`^${NUMBER}(?:[\\s,]+${NUMBER}){0,9999}$`);
const VIEW_BOX = new RegExp(`^${NUMBER}(?:[\\s,]+${NUMBER}){3}$`);
const PATH_DATA = /^[MmLlHhVvCcSsQqTtAaZz0-9\s,.eE+-]{1,500000}$/;
const TRANSFORM = new RegExp(`^(?:\\s*(?:matrix|translate|scale|rotate|skewX|skewY)\\(\\s*${NUMBER}(?:[\\s,]+${NUMBER}){0,5}\\s*\\)\\s*,?)+\\s*$`);
const ASPECT = /^(?:none|x(?:Min|Mid|Max)Y(?:Min|Mid|Max))(?:\s+(?:meet|slice))?$/;
const HEX = /^#(?:[0-9a-fA-F]{3,4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$/;
const COLOR_FUNCTION = /^(?:rgba?|hsla?)\(\s*[-+\d.eE%\s,/]{1,80}\)$/;
const COLOR_WORD = /^[a-zA-Z]{1,32}$/;
/** Font stacks: names, quotes, commas, spaces, hyphens. No functions, no escapes. */
const FONT_STACK = /^[A-Za-z0-9 ,'"_-]{1,300}$/;
const CLASS_TOKEN = /^[A-Za-z_-][\w-]{0,63}$/;
const URL_REF = /^url\(\s*(['"]?)#([^'")\s]{1,260})\1\s*\)$/;

/**
 * Mermaid 13's own variables. It writes a diagram's colours, font and line widths as custom properties on the root `svg`
 * (`--_l: var(--mermaid-lineColor, #888)`) and refers to them from the shapes (`stroke="var(--_l)"`). The page may set
 * `--mermaid-*`; Folio does not. Any other variable, such as the page's own, is refused.
 */
const OWN_VARIABLE = /^--_[A-Za-z][A-Za-z0-9]{0,15}$/;
const KNOWN_VARIABLE = /^--(?:_[A-Za-z][A-Za-z0-9]{0,15}|mermaid-[A-Za-z][A-Za-z0-9-]{0,63})$/;
const VARIABLE_REF = /^var\(\s*(--_[A-Za-z][A-Za-z0-9]{0,15})\s*\)$/;
/** The functions a variable's value may use: they compute a colour or a number. Never `url`, `image-set`, `attr`, `env` or others. */
const VALUE_FUNCTIONS: ReadonlySet<string> = new Set(['var', 'calc', 'clamp', 'min', 'max', 'color', 'color-mix', 'rgb', 'rgba', 'hsl', 'hsla']);
const VARIABLE_VALUE = /^[A-Za-z0-9 #%()*+,./'"_-]{1,1024}$/;

/** The value of one of the root's variables when it is made of known functions, known variables, words and numbers only; or null. */
function variableValue(value: string): string | null {
  if (!VARIABLE_VALUE.test(value) || value.includes('/*') || value.includes('//')) return null;
  let depth = 0;
  for (const [token, name] of value.matchAll(/([A-Za-z0-9_-]*)\(|\)/g)) {
    if (token === ')') depth--;
    else {
      // A bare `(` groups inside `calc`.
      if (name !== undefined && name !== '' && !VALUE_FUNCTIONS.has(name)) return null;
      depth++;
    }

    if (depth < 0 || depth > 32) return null;
  }

  if (depth !== 0 || value.split('"').length % 2 === 0 || value.split("'").length % 2 === 0) return null;
  for (const [name] of value.matchAll(/--[A-Za-z0-9_-]+/g)) if (!KNOWN_VARIABLE.test(name)) return null;
  return value;
}

/** `var(--_x)`, exactly one of the diagram's own variables without a fallback, normalised; or null. */
function variableRef(value: string): string | null {
  const name = VARIABLE_REF.exec(value.trim())?.[1];
  return name === undefined ? null : `var(${name})`;
}

/** The properties that may take a diagram's own variable. */
const VARIABLE_PROPERTIES = new Set(['fill', 'stroke', 'color', 'stop-color', 'flood-color', 'stroke-width', 'font-size', 'font-family']);

function isColor(value: string): boolean {
  return HEX.test(value) || COLOR_FUNCTION.test(value) || COLOR_WORD.test(value);
}

/** `url(#id)` with an id of diagram `diagramId` (any diagram when null), normalised; or null. */
function urlRef(value: string, diagramId: string | null): string | null {
  const m = URL_REF.exec(value.trim());
  const id = m?.[2];
  if (id === undefined || !idOf(id, diagramId)) return null;
  return `url(#${id})`;
}

function paint(value: string, diagramId: string | null): string | null {
  const v = value.trim();
  if (v.startsWith('url(')) return urlRef(v, diagramId);
  return isColor(v) ? v : null;
}

const KEYWORDS: Record<string, ReadonlySet<string>> = {
  'text-anchor': new Set(['start', 'middle', 'end', 'inherit']),
  'dominant-baseline': new Set(['auto', 'central', 'middle', 'hanging', 'alphabetic', 'ideographic', 'mathematical', 'text-before-edge', 'text-after-edge', 'text-top', 'text-bottom', 'baseline', 'inherit']),
  'alignment-baseline': new Set(['auto', 'central', 'middle', 'hanging', 'alphabetic', 'ideographic', 'mathematical', 'text-before-edge', 'text-after-edge', 'before-edge', 'after-edge', 'baseline', 'inherit']),
  'font-style': new Set(['normal', 'italic', 'oblique', 'inherit']),
  'font-weight': new Set(['normal', 'bold', 'bolder', 'lighter', 'inherit', '100', '200', '300', '400', '500', '600', '700', '800', '900']),
  'fill-rule': new Set(['nonzero', 'evenodd', 'inherit']),
  'clip-rule': new Set(['nonzero', 'evenodd', 'inherit']),
  'stroke-linecap': new Set(['butt', 'round', 'square', 'inherit']),
  'stroke-linejoin': new Set(['miter', 'round', 'bevel', 'arcs', 'miter-clip', 'inherit']),
  'text-align': new Set(['left', 'right', 'center', 'start', 'end', 'justify']),
  'text-decoration': new Set(['none', 'underline', 'line-through', 'overline']),
  'vertical-align': new Set(['middle', 'top', 'bottom', 'baseline', 'text-top', 'text-bottom']),
  display: new Set(['none', 'inline', 'block', 'inline-block', 'flex', 'inline-flex', 'table', 'table-cell', 'table-row']),
  visibility: new Set(['visible', 'hidden', 'collapse']),
  overflow: new Set(['visible', 'hidden', 'auto', 'clip']),
  'white-space': new Set(['normal', 'nowrap', 'pre', 'pre-wrap', 'pre-line', 'break-spaces']),
  'text-overflow': new Set(['clip', 'ellipsis']),
  'shape-rendering': new Set(['auto', 'optimizeSpeed', 'crispEdges', 'geometricPrecision']),
  'paint-order': new Set(['normal', 'fill', 'stroke', 'markers', 'stroke fill', 'fill stroke', 'stroke markers', 'markers stroke', 'stroke fill markers', 'fill stroke markers']),
  cursor: new Set(['pointer', 'default', 'auto']),
  'pointer-events': new Set(['none', 'auto', 'all', 'visiblePainted', 'visibleFill', 'visibleStroke', 'painted', 'fill', 'stroke', 'bounding-box']),
  'mix-blend-mode': new Set(['normal', 'multiply', 'screen', 'overlay', 'darken', 'lighten']),
  'align-items': new Set(['center', 'flex-start', 'flex-end', 'stretch', 'baseline', 'normal']),
  'justify-content': new Set(['center', 'flex-start', 'flex-end', 'space-between', 'space-around', 'normal']),
  'font-variant': new Set(['normal', 'small-caps']),
};

const COLOR_PROPERTIES = new Set(['fill', 'stroke', 'color', 'background-color', 'background', 'stop-color', 'flood-color', 'lighting-color']);
const LENGTH_PROPERTIES = new Set([
  'stroke-width', 'stroke-dashoffset', 'font-size', 'line-height', 'margin', 'padding', 'height', 'width', 'max-width',
  'min-width', 'max-height', 'min-height', 'rx', 'ry', 'border-radius', 'stroke-miterlimit', 'letter-spacing',
  'margin-top', 'margin-bottom', 'margin-left', 'margin-right', 'padding-top', 'padding-bottom', 'padding-left', 'padding-right',
]);
const LENGTH_KEYWORDS = new Set(['auto', 'none', 'normal', 'fit-content', 'max-content', 'min-content', 'inherit', 'initial']);
const OPACITY_PROPERTIES = new Set(['opacity', 'fill-opacity', 'stroke-opacity', 'flood-opacity', 'stop-opacity']);
const REF_PROPERTIES = new Set(['clip-path', 'marker-end', 'marker-start', 'marker-mid', 'mask']);
const FONT_PROPERTIES = new Set(['font-family', '--mermaid-font-family', '--mermaid-alt-font-family']);
const FILTER_FUNCTION = /(drop-shadow|brightness|blur)\(([^()]*|[^()]*\([^()]*\)[^()]*)\)/g;

function filterValue(value: string, diagramId: string | null): string | null {
  if (value === 'none') return value;
  if (value.startsWith('url(')) return urlRef(value, diagramId);
  // One or more of drop-shadow(lengths colour), brightness(n%), blur(length); nothing else.
  const rest = value.replace(FILTER_FUNCTION, (whole, name: string, args: string) => {
    const parts = args.trim().split(/\s+(?![^(]*\))/);
    if (name === 'brightness') return parts.length === 1 && LENGTH.test(parts[0] ?? '') ? '' : whole;
    if (name === 'blur') return parts.length === 1 && LENGTH.test(parts[0] ?? '') ? '' : whole;
    const lengths = parts.filter((p) => LENGTH.test(p));
    const colors = parts.filter((p) => !LENGTH.test(p));
    return lengths.length >= 2 && lengths.length <= 3 && colors.length <= 1 && colors.every(isColor) ? '' : whole;
  });
  return rest.trim().length === 0 ? value : null;
}

/** The checked value of CSS declaration `property: value` in a diagram, or null to drop it. */
export function mermaidDeclarationValue(property: string, value: string, diagramId: string | null): string | null {
  const v = value.trim();
  if (v.length === 0 || v.length > 512 || /[\\<>{};@]/.test(v)) return null;
  if (v.startsWith('var(')) return VARIABLE_PROPERTIES.has(property) ? variableRef(v) : null;
  if (COLOR_PROPERTIES.has(property)) return paint(v, diagramId);
  if (LENGTH_PROPERTIES.has(property)) return LENGTH_LIST.test(v) || LENGTH_KEYWORDS.has(v) ? v : null;
  if (OPACITY_PROPERTIES.has(property)) return LENGTH.test(v) ? v : null;
  if (property === 'stroke-dasharray') return v === 'none' || LENGTH_LIST.test(v) ? v : null;
  if (REF_PROPERTIES.has(property)) return v === 'none' ? v : urlRef(v, diagramId);
  if (FONT_PROPERTIES.has(property)) return FONT_STACK.test(v) ? v : null;
  if (property === 'filter') return filterValue(v, diagramId);
  return KEYWORDS[property]?.has(v) === true ? v : null;
}

const MAX_STYLE_LENGTH = 4096;

/**
 * A `style` attribute's declarations that pass, re-serialised (`prop: value; ...`), or null when none does.
 * Unlike the math scope, declarations are kept one by one: Mermaid writes junk such as `undefined;` among them.
 * Only the diagram's root `svg` (`isDiagramRoot`) may define variables.
 */
export function sanitizeMermaidDeclarations(style: string, diagramId: string | null, isDiagramRoot = false): string | null {
  if (style.length > MAX_STYLE_LENGTH) return null;
  const kept: string[] = [];
  for (const part of style.split(';')) {
    const colon = part.indexOf(':');
    if (colon < 0) continue;
    const written = part.slice(0, colon).trim();
    let value = part.slice(colon + 1).trim();
    if (OWN_VARIABLE.test(written)) {
      const own = isDiagramRoot ? variableValue(value) : null;
      if (own !== null) kept.push(`${written}: ${own}`);
      continue;
    }

    const property = written.toLowerCase();
    const important = /\s*!\s*important$/i.test(value);
    if (important) value = value.replace(/\s*!\s*important$/i, '');
    const clean = mermaidDeclarationValue(property, value, diagramId);
    if (clean !== null) kept.push(`${property}: ${clean}${important ? ' !important' : ''}`);
  }

  return kept.length === 0 ? null : kept.join('; ');
}

// ---- The <style> element ---------------------------------------------------------------------------

/** One compound step after the diagram id: descendant/child combinators, classes, ids, types, attribute tests, a few pseudos. */
const SELECTOR_STEP =
  /^(?:\s+|\s*>\s*|\.[A-Za-z_-][\w-]{0,63}|#[\p{L}\p{N}_.-]{1,260}|[A-Za-z][\w-]{0,31}|\*|\[(?:data-look|id|class)(?:[~|^$*]?=(?:"[\w .-]{0,64}"|[\w-]{1,64}))?\]|::?(?:hover|root|first-child|last-child|before|after))/u;
const MAX_RULES = 2000;
export const MAX_MERMAID_CSS = 200_000;

/** True when `selector` (one, no commas) selects only inside the diagram `diagramId` (any diagram when null). */
export function isScopedSelector(selector: string, diagramId: string | null): boolean {
  const s = selector.trim();
  const m = /^#(user-content-mermaid-[a-z0-9]{1,16})/.exec(s);
  if (m === null || (diagramId !== null && m[1] !== diagramId)) return false;
  let rest = s.slice(m[0].length);
  if (rest.length > 0 && !/^[\s.>:[#]/.test(rest)) return false; // `#id-more` would be another id
  while (rest.length > 0) {
    const step = SELECTOR_STEP.exec(rest);
    if (step === null || step[0].length === 0) return false;
    rest = rest.slice(step[0].length);
  }

  return true;
}

/** Splits CSS into top-level blocks `{ prelude, body }`, skipping nested blocks inside a body. Null on unbalanced text. */
function cssBlocks(css: string): { prelude: string; body: string; nested: boolean }[] | null {
  const out: { prelude: string; body: string; nested: boolean }[] = [];
  let i = 0;
  while (i < css.length) {
    const open = css.indexOf('{', i);
    if (open < 0) {
      return css.slice(i).trim().length === 0 ? out : null;
    }

    let depth = 1;
    let j = open + 1;
    let nested = false;
    for (; j < css.length && depth > 0; j++) {
      const c = css[j];
      if (c === '{') {
        depth++;
        nested = true;
      } else if (c === '}') depth--;
    }

    if (depth !== 0) return null;
    out.push({ prelude: css.slice(i, open).trim(), body: css.slice(open + 1, j - 1), nested });
    i = j;
    if (out.length > MAX_RULES) return null;
  }

  return out;
}

/**
 * The `<style>` text of diagram `diagramId` (any diagram when null) rebuilt from the rules that pass (ADR 0291):
 * each selector scoped to the diagram, each declaration through {@link mermaidDeclarationValue}. At-rules
 * (`@keyframes`, `@import`, `@font-face`, `@media` ...) and rules with nested blocks are dropped. Comments and
 * escapes make the whole sheet empty: Mermaid writes neither.
 */
export function sanitizeMermaidCss(css: string, diagramId: string | null): string {
  if (css.length > MAX_MERMAID_CSS || css.includes('\\') || css.includes('/*') || css.includes('<')) return '';
  const blocks = cssBlocks(css);
  if (blocks === null) return '';
  const rules: string[] = [];
  for (const { prelude, body, nested } of blocks) {
    if (nested || prelude.startsWith('@') || prelude.includes('@') || prelude.includes(';')) continue;
    const selectors = prelude.split(',').map((s) => s.trim());
    if (selectors.length === 0 || !selectors.every((s) => isScopedSelector(s, diagramId))) continue;
    const declarations = sanitizeMermaidDeclarations(body, diagramId);
    if (declarations === null) continue;
    rules.push(`${selectors.join(',')}{${declarations}}`);
  }

  return rules.join('\n');
}

// ---- Attributes ------------------------------------------------------------------------------------

/** Attribute (lower case) to its grammar. Presentation attributes share the CSS value checks. */
type Check = (value: string, diagramId: string | null) => string | null;

const lengthList: Check = (v) => (LENGTH_LIST.test(v.trim()) ? v.trim() : null);
const length: Check = (v) => (LENGTH.test(v.trim()) ? v.trim() : null);
const numberOnly: Check = (v) => (NUMBER_ONLY.test(v.trim()) ? v.trim() : null);
const css =
  (property: string): Check =>
  (v, id) =>
    mermaidDeclarationValue(property, v, id);

const SVG_ATTRIBUTES: Record<string, Check> = {
  x: lengthList, y: lengthList, dx: lengthList, dy: lengthList, x1: length, x2: length, y1: length, y2: length,
  cx: length, cy: length, r: length, rx: length, ry: length, fx: length, fy: length, width: length, height: length,
  refx: length, refy: length, markerwidth: length, markerheight: length, offset: length, stddeviation: lengthList,
  'stroke-width': (v) => variableRef(v) ?? length(v, null), 'stroke-dashoffset': length, 'stroke-miterlimit': numberOnly,
  'font-size': (v) => variableRef(v) ?? length(v, null),
  textlength: length, rotate: lengthList,
  d: (v) => (PATH_DATA.test(v) ? v : null),
  points: (v) => (NUMBER_LIST.test(v.trim()) ? v.trim() : null),
  transform: (v) => (v.length <= 2000 && TRANSFORM.test(v) ? v : null),
  'transform-origin': (v) => (/^[\w\s.%-]{1,64}$/.test(v) ? v : null),
  viewbox: (v) => (VIEW_BOX.test(v.trim()) ? v.trim() : null),
  preserveaspectratio: (v) => (ASPECT.test(v) ? v : null),
  orient: (v) => (v === 'auto' || v === 'auto-start-reverse' || LENGTH.test(v) ? v : null),
  markerunits: (v) => (v === 'strokeWidth' || v === 'userSpaceOnUse' ? v : null),
  gradientunits: (v) => (v === 'userSpaceOnUse' || v === 'objectBoundingBox' ? v : null),
  clippathunits: (v) => (v === 'userSpaceOnUse' || v === 'objectBoundingBox' ? v : null),
  filterunits: (v) => (v === 'userSpaceOnUse' || v === 'objectBoundingBox' ? v : null),
  in: (v) => (/^(?:SourceGraphic|SourceAlpha|[A-Za-z][\w-]{0,31})$/.test(v) ? v : null),
  in2: (v) => (/^(?:SourceGraphic|SourceAlpha|[A-Za-z][\w-]{0,31})$/.test(v) ? v : null),
  result: (v) => (/^[A-Za-z][\w-]{0,31}$/.test(v) ? v : null),
  operator: (v) => (/^(?:over|in|out|atop|xor|arithmetic)$/.test(v) ? v : null),
  mode: (v) => (/^(?:normal|multiply|screen|darken|lighten)$/.test(v) ? v : null),
  type: (v) => (/^(?:matrix|saturate|hueRotate|luminanceToAlpha)$/.test(v) ? v : null),
  values: (v) => (NUMBER_LIST.test(v.trim()) ? v.trim() : null),
  fill: css('fill'),
  stroke: css('stroke'),
  'stop-color': css('stop-color'),
  'flood-color': css('flood-color'),
  color: css('color'),
  opacity: css('opacity'),
  'fill-opacity': css('fill-opacity'),
  'stroke-opacity': css('stroke-opacity'),
  'flood-opacity': css('flood-opacity'),
  'stop-opacity': css('stop-opacity'),
  'stroke-dasharray': css('stroke-dasharray'),
  'stroke-linecap': css('stroke-linecap'),
  'stroke-linejoin': css('stroke-linejoin'),
  'fill-rule': css('fill-rule'),
  'clip-rule': css('clip-rule'),
  'text-anchor': css('text-anchor'),
  'dominant-baseline': css('dominant-baseline'),
  'alignment-baseline': css('alignment-baseline'),
  'font-weight': css('font-weight'),
  'font-style': css('font-style'),
  'font-family': css('font-family'),
  'text-decoration': css('text-decoration'),
  'shape-rendering': css('shape-rendering'),
  display: css('display'),
  visibility: css('visibility'),
  overflow: css('overflow'),
  'clip-path': css('clip-path'),
  'marker-end': css('marker-end'),
  'marker-start': css('marker-start'),
  'marker-mid': css('marker-mid'),
  filter: css('filter'),
  'data-look': (v) => (v === 'classic' || v === 'neo' || v === 'handDrawn' ? v : null),
};

const ROLES = new Set(['graphics-document document', 'graphics-document', 'document', 'img', 'presentation', 'none', 'graphics-symbol', 'graphics-object', 'group', 'list', 'listitem', 'note']);
const POSITION = /^\d{1,9}$/;
const ROOT_POSITIONS = new Set(['data-source-start', 'data-source-end', 'data-source-offset-start', 'data-source-offset-end']);
const HTML_CLASSES = new Set(['folio-mermaid', 'folio-mermaid-source', 'folio-mermaid-diagram', 'folio-block-error', 'folio-block-error-title', 'language-mermaid']);

/**
 * The value to keep for attribute `name` of a `tag` element (lower case) in a mermaid scope, or null to drop it.
 * `isRoot` marks the scope root; `diagramId` binds ids, references and selectors to one diagram (the page's
 * builder knows it; the DOMPurify pass, which does not, passes null and checks the shape only).
 */
export function mermaidAttributeValue(tag: string, name: string, value: string, isRoot: boolean, diagramId: string | null): string | null {
  const lower = name.toLowerCase();
  const t = tag.toLowerCase();
  if (lower.startsWith('on') || value.length > 500_000) return null;
  if (HTML_TAGS.has(t)) {
    // The block's own elements: the root (data-folio-*, positions), the source, the diagram wrapper, the error title.
    switch (lower) {
      case 'class': {
        const kept = value.split(/\s+/).filter((c) => HTML_CLASSES.has(c));
        return kept.length > 0 ? kept.join(' ') : null;
      }
      case 'data-folio-block':
        return isRoot && value === 'mermaid' ? value : null;
      case 'data-folio-error':
        return isRoot && value === 'true' ? value : null;
      case 'aria-hidden':
        return value === 'true' ? value : null;
      default:
        return ROOT_POSITIONS.has(lower) && isRoot && POSITION.test(value) ? value : null;
    }
  }

  if (!MERMAID_SVG_TAGS.has(t)) return null;
  switch (lower) {
    case 'id':
      return idOf(value, diagramId) ? value : null;
    case 'class': {
      const kept = value.split(/\s+/).filter((c) => CLASS_TOKEN.test(c) && !c.toLowerCase().startsWith('folio-'));
      return kept.length > 0 ? kept.slice(0, 32).join(' ') : null;
    }
    case 'style':
      return sanitizeMermaidDeclarations(value, diagramId, t === 'svg');
    case 'href':
      return t === 'a' && isSafeHref(value) ? value : null;
    case 'role':
      // Mermaid 13 calls the whole diagram one image, which hides its labels from a screen reader. Mermaid 12 called it a
      // document of graphics, whose text can be read; Folio keeps that.
      if (t === 'svg' && value === 'img') return 'graphics-document document';
      return ROLES.has(value) ? value : null;
    case 'aria-roledescription':
      return /^[\w -]{1,64}$/.test(value) ? value : null;
    case 'aria-label':
      return value.length <= 4096 ? value : null;
    case 'aria-hidden':
      return value === 'true' || value === 'false' ? value : null;
    case 'aria-labelledby':
    case 'aria-describedby': {
      const ids = value.split(/\s+/).filter((i) => i.length > 0);
      return ids.length > 0 && ids.length <= 8 && ids.every((i) => idOf(i, diagramId)) ? ids.join(' ') : null;
    }
    case 'tabindex':
      return t === 'a' && (value === '0' || value === '-1') ? value : null;
    default:
      break;
  }

  const check = SVG_ATTRIBUTES[lower];
  return check === undefined ? null : check(value, diagramId);
}

/** Attribute names (lower case, as DOMPurify compares them) a mermaid scope may carry. */
export function mermaidAttributeNames(): string[] {
  return [
    'class', 'style', 'id', 'href', 'role', 'aria-roledescription', 'aria-label', 'aria-hidden', 'aria-labelledby',
    'aria-describedby', 'tabindex', 'data-folio-block', 'data-folio-error', ...ROOT_POSITIONS, ...Object.keys(SVG_ATTRIBUTES),
  ];
}

/** SVG attribute names (lower case, as the HTML parser reports them) to their case-sensitive DOM names. */
export const SVG_ATTRIBUTE_CASE: ReadonlyMap<string, string> = new Map(
  ['viewBox', 'preserveAspectRatio', 'refX', 'refY', 'markerWidth', 'markerHeight', 'markerUnits', 'gradientUnits', 'clipPathUnits', 'filterUnits', 'stdDeviation', 'textLength'].map((n) => [n.toLowerCase(), n]),
);
