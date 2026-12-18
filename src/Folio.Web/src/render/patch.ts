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

export interface PatchResult {
  readonly mounted: MountedBlock[];
  readonly stats: PatchStats;
}

/**
 * Makes `root`'s children the blocks `next`, starting from `mounted` (which must be exactly
 * `root`'s current children, in order). Returns the new mounted list. Throws
 * {@link MissingBlockError} before touching the DOM when a block without a node has no copy here.
 */
export function patchBlocks(root: Element, mounted: readonly MountedBlock[], next: readonly Block[], policy: ContentPolicy = NO_CONTENT): PatchResult {
  const steps = patchSteps(root, mounted, next, policy, { mounted: [], flush: () => undefined });
  for (;;) {
    const step = steps.next();
    if (step.done === true) return step.value;
  }
}

/**
 * Time slicing of a patch (folio-8gx.8, ADR 0807). Building a block (inert document, allowlist, DOMPurify, adoption) is
 * the expensive part of a patch: a 4.8 MiB first render built about 37,000 top-level nodes in one 3.4 s task, during which
 * the page took no input and did not scroll. A sliced patch works for `budgetMs`, then waits for {@link PatchSlicing.yieldToHost}
 * before going on, so input, rendering and host messages are served in between.
 */
export interface PatchSlicing {
  /** Work per slice before yielding, in milliseconds. */
  readonly budgetMs: number;
  readonly now: () => number;
  /** Resolves after the page served what was waiting (input, a frame, messages). */
  readonly yieldToHost: () => Promise<void>;
}

/**
 * A slice ends only after this many blocks, so a patch of a typical document (and every unit test's) finishes in its
 * first slice, synchronously, as an unsliced patch does, however slow the machine.
 */
export const MIN_SLICE_BLOCKS = 16;

/** Work per slice by default: half a 60 Hz frame, so a frame's rendering and any input fit beside one. */
export const SLICE_BUDGET_MS = 8;

/**
 * A progressive patch inserts what it built after this much building (slice time, not wall time). The frame after an
 * insertion lays out the new blocks and walks the ones already there, so its cost has a part that grows with the document:
 * inserting after every slice made a 4.8 MiB first render spend about 1.8 s more in layout and pre-paint than inserting
 * once (Edge trace; 1.7 s against 0.6 s layout, 0.8 s against 0.1 s pre-paint). Batches keep that overhead small while
 * the document still visibly grows.
 *
 * The other part of that frame (style, layout tree and layout of the new blocks) is browser work the slicing cannot
 * split, and it is proportional to the batch. Counting building time keeps it about the same on any CPU: rendering a
 * block costs a roughly fixed fraction of building it, so a slower CPU builds fewer blocks per batch and renders each one
 * slower. Until folio-3h5 a batch was 250 ms of wall time, which made two things worse: the batch frame was the longest
 * task of a first render (46 to 123 ms in Edge on the development machine, 70 to 100 ms on CI, and 789 ms once on a CI
 * runner that slowed the page for a moment while it laid out a batch built at full speed), and where a frame took about
 * as long as the interval (Chromium throttled 4x to 6x) nearly every slice flushed a small batch and paid the growing
 * part again (ADR 0807, second addendum).
 */
export const FLUSH_BUILD_MS = 60;

/** A patch started by {@link startPatch}. */
export interface PatchTask {
  /** The result when the patch finished in its first slice (synchronously); undefined while it is sliced. */
  readonly result: PatchResult | undefined;
  /** The result, or undefined once cancelled. Rejects when building threw after the first slice. */
  readonly done: Promise<PatchResult | undefined>;
  /** True when this patch inserts its blocks as it builds them (`mounted` was empty), top first. */
  readonly progressive: boolean;
  /**
   * Stops the patch at the slice boundary it is waiting at. Returns the blocks `root` holds now, in order: the
   * original `mounted` (a patch of a non-empty preview changes the DOM only in its last slice) or, for a progressive
   * patch, the blocks inserted so far. After the patch finished, returns its result's blocks.
   */
  cancel(): MountedBlock[];
}

