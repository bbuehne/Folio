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
 * renderer that throws, rejects or works longer than `timeoutMs` turns its block into an inline error
 * box and counts as an error. A renderer that draws one block at a time says so through the block's clock
 * (`blockTurn.ts`, ADR 0864): the time a block waits for others is not its work, and has its own, much longer
 * limit (`waitMs`), so every block ends within `waitMs + timeoutMs`. A block that left the document is
 * cancelled at the next run: its signal is aborted, so it leaves the renderer's queue, and nobody waits for it.
 *
 * A block whose drawing depends on more than its own source (a chart that reads a data file, under the document's content
 * policy: {@link PageBlockRenderer.dataUse}) can be drawn again with {@link AsyncBlockHost.redraw} (ADR 0310 addendum). The old
 * drawing stays until the new one is ready, also while a failed draw is tried again.
 *
 * `run` returns the result synchronously when nothing is pending (so a document without async work completes
 * exactly as before), else a promise that settles when every block under `root` has settled, those of earlier
 * runs too. `pending` and {@link whenSettled} expose the same state to anyone else (folio-7aq.18's
 * render-complete signal, tests). `LivePreview` keeps the preview `pending` and holds `render.completed` back
 * until the run settles, and adds the run's errors to `blockErrors`.
 */
import { BLOCK_ATTRIBUTE } from './blockPolicy';
import type { BlockClock } from './blockTurn';
import type { DataUse } from './chartData';

export const BLOCK_STATE_ATTRIBUTE = 'data-folio-block-state';

export interface PageBlockRenderer {
  /** The `data-folio-block` value this renderer handles. */
  readonly kind: string;
  /**
   * Called once for each newly mounted block element of this kind. Return nothing when done, or a
   * promise. A rejection (or a throw) makes the block an error box with the error's message. `signal` is aborted when
   * the block is no longer wanted: it left the document, or the host gave it up. `clock`: see {@link BlockClock}.
   *
   * A renderer with {@link dataUse} is called again for a block it drew before (or whose last draw failed). It leaves what the
   * block shows alone until the new drawing is ready, and changes the block's content only inside `change`.
   */
  mount(el: HTMLElement, signal: AbortSignal, clock: BlockClock, change: ContentChange): void | Promise<void>;
  /**
   * What the block's last draw (or the running one, so far) read besides its source; undefined for nothing. Only a renderer
   * with this can have blocks drawn again by {@link AsyncBlockHost.redraw}.
   */
  dataUse?(el: Element): DataUse | undefined;
  /** Called before the error box replaces the block's content: what a later draw needs must survive that. */
  beforeError?(el: HTMLElement): void;
  /** True when an error box, the page's own or a copy of one, still holds what a new draw needs. */
  canRetry?(el: Element): boolean;
  /**
   * True when the output bakes in the theme's colours: {@link AsyncBlockHost.rerenderThemed} then calls `mount`
   * again on the kind's finished blocks after a theme change (ADR 0293). `mount` must cope with a block it drew.
   */
  readonly themed?: boolean;
}

/** Runs `draw`, which changes what a shown block shows; the preview keeps the reader's place around it. */
export type ContentChange = (draw: () => void) => void;

const atOnce: ContentChange = (draw) => {
  draw();
};

/** The waits before another try after a failed draw, for one block. Empty: a failure shows at once. */
export type Patience = readonly number[];

export interface BlockRunResult {
  /** Blocks this run mounted. */
  readonly blocks: number;
  /** Blocks that ended as an error: of this run, or of an earlier one that this run waited for. */
  readonly errors: number;
}

export interface AsyncBlockHostOptions {
  readonly renderers: readonly PageBlockRenderer[];
  /** A block that works longer than this is an error (default 10 s). Waiting for other blocks does not count. */
  readonly timeoutMs?: number;
  /** A block whose turn has not come this long after it was mounted is an error (default 5 min). */
  readonly waitMs?: number;
}

export const DEFAULT_BLOCK_TIMEOUT_MS = 10_000;
export const DEFAULT_BLOCK_WAIT_MS = 5 * 60_000;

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

/** The block is drawn again after an error: it is no error box any more. */
function clearBlockError(el: HTMLElement): void {
  el.classList.remove('folio-block-error');
  el.removeAttribute('data-folio-error');
  el.removeAttribute(PAGE_ERROR_ATTRIBUTE);
}

