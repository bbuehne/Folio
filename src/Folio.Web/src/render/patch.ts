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
 * DOM is built with `createElement` / `setAttribute` / `createTextNode` only. The tree comes from the
 * Markdown module with raw HTML dropped (ADR 0212); as a second line of defence this module refuses
 * script-capable tags, `on*` handlers, `style`, and link targets with a scheme other than
 * http/https/mailto (`urlPolicy.ts`).
 */
import { type Block, type LightNode, SOURCE_LINE_ATTRS, SOURCE_OFFSET_ATTRS } from './blocks';
import { isInlineImage, isSafeHref } from './urlPolicy';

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

const FORBIDDEN_TAGS = new Set([
  'script', 'style', 'iframe', 'frame', 'frameset', 'object', 'embed', 'link', 'meta', 'base',
  'template', 'form', 'svg', 'math', 'noscript', 'portal', 'applet',
]);
const TAG = /^[a-z][a-z0-9-]*$/;
const ATTRIBUTE = /^[a-z_:][a-z0-9_.:-]*$/i;

function allowedAttribute(tag: string, name: string, value: string): boolean {
  const lower = name.toLowerCase();
  if (!ATTRIBUTE.test(name) || lower.startsWith('on') || lower === 'style' || lower === 'srcdoc' || lower === 'formaction') return false;
  if (lower === 'href' || lower === 'xlink:href') return isSafeHref(value);
  if (lower === 'src' || lower === 'srcset') return tag === 'img' && lower === 'src' && isInlineImage(value);
  return true;
}

/** Builds DOM for a light node. A refused tag becomes a `span` with its children (text stays visible). */
export function buildNode(doc: Document, light: LightNode): Node {
  if (light.t === 'x') return doc.createTextNode(light.text);
  const tag = TAG.test(light.tag) && !FORBIDDEN_TAGS.has(light.tag) ? light.tag : 'span';
  const el = doc.createElement(tag);
  for (const [name, value] of light.attrs) {
    if (allowedAttribute(tag, name, value)) el.setAttribute(name, value);
  }

  for (const child of light.children) el.appendChild(buildNode(doc, child));
  return el;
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
  const all = [node, ...node.querySelectorAll('[data-source-start],[data-source-offset-start]')];
  for (const el of all) {
    if (lineDelta !== 0) for (const name of SOURCE_LINE_ATTRS) shiftAttribute(el, name, lineDelta);
    if (offsetDelta !== 0) for (const name of SOURCE_OFFSET_ATTRS) shiftAttribute(el, name, offsetDelta);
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
export function patchBlocks(root: Element, mounted: readonly MountedBlock[], next: readonly Block[]): { mounted: MountedBlock[]; stats: PatchStats } {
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
      resolved.push({ key: block.key, node: buildNode(doc, block.node), line: block.line, offset: block.offset });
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
