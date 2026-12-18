/**
 * The page side of async blocks (folio-7aq.6, folio-7aq.10; ADR 0260).
 *
 * The worker renders what it can (math, code) and marks each block's scope root with
 * `data-folio-block="<kind>"`. After every patch the preview calls {@link AsyncBlockHost.run}; for each
 * block element not seen before it runs the page renderer of its kind (`PageBlockRenderer.mount`):
 *
 * - math: waits until the KaTeX fonts the new formulas use have loaded (a screenshot or a
 *   render-complete wait must not see fallback glyphs);
 * - code: adds the toolbar (copy, line numbers), synchronously;
 * - Mermaid, Vega, maps (folio-7aq.7 to .9): render into the element here, from the source the worker
 *   left in it, with their own sanitizing (their ADRs).
 *
 * Each block's state is on the element as `data-folio-block-state` (`pending`, `done`, `error`). A
 * renderer that throws, rejects or takes longer than `timeoutMs` turns its block into an inline error
 * box and counts as an error. `run` returns the result synchronously when nothing is pending (so a
 * document without async work completes exactly as before), else a promise that settles when every
 * block of that run has settled. `pending` and {@link whenSettled} expose the same state to anyone else
 * (folio-7aq.18's render-complete signal, tests). `LivePreview` keeps the preview `pending` and holds
 * `render.completed` back until the run settles, and adds the run's errors to `blockErrors`.
 */
import { BLOCK_ATTRIBUTE } from './blockPolicy';

export const BLOCK_STATE_ATTRIBUTE = 'data-folio-block-state';

export interface PageBlockRenderer {
  /** The `data-folio-block` value this renderer handles. */
  readonly kind: string;
  /**
   * Called once for each newly mounted block element of this kind. Return nothing when done, or a
   * promise. A rejection (or a throw) makes the block an error box with the error's message.
   */
  mount(el: HTMLElement, signal: AbortSignal): void | Promise<void>;
  /**
   * True when the output bakes in the theme's colours: {@link AsyncBlockHost.rerenderThemed} then calls `mount`
   * again on the kind's finished blocks after a theme change (ADR 0293). `mount` must cope with a block it drew.
   */
  readonly themed?: boolean;
}

export interface BlockRunResult {
  /** Blocks this run mounted. */
  readonly blocks: number;
  /** Blocks of this run that ended as an error. */
  readonly errors: number;
}

export interface AsyncBlockHostOptions {
  readonly renderers: readonly PageBlockRenderer[];
  /** A block still pending after this long is an error (default 10 s). */
  readonly timeoutMs?: number;
}

export const DEFAULT_BLOCK_TIMEOUT_MS = 10_000;

function message(e: unknown): string {
  return e instanceof Error ? e.message : String(e);
}

/** Replaces `el`'s content with Folio's inline error box (app-built DOM, text only). */
export function showBlockError(el: HTMLElement, kind: string, text: string): void {
  const doc = el.ownerDocument;
  const title = doc.createElement('span');
  title.className = 'folio-block-error-title';
  title.textContent = `${kind[0]?.toUpperCase() ?? ''}${kind.slice(1)} error`;
  el.replaceChildren(title, doc.createTextNode(` ${text}`));
  el.classList.add('folio-block-error');
  el.setAttribute('data-folio-error', 'true');
  el.setAttribute(PAGE_ERROR_ATTRIBUTE, 'true');
}

/** Marks an error box the page made (not the worker), so a copy of it (patch.ts clones duplicates) is counted too. */
export const PAGE_ERROR_ATTRIBUTE = 'data-folio-page-error';

/** The blocks of one {@link AsyncBlockHost.run} or re-render. */
class BlockRun {
  /** Every block counted, so {@link prune} can drop the ones that left the document. */
  readonly #els: HTMLElement[] = [];
  readonly #errorEls = new Set<HTMLElement>();
  readonly #waits = new Map<HTMLElement, Promise<boolean>>();

