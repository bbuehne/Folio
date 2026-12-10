// mdast -> hast for the rendered view, plus Folio's hast stages (ADR 0212):
//
//   1. mdast-util-to-hast with Folio handlers: heading ids, GitHub alerts, sub/sup/mark,
//      definition lists, abbreviation definitions (render nothing), raw HTML policy.
//   2. Text stage: emoji shortcodes and abbreviations inside text (never in code/pre/kbd/...).
//   3. Source positions: data-source-* attributes on block elements (scroll sync, task write-back).
//   4. Caller transforms (`RenderOptions.hastTransforms`): the sanitization / URL seam that
//      folio-7aq.5 fills. They run last, on the finished tree, before any HTML string exists.

import { nameToEmoji } from 'gemoji';
import type { Element, ElementContent, Properties, Root as HastRoot, RootContent } from 'hast';
import type { Blockquote, Heading, Parents as MdastParents, Root } from 'mdast';
import { defListHastHandlers } from 'mdast-util-definition-list';
import { type Handler, type Handlers, type State, defaultHandlers, toHast as mdastToHast } from 'mdast-util-to-hast';
import { visit } from 'unist-util-visit';
import type { AbbrDefinition, Mark, Subscript, Superscript } from './nodes';
import { collectHeadings } from './outline';

/** What to do with raw HTML in the Markdown (`<span style=...>`, `<details>`, `<script>`...). */
export type RawHtmlPolicy =
  /** Drop it (default). Safe without a sanitizer; raw HTML is simply not shown. */
  | 'drop'
  /**
   * Keep it as hast `raw` nodes, emitted verbatim by `toHtml`. The output is then UNSANITIZED and
   * must go through the folio-7aq.5 sanitizer (DOMPurify in src/render) before it reaches a DOM.
   */
  | 'keep';

/** A hast transform run after Folio's own stages. May mutate the tree in place. */
export type HastTransform = (tree: HastRoot) => void;

export interface RenderOptions {
  /** Default `'drop'`. See {@link RawHtmlPolicy}. */
  readonly rawHtml?: RawHtmlPolicy;
  /**
   * Prefix for ids Folio generates from user text (heading anchors, footnotes), so user content
   * cannot clobber page globals by id. Default `'user-content-'` (as GitHub and remark-rehype).
   * In-document links `#slug` must be mapped to `prefix + slug` by the link handler.
   */
  readonly idPrefix?: string;
  /** Add `data-source-*` attributes to block elements. Default `true`. */
  readonly sourcePositions?: boolean;
  /**
   * The sanitization seam (folio-7aq.5): transforms run in order on the finished hast. URL
   * rewriting (relative images/links), remote-content blocking and attribute filtering go here.
   */
  readonly hastTransforms?: readonly HastTransform[];
}

/** GitHub alert types (SPEC 4.1), lower case as used in class names. */
export const alertTypes = ['note', 'tip', 'important', 'warning', 'caution'] as const;
export type AlertType = (typeof alertTypes)[number];

const alertTitles: Record<AlertType, string> = {
  note: 'Note',
  tip: 'Tip',
  important: 'Important',
  warning: 'Warning',
  caution: 'Caution',
};

const alertMarker = /^\[!(note|tip|important|warning|caution)\][ \t]*(\r?\n|$)/i;

function isElement(node: RootContent | ElementContent | undefined): node is Element {
  return node?.type === 'element';
}

/**
 * A top-level blockquote whose first line is exactly `[!TYPE]` becomes
 * `<div class="markdown-alert markdown-alert-TYPE"><p class="markdown-alert-title">Type</p>...`
 * (GitHub's markup). The mdast is not changed, so serialize still writes the blockquote.
 */
function blockquoteHandler(state: State, node: Blockquote, parent: MdastParents | undefined): Element {
  const quote = defaultHandlers.blockquote(state, node);
  if (parent?.type !== 'root') return quote;

  const firstIndex = quote.children.findIndex((child) => child.type === 'element');
  const first = quote.children[firstIndex];
  if (!isElement(first) || first.tagName !== 'p') return quote;
  const text = first.children[0];
  if (text?.type !== 'text') return quote;
  const match = alertMarker.exec(text.value);
  if (match === null) return quote;
  const lineEnded = match[2] !== '';
  // The marker must be alone on its line: `[!NOTE] more` or `[!NOTE] **x**` is a plain quote.
  if (!lineEnded && first.children.length > 1) return quote;

  const type = (match[1] ?? '').toLowerCase() as AlertType;
  text.value = text.value.slice(match[0].length);
  const body = [...quote.children];
  if (text.value === '' && first.children.length === 1) {
    body.splice(firstIndex, 1);
  } else if (text.value === '') {
    first.children.shift();
  }

  const title: Element = {
    type: 'element',
    tagName: 'p',
    properties: { className: ['markdown-alert-title'] },
    children: [{ type: 'text', value: alertTitles[type] }],
  };
  const alert: Element = {
    type: 'element',
    tagName: 'div',
    properties: { className: ['markdown-alert', `markdown-alert-${type}`] },
    children: [{ type: 'text', value: '\n' }, title, ...body.filter((child, i) => i > 0 || child.type !== 'text')],
  };
  state.patch(node, alert);
  return alert;
}

function simpleHandler(tagName: string): Handler {
  return (state: State, node: Subscript | Superscript | Mark): Element => {
    const result: Element = { type: 'element', tagName, properties: {}, children: state.all(node) };
    state.patch(node, result);
    return state.applyData(node, result);
  };
}

