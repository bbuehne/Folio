/**
 * Shapes at the antimeridian, the line where longitude 180 and -180 meet (folio-56l; ADR 0876).
 *
 * Longitudes jump by about 360 there, so a short line from Fiji to Samoa (`[179, -17], [-172, -14]`) read as plain
 * numbers runs the long way round the world. {@link arrange} makes the longitudes continuous before the map is
 * projected:
 *
 * 1. **Follow.** A step of more than 180 degrees between two neighbours of a line or ring goes the short way: the
 *    positions after it move by 360. A step of exactly 360 along one latitude is left alone (the edge of a world-wide
 *    box, or the equator as one line). A ring that goes round a pole does not close after this; it is closed along the pole.
 * 2. **Gather.** If something touches or crosses the line and all shapes fit within half the world on the round
 *    earth, each moves by whole turns so that they stand next to each other. This also joins shapes that were
 *    already cut at the line, as RFC 7946 3.1.9 asks.
 * 3. **Cut.** Otherwise, if the shapes are now wider than one world, whatever leaves [-180, 180] is cut at the line
 *    and the rest drawn on the other side.
 *
 * Maps with nothing at the line come back unchanged. The work is linear in the positions, apart from sorting the parts.
 */
import type { MapFeature, MapShape, Position } from './mapDraw';

const TURN = 360;
const HALF = 180;
/** A ring wound more than this many degrees is no shape on a map; it stays as written (and cutting stays linear). */
const MAX_RING_SPAN = 2 * TURN;

/** What moves as one: a polygon with its holes, a line or a point. */
export interface Unit {
  readonly parts: readonly (readonly Position[])[];
  readonly min: number;
  readonly max: number;
}

interface Extent {
  min: number;
  max: number;
}

function extentOf(parts: readonly (readonly Position[])[]): Extent {
  const e = { min: Infinity, max: -Infinity };
  for (const part of parts) {
    for (const [lon] of part) {
      if (lon < e.min) e.min = lon;
      if (lon > e.max) e.max = lon;
    }
  }

  return e;
}

function shiftPart(part: readonly Position[], by: number): readonly Position[] {
  return by === 0 ? part : part.map(([lon, lat]): Position => [lon + by, lat]);
}

/** Step 1 for one line or ring: the same array when no step is longer than half a turn. */
function follow(part: readonly Position[]): readonly Position[] {
  let out: Position[] | null = null;
  let offset = 0;
  let previous = part[0] ?? [0, 0];
  for (const [i, [lon, lat]] of part.entries()) {
    const step = lon - previous[0];
    const isWorldWide = Math.abs(step) > TURN || (Math.abs(step) === TURN && lat === previous[1]);
    previous = [lon, lat];
    if (Math.abs(step) > HALF && !isWorldWide) {
      offset -= Math.sign(step) * TURN;
      out ??= part.slice(0, i);
    }

    out?.push([lon + offset, lat]);
  }

  return out ?? part;
}

function followRing(ring: readonly Position[]): readonly Position[] {
  const first = ring[0];
  const last = ring.at(-1);
  if (first === undefined || last === undefined) return ring;
  // The closing edge can cross the line too, so an open ring is closed first.
  const closed = first[0] === last[0] && first[1] === last[1] ? ring : [...ring, first];
  const out = follow(closed);
  if (out === closed) return ring;
  const { min, max } = extentOf([out]);
  if (max - min > MAX_RING_SPAN) return ring;
  const start = out[0];
  const end = out.at(-1);
  if (start === undefined || end === undefined || start[0] === end[0]) return out;
  let sum = 0;
  for (const [, lat] of out) sum += lat;
  const pole = sum < 0 ? -90 : 90;
  return [...out, [end[0], pole], [start[0], pole]];
}

/** A polygon's rings, each hole on the same turn as the outer ring. */
export function followPolygon(rings: readonly (readonly Position[])[]): Unit {
  const [outer, ...holes] = rings.map(followRing);
  if (outer === undefined) return { parts: rings, ...extentOf(rings) };
  const { min, max } = extentOf([outer]);
  const placed = holes.map((hole) => {
    const h = extentOf([hole]);
    return shiftPart(hole, Math.round(((min + max) / 2 - (h.min + h.max) / 2) / TURN) * TURN);
  });
  return { parts: [outer, ...placed], min, max };
}

function unitsOf(shape: MapShape): Unit[] {
  if (shape.kind !== 'area') {
    return shape.parts.map((p) => {
      const parts = [shape.kind === 'line' ? follow(p) : p];
      return { parts, ...extentOf(parts) };
    });
  }

  const out: Unit[] = [];
  let at = 0;
  for (const count of shape.rings ?? [shape.parts.length]) {
    if (count > 0) out.push(followPolygon(shape.parts.slice(at, at + count)));
    at += count;
  }

  return out;
}

function mod(v: number): number {
  return ((v % TURN) + TURN) % TURN;
}