/** Marks an error box the page made (not the worker), so a copy of it (patch.ts clones duplicates) is counted too. */
export const PAGE_ERROR_ATTRIBUTE = 'data-folio-page-error';

/** A block ran out of time. Another try would take as long. */
class BlockLimitError extends Error {}

/** The two limits of one block. It counts as working from the start, until its renderer says that it waits. */
class BlockTimer implements BlockClock {
  readonly #kind: string;
  readonly #workMs: number;
  readonly #waitMs: number;
  readonly #expired: (error: Error) => void;
  #timer: ReturnType<typeof setTimeout> | undefined;
  #state: 'new' | 'waiting' | 'started' | 'stopped' = 'new';

  constructor(kind: string, workMs: number, waitMs: number, expired: (error: Error) => void) {
    this.#kind = kind;
    this.#workMs = workMs;
    this.#waitMs = waitMs;
    this.#expired = expired;
    this.#work();
  }

  queued(): void {
    if (this.#state !== 'new') return;
    this.#state = 'waiting';
    this.#arm(this.#waitMs, `The ${this.#kind} block was not drawn: the blocks before it took too long.`);
  }

  started(): void {
    if (this.#state !== 'waiting') return; // else the work limit runs since the mount, or the block has ended
    this.#state = 'started';
    this.#work();
  }

  stop(): void {
    this.#state = 'stopped';
    clearTimeout(this.#timer);
  }

  #work(): void {
    this.#arm(this.#workMs, `The ${this.#kind} block did not finish rendering within ${String(this.#workMs / 1000)} s.`);
  }

  #arm(ms: number, text: string): void {
    clearTimeout(this.#timer);
    this.#timer = setTimeout(() => {
      this.#expired(new BlockLimitError(text));
    }, ms);
  }
}

