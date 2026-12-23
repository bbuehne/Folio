/**
 * The land under a map (folio-fms; ADR 0878): the coastlines of Natural Earth at 1:50 million (public domain), from the
 * npm package world-atlas. The data is part of the map chunk, so nothing is fetched and a document without a map never
 * loads it. It is decoded when the first map needs it, and kept.
 *
 * {@link landPath} returns the land that lies in the frame as path data, cut at the frame and with no more points than
 * the drawing can show.
 */
import landSource from 'world-atlas/land-50m.json?raw';
import { feature as topojsonFeature } from 'topojson-client';
import type { Position } from './mapDraw';
import { followPolygon } from './mapSeam';

/** The narrowest view, in degrees, that shows the land: below it the simplified coast is visibly off. */
export const MIN_LAND_SPAN = 3;

const FULL_TURN = 2 * Math.PI;
/** How far outside the frame the land is cut, in pixels, so that the cut edges are not seen. */
const MARGIN = 3;
/** Points closer than this to the one before, in pixels, are left out. */
const MIN_STEP = 1;

interface LandPolygon {
  /** The rings in radians of Mercator. */
  readonly rings: readonly (readonly Position[])[];
  readonly minX: number;
  readonly maxX: number;
  readonly minY: number;
  readonly maxY: number;
}

/** A place on the projected plane, and the drawing's scale. */
export interface LandFrame {
  /** Radians of longitude at the left edge of the drawing. */
  readonly left: number;
  /** Radians of Mercator at the top edge. */
  readonly top: number;
  /** Pixels per radian. */
  readonly scale: number;
  readonly width: number;
  readonly height: number;
}

let land: readonly LandPolygon[] | undefined;

function readLand(project: (p: Position) => Position): readonly LandPolygon[] {
  const topology = JSON.parse(landSource) as { objects: { land: unknown } };
  const collection = topojsonFeature(topology, topology.objects.land) as { features: { geometry: { coordinates: Position[][][] } }[] };
  return collection.features
    .flatMap((f) => f.geometry.coordinates)
    .map((polygon) => {
      const rings = followPolygon(polygon).parts.map((ring) => ring.map(project));
      let [minX, maxX, minY, maxY] = [Infinity, -Infinity, Infinity, -Infinity];
      for (const [x, y] of rings.flat()) {
        minX = Math.min(minX, x);
        maxX = Math.max(maxX, x);
        minY = Math.min(minY, y);
        maxY = Math.max(maxY, y);
      }

      return { rings, minX, maxX, minY, maxY };
    });
}

/** The part of a ring on one side of a line parallel to an axis (0: x, 1: y). */
function clip(ring: readonly Position[], axis: 0 | 1, edge: number, side: 1 | -1): readonly Position[] {
  const other = axis === 0 ? 1 : 0;
  const out: Position[] = [];
  let previous = ring.at(-1);
  for (const p of ring) {
    if (previous !== undefined && (previous[axis] - edge) * side >= 0 !== (p[axis] - edge) * side >= 0) {
      const at = previous[other] + ((p[other] - previous[other]) * (edge - previous[axis])) / (p[axis] - previous[axis]);
      out.push(axis === 0 ? [edge, at] : [at, edge]);
    }

    if ((p[axis] - edge) * side >= 0) out.push(p);
    previous = p;
  }

  return out;
}

/** Path data of the land in `frame`; empty when there is none. */
export function landPath(frame: LandFrame, project: (p: Position) => Position, format: (v: number) => string): string {
  land ??= readLand(project);
  const { left, top, scale, width, height } = frame;
  const out: string[] = [];
  for (const polygon of land) {
    if ((top - polygon.minY) * scale < 0 || (top - polygon.maxY) * scale > height) continue;
    const first = Math.ceil((left - polygon.maxX) / FULL_TURN);
    for (let turn = first; (polygon.minX + turn * FULL_TURN - left) * scale <= width; turn++) {
      for (const ring of polygon.rings) {
        let cut: readonly Position[] = ring.map(([x, y]): Position => [(x + turn * FULL_TURN - left) * scale, (top - y) * scale]);
        cut = clip(cut, 0, -MARGIN, 1);
        cut = clip(cut, 0, width + MARGIN, -1);
        cut = clip(cut, 1, -MARGIN, 1);
        cut = clip(cut, 1, height + MARGIN, -1);
        const kept: Position[] = [];
        for (const p of cut) {
          const last = kept.at(-1);
          if (last === undefined || Math.abs(p[0] - last[0]) >= MIN_STEP || Math.abs(p[1] - last[1]) >= MIN_STEP) kept.push(p);
        }

        // An island smaller than the step has one or two points left.
        if (kept.length > 2) out.push(`M${kept.map(([x, y]) => `${format(x)} ${format(y)}`).join('L')}Z`);
      }
    }
  }

  return out.join('');
}