/**
 * Starts the same patch as {@link patchBlocks}, with the same final DOM, in slices when `slicing` is given:
 * - Into an empty preview (a first render) blocks are inserted in build order, top first: the first slice's at once,
 *   later ones in batches ({@link FLUSH_BUILD_MS}), so the top of a long document shows while the rest is built.
 * - Into a non-empty preview the new blocks are built first, slice by slice, outside the page; removing, inserting and
 *   re-numbering run together in the last slice, so the preview never mixes the old and the new render.
 * `beforeApply` runs just before the first DOM change (to read the scroll anchor and focus then, not when the patch
 * started). `onInsert` runs after each batch a progressive patch inserts, with that batch's nodes (folio-kwn: the
 * preview mounts their async blocks then, rather than all of them in the task that ends the render). Throws
 * {@link MissingBlockError} synchronously, before building or changing anything.
 */
export function startPatch(
  root: Element,
  mounted: readonly MountedBlock[],
  next: readonly Block[],
  policy: ContentPolicy,
  slicing: PatchSlicing | undefined,
  beforeApply?: () => void,
  onInsert?: (nodes: readonly Node[]) => void,
): PatchTask {
  const progress: Progress = { mounted: [], flush: () => undefined, onInsert };
  const progressive = mounted.length === 0;
  const steps = patchSteps(root, mounted, next, policy, progress, beforeApply);
  let result: PatchResult | undefined;
  /** `builtMs`: slice time since the last insertion (FLUSH_BUILD_MS). */
  const state = { cancelled: false, flushed: false, builtMs: 0 };

  /** Runs one slice; true when the patch is finished. */
  const slice = (): boolean => {
    const start = slicing?.now() ?? 0;
    let blocks = 0;
    for (;;) {
      const step = steps.next();
      if (step.done === true) {
        result = step.value;
        return true;
      }

      blocks++;
      if (slicing === undefined || blocks < MIN_SLICE_BLOCKS) continue;
      const now = slicing.now();
      if (now - start < slicing.budgetMs) continue;
      state.builtMs += now - start;
      if (!state.flushed || state.builtMs >= FLUSH_BUILD_MS) {
        // The first slice's blocks show at once; later ones in batches of FLUSH_BUILD_MS of building.
        progress.flush();
        state.flushed = true;
        state.builtMs = 0;
      }

      return false;
    }
  };

  const cancel = (): MountedBlock[] => {
    if (result !== undefined) return result.mounted;
    if (!state.cancelled) {
      state.cancelled = true;
      steps.return({ mounted: [], stats: { created: 0, reused: 0, cloned: 0, removed: 0, shifted: 0 } });
    }

    return progressive ? [...progress.mounted] : [...mounted];
  };

  if (slice() || slicing === undefined) return { result, done: Promise.resolve(result), progressive, cancel };
  const yieldToHost = slicing.yieldToHost;
  const done = (async (): Promise<PatchResult | undefined> => {
    for (;;) {
      await yieldToHost();
      if (state.cancelled) return undefined;
      if (slice()) return result;
    }
  })();
  return { result: undefined, done, progressive, cancel };
}

let channel: { port: MessagePort; waiting: (() => void)[] } | undefined;

/**
 * Yields to the page's event loop with a task of ordinary priority: `scheduler.postTask` (`user-visible`, Chromium 94
 * and later), else a `MessageChannel` message, which, unlike `setTimeout`, is not clamped to 4 ms after nesting.
 * Input is served before either. Not `scheduler.yield()`: its continuations outrank every ordinary task, so the host's
 * messages (and any other task of the page) waited for the whole patch; measured in Edge, a task queued from outside
 * waited 1.4 s during a 1.5 MiB first render, against under 100 ms with `postTask` (ADR 0807).
 */
