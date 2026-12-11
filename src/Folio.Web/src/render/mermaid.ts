/**
 * Mermaid diagrams in the preview (folio-7aq.7; ADR 0290 to 0295): the page renderer of the `mermaid` async-block
 * kind.
 *
 * Mermaid lays text out with the DOM (`getBBox`, `getComputedTextLength`), so it runs on the page, not in the render
 * worker (ADR 0290). The worker leaves `div.folio-mermaid[data-folio-block=mermaid] > pre.folio-mermaid-source >
 * code`; for each such block {@link MermaidBlocks} (through `AsyncBlockHost`):
 *
 * 1. loads Mermaid on first use (its own chunks, `import('mermaid')`; documents without a diagram never load it);
 * 2. prepares the source (`prepareMermaidSource`: directives and front matter `config` out, the allowed part of
 *    the document's configuration kept) and initializes Mermaid with Folio's fixed site configuration and the
 *    palette read from the preview's `--folio-md-*` variables;
 * 3. renders into an off-screen work element (Mermaid's temporary DOM never enters the preview), one diagram at a
 *    time (Mermaid's configuration is global; a queue keeps renders from interleaving);
 * 4. turns the SVG string into DOM with the mermaid scope (`sanitizeMermaidSvg`), runs the scoped DOMPurify pass
 *    (`purifyScopeContent`), and only then adopts it into the page, next to the source (which CSS then hides).
 *
 * Results (and errors) are cached by palette and source, so a block rebuilt with the same text (an edit nearby,
 * a duplicate) costs a clone. A syntax error rejects with Mermaid's message: the host shows the inline error box
 * and counts it. A theme change re-renders finished diagrams (`themed: true`, ADR 0293).
 */
import './mermaid.css';
import type { PageBlockRenderer } from './asyncBlockHost';
import { type MermaidPalette, mermaidSiteConfig, normalizePalette, paletteKey, prepareMermaidSource } from './mermaidConfig';
import { MERMAID_ID_PREFIX } from './mermaidPolicy';
import { sanitizeMermaidSvg } from './mermaidSvg';
import { purifyScopeContent } from './purify';
import { themeAt } from './themeAt';

/** The part of Mermaid's API Folio uses. */
export interface MermaidApi {
  initialize(config: Record<string, unknown>): void;
  render(id: string, text: string, container?: Element): Promise<{ svg: string }>;
}

export interface MermaidBlocksOptions {
  /** Loads Mermaid (default: the bundled chunk). Tests pass their own. */
  readonly load?: () => Promise<MermaidApi>;
  /** Cached diagrams (default 100). */
  readonly cacheSize?: number;
}

type Cached = { readonly diagram: HTMLElement } | { readonly error: string };

const SOURCE_SELECTOR = ':scope > .folio-mermaid-source > code';
const DIAGRAM_SELECTOR = ':scope > .folio-mermaid-diagram';
const MAX_ERROR = 2000;

function messageOf(e: unknown): string {
  // Mermaid's parse errors are Error objects whose message holds the line and the expected tokens; some carry `str`.
  if (e !== null && typeof e === 'object' && 'str' in e && typeof e.str === 'string') return e.str;
  const text = e instanceof Error ? e.message : String(e);
  return text.length > MAX_ERROR ? `${text.slice(0, MAX_ERROR)}…` : text;
}

/**
 * The palette of the preview at `el` (its `--folio-md-*` values, including a user stylesheet's overrides) and the theme in
 * force there (`themeAt`: the page's, or an export stage's own, ADR 0614).
 */
export function paletteAt(el: Element): MermaidPalette {
  const doc = el.ownerDocument;
  const theme = themeAt(el);
  const style = doc.defaultView?.getComputedStyle(el);
  const v = (name: string): string => style?.getPropertyValue(`--folio-md-${name}`) ?? '';
  return normalizePalette(theme, {
    bg: v('bg'), fg: v('fg'), muted: v('muted'), border: v('border'), preBg: v('pre-bg'), stripe: v('stripe'), link: v('link'),
    note: v('note'), tip: v('tip'), important: v('important'), warning: v('warning'), caution: v('caution'), error: v('error'), font: v('font'),
  });
}

/** The width a diagram is laid out for: the block's, in 50 px steps (a default where nothing is laid out). */
function widthOf(el: HTMLElement): number {
  const w = el.clientWidth;
  return w > 0 ? Math.max(200, Math.round(w / 50) * 50) : 800;
}

/** A small LRU over a Map. */
class Lru<V> {
  readonly #map = new Map<string, V>();
  readonly max: number;

  constructor(max: number) {
    this.max = max;
  }

  get(key: string): V | undefined {
    const value = this.#map.get(key);
    if (value !== undefined) {
      this.#map.delete(key);
      this.#map.set(key, value);
    }

    return value;
  }

  delete(key: string): void {
    this.#map.delete(key);
  }

  set(key: string, value: V): void {
    this.#map.delete(key);
    this.#map.set(key, value);
    while (this.#map.size > this.max) {
      const oldest = this.#map.keys().next().value;
      if (oldest === undefined) break;
      this.#map.delete(oldest);
    }
  }

