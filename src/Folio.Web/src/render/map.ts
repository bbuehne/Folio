/**
 * GeoJSON and TopoJSON maps in the preview (folio-7aq.9; ADR 0330 to 0333): the page renderer of the `map`
 * async-block kind.
 *
 * The worker leaves `div.folio-map[data-folio-block=map][data-folio-lang] > pre.folio-map-source`; for each such
 * block {@link MapBlocks} (through `AsyncBlockHost`):
 *
 * 1. loads `mapDraw.ts` (with topojson-client) on first use, as its own chunk: documents without a map never load it;
 * 2. parses and checks the fence (`parseMap`) and projects it into a fixed-width drawing (`drawMap`);
 * 3. builds the SVG itself with `createElementNS` in an inert document (feature properties go in as text nodes of
 *    `<title>`, never parsed), runs the scoped DOMPurify pass under the map allowlist (`mapPolicy.ts`), and only
 *    then adopts it into the page, next to the hidden source.
 *
 * Colours are classes painted by `map.css` from the `--folio-md-*` variables, so a theme change restyles a map in
 * place: the renderer is not `themed` and never draws again for a theme. Results (and errors) are cached by
 * language and text, so a block rebuilt with the same text costs a clone. A bad fence rejects with a reader-facing
 * message: the host shows the inline error box and counts it in `blockErrors`.
 *
 * Maps are static pictures: no tiles, no pan or zoom, nothing focusable, nothing that captures the wheel (ADR 0331).
 */
import './map.css';
import type { PageBlockRenderer } from './asyncBlockHost';
import { SVG_NAMESPACE } from './blockPolicy';
import type { MapDrawing, MapFeature } from './mapDraw';
import { MAP_SOURCE_CLASS, type MapLanguage } from './mapPolicy';
import { purifyScopeContent } from './purify';

/** The part of `mapDraw.ts` this renderer uses (tests pass their own loader). */
export interface MapDrawApi {
  parseMap(text: string, language: MapLanguage): MapFeature[];
  drawMap(features: readonly MapFeature[]): MapDrawing;
}

export interface MapBlocksOptions {
  /** Loads the drawing code (default: the bundled chunk). */
  readonly load?: () => Promise<MapDrawApi>;
  /** Cached maps (default 32). */
  readonly cacheEntries?: number;
}

type Cached = { readonly svg: Element } | { readonly error: string };

const SOURCE_SELECTOR = `:scope > pre.${MAP_SOURCE_CLASS}`;
const MAP_SELECTOR = ':scope > svg.folio-map-svg';
const MAX_ERROR = 2000;

function messageOf(e: unknown): string {
  const text = e instanceof Error ? e.message : String(e);
  return text.length > MAX_ERROR ? `${text.slice(0, MAX_ERROR)}…` : text;
}

/**
 * Builds the SVG of `drawing` with `doc`'s factory methods and sanitizes it under the map scope. Throws when nothing
 * is left (the allowlist refused the root: a bug, never a document problem).
 */
export function buildMapSvg(doc: Document, drawing: MapDrawing): Element {
  const make = (tag: string, attributes: Record<string, string>, parent: Element): Element => {
    const el = doc.createElementNS(SVG_NAMESPACE, tag);
    for (const [name, value] of Object.entries(attributes)) el.setAttribute(name, value);
    parent.appendChild(el);
    return el;
  };
  const titled = (el: Element, title: string | null): void => {
    if (title === null) return;
    const t = doc.createElementNS(SVG_NAMESPACE, 'title');
    t.textContent = title; // text, never markup
    el.appendChild(t);
  };

  const width = String(drawing.width);
  const height = String(drawing.height);
  const svg = doc.createElementNS(SVG_NAMESPACE, 'svg');
  for (const [name, value] of Object.entries({ class: 'folio-map-svg', viewBox: `0 0 ${width} ${height}`, width, height, role: 'img', 'aria-label': drawing.label })) {
    svg.setAttribute(name, value);
  }

  make('rect', { class: 'folio-map-bg', x: '0', y: '0', width, height }, svg);
  if (drawing.land.length > 0) make('path', { class: 'folio-map-land', d: drawing.land, 'fill-rule': 'evenodd' }, svg);
  if (drawing.graticule.length > 0) make('path', { class: 'folio-map-graticule', d: drawing.graticule }, svg);
  const shapes = make('g', { class: 'folio-map-features' }, svg);
  for (const a of drawing.areas) titled(make('path', { class: 'folio-map-area', d: a.d, 'fill-rule': 'evenodd' }, shapes), a.title);
  for (const l of drawing.lines) titled(make('path', { class: 'folio-map-line', d: l.d }, shapes), l.title);
  for (const p of drawing.points) titled(make('circle', { class: 'folio-map-point', cx: p.cx, cy: p.cy, r: '5' }, shapes), p.title);

  const holder = doc.createElement('div');
  holder.appendChild(svg);
  purifyScopeContent(svg, 'map');
  const clean = holder.firstElementChild;
  if (clean?.localName !== 'svg') throw new Error('The map had nothing left to draw after sanitizing.');
  return clean;
}

