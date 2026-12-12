/**
 * Incremental DOM patching of the live preview (folio-7aq.14, ADR 0214).
 *
 * The preview content is a list of top-level blocks, each keyed by the fingerprint the worker
 * computed (`blocks.ts`). A new render is applied by keeping the unchanged prefix and suffix,
 * reusing (moving) or cloning blocks whose key is already on the page, building only the new ones,
 * and re-numbering the `data-source-*` attributes of kept blocks that moved in the source. The
 * preview is never rebuilt as a whole on a keystroke, so its scroll position, selection and any
 * state inside untouched blocks survive.
 *
 * DOM is built with `createElement` / `setAttribute` / `createTextNode` only, never `innerHTML`. The tree
 * was sanitized by the worker (`sanitize.ts`, ADR 0230); this module is the page's second and third
 * line of defence (ADR 0230):
 * - a new block is built in an inert document (no browsing context: nothing loads, no handler runs),
 *   keeping only allowlisted elements and attributes (`allowlist.ts`), `style` values the style
 *   filter accepts, `href` values the link policy accepts and `src` values the content policy loads;
 * - DOMPurify then sanitizes the built block in place (`purify.ts`) with the same allowlist and hooks;
 * - only then is the block adopted into the page's document, where images start to load.
 */
import type { ContentPolicy } from '../bridge/protocol';
import { checkedAttributeValue, isAllowedAttributeName, isAllowedTag } from './allowlist';
import { BLOCK_ATTRIBUTE, type BlockKind, blockKindOf, isScopedTag, isSvgTag, scopedAttributeValue, SVG_NAMESPACE } from './blockPolicy';
import { type Block, type LightNode, SOURCE_LINE_ATTRS, SOURCE_OFFSET_ATTRS, TASK_MARKER_ATTR } from './blocks';
import { purifyInPlace } from './purify';
import { sanitizeStyle } from './styleFilter';
import { isLoadableImageSrc, isSafeHref, NO_CONTENT } from './urlPolicy';

/** A block as it sits in the DOM, with the source position its attributes carry now. */
export interface MountedBlock {
  readonly key: string;
  readonly node: Node;
  line: number | null;
  offset: number | null;
}

export interface PatchStats {
  /** Blocks built from a node the worker sent. */
  created: number;
  /** Blocks kept in place or moved. */
  reused: number;
  /** Blocks copied from another block with the same key (duplicates). */
  cloned: number;
  removed: number;
  /** Kept blocks whose `data-source-*` attributes were re-numbered. */
  shifted: number;
}

/** The worker omitted a node the page does not hold: the caller must request a full render. */
export class MissingBlockError extends Error {
  constructor(key: string) {
    super(`The preview holds no block with key ${key}.`);
    this.name = 'MissingBlockError';
  }
}

/** The value to set for attribute `name` of a `tag` element, or null to leave it out. */
function attributeValue(tag: string, name: string, value: string, policy: ContentPolicy): string | null {
  const lower = name.toLowerCase();
  if (lower !== name || !isAllowedAttributeName(lower)) return null;
  if (lower === 'style') return sanitizeStyle(value);
  if (lower === 'href') return tag === 'a' && isSafeHref(value) ? value : null;
  if (lower === 'src') return tag === 'img' && isLoadableImageSrc(value, policy) ? value : null;
  return checkedAttributeValue(tag, lower, value);
}

/** The async-block kind a light element opens (ADR 0260), or null. */
function scopeOpenedBy(light: LightNode): BlockKind | null {
  if (light.t !== 'e') return null;
  for (const [name, value] of light.attrs) if (name === BLOCK_ATTRIBUTE) return blockKindOf(value);
  return null;
}

/**
 * Builds an element inside an async-block scope with that scope's allowlist (`blockPolicy.ts`). A
 * refused tag is dropped with its content (renderers never write one). SVG tags are created in the SVG
 * namespace.
 */
