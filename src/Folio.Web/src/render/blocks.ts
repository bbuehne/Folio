/**
 * hast -> "light" blocks for the live preview (folio-7aq.14, ADR 0214). Runs in the render worker.
 *
 * The worker cannot hand DOM nodes to the page, and hast properties are not attribute names
 * (`className`, `dataSourceStart`, booleans, lists). This module turns the finished hast into a
 * small, structured-clone friendly tree of tag + attribute pairs + text, which the page turns into
 * DOM with `createElement` / `setAttribute` / `createTextNode` only (never `innerHTML`).
 *
 * Every top-level child of the hast root is one block. Each block gets a fingerprint (`key`) of its
 * rendering with the `data-source-*` positions taken relative to the block's own start. Two blocks
 * with equal keys render identically up to a uniform shift of their positions, which is what lets
 * the page keep (and only re-number) every block an edit did not touch.
 *
 * DOM-free and Monaco-free; tested in the node Vitest project.
 */
import type { Element, ElementContent, Root as HastRoot, RootContent } from 'hast';
import { find, html, svg } from 'property-information';

/** An element: tag, attributes as `[name, value]` pairs in hast order, children. */
export interface LightElement {
  readonly t: 'e';
  readonly tag: string;
  readonly attrs: readonly (readonly [string, string])[];
  readonly children: readonly LightNode[];
}

export interface LightText {
  readonly t: 'x';
  readonly text: string;
}

export type LightNode = LightElement | LightText;

/** One top-level block of the preview. */
export interface Block {
  /** Fingerprint of the rendering with positions relative to `line` / `offset` (see the module comment). */
  readonly key: string;
  /**
   * `data-source-start` of the block element (1-based), or of its first positioned descendant when
   * it has none (footnotes section); null when nothing in it carries a position.
   */
  readonly line: number | null;
  /** `data-source-offset-start`, chosen the same way, or null. */
  readonly offset: number | null;
  /** The block. Omitted when the page already holds a block with this key (see {@link toBlocks}). */
  readonly node?: LightNode;
}

export const SOURCE_LINE_ATTRS = ['data-source-start', 'data-source-end'] as const;
export const SOURCE_OFFSET_ATTRS = ['data-source-offset-start', 'data-source-offset-end'] as const;
/** A task checkbox's marker offset (ADR 0280): an absolute source offset like the `data-source-offset-*` ones. */
export const TASK_MARKER_ATTR = 'data-task-marker';

/**
 * Attribute name and string value of a hast property, or null when the property must not be set
 * (`false`, `null`, `undefined`, NaN). Mirrors hast-util-to-html's rules for HTML.
 */
export function attributeOf(property: string, value: unknown, space: 'html' | 'svg' = 'html'): readonly [string, string] | null {
  const info = find(space === 'svg' ? svg : html, property);
  if (value === null || value === undefined || value === false) return null;
  if (typeof value === 'number' && Number.isNaN(value)) return null;
  let text: string;
  if (Array.isArray(value)) {
    text = value.map(String).join(info.commaSeparated ? ', ' : ' ');
  } else if (value === true) {
    text = info.boolean || info.overloadedBoolean ? '' : 'true';
  } else if (typeof value === 'string' || typeof value === 'number') {
    text = String(value);
  } else {
    return null; // hast property values are strings, numbers, booleans or lists
  }

  return [info.attribute, text];
}

/**
 * hast elements whose subtree never changes once built and holds no source positions: async-block
 * renderings shared through the worker's caches (`asyncBlocks.ts`). Their light tree and its
 * serialization are computed once, so a long highlighted block costs (almost) nothing on renders that
 * do not change it (ADR 0260).
 */
const stableHast = new WeakMap<Element, LightElement>();
/** Serializations of stable light subtrees (position-free, so independent of the block's bases). */
const stableText = new WeakMap<LightNode, string>();

function convert(node: ElementContent | RootContent, space: 'html' | 'svg'): LightNode | null {
  if (node.type === 'text') return { t: 'x', text: node.value };
  if (node.type !== 'element') return null; // comments, doctypes; `raw` never reaches the preview (ADR 0212)
  const stable = stableHast.get(node);
  if (stable !== undefined) return stable;
  const inner = space === 'svg' || node.tagName === 'svg' ? 'svg' : 'html';
  const attrs: (readonly [string, string])[] = [];
  for (const [property, value] of Object.entries(node.properties)) {
    const attr = attributeOf(property, value, inner);
    if (attr !== null) attrs.push(attr);
  }

  const children: LightNode[] = [];
  for (const child of node.children) {
    const light = convert(child, inner);
    if (light !== null) children.push(light);
  }

  return { t: 'e', tag: node.tagName, attrs, children };
}

