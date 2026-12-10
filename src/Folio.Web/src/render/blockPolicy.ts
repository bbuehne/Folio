/**
 * The scoped allowlists of async blocks (folio-7aq.6, folio-7aq.10; ADR 0260, 0262, 0264).
 *
 * An async block is an element the render worker produced from a Markdown construct that needs a
 * renderer (math, highlighted code; later diagrams, charts, maps). It carries `data-folio-block="<kind>"`.
 * Inside such an element, and only there, a slightly different allowlist applies: the one its renderer
 * needs (KaTeX: its own classes, `top`/`left` offsets and a few SVG shapes; Shiki: token colours as
 * three custom properties). Outside, the general preview allowlist (`allowlist.ts`) is unchanged.
 *
 * Why this is safe:
 * - Nothing in a scope can run code or load anything: the tags are presentational (`span`, `div`,
 *   `pre`, `code`, and for math `svg`/`path`/`line`), there are no URL attributes and no event
 *   handlers, and every style value is checked by a strict per-scope grammar (no functions, no
 *   escapes, no `url()`), stricter than the general style filter where they overlap.
 * - The document cannot open a scope: `data-*` attributes from the document's HTML are dropped by the
 *   worker's sanitizer, and the marker is only written by the async-block stage on the sanitized tree.
 *   Even if a sanitizer bug let one through, the scope allowlist is safe on its own (first point).
 * - The same functions check the tree in the worker (`sanitizeScopedTree`, before the block leaves the
 *   worker) and on the page (`patch.ts` builds the scope with them, then DOMPurify runs on the scope
 *   with this allowlist, ADR 0230's three layers).
 *
 * DOM-free and dependency-free: used by the worker and the page.
 */
import type { Element, ElementContent, Properties } from 'hast';
import { VEGA_SVG_TAGS, VEGA_TAGS_LOWER, vegaAttributeNames, vegaAttributeValue } from './vegaPolicy';
import { MERMAID_SCOPE_TAGS, mermaidAttributeNames, mermaidAttributeValue, sanitizeMermaidCss } from './mermaidPolicy';
import { MAP_SVG_TAGS, MAP_TAGS, mapAttributeNames, mapAttributeValue } from './mapPolicy';

export const BLOCK_ATTRIBUTE = 'data-folio-block';
export const SVG_NAMESPACE = 'http://www.w3.org/2000/svg';

/** The kinds of async block this build renders. */
export const BLOCK_KINDS = ['math', 'code', 'mermaid', 'vega', 'map'] as const;
export type BlockKind = (typeof BLOCK_KINDS)[number];

export function blockKindOf(value: string | null | undefined): BlockKind | null {
  return BLOCK_KINDS.find((k) => k === value) ?? null;
}

const SVG_TAGS = new Set(['svg', 'path', 'line', ...VEGA_SVG_TAGS, ...MAP_SVG_TAGS]);

export function isSvgTag(tag: string): boolean {
  return SVG_TAGS.has(tag);
}

const SCOPE_TAGS: Record<BlockKind, ReadonlySet<string>> = {
  math: new Set(['span', 'div', 'code', 'svg', 'path', 'line']),
  code: new Set(['pre', 'code', 'span', 'div']),
  mermaid: MERMAID_SCOPE_TAGS, // mermaidPolicy.ts (folio-7aq.7, ADR 0291)
  vega: new Set(['div', 'pre', ...VEGA_SVG_TAGS]),
  map: MAP_TAGS, // mapPolicy.ts (folio-7aq.9, ADR 0332)
};

export function isScopedTag(kind: BlockKind, tag: string): boolean {
  // SVG names are camel case in hast and in the DOM's `nodeName` but lower case in `localName` (clipPath).
  if (kind === 'vega') return VEGA_TAGS_LOWER.has(tag.toLowerCase());
  return SCOPE_TAGS[kind].has(tag);
}

/** The element names of a scope, lower case as DOMPurify compares them (ALLOWED_TAGS; SVG's clipPath is clippath). */
export function scopeTagNames(kind: BlockKind): string[] {
  return [...SCOPE_TAGS[kind]].map((t) => t.toLowerCase());
}

/**
 * The text a `<style>` element inside a `kind` scope may keep, or null when the kind has none (only mermaid has:
 * its rules are rebuilt by `sanitizeMermaidCss`, ADR 0291).
 */
export function scopedStyleText(kind: BlockKind, css: string): string | null {
  return kind === 'mermaid' ? sanitizeMermaidCss(css, null) : null;
}

/**
 * KaTeX 0.19.1's class vocabulary (every class in katex.css and every class its HTML output uses;
 * `tests/unit/render/katex.node.test.ts` checks this list against the installed katex.css), plus Folio's
 * own math classes.
 */