function buildScoped(doc: Document, light: LightNode, kind: BlockKind, isRoot: boolean): Node | null {
  if (light.t === 'x') return doc.createTextNode(light.text);
  if (!isScopedTag(kind, light.tag)) return null;
  const el = isSvgTag(light.tag) ? doc.createElementNS(SVG_NAMESPACE, light.tag) : doc.createElement(light.tag);
  for (const [name, value] of light.attrs) {
    const kept = scopedAttributeValue(kind, light.tag, name, value, isRoot);
    if (kept !== null) el.setAttribute(name, kept);
  }

  for (const child of light.children) {
    const built = buildScoped(doc, child, kind, false);
    if (built !== null) el.appendChild(built);
  }

  return el;
}

/** Builds `light` with `doc`'s factory methods. A refused tag becomes a `span` with its children (text stays visible). */
function build(doc: Document, light: LightNode, policy: ContentPolicy): Node {
  if (light.t === 'x') return doc.createTextNode(light.text);
  const kind = scopeOpenedBy(light);
  if (kind !== null) return buildScoped(doc, light, kind, true) ?? doc.createTextNode('');
  const tag = isAllowedTag(light.tag) ? light.tag : 'span';
  const el = doc.createElement(tag);
  for (const [name, value] of light.attrs) {
    const kept = attributeValue(tag, name, value, policy);
    if (kept !== null) el.setAttribute(name, kept);
  }

  for (const child of light.children) el.appendChild(build(doc, child, policy));
  return el;
}

/**
 * Blocks built in one inert document before a new one is made (folio-8gx.1, ADR 0802). DOMPurify creates a
 * `NodeIterator` on the inert document for every sanitize call, and Chromium keeps each one registered on its
 * document until a garbage collection; every node later adopted out of that document (removed from it) walks
 * all of them. With one document for the page's lifetime that walk grew with every block ever built, so a
 * first render of N blocks cost O(N^2): a 2 MiB Markdown document (15,000 blocks) took 24 s to render, 5 MB
 * about a minute. A fresh document every few dozen blocks bounds the walk.
 */
export const INERT_DOCUMENT_BLOCKS = 64;

let inert: Document | undefined;
let inertUses = 0;

/** A document without a browsing context: its elements load nothing and run nothing (DOMPurify's own trick). */
function inertDocument(doc: Document): Document {
  if (inert === undefined || inert.defaultView !== null || inertUses >= INERT_DOCUMENT_BLOCKS) {
    inert = doc.implementation.createHTMLDocument('');
    inertUses = 0;
  }

  inertUses++;
  return inert;
}

/** Test hook: the inert document the next {@link buildNode} would use, without counting a use. */
export function currentInertDocumentForTest(): Document | undefined {
  return inert;
}

/**
 * Builds DOM for a light node for `doc` (ADR 0230): in an inert document, through the page's allowlist,
 * then DOMPurify in place, then adopted into `doc`. Text is created directly.
 */
export function buildNode(doc: Document, light: LightNode, policy: ContentPolicy = NO_CONTENT): Node {
  if (light.t === 'x') return doc.createTextNode(light.text);
  const scratch = inertDocument(doc);
  const wrapper = scratch.createElement('div');
  wrapper.appendChild(build(scratch, light, policy));
  purifyInPlace(wrapper, policy);
  const built = wrapper.firstChild ?? doc.createTextNode('');
  return doc.adoptNode(built);
}

function shiftAttribute(el: Element, name: string, delta: number): void {
  const value = el.getAttribute(name);
  if (value === null) return;
  const n = Number(value);
  if (Number.isFinite(n)) el.setAttribute(name, String(n + delta));
}

/** Adds the deltas to every `data-source-*` attribute in `node` (itself included). */
function shiftPositions(node: Node, lineDelta: number, offsetDelta: number): void {
  if (!(node instanceof Element)) return;
  const all = [node, ...node.querySelectorAll('[data-source-start],[data-source-offset-start],[data-task-marker]')];
  for (const el of all) {
    if (lineDelta !== 0) for (const name of SOURCE_LINE_ATTRS) shiftAttribute(el, name, lineDelta);
    if (offsetDelta !== 0) for (const name of [...SOURCE_OFFSET_ATTRS, TASK_MARKER_ATTR]) shiftAttribute(el, name, offsetDelta);
  }
}

