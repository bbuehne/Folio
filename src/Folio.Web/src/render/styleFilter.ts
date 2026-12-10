/**
 * The `style` attribute policy of the preview (folio-7aq.5, ADR 0231). SPEC 4.1 allows `style` so that
 * `<span style="color:...">` works; this filter keeps that and refuses everything that could load a
 * resource or put document content over the app's own UI.
 *
 * - Allowlist of properties (text, colour, box, table and flex/grid layout). Not allowed: `position`,
 *   `inset`/`top`/`left`/..., `z-index`, `transform`, `translate`, `filter`, `mask`, `clip-path`,
 *   `box-shadow`, `outline`, `animation`, `transition`, `content`, `cursor`, custom properties and
 *   anything unknown. The page also contains the preview's painting (preview.css), so even an allowed
 *   property (a negative margin, a text shadow) cannot paint outside the pane or over its bar.
 * - Allowlist of functions (colours, `calc`/`min`/`max`/`clamp`, gradients). `url()`, `image-set()`,
 *   `image()`, `cross-fade()`, `element()`, `paint()`, `src()`, `attr()`, `var()`, `env()` and
 *   `expression()` are refused because they are not on the list, in any letter case.
 * - A style containing a backslash (CSS escapes can spell any function name), a comment, `@`, braces,
 *   `<`, `>` or a control character is refused as a whole, so no tokenizer trick has to be understood.
 * - A style that sets a readable background but no `color` gets a `color` that contrasts with that background
 *   (`styleContrast.ts`, ADR 0390), because the inherited theme colour may be unreadable on it.
 * - A refused declaration is dropped; the others stay. The result is rebuilt from the parts that
 *   passed (`prop: value; ...`), or null when nothing passed.
 *
 * DOM-free: runs in the render worker (hast stage) and again on the page (`patch.ts`, DOMPurify hook).
 */

import { readableTextColor } from './styleContrast';

const BACKGROUND_PROPERTIES = new Set(['background', 'background-color', 'background-image']);

const ALLOWED_PROPERTIES = new Set([
  // Text and colour
  'color', 'background-color', 'background', 'background-image', 'opacity',
  'font', 'font-family', 'font-size', 'font-style', 'font-variant', 'font-weight', 'font-stretch',
  'line-height', 'letter-spacing', 'word-spacing', 'text-align', 'text-align-last', 'text-indent',
  'text-transform', 'text-decoration', 'text-decoration-line', 'text-decoration-color',
  'text-decoration-style', 'text-decoration-thickness', 'text-underline-offset', 'text-shadow',
  'text-wrap', 'white-space', 'word-break', 'overflow-wrap', 'hyphens', 'vertical-align', 'direction',
  'unicode-bidi', 'writing-mode', 'tab-size', 'font-feature-settings', 'font-kerning',
  // Box
  'display', 'box-sizing', 'width', 'height', 'min-width', 'min-height', 'max-width', 'max-height',
  'margin', 'margin-top', 'margin-right', 'margin-bottom', 'margin-left', 'margin-block',
  'margin-inline', 'margin-block-start', 'margin-block-end', 'margin-inline-start', 'margin-inline-end',
  'padding', 'padding-top', 'padding-right', 'padding-bottom', 'padding-left', 'padding-block',
  'padding-inline', 'padding-block-start', 'padding-block-end', 'padding-inline-start', 'padding-inline-end',
  'border', 'border-width', 'border-style', 'border-color', 'border-radius',
  'border-top', 'border-right', 'border-bottom', 'border-left',
  'border-top-width', 'border-right-width', 'border-bottom-width', 'border-left-width',
  'border-top-style', 'border-right-style', 'border-bottom-style', 'border-left-style',
  'border-top-color', 'border-right-color', 'border-bottom-color', 'border-left-color',
  'border-top-left-radius', 'border-top-right-radius', 'border-bottom-left-radius', 'border-bottom-right-radius',
  'float', 'clear', 'overflow', 'overflow-x', 'overflow-y', 'visibility', 'aspect-ratio', 'object-fit',
  // Lists and tables
  'list-style', 'list-style-type', 'list-style-position', 'border-collapse', 'border-spacing',
  'caption-side', 'empty-cells', 'table-layout',
  // Flex, grid and columns
  'flex', 'flex-direction', 'flex-wrap', 'flex-flow', 'flex-grow', 'flex-shrink', 'flex-basis', 'order',
  'justify-content', 'justify-items', 'justify-self', 'align-content', 'align-items', 'align-self',
  'place-content', 'place-items', 'place-self', 'gap', 'row-gap', 'column-gap',
  'grid-template-columns', 'grid-template-rows', 'grid-template-areas', 'grid-column', 'grid-row',
  'grid-area', 'grid-auto-flow', 'grid-auto-columns', 'grid-auto-rows',
  'columns', 'column-count', 'column-width', 'column-rule', 'column-span',
]);

