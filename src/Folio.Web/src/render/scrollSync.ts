/**
 * Bidirectional scroll sync between the editor and the preview in Split mode (folio-7aq.14,
 * ADR 0217). The editor's top visible (fractional) source line is mapped onto the preview through
 * the scroll map, and the other way round. DOM- and Monaco-free: both sides are small surfaces, so
 * the rules are unit tested with fakes.
 *
 * Loop suppression: every programmatic scroll is remembered with its resulting position for a short
 * window; the scroll event it causes is recognised by that position and ignored, so a sync never
 * triggers a sync back. A user scroll during the window lands elsewhere and is handled normally.
 * The DOM reports a programmatic scroll later, Monaco while it is being made: an event that arrives
 * before the position is known is ignored as well.
 */

export type Side = 'editor' | 'preview';

export interface ScrollSurface {
  scrollTop(): number;
  maxScrollTop(): number;
  /** Scrolls (clamped by the surface) and returns the position actually reached. */
  setScrollTop(top: number): number;
  /** Fractional source line at the top of the viewport for scroll position `top`. */
  lineAt(top: number): number;
  /** Scroll position that puts fractional source line `line` at the top of the viewport. */
  topForLine(line: number): number;
}

export interface ScrollSyncOptions {
  now?: () => number;
  /** Runs `fn` before the next paint (requestAnimationFrame); coalesces bursts of scroll events. */
  schedule?: (fn: () => void) => void;
  /** How long a programmatic scroll's echo is expected. */
  echoWindowMs?: number;
}

interface Expectation {
  top: number;
  until: number;
}

/** Positions within this many pixels of the scroll end count as "at the end". */
const END_SLACK = 1;

export class ScrollSync {
  readonly #editor: ScrollSurface;
  readonly #preview: ScrollSurface;
  readonly #now: () => number;
  readonly #schedule: (fn: () => void) => void;
  readonly #echoWindowMs: number;
  readonly #expect = new Map<Side, Expectation>();
  /** The side whose position is being set right now. */
  #setting: Side | undefined;
  #enabled = false;
  #pending: Side | undefined;
  #lastSource: Side = 'editor';

  constructor(editor: ScrollSurface, preview: ScrollSurface, options: ScrollSyncOptions = {}) {
    this.#editor = editor;
    this.#preview = preview;
    this.#now = options.now ?? ((): number => performance.now());
    this.#schedule = options.schedule ?? ((fn): void => void requestAnimationFrame(fn));
    this.#echoWindowMs = options.echoWindowMs ?? 150;
  }

  /** Sync runs only while enabled (Split mode with a rendered preview). */
  get enabled(): boolean {
    return this.#enabled;
  }

  set enabled(value: boolean) {
    this.#enabled = value;
    if (!value) this.#pending = undefined;
  }

  /** The side the user scrolled last; the other side follows it after a re-render. */
  get lastSource(): Side {
    return this.#lastSource;
  }

  /** Call from the side's scroll event. */
  scrolled(side: Side): void {
    if (this.#setting === side) return; // Monaco reports the move while it is still being made (folio-w6kt)
    const surface = side === 'editor' ? this.#editor : this.#preview;
    if (this.#isEcho(side, surface.scrollTop())) return;
    this.#lastSource = side;
    if (!this.#enabled) return;
    const first = this.#pending === undefined;
    this.#pending = side;
    if (first) {
      this.#schedule(() => {
        const source = this.#pending;
        this.#pending = undefined;
        if (source !== undefined && this.#enabled) this.sync(source);
      });
    }
  }

  /** Moves the other side to match `from` now (also used after a re-render). */
  sync(from: Side): void {
    const source = from === 'editor' ? this.#editor : this.#preview;
    const target = from === 'editor' ? this.#preview : this.#editor;
    const top = source.scrollTop();
    const max = source.maxScrollTop();
    let next: number;
    if (max > 0 && top >= max - END_SLACK) next = target.maxScrollTop();
    else if (top <= 0) next = 0;
    else next = target.topForLine(source.lineAt(top));
    this.setProgrammatic(from === 'editor' ? 'preview' : 'editor', next);
  }

  /** Scrolls `side` without the resulting scroll event counting as a user scroll. */
  setProgrammatic(side: Side, top: number): void {
    const surface = side === 'editor' ? this.#editor : this.#preview;
    if (!Number.isFinite(top)) return;
    const before = surface.scrollTop();
    const outer = this.#setting;
    this.#setting = side;
    let reached: number;
    try {
      reached = surface.setScrollTop(Math.max(0, top));
    } finally {
      this.#setting = outer;
    }

    if (Math.abs(reached - before) < 0.5) return; // no movement, no event to expect
    this.#expect.set(side, { top: reached, until: this.#now() + this.#echoWindowMs });
  }

  #isEcho(side: Side, top: number): boolean {
    const e = this.#expect.get(side);
    if (e === undefined) return false;
    if (this.#now() > e.until) {
      this.#expect.delete(side);
      return false;
    }

    if (Math.abs(top - e.top) <= 1) return true;
    this.#expect.delete(side); // the user moved it meanwhile
    return false;
  }
}