export const KATEX_CLASSES: ReadonlySet<string> = new Set([
  'accent-body', 'accent-full', 'accentunder', 'amsrm', 'angl', 'anglpad', 'arraycolsep', 'boldsymbol',
  'boxpad', 'brace-center', 'brace-left', 'brace-right', 'cancel-lap', 'cancel-pad', 'cd-arrow-pad',
  'cd-label-left', 'cd-label-right', 'cd-vert-arrow', 'clap', 'col-align-c', 'col-align-l', 'col-align-r',
  'colorbox', 'delim-size1', 'delim-size4', 'delimcenter', 'delimsizing', 'eqn-num', 'fbox', 'fcolorbox',
  'fleqn', 'fontsize-ensurer', 'frac-line', 'halfarrow-left', 'halfarrow-right', 'hide-tail', 'katex',
  'katex-accent', 'katex-base', 'katex-display', 'katex-fix', 'katex-hdashline', 'katex-hline', 'katex-html',
  'katex-inner', 'katex-mathml', 'katex-newline', 'katex-overlay', 'katex-overline', 'katex-root',
  'katex-rule', 'katex-sizing', 'katex-smash', 'katex-sout', 'katex-stretchy', 'katex-strut', 'katex-tag',
  'katex-thinbox', 'katex-underline', 'katex-vbox', 'katex-version', 'large-op', 'leqno', 'llap', 'mainrm',
  'mathbb', 'mathbf', 'mathboldfrak', 'mathboldsf', 'mathcal', 'mathfrak', 'mathit', 'mathitsf',
  'mathnormal', 'mathrm', 'mathscr', 'mathsf', 'mathsfit', 'mathtt', 'mbin', 'mclose', 'mfrac', 'minner',
  'mml-eqn-num', 'mop', 'mopen', 'mord', 'mover', 'mpunct', 'mrel', 'mspace', 'msupsub', 'mtable', 'mtight',
  'mtr-glue', 'mult', 'munder', 'munderover', 'nobreak', 'nulldelimiter', 'op-limits', 'op-symbol',
  'overline-line', 'pstrut', 'reflectbox', 'reset-size1', 'reset-size10', 'reset-size11', 'reset-size2',
  'reset-size3', 'reset-size4', 'reset-size5', 'reset-size6', 'reset-size7', 'reset-size8', 'reset-size9',
  'rlap', 'size1', 'size10', 'size11', 'size2', 'size3', 'size4', 'size5', 'size6', 'size7', 'size8',
  'size9', 'small-op', 'sqrt', 'svg-align', 'text', 'textbb', 'textbf', 'textboldfrak', 'textboldsf',
  'textfrak', 'textit', 'textitsf', 'textrm', 'textscr', 'textsf', 'texttt', 'underline-line',
  'vertical-separator', 'vlist', 'vlist-r', 'vlist-s', 'vlist-t', 'vlist-t2', 'x-arrow', 'x-arrow-pad',
  // Folio's own
  'folio-math', 'folio-math-inline', 'folio-math-display', 'folio-block-error', 'folio-block-error-title',
  'folio-block-error-source',
]);