const ALLOWED_FUNCTIONS = new Set([
  'rgb', 'rgba', 'hsl', 'hsla', 'hwb', 'lab', 'lch', 'oklab', 'oklch', 'color', 'color-mix',
  'calc', 'min', 'max', 'clamp', 'minmax', 'repeat', 'fit-content',
  'linear-gradient', 'radial-gradient', 'conic-gradient',
  'repeating-linear-gradient', 'repeating-radial-gradient', 'repeating-conic-gradient',
]);

/** Refused anywhere in a style: escapes, comments, at-rules, blocks, tags, control characters. */
// eslint-disable-next-line no-control-regex
const FORBIDDEN_ANYWHERE = /[\\@{}<>\u0000-\u0008\u000e-\u001f\u007f]|\/\*|\*\//;
const PROPERTY = /^[a-z][a-z-]*$/;
/** An identifier directly followed by `(`, optionally with spaces (which CSS would not accept, so refused too). */
const FUNCTION = /([a-z0-9_-]*)\s*\(/gi;

export const MAX_STYLE_LENGTH = 4096;
const MAX_VALUE_LENGTH = 1024;

/** Splits on `;` outside quotes and parentheses. Returns null when quotes or parentheses do not balance. */
function declarations(style: string): string[] | null {
  const out: string[] = [];
  let depth = 0;
  let quote: string | null = null;
  let start = 0;
  for (let i = 0; i < style.length; i++) {
    const c = style[i];
    if (quote !== null) {
      if (c === quote) quote = null;
      continue;
    }

    if (c === '"' || c === "'") quote = c;
    else if (c === '(') depth++;
    else if (c === ')') {
      depth--;
      if (depth < 0) return null;
    } else if (c === ';' && depth === 0) {
      out.push(style.slice(start, i));
      start = i + 1;
    }
  }

  if (quote !== null || depth !== 0) return null;
  out.push(style.slice(start));
  return out;
}

function valueAllowed(value: string): boolean {
  if (value.length === 0 || value.length > MAX_VALUE_LENGTH) return false;
  // Quoted strings are checked too (`font-family: "url(x)"` is refused): stricter, and rare.
  FUNCTION.lastIndex = 0;
  for (let m = FUNCTION.exec(value); m !== null; m = FUNCTION.exec(value)) {
    const name = (m[1] ?? '').toLowerCase();
    if (!ALLOWED_FUNCTIONS.has(name)) return false;
  }

  return true;
}

/**
 * The allowed part of a `style` attribute value, normalised as `prop: value; prop: value`, or null
 * when nothing is allowed (the attribute must then be removed).
 */
export function sanitizeStyle(style: string): string | null {
  if (style.length > MAX_STYLE_LENGTH || FORBIDDEN_ANYWHERE.test(style)) return null;
  const parts = declarations(style);
  if (parts === null) return null;
  const kept: string[] = [];
  let hasColor = false;
  let background: string | null = null;
  for (const part of parts) {
    if (part.trim().length === 0) continue;
    const colon = part.indexOf(':');
    if (colon < 0) continue;
    const property = part.slice(0, colon).trim().toLowerCase();
    const value = part.slice(colon + 1).trim();
    if (!PROPERTY.test(property) || !ALLOWED_PROPERTIES.has(property) || !valueAllowed(value)) continue;
    kept.push(`${property}: ${value}`);
    if (property === 'color') hasColor = true;
    else if (BACKGROUND_PROPERTIES.has(property)) background = readableTextColor(value) ?? background;
  }

  // An author background without an author colour: the theme's text colour may be unreadable on it (ADR 0390).
  if (!hasColor && background !== null) kept.push(`color: ${background}`);
  return kept.length === 0 ? null : kept.join('; ');
}
