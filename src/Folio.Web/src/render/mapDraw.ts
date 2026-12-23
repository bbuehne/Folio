/**
 * GeoJSON and TopoJSON map fences to a drawing (folio-7aq.9; ADR 0330, 0331): the DOM-free half of map blocks,
 * loaded by the page with the first map (`map.ts` imports it dynamically, so documents without a map never load it
 * or topojson-client).
 *
 * 1. {@link parseMap} parses the fence text as JSON and walks it as GeoJSON (RFC 7946: Feature, FeatureCollection,
 *    every geometry type, GeometryCollection), or as a TopoJSON Topology, which is checked (object types, arc
 *    indices, quantization transform) and then decoded by topojson-client's `feature` into GeoJSON that goes through
 *    the same walk. Every position must be two or more finite numbers within longitude [-360, 360] and latitude
 *    [-90, 90]. Sizes are capped ({@link MAP_LIMITS}). Anything else throws a {@link MapError} whose message the
 *    page shows in the inline error box.
 * 2. {@link drawMap} makes shapes continuous across the antimeridian (`mapSeam.ts`), projects them with spherical
 *    Web Mercator (the projection of GitHub's map view), fits their bounds into a 640 px wide frame, and returns
 *    path data, circle centres, the basemap (the land, `mapLand.ts`, and a graticule: lines of longitude and latitude
 *    at a round step) and an accessible label. Numbers are rounded to 0.1 px. A feature's `properties` become plain text for a `<title>` (a hover tooltip) and nothing else: never
 *    markup, a link, an image, a colour or a style.
 *
 * Nothing here fetches anything: the land comes with the chunk, there are no tiles, and a fence cannot name a data file (GitHub's map fences hold
 * the data inline only).
 */
import { feature as topojsonFeature } from 'topojson-client';
import { landPath, MIN_LAND_SPAN } from './mapLand';
import type { MapLanguage } from './mapPolicy';
import { arrange } from './mapSeam';

/** A problem with the document's map, worded for the reader. */
export class MapError extends Error {
  override readonly name = 'MapError';
}

export const MAP_LIMITS = {
  /** Characters of fence text. */
  source: 5_000_000,
  /** Positions in all shapes (and, for TopoJSON, in all arcs). */
  positions: 200_000,
  /** Features (each may carry a title). */
  features: 20_000,
  /** Nesting of GeometryCollections. */
  depth: 8,
  /** Objects of a Topology. */
  objects: 1_000,
} as const;

export type Position = readonly [number, number];

/** One drawable part of a feature: an area (rings, holes by even-odd), a line, or points. */
export interface MapShape {
  readonly kind: 'area' | 'line' | 'point';
  /** area: one entry per ring; line: one entry per line; point: one entry per point (a single position). */
  readonly parts: readonly (readonly Position[])[];
  /** area: how many of `parts` belong to each polygon in turn (its outer ring, then its holes). */
  readonly rings?: readonly number[];
}

export interface MapFeature {
  readonly shapes: readonly MapShape[];
  /** `properties` as plain text lines (`key: value`), or null. */
  readonly title: string | null;
  /** `properties.name` or `properties.title` when it is a string, for the accessible label. */
  readonly name: string | null;
}

type Json = unknown;

function isObject(v: Json): v is Record<string, Json> {
  return typeof v === 'object' && v !== null && !Array.isArray(v);
}

/** An own property of `o` (never one from the prototype chain, so `__proto__` or `constructor` keys are plain data). */
function own(o: Record<string, Json>, key: string): Json {
  return Object.hasOwn(o, key) ? o[key] : undefined;
}

/** `JSON.stringify`, typed as what it returns at run time (undefined for `undefined` and functions). */
function stringify(v: Json): string | undefined {
  return JSON.stringify(v);
}

function preview(v: Json): string {
  let text: string;
  try {
    text = stringify(v) ?? String(v);
  } catch {
    text = String(v);
  }

  return text.length > 40 ? `${text.slice(0, 40)}…` : text;
}