function delta(next: number | null, current: number | null): number {
  return next === null || current === null ? 0 : next - current;
}

/**
 * Makes `root`'s children the blocks `next`, starting from `mounted` (which must be exactly
 * `root`'s current children, in order). Returns the new mounted list. Throws
 * {@link MissingBlockError} before touching the DOM when a block without a node has no copy here.
 */
export function patchBlocks(
  root: Element,
  mounted: readonly MountedBlock[],
  next: readonly Block[],
  policy: ContentPolicy = NO_CONTENT,
): { mounted: MountedBlock[]; stats: PatchStats } {
  const doc = root.ownerDocument;
  const stats: PatchStats = { created: 0, reused: 0, cloned: 0, removed: 0, shifted: 0 };

  let prefix = 0;
  while (prefix < mounted.length && prefix < next.length && mounted[prefix]?.key === next[prefix]?.key) prefix++;
  let suffix = 0;
  while (
    suffix < mounted.length - prefix &&
    suffix < next.length - prefix &&
    mounted[mounted.length - 1 - suffix]?.key === next[next.length - 1 - suffix]?.key
  ) {
    suffix++;
  }

  const oldMiddle = mounted.slice(prefix, mounted.length - suffix);
  const pool = new Map<string, MountedBlock[]>();
  for (const block of oldMiddle) {
    const list = pool.get(block.key);
    if (list === undefined) pool.set(block.key, [block]);
    else list.push(block);
  }

  const anyByKey = new Map<string, MountedBlock>();
  for (const block of mounted) if (!anyByKey.has(block.key)) anyByKey.set(block.key, block);

  // Resolve every new middle block first: nothing in the DOM changes if one is missing.
  const resolved: MountedBlock[] = [];
  const reusedSet = new Set<MountedBlock>();
  for (const block of next.slice(prefix, next.length - suffix)) {
    const reuse = pool.get(block.key)?.shift();
    if (reuse !== undefined) {
      reusedSet.add(reuse);
      resolved.push(reuse);
      stats.reused++;
    } else if (block.node !== undefined) {
      resolved.push({ key: block.key, node: buildNode(doc, block.node, policy), line: block.line, offset: block.offset });
      stats.created++;
    } else {
      const source = anyByKey.get(block.key);
      if (source === undefined) throw new MissingBlockError(block.key);
      resolved.push({ key: block.key, node: source.node.cloneNode(true), line: source.line, offset: source.offset });
      stats.cloned++;
    }
  }

  for (const block of oldMiddle) {
    if (reusedSet.has(block)) continue;
    root.removeChild(block.node);
    stats.removed++;
  }

  const before = mounted[mounted.length - suffix]?.node ?? null;
  // Walk the middle in order; nodes already in place are not moved.
  let cursor: Node | null = prefix > 0 ? (mounted[prefix - 1]?.node.nextSibling ?? null) : root.firstChild;
  for (const block of resolved) {
    if (block.node === cursor) {
      cursor = cursor.nextSibling;
    } else {
      root.insertBefore(block.node, cursor ?? before);
    }
  }

  const result: MountedBlock[] = [...mounted.slice(0, prefix), ...resolved, ...mounted.slice(mounted.length - suffix)];
  stats.reused += prefix + suffix;
  result.forEach((block, i) => {
    const target = next[i];
    if (target === undefined) return;
    const lineDelta = delta(target.line, block.line);
    const offsetDelta = delta(target.offset, block.offset);
    if (lineDelta !== 0 || offsetDelta !== 0) {
      shiftPositions(block.node, lineDelta, offsetDelta);
      stats.shifted++;
    }

    block.line = target.line;
    block.offset = target.offset;
  });

  return { mounted: result, stats };
}