function lightOf(node: ElementContent | RootContent): LightNode | null {
  return convert(node, 'html');
}

/**
 * Marks `el` as stable: its light tree and serialization are computed now and reused whenever `el`
 * appears in a later tree. The caller must never change `el` or its subtree afterwards, and it must hold
 * no `data-source-*` attributes.
 */
export function markStable(el: Element): void {
  if (stableHast.has(el)) return;
  const light = convert(el, el.tagName === 'svg' ? 'svg' : 'html');
  if (light === null || light.t !== 'e') return;
  const out: string[] = [];
  serialize(light, null, null, out);
  stableText.set(light, out.join(''));
  stableHast.set(el, light);
}

/**
 * The first value of attribute `name` in `node` or its descendants (pre-order). A block without a
 * position of its own (the footnotes section) takes its base from its first positioned descendant,
 * so it too keeps its key when it only moves.
 */
function numberAttr(node: LightNode, name: string): number | null {
  if (node.t !== 'e') return null;
  for (const [n, v] of node.attrs) {
    if (n === name) {
      const value = Number(v);
      return Number.isFinite(value) ? value : null;
    }
  }

  for (const child of node.children) {
    const value = numberAttr(child, name);
    if (value !== null) return value;
  }

  return null;
}

/** Serializes `node` for the fingerprint, with source lines/offsets relative to the given bases. */
function serialize(node: LightNode, baseLine: number | null, baseOffset: number | null, out: string[]): void {
  const memo = stableText.get(node);
  if (memo !== undefined) {
    out.push(memo);
    return;
  }

  if (node.t === 'x') {
    out.push('"', node.text.length.toString(36), ':', node.text);
    return;
  }

  out.push('<', node.tag);
  for (const [name, value] of node.attrs) {
    let v = value;
    if (baseLine !== null && (name === 'data-source-start' || name === 'data-source-end')) v = String(Number(value) - baseLine);
    else if (baseOffset !== null && (name === 'data-source-offset-start' || name === 'data-source-offset-end' || name === TASK_MARKER_ATTR)) v = String(Number(value) - baseOffset);
    out.push(' ', name, '=', v.length.toString(36), ':', v);
  }

  out.push('>');
  for (const child of node.children) serialize(child, baseLine, baseOffset, out);
  out.push('</>');
}

/** 53-bit string hash (cyrb53, public domain). Two independent seeds make a 106-bit key. */
function cyrb53(text: string, seed: number): number {
  let h1 = 0xdeadbeef ^ seed;
  let h2 = 0x41c6ce57 ^ seed;
  for (let i = 0; i < text.length; i++) {
    const ch = text.charCodeAt(i);
    h1 = Math.imul(h1 ^ ch, 2654435761);
    h2 = Math.imul(h2 ^ ch, 1597334677);
  }

  h1 = Math.imul(h1 ^ (h1 >>> 16), 2246822507);
  h1 ^= Math.imul(h2 ^ (h2 >>> 13), 3266489909);
  h2 = Math.imul(h2 ^ (h2 >>> 16), 2246822507);
  h2 ^= Math.imul(h1 ^ (h1 >>> 13), 3266489909);
  return 4294967296 * (2097151 & h2) + (h1 >>> 0);
}

/** The block's fingerprint: length plus two hashes of its position-relative serialization. */
export function blockKey(node: LightNode): string {
  const out: string[] = [];
  serialize(node, numberAttr(node, 'data-source-start'), numberAttr(node, 'data-source-offset-start'), out);
  const text = out.join('');
  return `${text.length.toString(36)}.${cyrb53(text, 1).toString(36)}.${cyrb53(text, 2).toString(36)}`;
}

/** The length of the serialization a {@link blockKey} was made from (its first field), or 0 when `key` is not one. */
export function keyLength(key: string): number {
  const dot = key.indexOf('.');
  const n = dot > 0 ? parseInt(key.slice(0, dot), 36) : Number.NaN;
  return Number.isFinite(n) ? n : 0;
}

/**
 * The hast root's children as blocks. When `known` is given (the keys of the blocks the page shows
 * now), blocks whose key is in it are sent without their node: the page reuses its own copy.
 */
export function toBlocks(tree: HastRoot, known?: ReadonlySet<string>): Block[] {
  const blocks: Block[] = [];
  for (const child of tree.children) {
    const node = lightOf(child);
    if (node === null) continue;
    const key = blockKey(node);
    const line = numberAttr(node, 'data-source-start');
    const offset = numberAttr(node, 'data-source-offset-start');
    blocks.push(known?.has(key) === true ? { key, line, offset } : { key, line, offset, node });
  }

  return blocks;
}