const MAX_TITLE_ENTRIES = 12;
const MAX_TITLE_KEY = 80;
const MAX_TITLE_VALUE = 200;
const MAX_NAME = 100;
/** C0 and C1 controls (but tab and line feed) and the Unicode line and paragraph separators. */
function isControl(code: number): boolean {
  return code < 9 || (code > 10 && code < 32) || (code >= 0x7f && code <= 0x9f) || code === 0x2028 || code === 0x2029;
}

function clip(text: string, max: number): string {
  const cut = text.length > max ? text.slice(0, max) : text;
  const clean = Array.from(cut, (ch) => (isControl(ch.charCodeAt(0)) ? ' ' : ch)).join('');
  return text.length > max ? `${clean}…` : clean;
}

function valueText(v: Json): string {
  if (typeof v === 'string') return v;
  if (typeof v === 'number' || typeof v === 'boolean') return String(v);
  if (v === null) return 'null';
  try {
    return stringify(v) ?? '';
  } catch {
    return '';
  }
}

/** `properties` as text: one `key: value` line per entry (the first {@link MAX_TITLE_ENTRIES}). */
export function describeProperties(properties: Json): { title: string | null; name: string | null } {
  if (!isObject(properties)) return { title: null, name: null };
  const entries = Object.entries(properties);
  if (entries.length === 0) return { title: null, name: null };
  const lines = entries.slice(0, MAX_TITLE_ENTRIES).map(([k, v]) => `${clip(k, MAX_TITLE_KEY)}: ${clip(valueText(v), MAX_TITLE_VALUE)}`);
  if (entries.length > MAX_TITLE_ENTRIES) lines.push(`(${String(entries.length - MAX_TITLE_ENTRIES)} more)`);
  const named = own(properties, 'name') ?? own(properties, 'title');
  const name = typeof named === 'string' && named.trim().length > 0 ? clip(named.trim(), MAX_NAME) : null;
  return { title: lines.join('\n'), name };
}

/** Walks GeoJSON into features, checking every position and counting against the limits. */
class Walker {
  positions = 0;
  readonly features: MapFeature[] = [];

  position(p: Json): Position {
    if (!Array.isArray(p) || p.length < 2 || p.length > 4) throw new MapError(`A position must be an array of two numbers, [longitude, latitude]; found ${preview(p)}.`);
    const [x, y] = p as Json[];
    if (typeof x !== 'number' || typeof y !== 'number' || !Number.isFinite(x) || !Number.isFinite(y)) throw new MapError(`A position must be an array of two numbers, [longitude, latitude]; found ${preview(p)}.`);
    if (Math.abs(x) > 360 || Math.abs(y) > 90) {
      throw new MapError(`The position ${preview(p)} is outside the longitude/latitude range; GeoJSON positions are WGS 84 degrees, [longitude, latitude].`);
    }

    if (++this.positions > MAP_LIMITS.positions) throw new MapError(`The map has more than ${MAP_LIMITS.positions.toLocaleString('en-US')} positions; it is too large to draw.`);
    return [x, y];
  }

  positions1(list: Json, what: string, min: number): Position[] {
    if (!Array.isArray(list)) throw new MapError(`The coordinates of a ${what} must be an array of positions.`);
    if (list.length < min) throw new MapError(`A ${what} needs at least ${String(min)} positions; found ${String(list.length)}.`);
    return list.map((p) => this.position(p));
  }

  array(list: Json, what: string): Json[] {
    if (!Array.isArray(list)) throw new MapError(`The coordinates of a ${what} must be an array.`);
    return list;
  }

