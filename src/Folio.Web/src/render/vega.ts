/**
 * The page side of chart blocks (folio-7aq.8; ADR 0300 to 0303): the `vega` async-block renderer.
 *
 * For each new `div[data-folio-block="vega"]` (the worker left the spec in `pre.folio-vega-source`) it asks
 * the chart worker for an SVG string, then:
 *
 * 1. parses the string as XML in an inert document (a string that is not well-formed XML is an error),
 * 2. refuses a chart wider or taller than {@link MAX_CHART_DIMENSION},
 * 3. unwraps every `<a>` (Vega writes one around marks with an `href` encoding; links are never kept),
 * 4. runs DOMPurify under the vega scope allowlist (`vegaPolicy.ts`, `purify.ts`): the SVG is untrusted,
 * 5. gives every `id` a per-chart prefix (two charts on one page both call their clip path `clip1`),
 * 6. puts the result in the block, next to the hidden source.
 *
 * The result is cached by (theme, language, spec text), so cloned blocks, undo, and theme round trips do
 * not render again (a chart that read data is never cached). A theme change (`data-folio-theme` on `<html>`) re-renders every chart with the new
 * colours (SVG presentation attributes cannot use CSS variables); the old chart stays until the new one is
 * ready. The block is rendered once per element by `AsyncBlockHost`, which also gives it the pending,
 * done and error states, the 10 s timeout and the inline error box.
 */
import { BLOCK_STATE_ATTRIBUTE, type ContentChange, type PageBlockRenderer } from './asyncBlockHost';
import { type BlockClock, type QueueTurn, SharedTurn } from './blockTurn';
import { type DataReader, samePolicy } from './chartData';
import { purifyScope } from './purify';
import { themeAt } from './themeAt';
import { type ChartLanguage, type ChartScheme, type ChartTheme, MAX_CHART_DIMENSION } from './vegaRender';
import { VEGA_SOURCE_CLASS } from './vegaPolicy';
import './vega.css';

/** Renders a spec to an SVG string off the main thread (`vegaBackend.ts`; a fake in tests). */
export interface ChartBackend {
  /**
   * `data` answers the spec's data URLs (ADR 0310); absent: every `data.url` is refused. `turn`: told when the request waits
   * for others and when its own work starts; its signal takes the request back (ADR 0864).
   */
  render(request: { language: ChartLanguage; source: string; theme: ChartTheme; data?: DataReader }, turn?: QueueTurn): Promise<string>;
  dispose(): void;
}

export interface VegaBlocksOptions {
  /** The preview root: charts are found under it when the theme changes. */
  readonly root: HTMLElement;
  readonly backend: ChartBackend;
  /** The theme a block should render with. Default: the computed `--folio-md-*` values at the block. */
  readonly readTheme?: (el: Element) => ChartTheme;
  /** Entries kept in the result cache (default 32). */
  readonly cacheEntries?: number;
  /**
   * A data reader for one render of a chart (folio-7aq.20, ADR 0310): the shown document's policy and the host's
   * `content.readData`. Absent or undefined: every `data.url` is refused.
   */
  readonly dataReader?: () => DataReader | undefined;
}

export const THEME_ATTRIBUTE = 'data-folio-vega-theme';
/**
 * The spec of a chart that read data and is an error box now, whose content the box replaced: what a later draw needs (ADR 0310
 * addendum). An attribute, not a hidden element: it is no text of the page, and a clone of the box carries it.
 */
export const SPEC_ATTRIBUTE = 'data-folio-vega-spec';
const SOURCE_SELECTOR = `:scope > pre.${VEGA_SOURCE_CLASS}`;
const MAX_CACHED_SVG = 2_000_000;

function schemeOf(doc: Document): ChartScheme {
  const value = doc.documentElement.getAttribute('data-folio-theme');
  return value === 'dark' || value === 'highContrast' ? value : 'light';
}

/**
 * The theme from the preview's CSS variables and the theme in force at `el` (`themeAt`: the page's, or an export stage's
 * own, ADR 0614). Empty values (no stylesheet) fall back inside `checkedTheme`.
 */