function headingHandler(ids: Map<Heading, string>): Handler {
  return (state: State, node: Heading): Element => {
    const result = defaultHandlers.heading(state, node);
    const id = ids.get(node);
    if (id !== undefined) result.properties.id = id;
    return result;
  };
}

const ignore: Handler = () => undefined;

// Elements that get data-source-* (block-level output of the Markdown constructs we support).
const sourceBlockTags = new Set([
  'p', 'h1', 'h2', 'h3', 'h4', 'h5', 'h6', 'blockquote', 'div', 'ul', 'ol', 'li', 'pre', 'table',
  'tr', 'hr', 'dl', 'dt', 'dd',
]);

/**
 * The source-position stage (ADR 0212) as a hast transform: `data-source-*` on block elements from
 * their `position`. Exported for callers that turn `sourcePositions` off and re-parse raw HTML first
 * (folio-7aq.5, ADR 0230): running it after their sanitizer means every `data-source-*` attribute in
 * the output was written here, never by the document's own HTML.
 */
export function addSourcePositions(tree: HastRoot): void {
  visit(tree, 'element', (node: Element) => {
    if (!sourceBlockTags.has(node.tagName) || node.position === undefined) return;
    const { start, end } = node.position;
    const props: Properties = node.properties;
    props.dataSourceStart = start.line;
    props.dataSourceEnd = end.line;
    if (start.offset !== undefined) props.dataSourceOffsetStart = start.offset;
    if (end.offset !== undefined) props.dataSourceOffsetEnd = end.offset;
  });
}

// Text inside these elements is left exactly as written.
const literalTextParents = new Set(['code', 'pre', 'kbd', 'samp', 'script', 'style', 'abbr', 'textarea']);

const shortcode = /:([a-z0-9_+-]+):/g;

function escapeRegExp(value: string): string {
  return value.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

function abbreviationPattern(abbreviations: ReadonlyMap<string, string>): RegExp | null {
  if (abbreviations.size === 0) return null;
  const labels = [...abbreviations.keys()].sort((a, b) => b.length - a.length).map(escapeRegExp);
  return new RegExp(`(?<![\\p{L}\\p{N}_])(?:${labels.join('|')})(?![\\p{L}\\p{N}_])`, 'gu');
}

function replaceEmoji(value: string): string {
  return value.replace(shortcode, (whole, name: string) => nameToEmoji[name] ?? whole);
}

function splitAbbreviations(
  value: string,
  pattern: RegExp | null,
  abbreviations: ReadonlyMap<string, string>,
): ElementContent[] {
  if (pattern === null) return [{ type: 'text', value }];
  const out: ElementContent[] = [];
  let last = 0;
  for (const match of value.matchAll(pattern)) {
    const label = match[0];
    if (match.index > last) out.push({ type: 'text', value: value.slice(last, match.index) });
    const title = abbreviations.get(label) ?? '';
    out.push({
      type: 'element',
      tagName: 'abbr',
      properties: title === '' ? {} : { title },
      children: [{ type: 'text', value: label }],
    });
    last = match.index + label.length;
  }
  if (last < value.length) out.push({ type: 'text', value: value.slice(last) });
  return out;
}

function transformText(tree: HastRoot, abbreviations: ReadonlyMap<string, string>): void {
  const pattern = abbreviationPattern(abbreviations);
  const walk = (parent: HastRoot | Element): void => {
    if (parent.type === 'element' && literalTextParents.has(parent.tagName)) return;
    const next: (RootContent | ElementContent)[] = [];
    let changed = false;
    for (const child of parent.children) {
      if (child.type === 'text') {
        const parts = splitAbbreviations(replaceEmoji(child.value), pattern, abbreviations);
        const only = parts[0];
        if (parts.length === 1 && only?.type === 'text') {
          (child).value = only.value;
          next.push(child);
        } else {
          changed = true;
          next.push(...parts);
        }
      } else {
        if (child.type === 'element') walk(child);
        next.push(child);
      }
    }
    if (changed) parent.children = next;
  };
  walk(tree);
}

function collectAbbreviations(tree: Root): Map<string, string> {
  const abbreviations = new Map<string, string>();
  visit(tree, 'abbrDefinition', (node: AbbrDefinition) => {
    // First definition wins, like link reference definitions.
    if (!abbreviations.has(node.label)) abbreviations.set(node.label, node.value);
  });
  return abbreviations;
}

/** mdast -> hast with every Folio stage applied. Does not mutate `tree`. */
export function toHast(tree: Root, options: RenderOptions = {}): HastRoot {
  const idPrefix = options.idPrefix ?? 'user-content-';
  const ids = new Map<Heading, string>();
  for (const heading of collectHeadings(tree)) ids.set(heading.node, idPrefix + heading.slug);

  const handlers: Handlers = {
    ...defListHastHandlers,
    blockquote: blockquoteHandler,
    heading: headingHandler(ids),
    subscript: simpleHandler('sub'),
    superscript: simpleHandler('sup'),
    mark: simpleHandler('mark'),
    abbrDefinition: ignore,
  };

  const result = mdastToHast(tree, {
    handlers,
    allowDangerousHtml: options.rawHtml === 'keep',
    clobberPrefix: idPrefix,
  });
  const hast: HastRoot = result.type === 'root' ? result : { type: 'root', children: [result] };

  transformText(hast, collectAbbreviations(tree));
  if (options.sourcePositions ?? true) addSourcePositions(hast);
  for (const transform of options.hastTransforms ?? []) transform(hast);
  return hast;
}