  /** The shapes of a geometry object (null: none). */
  geometry(g: Json, depth: number, out: MapShape[]): void {
    if (g === null) return; // a feature without a location (RFC 7946 3.2)
    if (!isObject(g)) throw new MapError(`A geometry must be an object; found ${preview(g)}.`);
    const type = own(g, 'type');
    const coordinates = own(g, 'coordinates');
    switch (type) {
      case 'Point':
        out.push({ kind: 'point', parts: [[this.position(coordinates)]] });
        return;
      case 'MultiPoint':
        out.push({ kind: 'point', parts: this.array(coordinates, 'MultiPoint').map((p) => [this.position(p)]) });
        return;
      case 'LineString':
        out.push({ kind: 'line', parts: [this.positions1(coordinates, 'LineString', 2)] });
        return;
      case 'MultiLineString':
        out.push({ kind: 'line', parts: this.array(coordinates, 'MultiLineString').map((l) => this.positions1(l, 'LineString', 2)) });
        return;
      case 'Polygon': {
        const parts = this.array(coordinates, 'Polygon').map((r) => this.positions1(r, 'polygon ring', 3));
        out.push({ kind: 'area', parts, rings: [parts.length] });
        return;
      }
      case 'MultiPolygon': {
        const polygons = this.array(coordinates, 'MultiPolygon').map((p) => this.array(p, 'Polygon').map((r) => this.positions1(r, 'polygon ring', 3)));
        out.push({ kind: 'area', parts: polygons.flat(), rings: polygons.map((p) => p.length) });
        return;
      }
      case 'GeometryCollection': {
        if (depth >= MAP_LIMITS.depth) throw new MapError(`GeometryCollections are nested more than ${String(MAP_LIMITS.depth)} deep.`);
        const geometries = own(g, 'geometries');
        if (!Array.isArray(geometries)) throw new MapError('A GeometryCollection needs a "geometries" array.');
        for (const child of geometries) this.geometry(child, depth + 1, out);
        return;
      }
      default:
        throw new MapError(`${clip(preview(type), 60)} is not a GeoJSON geometry type (expected Point, MultiPoint, LineString, MultiLineString, Polygon, MultiPolygon or GeometryCollection).`);
    }
  }

  feature(f: Record<string, Json>): void {
    if (this.features.length >= MAP_LIMITS.features) throw new MapError(`The map has more than ${MAP_LIMITS.features.toLocaleString('en-US')} features; it is too large to draw.`);
    if (!Object.hasOwn(f, 'geometry')) throw new MapError('A Feature needs a "geometry" member (null for none).');
    const shapes: MapShape[] = [];
    this.geometry(own(f, 'geometry'), 0, shapes);
    if (shapes.length === 0) return;
    const { title, name } = describeProperties(own(f, 'properties'));
    this.features.push({ shapes, title, name });
  }

  /** Any GeoJSON object at the top (or a member of a FeatureCollection). */
  object(o: Json): void {
    if (!isObject(o)) throw new MapError('The map must be a GeoJSON object (a FeatureCollection, a Feature or a geometry).');
    const type = own(o, 'type');
    if (type === 'FeatureCollection') {
      const features = own(o, 'features');
      if (!Array.isArray(features)) throw new MapError('A FeatureCollection needs a "features" array.');
      for (const f of features) {
        if (!isObject(f) || own(f, 'type') !== 'Feature') throw new MapError(`Each member of "features" must be a Feature; found ${preview(f)}.`);
        this.feature(f);
      }
    } else if (type === 'Feature') {
      this.feature(o);
    } else {
      const shapes: MapShape[] = [];
      this.geometry(o, 0, shapes);
      if (shapes.length > 0) this.features.push({ shapes, title: null, name: null });
    }
  }
}

// ---- TopoJSON --------------------------------------------------------------------------------------------------

function isInteger(v: Json): v is number {
  return typeof v === 'number' && Number.isInteger(v);
}