export function readCssTheme(el: Element): ChartTheme {
  const style = el.ownerDocument.defaultView?.getComputedStyle(el);
  const get = (name: string): string => style?.getPropertyValue(name).trim() ?? '';
  return {
    scheme: themeAt(el),
    fg: get('--folio-md-fg'),
    muted: get('--folio-md-muted'),
    border: get('--folio-md-border'),
    font: get('--folio-md-font'),
  };
}

function elementsNamed(root: Element, name: string): Element[] {
  return [...root.getElementsByTagNameNS('*', name)];
}

/** Replaces each `<a>` by its children: a chart never carries a link. */
function unwrapLinks(root: Element): void {
  for (const a of elementsNamed(root, 'a')) {
    const parent = a.parentNode;
    if (parent === null) continue;
    while (a.firstChild !== null) parent.insertBefore(a.firstChild, a);
    parent.removeChild(a);
  }
}

const URL_REFERENCE = /url\(#([^)]*)\)/g;

/** Prefixes every `id` of the chart and the `url(#id)` references to them. */
function prefixIds(svg: Element, prefix: string): void {
  const ids = new Set<string>();
  for (const el of [svg, ...svg.querySelectorAll('*')]) {
    const id = el.getAttribute('id');
    if (id !== null) {
      ids.add(id);
      el.setAttribute('id', `${prefix}${id}`);
    }
  }

  if (ids.size === 0) return;
  for (const el of [svg, ...svg.querySelectorAll('*')]) {
    for (const name of ['clip-path', 'fill', 'stroke']) {
      const value = el.getAttribute(name);
      if (value === null || !value.includes('url(#')) continue;
      el.setAttribute(name, value.replace(URL_REFERENCE, (_all, id: string) => (ids.has(id) ? `url(#${prefix}${id})` : 'none')));
    }
  }
}

/**
 * Takes the `graphics-symbol` role (and its role description) off chart elements that have no name: an
 * `aria-label` or a `<title>` child. Vega marks a mark container without a description as a named symbol, so a
 * screen reader announced "rect mark container" with nothing else (axe `svg-img-alt`, folio-8gx.2, ADR 0815). A
 * symbol the spec describes keeps its role and label; the chart root keeps its own role and name.
 */
function dropUnnamedSymbolRoles(svg: Element): void {
  for (const el of svg.querySelectorAll('[role="graphics-symbol"]')) {
    const named = (el.getAttribute('aria-label') ?? '').trim().length > 0 || [...el.children].some((c) => c.localName === 'title');
    if (named) continue;
    el.removeAttribute('role');
    el.removeAttribute('aria-roledescription');
  }
}

let placed = 0;

/**
 * Parses, checks and sanitizes `svgText` and returns the chart as an element of `doc` (not yet inserted).
 * Throws an Error with a reader-facing message when the string is not a drawable chart.
 */
export function sanitizeChartSvg(doc: Document, svgText: string): Element {
  if (svgText.includes('<!') || svgText.includes('<?xml-stylesheet')) throw new Error('The chart image contained markup that is not allowed.');
  const parsed = new DOMParser().parseFromString(svgText, 'image/svg+xml');
  const root = parsed.documentElement;
  if (root.localName !== 'svg' || parsed.getElementsByTagName('parsererror').length > 0) throw new Error('The chart image was not valid SVG.');
  const scratch = doc.implementation.createHTMLDocument('');
  const imported = scratch.importNode(root, true);
  unwrapLinks(imported);
  for (const dimension of ['width', 'height']) {
    const value = Number.parseFloat(imported.getAttribute(dimension) ?? '0');
    if (!Number.isFinite(value) || value > MAX_CHART_DIMENSION) throw new Error(`The chart is larger than ${String(MAX_CHART_DIMENSION)} px; make it smaller.`);
  }

  const scope = scratch.createElement('div');
  scope.setAttribute('data-folio-block', 'vega');
  scope.appendChild(imported);
  purifyScope(scope, 'vega');
  const clean = scope.firstElementChild;
  if (clean?.localName !== 'svg') throw new Error('The chart had nothing left to draw after sanitizing.');
  prefixIds(clean, `fv${String(++placed)}-`);
  dropUnnamedSymbolRoles(clean);
  return doc.importNode(clean, true);
}

export class VegaBlocks {
  readonly #root: HTMLElement;
  readonly #backend: ChartBackend;
  readonly #readTheme: (el: Element) => ChartTheme;
  readonly #cache = new Map<string, string>();
  /** Renders in flight, so charts with the same spec on one page ask the worker once. */
  readonly #inflight = new Map<string, { readonly svg: Promise<string>; readonly data: DataReader | undefined; readonly turn: SharedTurn }>();
  readonly #dataReader: (() => DataReader | undefined) | undefined;
  readonly #cacheEntries: number;
  readonly #tokens = new WeakMap<Element, number>();
  /** The reader of each block's newest draw. */
  readonly #readers = new WeakMap<Element, DataReader>();
  readonly #observer: MutationObserver | undefined;
  #token = 0;

  constructor(options: VegaBlocksOptions) {
    this.#root = options.root;
    this.#backend = options.backend;
    this.#readTheme = options.readTheme ?? readCssTheme;
    this.#cacheEntries = options.cacheEntries ?? 32;
    this.#dataReader = options.dataReader;
    const doc = options.root.ownerDocument;
    if (typeof MutationObserver !== 'undefined') {
      this.#observer = new MutationObserver(() => {
        this.#rerender();
      });
      this.#observer.observe(doc.documentElement, { attributes: true, attributeFilter: ['data-folio-theme'] });
    }
  }

  /** Charts rendered from the cache or by the worker are counted here (tests, diagnostics). */
  cacheSize(): number {
    return this.#cache.size;
  }

  dispose(): void {
    this.#observer?.disconnect();
    this.#backend.dispose();
  }

  /** The page renderer for `data-folio-block="vega"`. */
  renderer(): PageBlockRenderer {
    return {
      kind: 'vega',
      mount: (el, signal, clock, change) => this.#mount(el, signal, clock, change),
      dataUse: (el) => {
        const reader = this.#readers.get(el);
        // A chart still being drawn may read later, with the reader it has now.
        return reader?.used === true || el.getAttribute(BLOCK_STATE_ATTRIBUTE) === 'pending' ? reader : undefined;
      },
      beforeError: (el) => {
        const source = el.querySelector(SOURCE_SELECTOR)?.textContent;
        if (source !== undefined && this.#readers.get(el)?.used === true) el.setAttribute(SPEC_ATTRIBUTE, source);
      },
      canRetry: (el) => el.hasAttribute(SPEC_ATTRIBUTE),
    };
  }

  /** `block`: the mounted block that waits for the chart; absent: a theme change, which always wants it. */
  async #svgFor(el: Element, language: ChartLanguage, source: string, block?: { signal: AbortSignal; clock: BlockClock }): Promise<{ svg: string; scheme: ChartScheme }> {
    const theme = this.#readTheme(el);
    const key = `${theme.scheme}\u0000${theme.fg}\u0000${theme.muted}\u0000${theme.border}\u0000${theme.font}\u0000${language}\u0000${source}`;
    const hit = this.#cache.get(key);
    if (hit !== undefined) {
      this.#cache.delete(key); // refresh its place
      this.#cache.set(key, hit);
      this.#readers.delete(el);
      return { svg: hit, scheme: theme.scheme };
    }

    const data = this.#dataReader?.();
    let entry = this.#inflight.get(key);
    if (entry?.data !== undefined && (entry.data.used || data === undefined || !samePolicy(entry.data.policy, data.policy))) {
      entry = undefined; // it may have read a file before that changed, or is judged by an older policy
    }

    const turn = entry?.turn ?? new SharedTurn();
    if (block === undefined) turn.keep();
    else turn.join(block.signal, block.clock);
    if (entry === undefined) {
      const created = { svg: this.#backend.render(data === undefined ? { language, source, theme } : { language, source, theme, data }, turn), data, turn };
      entry = created;
      this.#inflight.set(key, created);
      const forget = (): void => {
        if (this.#inflight.get(key) === created) this.#inflight.delete(key);
      };
      created.svg.then(forget, forget);
      // At once: a block mounted from now on must not wait for a request that was taken back.
      turn.signal.addEventListener('abort', forget, { once: true });
    }

    if (entry.data === undefined) this.#readers.delete(el);
    else this.#readers.set(el, entry.data);
    const svg = await entry.svg;
    // A chart that read data depends on files (or remote content) that change without its spec changing: it is
    // drawn from the data again next time, never from the cache (ADR 0310).
    if (svg.length <= MAX_CACHED_SVG && entry.data?.used !== true) {
      this.#cache.set(key, svg);
      while (this.#cache.size > this.#cacheEntries) {
        const oldest = this.#cache.keys().next().value;
        if (oldest === undefined) break;
        this.#cache.delete(oldest);
      }
    }

    return { svg, scheme: theme.scheme };
  }

  #sourceOf(el: Element): { language: ChartLanguage; source: string } | null {
    const source = el.querySelector(SOURCE_SELECTOR)?.textContent ?? el.getAttribute(SPEC_ATTRIBUTE);
    if (source === null) return null;
    return { language: el.getAttribute('data-folio-lang') === 'vega-lite' ? 'vega-lite' : 'vega', source };
  }

  async #mount(el: HTMLElement, signal: AbortSignal, clock: BlockClock, change: ContentChange): Promise<void> {
    const spec = this.#sourceOf(el);
    if (spec === null) throw new Error('The chart has no spec.');
    const token = ++this.#token;
    this.#tokens.set(el, token);
    for (;;) {
      const { svg, scheme } = await this.#svgFor(el, spec.language, spec.source, { signal, clock });
      if (signal.aborted || this.#tokens.get(el) !== token) return;
      if (this.#readTheme(el).scheme !== scheme) continue; // the theme changed meanwhile, which draws only finished charts again
      this.#place(el, svg, scheme, change);
      return;
    }
  }

  #place(el: HTMLElement, svgText: string, scheme: ChartScheme, change: ContentChange): void {
    const chart = sanitizeChartSvg(el.ownerDocument, svgText);
    let source = el.querySelector(SOURCE_SELECTOR);
    if (source === null) {
      source = el.ownerDocument.createElement('pre'); // an error box took its place
      source.className = VEGA_SOURCE_CLASS;
      source.textContent = el.getAttribute(SPEC_ATTRIBUTE);
    }

    const kept = source;
    change(() => {
      el.replaceChildren(kept, chart);
      el.removeAttribute(SPEC_ATTRIBUTE);
      el.setAttribute(THEME_ATTRIBUTE, scheme);
    });
  }

  /** The theme changed: render every finished chart again with the new colours. */
  #rerender(): void {
    const scheme = schemeOf(this.#root.ownerDocument);
    for (const el of this.#root.querySelectorAll<HTMLElement>('[data-folio-block="vega"][data-folio-block-state="done"]')) {
      if (el.getAttribute(THEME_ATTRIBUTE) === scheme) continue;
      const spec = this.#sourceOf(el);
      if (spec === null) continue;
      const token = ++this.#token;
      this.#tokens.set(el, token);
      this.#svgFor(el, spec.language, spec.source).then(
        (result) => {
          if (this.#tokens.get(el) !== token || !el.isConnected) return;
          try {
            this.#place(el, result.svg, result.scheme, (draw) => {
              draw();
            });
          } catch (e) {
            console.warn('[vega] re-render after a theme change was refused', e);
          }
        },
        (e: unknown) => {
          // The old chart stays; the colours are wrong for this theme but the content is right.
          console.warn('[vega] re-render after a theme change failed', e);
        },
      );
    }
  }
}