/** A small LRU over a Map. */
class Lru<V> {
  readonly #map = new Map<string, V>();
  readonly #max: number;

  constructor(max: number) {
    this.#max = max;
  }

  get(key: string): V | undefined {
    const value = this.#map.get(key);
    if (value !== undefined) {
      this.#map.delete(key);
      this.#map.set(key, value);
    }

    return value;
  }

  set(key: string, value: V): void {
    this.#map.delete(key);
    this.#map.set(key, value);
    while (this.#map.size > this.#max) {
      const oldest = this.#map.keys().next().value;
      if (oldest === undefined) break;
      this.#map.delete(oldest);
    }
  }

  delete(key: string): void {
    this.#map.delete(key);
  }

  get size(): number {
    return this.#map.size;
  }
}

export class MapBlocks {
  readonly #load: () => Promise<MapDrawApi>;
  readonly #cache: Lru<Promise<Cached>>;
  #api: Promise<MapDrawApi> | undefined;
  #inert: Document | undefined;
  readonly #generation = new WeakMap<Element, number>();
  /** Maps drawn (cache misses), for tests and diagnostics. */
  draws = 0;

  constructor(options: MapBlocksOptions = {}) {
    this.#load = options.load ?? (() => import('./mapDraw'));
    this.#cache = new Lru(options.cacheEntries ?? 32);
  }

  get cacheSize(): number {
    return this.#cache.size;
  }

  /** The page renderer for `data-folio-block="map"`. */
  renderer(): PageBlockRenderer {
    return {
      kind: 'map',
      mount: (el, signal) => this.#mount(el, signal),
    };
  }

  async #mount(el: HTMLElement, signal: AbortSignal): Promise<void> {
    const source = el.querySelector(SOURCE_SELECTOR)?.textContent;
    if (source === undefined) throw new Error('The map source is missing.');
    const language: MapLanguage = el.getAttribute('data-folio-lang') === 'topojson' ? 'topojson' : 'geojson';
    const generation = (this.#generation.get(el) ?? 0) + 1;
    this.#generation.set(el, generation);
    const key = `${language}\u0000${source}`;
    let entry = this.#cache.get(key);
    if (entry === undefined) {
      const drawing = this.#draw(source, language);
      entry = drawing;
      this.#cache.set(key, drawing);
      drawing.catch(() => {
        this.#cache.delete(key); // a failed load is not cached: the next mount tries again
      });
    }

    const cached = await entry;
    if ('error' in cached) throw new Error(cached.error);
    if (signal.aborted || this.#generation.get(el) !== generation || el.getAttribute('data-folio-error') === 'true') return;
    const svg = el.ownerDocument.importNode(cached.svg, true);
    const previous = el.querySelector(MAP_SELECTOR);
    if (previous === null) el.appendChild(svg);
    else previous.replaceWith(svg);
  }

  async #draw(source: string, language: MapLanguage): Promise<Cached> {
    let api: MapDrawApi;
    try {
      this.#api ??= this.#load();
      api = await this.#api;
    } catch (e) {
      this.#api = undefined;
      throw new Error(`The map code could not be loaded: ${messageOf(e)}`, { cause: e });
    }

    this.draws++;
    try {
      const drawing = api.drawMap(api.parseMap(source, language));
      this.#inert ??= document.implementation.createHTMLDocument('');
      return { svg: buildMapSvg(this.#inert, drawing) };
    } catch (e) {
      return { error: messageOf(e) };
    }
  }
}