/** Checks a TopoJSON geometry object (before topojson-client walks it): types, arc indices, nesting. */
function checkTopoGeometry(o: Json, arcCount: number, depth: number): void {
  if (!isObject(o)) throw new MapError(`A TopoJSON object must be an object; found ${preview(o)}.`);
  const type = own(o, 'type');
  const arcIndex = (i: Json): void => {
    if (!isInteger(i)) throw new MapError(`A TopoJSON arc index must be an integer; found ${preview(i)}.`);
    const index = i < 0 ? ~i : i;
    if (index >= arcCount) throw new MapError(`The TopoJSON arc index ${String(i)} is out of range (the topology has ${String(arcCount)} arcs).`);
  };
  const list = (v: Json, what: string): Json[] => {
    if (!Array.isArray(v)) throw new MapError(`The "arcs" of a TopoJSON ${what} must be an array.`);
    return v;
  };
  const arcs = own(o, 'arcs');
  switch (type) {
    case null:
    case 'Point':
    case 'MultiPoint':
      return; // positions are checked after decoding
    case 'LineString':
      list(arcs, 'LineString').forEach(arcIndex);
      return;
    case 'MultiLineString':
    case 'Polygon':
      for (const line of list(arcs, type)) list(line, type).forEach(arcIndex);
      return;
    case 'MultiPolygon':
      for (const polygon of list(arcs, 'MultiPolygon')) for (const ring of list(polygon, 'MultiPolygon')) list(ring, 'MultiPolygon').forEach(arcIndex);
      return;
    case 'GeometryCollection': {
      if (depth >= MAP_LIMITS.depth) throw new MapError(`GeometryCollections are nested more than ${String(MAP_LIMITS.depth)} deep.`);
      const geometries = own(o, 'geometries');
      if (!Array.isArray(geometries)) throw new MapError('A TopoJSON GeometryCollection needs a "geometries" array.');
      for (const g of geometries) checkTopoGeometry(g, arcCount, depth + 1);
      return;
    }
    default:
      throw new MapError(`${clip(preview(type), 60)} is not a TopoJSON geometry type.`);
  }
}

function checkPair(v: Json, what: string): void {
  if (!Array.isArray(v) || v.length !== 2 || !v.every((n) => typeof n === 'number' && Number.isFinite(n))) throw new MapError(`The TopoJSON transform's "${what}" must be two numbers.`);
}

/** Checks a Topology and decodes each of its objects into GeoJSON walked by `walker`. */
function walkTopology(topology: Record<string, Json>, walker: Walker): void {
  const objects = own(topology, 'objects');
  if (!isObject(objects)) throw new MapError('A TopoJSON Topology needs an "objects" object.');
  const arcs = own(topology, 'arcs');
  if (!Array.isArray(arcs)) throw new MapError('A TopoJSON Topology needs an "arcs" array.');
  const transform = own(topology, 'transform');
  if (transform !== undefined && transform !== null) {
    if (!isObject(transform)) throw new MapError('The TopoJSON "transform" must be an object.');
    checkPair(own(transform, 'scale'), 'scale');
    checkPair(own(transform, 'translate'), 'translate');
  }

  let positions = 0;
  for (const arc of arcs) {
    if (!Array.isArray(arc)) throw new MapError('Each TopoJSON arc must be an array of positions.');
    for (const p of arc) {
      if (!Array.isArray(p) || p.length < 2 || !p.every((n) => typeof n === 'number' && Number.isFinite(n))) throw new MapError(`A TopoJSON arc position must be numbers; found ${preview(p)}.`);
      if (++positions > MAP_LIMITS.positions) throw new MapError(`The map has more than ${MAP_LIMITS.positions.toLocaleString('en-US')} positions; it is too large to draw.`);
    }
  }

  const entries = Object.entries(objects);
  if (entries.length > MAP_LIMITS.objects) throw new MapError(`The topology has more than ${String(MAP_LIMITS.objects)} objects.`);
  // A clean copy holding only what topojson-client reads, so nothing else of the document's object reaches it.
  const clean = { type: 'Topology', arcs, transform: isObject(transform) ? { scale: own(transform, 'scale'), translate: own(transform, 'translate') } : undefined };
  for (const [, object] of entries) {
    checkTopoGeometry(object, arcs.length, 0);
    let decoded: Json;
    try {
      decoded = topojsonFeature(clean, object);
    } catch (e) {
      throw new MapError(`The TopoJSON could not be decoded: ${e instanceof Error ? e.message : String(e)}`);
    }

    walker.object(decoded);
  }
}