  /** Counts `el`; `error` when it ended as an error synchronously. */
  add(el: HTMLElement, error = false): void {
    this.#els.push(el);
    if (error) this.#errorEls.add(el);
  }

  wait(el: HTMLElement, tracked: Promise<boolean>): void {
    this.#waits.set(el, tracked);
  }

  /**
   * Forgets the blocks no longer inside `root` (a cancelled progressive render mounted them, then its content went
   * away: folio-as6). Their pending work still runs out on its own; nothing waits for it.
   */
  prune(root: Element): void {
    for (const el of this.#els) {
      if (root.contains(el)) continue;
      this.#errorEls.delete(el);
      this.#waits.delete(el);
    }
    const kept = this.#els.filter((el) => root.contains(el));
    this.#els.length = 0;
    this.#els.push(...kept);
  }

  result(): BlockRunResult | Promise<BlockRunResult> {
    const blocks = this.#els.length;
    const errors = this.#errorEls.size;
    if (this.#waits.size === 0) return { blocks, errors };
    return Promise.all(this.#waits.values()).then((failed) => ({ blocks, errors: errors + failed.filter((f) => f).length }));
  }
}

export class AsyncBlockHost {
  readonly #renderers = new Map<string, PageBlockRenderer>();
  readonly #timeoutMs: number;
  readonly #pending = new Set<Promise<unknown>>();
  /** Elements this host mounted, so a cloned element (same attributes, not mounted) is mounted too. */
  readonly #mounted = new WeakSet<Element>();
  #controller = new AbortController();
  /** The blocks {@link mountWithin} mounted since the last {@link run}, which counts them. */
  #carry: BlockRun | undefined;
  #waiters: (() => void)[] = [];

  constructor(options: AsyncBlockHostOptions) {
    for (const r of options.renderers) this.#renderers.set(r.kind, r);
    this.#timeoutMs = options.timeoutMs ?? DEFAULT_BLOCK_TIMEOUT_MS;
  }

  /** Blocks whose page renderer has not settled yet (all runs). */
  get pending(): number {
    return this.#pending.size;
  }

  /** Resolves when no block is pending (at once when none is). */
  whenSettled(): Promise<void> {
    if (this.#pending.size === 0) return Promise.resolve();
    return new Promise((resolve) => this.#waiters.push(resolve));
  }

  /** Abandons pending blocks (the content was cleared): their results are ignored. */
  reset(): void {
    this.#carry = undefined;
    this.#controller.abort();
    this.#controller = new AbortController();
  }

  /**
   * Mounts every block under `root` not mounted before. Synchronous result when nothing is left
   * pending, else a promise of it. The result also counts the blocks {@link mountWithin} mounted since the last run
   * (or reset).
   */
  run(root: Element): BlockRunResult | Promise<BlockRunResult> {
    const run = this.#carry ?? new BlockRun();
    this.#carry = undefined;
    run.prune(root);
    const signal = this.#controller.signal;
    for (const el of root.querySelectorAll<HTMLElement>(`[${BLOCK_ATTRIBUTE}]`)) this.#mountNew(run, el, signal);
    return run.result();
  }

  /**
   * Mounts the blocks not mounted before in `nodes` (each node and its descendants) now, ahead of the next
   * {@link run}, whose result counts them (folio-kwn). A progressive first render (ADR 0807) mounts each batch's blocks
   * as it inserts the batch, so the toolbars of every code block of a long document are not all built, styled and laid
   * out in the one task and frame that end the render.
   */
  mountWithin(nodes: Iterable<Node>): void {
    const run = (this.#carry ??= new BlockRun());
    const signal = this.#controller.signal;
    for (const node of nodes) {
      if (!(node instanceof Element)) continue;
      if (node.hasAttribute(BLOCK_ATTRIBUTE)) this.#mountNew(run, node as HTMLElement, signal);
      for (const el of node.querySelectorAll<HTMLElement>(`[${BLOCK_ATTRIBUTE}]`)) this.#mountNew(run, el, signal);
    }
  }

  #mountNew(run: BlockRun, el: HTMLElement, signal: AbortSignal): void {
    if (this.#mounted.has(el)) return;
    this.#mounted.add(el);
    const kind = el.getAttribute(BLOCK_ATTRIBUTE) ?? '';
    const renderer = this.#renderers.get(kind);
    if (renderer === undefined) return; // rendered completely by the worker
    if (el.getAttribute('data-folio-error') === 'true') {
      // The worker's error box (counted by the worker), or a copy of a page error box (patch.ts clones
      // duplicates): only the latter is counted here.
      run.add(el, el.hasAttribute(PAGE_ERROR_ATTRIBUTE));
      el.setAttribute(BLOCK_STATE_ATTRIBUTE, 'error');
      return;
    }

    this.#mountOne(run, el, kind, renderer, signal);
  }

  /**
   * Draws the finished blocks of the themed kinds under `root` again (ADR 0293): called after the app theme or the
   * preview's colours changed, for renderers that bake colours into their output (Mermaid). Blocks still pending
   * or in error are left alone. Same result contract as {@link run}.
   */
  rerenderThemed(root: Element): BlockRunResult | Promise<BlockRunResult> {
    const run = new BlockRun();
    const signal = this.#controller.signal;
    for (const el of root.querySelectorAll<HTMLElement>(`[${BLOCK_ATTRIBUTE}]`)) {
      const kind = el.getAttribute(BLOCK_ATTRIBUTE) ?? '';
      const renderer = this.#renderers.get(kind);
      if (renderer?.themed !== true || el.getAttribute(BLOCK_STATE_ATTRIBUTE) !== 'done') continue;
      this.#mounted.add(el);
      this.#mountOne(run, el, kind, renderer, signal);
    }

    return run.result();
  }

  #mountOne(run: BlockRun, el: HTMLElement, kind: string, renderer: PageBlockRenderer, signal: AbortSignal): void {
    let result: void | Promise<void>;
    try {
      result = renderer.mount(el, signal);
    } catch (e) {
      showBlockError(el, kind, message(e));
      el.setAttribute(BLOCK_STATE_ATTRIBUTE, 'error');
      run.add(el, true);
      return;
    }

    run.add(el);
    if (result === undefined) {
      el.setAttribute(BLOCK_STATE_ATTRIBUTE, 'done');
      return;
    }

    el.setAttribute(BLOCK_STATE_ATTRIBUTE, 'pending');
    run.wait(el, this.#track(el, kind, result, signal));
  }

  /** Resolves true when the block ended as an error. */
  #track(el: HTMLElement, kind: string, work: Promise<void>, signal: AbortSignal): Promise<boolean> {
    let timer: ReturnType<typeof setTimeout> | undefined;
    const timeout = new Promise<never>((_, reject) => {
      timer = setTimeout(() => {
        reject(new Error(`The ${kind} block did not finish rendering within ${String(this.#timeoutMs / 1000)} s.`));
      }, this.#timeoutMs);
    });
    const settled = Promise.race([work, timeout]).then(
      () => {
        if (!signal.aborted) el.setAttribute(BLOCK_STATE_ATTRIBUTE, 'done');
        return false;
      },
      (e: unknown) => {
        if (signal.aborted) return false;
        showBlockError(el, kind, message(e));
        el.setAttribute(BLOCK_STATE_ATTRIBUTE, 'error');
        return true;
      },
    );
    const tracked = settled.finally(() => {
      clearTimeout(timer);
      this.#pending.delete(tracked);
      if (this.#pending.size === 0) {
        const waiters = this.#waiters;
        this.#waiters = [];
        for (const w of waiters) w();
      }
    });
    this.#pending.add(tracked);
    return tracked;
  }
}