  get size(): number {
    return this.#map.size;
  }
}

export class MermaidBlocks {
  readonly #load: () => Promise<MermaidApi>;
  readonly #cache: Lru<Promise<Cached>>;
  #mermaid: Promise<MermaidApi> | undefined;
  #queue: Promise<unknown> = Promise.resolve();
  #counter = 0;
  #work: HTMLElement | undefined;
  #inert: Document | undefined;
  /** The newest mount of each block, so an older render finishing late never replaces a newer one. */
  readonly #generation = new WeakMap<Element, number>();
  /** Mermaid renders started (cache misses), for tests and diagnostics. */
  renders = 0;

  constructor(options: MermaidBlocksOptions = {}) {
    this.#load = options.load ?? (async () => (await import('mermaid')).default);
    this.#cache = new Lru(options.cacheSize ?? 100);
  }

  get cacheSize(): number {
    return this.#cache.size;
  }

  /** The page renderer for `AsyncBlockHost`. */
  renderer(): PageBlockRenderer {
    return {
      kind: 'mermaid',
      themed: true,
      mount: (el, signal) => this.#mount(el, signal),
    };
  }

  async #mount(el: HTMLElement, signal: AbortSignal): Promise<void> {
    const source = el.querySelector(SOURCE_SELECTOR)?.textContent;
    if (source === undefined) throw new Error('The diagram source is missing.');
    const generation = (this.#generation.get(el) ?? 0) + 1;
    this.#generation.set(el, generation);
    const palette = paletteAt(el);
    // Width-filling diagrams (gantt) are laid out for the block's width, in steps, so it is part of the key.
    const width = widthOf(el);
    const key = `${paletteKey(palette)}\u0000${String(width)}\u0000${source}`;
    let entry = this.#cache.get(key);
    if (entry === undefined) {
      // The promise is cached at once, so the same diagram twice on a page (or mounted again meanwhile) renders once.
      const rendering = this.#enqueue(() => this.#render(source, palette, width));
      entry = rendering;
      this.#cache.set(key, rendering);
      rendering.catch(() => {
        this.#cache.delete(key); // a failed load is not cached: the next mount tries again
      });
    }

    const cached = await entry;
    if ('error' in cached) throw new Error(cached.error);
    // Superseded: the content was cleared, a newer mount of this block runs, or the host already gave up (timeout).
    if (signal.aborted || this.#generation.get(el) !== generation || el.getAttribute('data-folio-error') === 'true') return;
    const doc = el.ownerDocument;
    const diagram = doc.importNode(cached.diagram, true);
    const previous = el.querySelector(DIAGRAM_SELECTOR);
    if (previous === null) el.appendChild(diagram);
    else previous.replaceWith(diagram);
  }

  /** Runs `job` after every earlier render: Mermaid's configuration and id counters are global. */
  #enqueue<T>(job: () => Promise<T>): Promise<T> {
    const run = this.#queue.then(job, job);
    this.#queue = run.then(
      () => undefined,
      () => undefined,
    );
    return run;
  }

  async #render(source: string, palette: MermaidPalette, width: number): Promise<Cached> {
    let prepared;
    try {
      prepared = prepareMermaidSource(source);
    } catch (e) {
      return { error: messageOf(e) };
    }

    let mermaid: MermaidApi;
    try {
      this.#mermaid ??= this.#load();
      mermaid = await this.#mermaid;
    } catch (e) {
      this.#mermaid = undefined;
      // A failed load is not cached: the next render tries again.
      throw new Error(`Mermaid could not be loaded: ${messageOf(e)}`, { cause: e });
    }

    const id = `${MERMAID_ID_PREFIX}${(++this.#counter).toString(36)}`;
    const work = this.#workElement();
    work.style.width = `${String(width)}px`;
    this.renders++;
    let svg: string;
    try {
      mermaid.initialize(mermaidSiteConfig(palette, prepared.config));
      svg = (await mermaid.render(id, prepared.text, work)).svg;
    } catch (e) {
      return { error: messageOf(e) };
    } finally {
      work.replaceChildren();
    }

    try {
      const inert = this.#inertDocument();
      const diagram = sanitizeMermaidSvg(svg, id, inert);
      purifyScopeContent(diagram, 'mermaid');
      return { diagram };
    } catch (e) {
      return { error: messageOf(e) };
    }
  }

  /** The off-screen element Mermaid draws in (laid out, so text can be measured, but never seen or read out). */
  #workElement(): HTMLElement {
    if (this.#work?.isConnected === true) return this.#work;
    const work = document.createElement('div');
    work.className = 'folio-mermaid-work';
    work.setAttribute('aria-hidden', 'true');
    document.body.appendChild(work);
    this.#work = work;
    return work;
  }

  /** A document without a browsing context, where the sanitized diagram is built before it is adopted. */
  #inertDocument(): Document {
    this.#inert ??= document.implementation.createHTMLDocument('');
    return this.#inert;
  }
}