/** Parses and checks a fence. Throws {@link MapError} with a reader-facing message. */
export function parseMap(text: string, language: MapLanguage): MapFeature[] {
  if (text.length > MAP_LIMITS.source) throw new MapError(`The map is larger than ${(MAP_LIMITS.source / 1_000_000).toString()} million characters; it is too large to draw.`);
  if (text.trim().length === 0) throw new MapError('The map fence is empty.');
  let root: Json;
  try {
    root = JSON.parse(text) as Json;
  } catch (e) {
    throw new MapError(`The map is not valid JSON: ${e instanceof Error ? e.message : String(e)}`);
  }

  const walker = new Walker();
  if (isObject(root) && own(root, 'type') === 'Topology') walkTopology(root, walker);
  else if (language === 'topojson') throw new MapError('A topojson fence must hold a TopoJSON object of type "Topology".');
  else walker.object(root);
  if (walker.features.length === 0) throw new MapError('The map has nothing to draw (no geometry).');
  return walker.features;
}

// ---- Drawing ---------------------------------------------------------------------------------------------------

export interface MapDrawing {
  readonly width: number;
  readonly height: number;
  /** Path data of the land under the shapes; empty for a view too small for it or with no land in it. */
  readonly land: string;
  /** Path data of the graticule. */
  readonly graticule: string;
  readonly areas: readonly { readonly d: string; readonly title: string | null }[];
  readonly lines: readonly { readonly d: string; readonly title: string | null }[];
  readonly points: readonly { readonly cx: string; readonly cy: string; readonly title: string | null }[];
  /** The accessible name of the map. */
  readonly label: string;
}

export const MAP_WIDTH = 640;
const PADDING = 20;
const MIN_HEIGHT = 200;
const MAX_HEIGHT = 440;
const MAX_LAT = 85.0511287798;
const RAD = Math.PI / 180;
/** The smallest span (radians of Mercator) shown: a lone point gets about 1.1 degrees around it. */
const MIN_SPAN = 0.02;
const GRATICULE_STEPS = [0.01, 0.02, 0.05, 0.1, 0.2, 0.5, 1, 2, 5, 10, 15, 30, 45, 90];
const MAX_LABEL_NAMES = 400;

function mercatorY(lat: number): number {
  const clamped = Math.max(-MAX_LAT, Math.min(MAX_LAT, lat));
  return Math.log(Math.tan(Math.PI / 4 + (clamped * RAD) / 2));
}

function latitudeOf(y: number): number {
  return (2 * Math.atan(Math.exp(y)) - Math.PI / 2) / RAD;
}

/** A number with at most one decimal and no `-0` (the scope's number grammar). */
function fmt(v: number): string {
  const r = Math.round(v * 10) / 10;
  return Object.is(r, -0) || r === 0 ? '0' : String(r);
}

function plural(n: number, word: string): string {
  return `${String(n)} ${word}${n === 1 ? '' : 's'}`;
}