/** A block whose renderer has not settled. */
interface ActiveBlock {
  /** Resolves true when the block ended as an error. */
  readonly ended: Promise<boolean>;
  /** Ends it at once, not as an error: its result is not wanted any more. */
  readonly cancel: () => void;
  /** What it draws from changed: it is drawn once more when the running draw ends, or now if it waits for another try. */
  readonly again: (patience: Patience, change: ContentChange) => void;
}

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
   * away: folio-as6). Nothing waits for them.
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
  readonly #waitMs: number;
  readonly #active = new Map<HTMLElement, ActiveBlock>();
  /** Elements this host mounted, so a cloned element (same attributes, not mounted) is mounted too. */
  readonly #mounted = new WeakSet<Element>();
  /** The blocks {@link mountWithin} mounted since the last {@link run}, which counts them. */
  #carry: BlockRun | undefined;
  #waiters: (() => void)[] = [];

  constructor(options: AsyncBlockHostOptions) {
    for (const r of options.renderers) this.#renderers.set(r.kind, r);
    this.#timeoutMs = options.timeoutMs ?? DEFAULT_BLOCK_TIMEOUT_MS;
    this.#waitMs = options.waitMs ?? DEFAULT_BLOCK_WAIT_MS;
  }

  /** Blocks whose page renderer has not settled yet (all runs). */
  get pending(): number {
    return this.#active.size;
  }

  /** Resolves when no block is pending (at once when none is). */
  whenSettled(): Promise<void> {
    if (this.#active.size === 0) return Promise.resolve();
    return new Promise((resolve) => this.#waiters.push(resolve));
  }

  /** Abandons pending blocks (the content was cleared): their results are ignored. */
  reset(): void {
    this.#carry = undefined;
    for (const block of [...this.#active.values()]) block.cancel();
  }

  /**
   * Mounts every block under `root` not mounted before. Synchronous result when nothing is left
   * pending, else a promise of it. The result also counts the blocks {@link mountWithin} mounted since the last run
   * (or reset), and waits for the blocks of earlier runs that are still pending: a small edit must not report the document
   * complete while its diagrams are being drawn. Pending blocks no longer under `root` are cancelled.
   */
  run(root: Element): BlockRunResult | Promise<BlockRunResult> {
    const run = this.#carry ?? new BlockRun();
    this.#carry = undefined;
    run.prune(root);
    for (const el of root.querySelectorAll<HTMLElement>(`[${BLOCK_ATTRIBUTE}]`)) this.#mountNew(run, el);
    // After the new blocks joined their queues: a block rebuilt with the same source then keeps the place of its old copy.
    for (const [el, block] of [...this.#active]) {
      if (root.contains(el)) run.wait(el, block.ended);
      else block.cancel();
    }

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
    for (const node of nodes) {
      if (!(node instanceof Element)) continue;
      if (node.hasAttribute(BLOCK_ATTRIBUTE)) this.#mountNew(run, node as HTMLElement);
      for (const el of node.querySelectorAll<HTMLElement>(`[${BLOCK_ATTRIBUTE}]`)) this.#mountNew(run, el);
    }
  }

  #mountNew(run: BlockRun, el: HTMLElement): void {
    if (this.#mounted.has(el)) return;
    this.#mounted.add(el);
    const kind = el.getAttribute(BLOCK_ATTRIBUTE) ?? '';
    const renderer = this.#renderers.get(kind);
    if (renderer === undefined) return; // rendered completely by the worker
    if (el.getAttribute('data-folio-error') === 'true' && !(el.hasAttribute(PAGE_ERROR_ATTRIBUTE) && renderer.canRetry?.(el) === true)) {
      // The worker's error box (counted by the worker), or a copy of a page error box (patch.ts clones
      // duplicates): only the latter is counted here.
      run.add(el, el.hasAttribute(PAGE_ERROR_ATTRIBUTE));
      el.setAttribute(BLOCK_STATE_ATTRIBUTE, 'error');
      return;
    }

    this.#mountOne(run, el, kind, renderer);
  }

  /**
   * Draws the finished blocks of the themed kinds under `root` again (ADR 0293): called after the app theme or the
   * preview's colours changed, for renderers that bake colours into their output (Mermaid). Blocks still pending
   * or in error are left alone. Same result contract as {@link run}.
   */
  rerenderThemed(root: Element): BlockRunResult | Promise<BlockRunResult> {
    const run = new BlockRun();
    for (const el of root.querySelectorAll<HTMLElement>(`[${BLOCK_ATTRIBUTE}]`)) {
      const kind = el.getAttribute(BLOCK_ATTRIBUTE) ?? '';
      const renderer = this.#renderers.get(kind);
      if (renderer?.themed !== true || el.getAttribute(BLOCK_STATE_ATTRIBUTE) !== 'done') continue;
      this.#mounted.add(el);
      this.#mountOne(run, el, kind, renderer);
    }

    return run.result();
  }

  /**
   * Draws the blocks under `root` again for which `wanted` answers, from what they read (ADR 0310 addendum); the others are not
   * touched. The answer is how long to be patient: a failed draw is tried again after each of its waits before the block
   * becomes an error box, and until then it shows what it did. `change` runs every change of a block's content.
   *
   * A block still being drawn is not started twice: it is drawn once more after that, however often this is called. Blocks not
   * mounted yet are left to {@link run}, which draws them from what is true then. Same result contract as {@link run}.
   */
  redraw(root: Element, wanted: (use: DataUse) => Patience | undefined, change: ContentChange = atOnce): BlockRunResult | Promise<BlockRunResult> {
    const run = new BlockRun();
    for (const el of root.querySelectorAll<HTMLElement>(`[${BLOCK_ATTRIBUTE}]`)) {
      if (!this.#mounted.has(el)) continue;
      const kind = el.getAttribute(BLOCK_ATTRIBUTE) ?? '';
      const renderer = this.#renderers.get(kind);
      const use = renderer?.dataUse?.(el);
      const patience = use === undefined ? undefined : wanted(use);
      if (renderer === undefined || patience === undefined) continue;
      const active = this.#active.get(el);
      if (active === undefined) this.#mountOne(run, el, kind, renderer, patience, change);
      else {
        active.again(patience, change);
        run.add(el);
        run.wait(el, active.ended);
      }
    }

    return run.result();
  }

  /** What the drawn blocks under `root` read, for each block that read anything. */
  dataUses(root: Element): DataUse[] {
    const uses: DataUse[] = [];
    for (const el of root.querySelectorAll(`[${BLOCK_ATTRIBUTE}]`)) {
      const use = this.#renderers.get(el.getAttribute(BLOCK_ATTRIBUTE) ?? '')?.dataUse?.(el);
      if (use !== undefined) uses.push(use);
    }

    return uses;
  }

  #fail(el: HTMLElement, kind: string, renderer: PageBlockRenderer, e: unknown, change: ContentChange): void {
    renderer.beforeError?.(el);
    change(() => {
      showBlockError(el, kind, message(e));
    });
    el.setAttribute(BLOCK_STATE_ATTRIBUTE, 'error');
  }

  /** One draw of a block. Rejects when it failed or ran out of time; resolves when it is done or the block is cancelled. */
  #draw(el: HTMLElement, kind: string, renderer: PageBlockRenderer, block: AbortSignal, change: ContentChange): void | Promise<void> {
    const controller = new AbortController();
    const { signal } = controller;
    let expired: (error: Error) => void = () => undefined;
    // Ends the wait for the renderer: rejected when a limit is reached, resolved when the block is cancelled.
    const gaveUp = new Promise<void>((resolve, reject) => {
      expired = reject;
      signal.addEventListener('abort', () => {
        resolve();
      }, { once: true });
    });
    const stop = (): void => {
      controller.abort();
    };
    block.addEventListener('abort', stop, { once: true });
    const timer = new BlockTimer(kind, this.#timeoutMs, this.#waitMs, expired);
    const ended = (): void => {
      timer.stop();
      block.removeEventListener('abort', stop);
    };
    let result: void | Promise<void>;
    try {
      result = renderer.mount(el, signal, timer, change);
    } catch (e) {
      ended();
      throw e;
    }

    if (result === undefined) {
      ended();
      return;
    }

    return Promise.race([result, gaveUp]).then(ended, (e: unknown) => {
      ended();
      controller.abort(); // after a timeout: the renderer can drop the block's place, and draws nothing over the box
      throw e;
    });
  }

  #mountOne(run: BlockRun, el: HTMLElement, kind: string, renderer: PageBlockRenderer, patience: Patience = [], change: ContentChange = atOnce): void {
    const controller = new AbortController();
    const { signal } = controller;
    const cancelled = (): boolean => signal.aborted;
    let drawing: void | Promise<void>;
    try {
      drawing = this.#draw(el, kind, renderer, signal, change);
    } catch (e) {
      this.#fail(el, kind, renderer, e, change);
      run.add(el, true);
      return;
    }

    run.add(el);
    if (drawing === undefined) {
      el.setAttribute(BLOCK_STATE_ATTRIBUTE, 'done');
      return;
    }

    el.setAttribute(BLOCK_STATE_ATTRIBUTE, 'pending');
    /** Asked for while a draw runs or a try is waited for. */
    let next: { readonly patience: Patience; readonly change: ContentChange } | undefined;
    let wake: () => void = () => undefined;
    const untilTry = (ms: number): Promise<void> =>
      new Promise((resolve) => {
        const timer = setTimeout(resolve, ms);
        wake = () => {
          clearTimeout(timer);
          resolve();
        };
      });

    const draws = async (first: Promise<void>): Promise<boolean> => {
      let current: void | Promise<void> = first;
      let tries = 0;
      for (;;) {
        let failure: { readonly error: unknown } | undefined;
        try {
          await current;
        } catch (error) {
          failure = { error };
        }

        if (cancelled()) return false;
        if (next === undefined && failure !== undefined) {
          const wait = failure.error instanceof BlockLimitError ? undefined : patience[tries++];
          if (wait === undefined) {
            this.#fail(el, kind, renderer, failure.error, change);
            return true;
          }

          await untilTry(wait);
          if (cancelled()) return false;
        } else if (next === undefined) {
          if (el.classList.contains('folio-block-error')) {
            change(() => {
              clearBlockError(el);
            });
          }

          el.setAttribute(BLOCK_STATE_ATTRIBUTE, 'done');
          return false;
        }

        if (next !== undefined) {
          ({ patience, change } = next);
          next = undefined;
        }

        try {
          current = this.#draw(el, kind, renderer, signal, change);
        } catch (error) {
          current = Promise.reject(error instanceof Error ? error : new Error(String(error)));
        }
      }
    };

    const block: ActiveBlock = {
      ended: draws(drawing).finally(() => {
        this.#forget(el, block);
      }),
      cancel: () => {
        controller.abort();
        wake();
        this.#forget(el, block);
      },
      again: (p, c) => {
        next = { patience: p, change: c };
        wake();
      },
    };
    this.#active.set(el, block);
    run.wait(el, block.ended);
  }

  /** `block` ended. */
  #forget(el: HTMLElement, block: ActiveBlock): void {
    if (this.#active.get(el) !== block) return;
    this.#active.delete(el);
    if (this.#active.size > 0) return;
    const waiters = this.#waiters;
    this.#waiters = [];
    for (const w of waiters) w();
  }
}