export function yieldToHost(): Promise<void> {
  const scheduler = (globalThis as { scheduler?: { postTask?: (fn: () => void, options?: { priority?: string }) => Promise<void> } }).scheduler;
  if (typeof scheduler?.postTask === 'function') return scheduler.postTask(() => undefined, { priority: 'user-visible' });
  if (channel === undefined) {
    const pair = new MessageChannel();
    const state = { port: pair.port2, waiting: [] as (() => void)[] };
    pair.port1.onmessage = (): void => {
      state.waiting.shift()?.();
    };
    channel = state;
  }

  const state = channel;
  return new Promise((resolve) => {
    state.waiting.push(resolve);
    state.port.postMessage(null);
  });
}

/** What a progressive patch (into an empty preview) has put into the page so far. */
interface Progress {
  /** The blocks in the page, in order. */
  readonly mounted: MountedBlock[];
  /** Inserts the blocks built since the last flush (a no-op for a patch of a non-empty preview). */
  flush: () => void;
  /** Called after `flush` inserted blocks, with their nodes in order. */
  readonly onInsert?: ((nodes: readonly Node[]) => void) | undefined;
}

/**
 * The patch as steps: each `yield` follows one built block, a point where the patch may pause because the DOM is
 * consistent there (`progress.mounted` is exactly what a progressive patch inserted so far).
 */
function* patchSteps(
  root: Element,
  mounted: readonly MountedBlock[],
  next: readonly Block[],
  policy: ContentPolicy,
  progress: Progress,
  beforeApply?: () => void,
): Generator<void, PatchResult, void> {
  const doc = root.ownerDocument;
  const stats: PatchStats = { created: 0, reused: 0, cloned: 0, removed: 0, shifted: 0 };

  const anyByKey = new Map<string, MountedBlock>();
  for (const block of mounted) if (!anyByKey.has(block.key)) anyByKey.set(block.key, block);
  // Every block is reused, built or cloned from a block with its key: refuse before building or touching anything.
  for (const block of next) if (block.node === undefined && !anyByKey.has(block.key)) throw new MissingBlockError(block.key);

  if (mounted.length === 0) {
    // Nothing to keep (a first render): blocks go into the page in build order, top first, in batches (`flush`).
    beforeApply?.();
    const before = root.firstChild;
    const fragment = doc.createDocumentFragment();
    let batch: MountedBlock[] = [];
    progress.flush = (): void => {
      if (batch.length === 0) return;
      root.insertBefore(fragment, before);
      for (const block of batch) progress.mounted.push(block);
      const inserted = batch;
      batch = [];
      progress.onInsert?.(inserted.map((b) => b.node));
    };
    for (const block of next) {
      if (block.node === undefined) continue; // unreachable: refused above
      const built: MountedBlock = { key: block.key, node: buildNode(doc, block.node, policy), line: block.line, offset: block.offset };
      fragment.appendChild(built.node);
      batch.push(built);
      stats.created++;
      yield;
    }

    progress.flush();
    return { mounted: progress.mounted, stats };
  }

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

  // Resolve every new middle block first, building outside the page (a sliced patch pauses after each build); the DOM
  // changes only after the last one. Copies are made then too, so they copy the source as it is when inserted.
  const resolved: MountedBlock[] = [];
  const copies: { index: number; source: MountedBlock }[] = [];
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
      yield;
    } else {
      const source = anyByKey.get(block.key);
      if (source === undefined) throw new MissingBlockError(block.key); // unreachable: refused above
      copies.push({ index: resolved.length, source });
      resolved.push(source); // replaced by its copy below
      stats.cloned++;
    }
  }

  beforeApply?.();
  for (const { index, source } of copies) resolved[index] = { key: source.key, node: source.node.cloneNode(true), line: source.line, offset: source.offset };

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