/** Projects and fits the features into the frame. */
export function drawMap(source: readonly MapFeature[]): MapDrawing {
  const features = arrange(source);
  let minX = Infinity;
  let minY = Infinity;
  let maxX = -Infinity;
  let maxY = -Infinity;
  for (const f of features) {
    for (const s of f.shapes) {
      for (const part of s.parts) {
        for (const [lon, lat] of part) {
          const x = lon * RAD;
          const y = mercatorY(lat);
          if (x < minX) minX = x;
          if (x > maxX) maxX = x;
          if (y < minY) minY = y;
          if (y > maxY) maxY = y;
        }
      }
    }
  }

  if (!Number.isFinite(minX)) throw new MapError('The map has nothing to draw (no geometry).');
  // A lone point (or shapes that all sit on one spot) gets a small area around it.
  if (maxX - minX < MIN_SPAN && maxY - minY < MIN_SPAN) {
    const cx = (minX + maxX) / 2;
    const cy = (minY + maxY) / 2;
    minX = cx - MIN_SPAN / 2;
    maxX = cx + MIN_SPAN / 2;
    minY = cy - MIN_SPAN / 2;
    maxY = cy + MIN_SPAN / 2;
  }

  const bw = maxX - minX;
  const bh = maxY - minY;
  const inner = MAP_WIDTH - 2 * PADDING;
  const fitX = bw > 0 ? inner / bw : Infinity;
  const fitY = bh > 0 ? (MAX_HEIGHT - 2 * PADDING) / bh : Infinity;
  let scale = Math.min(fitX, fitY);
  const height = Math.round(Math.max(MIN_HEIGHT, Math.min(MAX_HEIGHT, bh * scale + 2 * PADDING)));
  scale = Math.min(fitX, bh > 0 ? (height - 2 * PADDING) / bh : Infinity);
  const ox = (MAP_WIDTH - bw * scale) / 2;
  const oy = (height - bh * scale) / 2;
  const px = (lon: number): number => ox + (lon * RAD - minX) * scale;
  const py = (lat: number): number => oy + (maxY - mercatorY(lat)) * scale;

  const pathOf = (parts: readonly (readonly Position[])[], close: boolean): string => {
    const out: string[] = [];
    for (const part of parts) {
      let last = '';
      part.forEach(([lon, lat], i) => {
        const xy = `${fmt(px(lon))} ${fmt(py(lat))}`;
        if (i > 0 && xy === last) return;
        out.push(i === 0 ? `M${xy}` : `L${xy}`);
        last = xy;
      });
      if (close) out.push('Z');
    }

    return out.join(' ');
  };

  const areas: { d: string; title: string | null }[] = [];
  const lines: { d: string; title: string | null }[] = [];
  const points: { cx: string; cy: string; title: string | null }[] = [];
  let pointCount = 0;
  const names: string[] = [];
  for (const f of features) {
    if (f.name !== null) names.push(f.name);
    for (const s of f.shapes) {
      if (s.kind === 'area') areas.push({ d: pathOf(s.parts, true), title: f.title });
      else if (s.kind === 'line') lines.push({ d: pathOf(s.parts, false), title: f.title });
      else {
        for (const part of s.parts) {
          const p = part[0];
          if (p === undefined) continue;
          points.push({ cx: fmt(px(p[0])), cy: fmt(py(p[1])), title: f.title });
          pointCount++;
        }
      }
    }
  }

  // The graticule over the visible frame, at the first round step that gives at most 8 lines across.
  const lonMin = (minX - ox / scale) / RAD;
  const lonMax = (minX + (MAP_WIDTH - ox) / scale) / RAD;
  const latMax = latitudeOf(maxY + oy / scale);
  const latMin = latitudeOf(maxY - (height - oy) / scale);
  const span = Math.max(lonMax - lonMin, latMax - latMin);
  const step = GRATICULE_STEPS.find((s) => span / s <= 8) ?? 90;
  const grid: string[] = [];
  for (let k = Math.ceil(lonMin / step); k * step <= lonMax && grid.length < 40; k++) {
    const x = fmt(px(k * step));
    grid.push(`M${x} 0L${x} ${String(height)}`);
  }

  for (let k = Math.ceil(Math.max(latMin, -MAX_LAT) / step); k * step <= Math.min(latMax, MAX_LAT) && grid.length < 80; k++) {
    const y = fmt(py(k * step));
    grid.push(`M0 ${y}L${String(MAP_WIDTH)} ${y}`);
  }

  const counts = [
    areas.length > 0 ? plural(areas.length, 'area') : null,
    lines.length > 0 ? plural(lines.length, 'line') : null,
    pointCount > 0 ? plural(pointCount, 'point') : null,
  ].filter((c) => c !== null);
  let label = `Map of ${plural(features.length, 'feature')}: ${counts.join(', ')}.`;
  if (names.length > 0) {
    let listed = names.join('; ');
    if (listed.length > MAX_LABEL_NAMES) listed = `${listed.slice(0, MAX_LABEL_NAMES)}…`;
    label += ` ${listed}`;
  }

  const land = span < MIN_LAND_SPAN
    ? ''
    : landPath({ left: minX - ox / scale, top: maxY + oy / scale, scale, width: MAP_WIDTH, height }, ([lon, lat]) => [lon * RAD, mercatorY(lat)], fmt);
  return { width: MAP_WIDTH, height, land, graticule: grid.join(' '), areas, lines, points, label };
}