/** Step 2: the longitude the shapes start at when they fit within half the world, or null. */
function gatherFrom(units: readonly Unit[], span: number): number | null {
  const spans = units.map((u) => ({ from: mod(u.min), to: mod(u.min) + u.max - u.min })).sort((a, b) => a.from - b.from);
  let reach = -Infinity;
  for (const s of spans) reach = Math.max(reach, s.to - TURN);
  let gap = 0;
  let start = 0;
  for (const s of spans) {
    if (s.from - reach > gap) {
      gap = s.from - reach;
      start = s.from;
    }

    reach = Math.max(reach, s.to);
  }

  return gap >= HALF && TURN - gap < span ? start : null;
}

/** Which turn of the world a longitude is on: 0 for [-180, 180). */
function turnOf(lon: number): number {
  return Math.floor((lon + HALF) / TURN);
}

function latitudeAt(a: Position, b: Position, lon: number): number {
  return a[1] + ((b[1] - a[1]) * (lon - a[0])) / (b[0] - a[0]);
}

/** Step 3 for a line: its pieces, each within [-180, 180]. */
function cutLine(line: readonly Position[]): (readonly Position[])[] {
  const out: Position[][] = [];
  let piece: Position[] = [];
  let turn = 0;
  line.forEach((p, i) => {
    const previous = line[i - 1];
    if (previous === undefined) {
      // A line that starts on the line itself belongs to the side it goes to.
      const next = line[1] ?? p;
      turn = turnOf(p[0]);
      if (next[0] < p[0] && mod(p[0] + HALF) === 0) turn--;
    } else {
      for (;;) {
        const low = turn * TURN - HALF;
        const edge = p[0] > low + TURN ? low + TURN : p[0] < low ? low : null;
        if (edge === null) break;
        const lat = latitudeAt(previous, p, edge);
        piece.push([edge - turn * TURN, lat]);
        out.push(piece);
        turn += edge === low ? -1 : 1;
        piece = [[edge - turn * TURN, lat]];
      }
    }

    piece.push([p[0] - turn * TURN, p[1]]);
  });
  out.push(piece);
  return out.filter((part) => part.length > 1);
}

/** The part of a ring on one side of the meridian `edge` (Sutherland and Hodgman's clipping). */
function clipRing(ring: readonly Position[], edge: number, side: 1 | -1): readonly Position[] {
  const inside = (p: Position): boolean => (p[0] - edge) * side >= 0;
  const out: Position[] = [];
  let previous = ring.at(-1);
  for (const p of ring) {
    if (previous !== undefined && inside(previous) !== inside(p)) out.push([edge, latitudeAt(previous, p, edge)]);
    if (inside(p)) out.push(p);
    previous = p;
  }

  return out;
}

/** Step 3 for a polygon's ring. */
function cutRing(ring: readonly Position[]): (readonly Position[])[] {
  const { min, max } = extentOf([ring]);
  const out: (readonly Position[])[] = [];
  for (let turn = turnOf(min); turn * TURN - HALF < max; turn++) {
    const low = turn * TURN - HALF;
    const piece = clipRing(clipRing(ring, low, 1), low + TURN, -1);
    const e = extentOf([piece]);
    if (piece.length > 2 && e.max > e.min) out.push(shiftPart(piece, -turn * TURN));
  }

  return out;
}

function cutUnit(unit: Unit, kind: MapShape['kind']): (readonly Position[])[] {
  if (unit.min >= -HALF && unit.max <= HALF) return [...unit.parts];
  if (kind === 'line') return unit.parts.flatMap(cutLine);
  if (kind === 'area') return unit.parts.flatMap(cutRing);
  return unit.parts.map((p) => shiftPart(p, -turnOf(unit.min) * TURN));
}

/** `features` with continuous longitudes around the antimeridian (see the top of this file). */
export function arrange(features: readonly MapFeature[]): readonly MapFeature[] {
  const units = features.map((f) => f.shapes.map(unitsOf));
  const all = units.flat(2);
  let min = Infinity;
  let max = -Infinity;
  for (const u of all) {
    min = Math.min(min, u.min);
    max = Math.max(max, u.max);
  }

  if (min > -HALF && max < HALF) return features;
  const start = gatherFrom(all, max - min);
  const isCut = start === null && max - min > TURN;
  const partsOf = (unit: Unit, kind: MapShape['kind']): readonly (readonly Position[])[] => {
    if (isCut) return cutUnit(unit, kind);
    if (start === null) return unit.parts;
    const by = Math.round((start + mod(mod(unit.min) - start) - unit.min) / TURN) * TURN;
    return unit.parts.map((p) => shiftPart(p, by));
  };
  return features.map((f, i) => ({
    ...f,
    shapes: f.shapes.map((s, j) => ({ kind: s.kind, parts: (units[i]?.[j] ?? []).flatMap((u) => partsOf(u, s.kind)) })),
  }));
}