/** Classes of a highlighted code block (`highlight.ts` writes them; `code.css` styles them). */
const CODE_CLASSES = /^(?:folio-code|folio-code-plain|line|fi|fb|fu|fs|language-[A-Za-z0-9_+#.-]{1,64})$/;

function classAllowed(kind: 'math' | 'code', cls: string): boolean {
  return kind === 'math' ? KATEX_CLASSES.has(cls) : CODE_CLASSES.test(cls);
}

// ---- Styles ------------------------------------------------------------------------------------

/** A CSS length or number: what KaTeX writes (`-0.25em`, `0`, `1.2em`). Magnitude capped (ADR 0262). */
const LENGTH = /^-?(?:\d{1,4}(?:\.\d{1,6})?|\.\d{1,6})(?:em|ex|px|pt|%)?$/;
const HEX = /^#(?:[0-9a-fA-F]{3,4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$/;
/** Colour keywords KaTeX passes through from `\color{name}` (letters only: no functions possible). */
const WORD = /^[a-zA-Z]{1,32}$/;

const MATH_LENGTH_PROPERTIES = new Set([
  'height', 'vertical-align', 'top', 'bottom', 'left', 'right', 'margin', 'margin-left', 'margin-right',
  'margin-top', 'margin-bottom', 'padding-left', 'padding-right', 'padding-top', 'padding-bottom',
  'min-width', 'width', 'max-width', 'border-width', 'border-top-width', 'border-bottom-width',
  'border-left-width', 'border-right-width',
]);
const MATH_COLOR_PROPERTIES = new Set(['color', 'background-color', 'border-color', 'border-top-color', 'border-bottom-color', 'border-left-color', 'border-right-color']);
const MATH_KEYWORD_PROPERTIES: Record<string, ReadonlySet<string>> = {
  position: new Set(['relative']),
  'border-style': new Set(['solid', 'dashed', 'none']),
  'border-right-style': new Set(['solid', 'dashed', 'none']),
  'border-left-style': new Set(['solid', 'dashed', 'none']),
  'border-top-style': new Set(['solid', 'dashed', 'none']),
  'border-bottom-style': new Set(['solid', 'dashed', 'none']),
};

function mathDeclaration(property: string, value: string): boolean {
  if (MATH_LENGTH_PROPERTIES.has(property)) {
    const parts = value.split(/\s+/);
    return parts.length >= 1 && parts.length <= 4 && parts.every((p) => LENGTH.test(p));
  }

  if (MATH_COLOR_PROPERTIES.has(property)) return HEX.test(value) || WORD.test(value);
  return MATH_KEYWORD_PROPERTIES[property]?.has(value) === true;
}

/** Shiki token colours for the light, dark and high-contrast themes (`highlight.ts`). */
const CODE_PROPERTIES = new Set(['--sl', '--sd', '--sh']);

function codeDeclaration(property: string, value: string): boolean {
  return CODE_PROPERTIES.has(property) && HEX.test(value);
}

export const MAX_SCOPED_STYLE_LENGTH = 512;

/**
 * The `style` value to keep inside a scope, normalised as `prop: value; ...`, or null to drop the
 * attribute. Every declaration must pass (a style is all or nothing here: renderers write only these).
 */
export function sanitizeScopedStyle(kind: BlockKind, style: string): string | null {
  if (kind === 'vega' || kind === 'map') return null; // these scopes have no style attribute (vegaPolicy.ts, mapPolicy.ts)
  if (style.length > MAX_SCOPED_STYLE_LENGTH) return null;
  const kept: string[] = [];
  for (const part of style.split(';')) {
    if (part.trim().length === 0) continue;
    const colon = part.indexOf(':');
    if (colon < 0) return null;
    const property = part.slice(0, colon).trim().toLowerCase();
    const value = part.slice(colon + 1).trim();
    const ok = kind === 'math' ? mathDeclaration(property, value) : codeDeclaration(property, value);
    if (!ok) return null;
    kept.push(`${property}: ${value}`);
  }

  return kept.length === 0 ? null : kept.join('; ');
}

// ---- Attributes --------------------------------------------------------------------------------

const PATH_DATA = /^[MmLlHhVvCcSsQqTtAaZz0-9\s,.eE-]{1,20000}$/;
const VIEW_BOX = /^-?\d{1,7}(?:\.\d+)?(?:[\s,]+-?\d{1,7}(?:\.\d+)?){3}$/;
const ASPECT = /^(?:none|x(?:Min|Mid|Max)Y(?:Min|Mid|Max))(?:\s+(?:meet|slice))?$/;
const SVG_LENGTH = /^\d{1,7}(?:\.\d{1,6})?(?:em|ex|px|%)?$/;
const LANGUAGE = /^[A-Za-z0-9_+#.-]{1,64}$/;
const POSITION = /^\d{1,9}$/;
const POSITION_ATTRIBUTES = new Set(['data-source-start', 'data-source-end', 'data-source-offset-start', 'data-source-offset-end']);

/**
 * The value to keep for attribute `name` (as written in the light tree / DOM; case-insensitive for
 * SVG's camelCase names) of a `tag` element inside a `kind` scope, or null to drop it. `isRoot` is true
 * for the element that carries `data-folio-block` itself.
 */
export function scopedAttributeValue(kind: BlockKind, tag: string, name: string, value: string, isRoot: boolean): string | null {
  if (kind === 'mermaid') return mermaidAttributeValue(tag, name, value, isRoot, null); // mermaidPolicy.ts
  if (kind === 'vega') return vegaAttributeValue(tag, name, value, isRoot);
  if (kind === 'map') return mapAttributeValue(tag, name, value, isRoot);
  const lower = name.toLowerCase();
  switch (lower) {
    case 'class': {
      const kept = value.split(/\s+/).filter((c) => c.length > 0 && classAllowed(kind, c));
      return kept.length > 0 ? kept.join(' ') : null;
    }
    case 'style':
      return sanitizeScopedStyle(kind, value);
    case 'aria-hidden':
      return value === 'true' ? value : null;
    case 'aria-label':
    case 'title':
      return value.length <= 4096 ? value : null;
    case 'role':
      return value === 'img' || value === 'note' || value === 'math' ? value : null;
    case BLOCK_ATTRIBUTE:
      return isRoot && blockKindOf(value) === kind ? value : null;
    case 'data-folio-lang':
      return isRoot && kind === 'code' && LANGUAGE.test(value) ? value : null;
    case 'data-folio-display':
      return isRoot && kind === 'math' && (value === 'inline' || value === 'block') ? value : null;
    case 'data-folio-error':
      return isRoot && value === 'true' ? value : null;
    default:
      break;
  }

  if (POSITION_ATTRIBUTES.has(lower)) return isRoot && POSITION.test(value) ? value : null;
  if (kind !== 'math' || !isSvgTag(tag)) return null;
  if (tag === 'svg') {
    if (lower === 'width' || lower === 'height') return SVG_LENGTH.test(value) ? value : null;
    if (lower === 'viewbox') return VIEW_BOX.test(value) ? value : null;
    if (lower === 'preserveaspectratio') return ASPECT.test(value) ? value : null;
    return null;
  }

  if (tag === 'path') return lower === 'd' && PATH_DATA.test(value) ? value : null;
  // line
  if (lower === 'x1' || lower === 'x2' || lower === 'y1' || lower === 'y2') return SVG_LENGTH.test(value) ? value : null;
  if (lower === 'stroke-width') return SVG_LENGTH.test(value) ? value : null;
  return null;
}

/** Attribute names (lower case, as DOMPurify compares them) a scope may carry; values are checked by {@link scopedAttributeValue}. */
export function scopedAttributeNames(kind: BlockKind): string[] {
  if (kind === 'mermaid') return mermaidAttributeNames();
  if (kind === 'vega') return vegaAttributeNames();
  if (kind === 'map') return mapAttributeNames();
  const common = ['class', 'style', 'aria-hidden', 'aria-label', 'title', 'role', BLOCK_ATTRIBUTE, 'data-folio-error', ...POSITION_ATTRIBUTES];
  return kind === 'math'
    ? [...common, 'data-folio-display', 'width', 'height', 'viewbox', 'preserveaspectratio', 'd', 'x1', 'x2', 'y1', 'y2', 'stroke-width']
    : [...common, 'data-folio-lang'];
}

// ---- The worker's check of a renderer's hast ---------------------------------------------------

/**
 * hast property names the scope check understands, mapped to their attribute names. Renderers write
 * hast with exactly these property names (`math.ts`, `highlight.ts`); anything else is dropped.
 */
const PROPERTY_ATTRIBUTES: Record<string, string> = {
  className: 'class',
  style: 'style',
  ariaHidden: 'aria-hidden',
  ariaLabel: 'aria-label',
  title: 'title',
  role: 'role',
  dataFolioBlock: BLOCK_ATTRIBUTE,
  dataFolioLang: 'data-folio-lang',
  dataFolioDisplay: 'data-folio-display',
  dataFolioError: 'data-folio-error',
  dataSourceStart: 'data-source-start',
  dataSourceEnd: 'data-source-end',
  dataSourceOffsetStart: 'data-source-offset-start',
  dataSourceOffsetEnd: 'data-source-offset-end',
  width: 'width',
  height: 'height',
  viewBox: 'viewBox',
  preserveAspectRatio: 'preserveAspectRatio',
  d: 'd',
  x1: 'x1',
  x2: 'x2',
  y1: 'y1',
  y2: 'y2',
  strokeWidth: 'stroke-width',
};

function propertyText(value: unknown): string | null {
  if (Array.isArray(value)) return value.map(String).join(' ');
  if (typeof value === 'string' || typeof value === 'number') return String(value);
  if (value === true) return 'true';
  return null;
}

/**
 * A copy of `el` (the scope root) with only what the `kind` allowlist accepts: refused elements are
 * dropped with their content (a renderer never writes them), refused attributes are dropped. Text is kept.
 */
export function sanitizeScopedTree(kind: BlockKind, el: Element): Element {
  const clean = (node: Element, isRoot: boolean): Element | null => {
    if (!isScopedTag(kind, node.tagName)) return null;
    const properties: Properties = {};
    for (const [property, raw] of Object.entries(node.properties)) {
      const attribute = PROPERTY_ATTRIBUTES[property];
      const text = propertyText(raw);
      if (attribute === undefined || text === null) continue;
      const kept = scopedAttributeValue(kind, node.tagName, attribute, text, isRoot);
      if (kept === null) continue;
      properties[property] = property === 'className' ? kept.split(' ') : kept;
    }

    const children: ElementContent[] = [];
    for (const child of node.children) {
      if (child.type === 'text') children.push({ type: 'text', value: child.value });
      else if (child.type === 'element') {
        const c = clean(child, false);
        if (c !== null) children.push(c);
      }
    }

    return { type: 'element', tagName: node.tagName, properties, children };
  };

  const root = clean(el, true);
  if (root === null) throw new Error(`An async block root <${el.tagName}> is not allowed in the ${kind} scope.`);
  return root;
}
