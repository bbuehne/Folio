// Map shapes at the antimeridian (folio-56l; ADR 0876): followed the short way, gathered side by side, or cut at the
// line when the map covers the world.
import { describe, expect, it } from 'vitest';
import { drawMap, MAP_LIMITS, parseMap, type MapFeature, type Position } from '../../../src/render/mapDraw';
import { arrange } from '../../../src/render/mapSeam';

type Geometry = Readonly<Record<string, unknown>>;

const parse = (...geometries: Geometry[]): MapFeature[] => parseMap(JSON.stringify({ type: 'GeometryCollection', geometries }), 'geojson');
/** The parts of every shape after the arrangement, in order. */
const parts = (...geometries: Geometry[]): (readonly Position[])[] => arrange(parse(...geometries)).flatMap((f) => f.shapes.flatMap((s) => [...s.parts]));
const line = (...coordinates: number[][]): Geometry => ({ type: 'LineString', coordinates });
const polygon = (...coordinates: number[][][]): Geometry => ({ type: 'Polygon', coordinates });
const point = (lon: number, lat: number): Geometry => ({ type: 'Point', coordinates: [lon, lat] });
const box = (west: number, south: number, east: number, north: number): number[][] => [[west, south], [east, south], [east, north], [west, north], [west, south]];
const width = (list: readonly (readonly Position[])[]): number => {
  const lons = list.flat().map((p) => p[0]);
  return Math.max(...lons) - Math.min(...lons);
};
/** The area of a ring in square degrees. */
const areaOf = (ring: readonly Position[]): number => {
  let sum = 0;
  ring.forEach((p, i) => {
    const q = ring[(i + 1) % ring.length] ?? p;
    sum += p[0] * q[1] - q[0] * p[1];
  });
  return Math.abs(sum / 2);
};

const WORLD = box(-180, -60, 180, 60);

describe('a shape that crosses the line', () => {
  it('a line goes the short way, in both directions', () => {
    expect(parts(line([170, 0], [-170, 10]))).toEqual([[[170, 0], [190, 10]]]);
    expect(width(parts(line([-170, 0], [170, 10])))).toBe(20);
    expect(width(parts(line([170, 0], [-170, 1], [170, 2], [-170, 3])))).toBe(20);
  });

  it('a polygon keeps its size, closed or not', () => {
    const closed = parts(polygon(box(170, -20, -170, -10)));
    expect(width(closed)).toBe(20);
    expect(areaOf(closed[0] ?? [])).toBe(200);
    const open = parts(polygon([[-170, -20], [-170, -10], [170, -10], [170, -20]]));
    expect(areaOf(open[0] ?? [])).toBe(200);
  });

  it('a hole stays inside its polygon, whichever side it was written on', () => {
    for (const hole of [box(172, -18, 176, -12), box(-176, -18, -172, -12)]) {
      const [outer, inner] = parts(polygon(box(170, -20, -170, -10), hole));
      const lons = (outer ?? []).map((p) => p[0]);
      for (const [lon] of inner ?? []) {
        expect(lon).toBeGreaterThan(Math.min(...lons));
        expect(lon).toBeLessThan(Math.max(...lons));
      }
    }
  });

  it('a ring round a pole is closed along the pole', () => {
    const ring = [[0, -70], [90, -70], [180, -70], [-90, -70], [0, -70]];
    const [south] = parts(polygon(ring));
    expect(areaOf(south ?? [])).toBe(360 * 20);
    const [north] = parts(polygon(ring.map(([lon = 0, lat = 0]) => [lon, -lat])));
    expect(areaOf(north ?? [])).toBe(360 * 20);
  });

  it('fills the frame when drawn, instead of a strip across the world', () => {
    const d = drawMap(parse(polygon(box(177, -19, -178, -16))));
    const xs = [...(d.areas[0]?.d ?? '').matchAll(/[ML](-?[\d.]+)/g)].map((m) => Number(m[1]));
    expect(Math.min(...xs)).toBe(20);
    expect(Math.max(...xs)).toBe(620);
    const y = [...(d.areas[0]?.d ?? '').matchAll(/[ML]-?[\d.]+ (-?[\d.]+)/g)].map((m) => Number(m[1]));
    expect(Math.max(...y) - Math.min(...y)).toBeGreaterThan(300);
  });
});

describe('shapes on both sides of the line', () => {
  it('halves already cut at the line stand together again', () => {
    const list = parts({ type: 'MultiPolygon', coordinates: [[box(177, -19, 180, -16)], [box(-180, -19, -178, -16)]] });
    expect(width(list)).toBe(5);
  });

  it('points beside a crossing line come along', () => {
    const list = parts(line([178, -18], [-172, -14]), point(178, -18), point(-172, -14));
    expect(width(list)).toBe(10);
  });

  it('nothing moves when no shape is at the line', () => {
    const features = parse(point(-74, 40.7), point(139.7, 35.7), line([-100, 0], [80, 0]));
    expect(arrange(features)).toBe(features);
  });

  it('longitudes counted from 0 to 360 stay as written', () => {
    expect(parts(line([170, 0], [200, 0]), point(210, 5))).toEqual([[[170, 0], [200, 0]], [[210, 5]]]);
  });
});

describe('a map of the whole world', () => {
  it('a world-wide box and the equator as one line are not taken for crossings', () => {
    expect(parts(polygon(WORLD))).toEqual([WORLD]);
    expect(parts(line([-180, 0], [180, 0]))).toEqual([[[-180, 0], [180, 0]]]);
  });

  it('a step of exactly one turn between two latitudes is a crossing', () => {
    // As in Natural Earth's coast of Fiji: one point on the line, the next on its other side.
    const island = [[179.4, -16.8], [180, -16.5], [-180, -16.4], [179.5, -16.2], [179.4, -16.8]];
    expect(width(parts(polygon(island)))).toBeCloseTo(0.6, 9);
    expect(width(parts(line([170, 0], [180, 5], [-180, 5.1], [-170, 10])))).toBe(20);
  });

  it('cuts a crossing line where it meets the edge', () => {
    const [, ...pieces] = parts(polygon(WORLD), line([170, 0], [-170, 10]));
    expect(pieces).toEqual([[[170, 0], [180, 5]], [[-180, 5], [-170, 10]]]);
    const [, ...back] = parts(polygon(WORLD), line([-170, 0], [170, 10]));
    expect(back).toEqual([[[-170, 0], [-180, 5]], [[180, 5], [170, 10]]]);
  });

  it('a line that starts or ends on the edge is not cut to a bare point', () => {
    expect(parts(polygon(WORLD), line([180, 0], [170, 0]), line([190, 1], [180, 1])).slice(1)).toEqual([[[180, 0], [170, 0]], [[-170, 1], [-180, 1]]]);
  });

  it('cuts a crossing polygon and its hole, and keeps their area', () => {
    const [, ...pieces] = parts(polygon(WORLD), polygon(box(170, -20, -170, -10), box(175, -18, -175, -12)));
    expect(pieces).toHaveLength(4);
    expect(pieces.map(areaOf).reduce((a, b) => a + b)).toBe(200 + 60);
    for (const [lon] of pieces.flat()) expect(Math.abs(lon)).toBeLessThanOrEqual(180);
  });

  it('a point past the edge is drawn on the other side', () => {
    expect(parts(polygon(WORLD), point(190, 3)).at(-1)).toEqual([[-170, 3]]);
  });
});

it('winding round the world many times stays quick and within bounds', () => {
  const winding = Array.from({ length: MAP_LIMITS.positions / 2 - 10 }, (_, i) => [((i * 170) % 360) - 180, (i % 100) - 50]);
  const start = performance.now();
  const list = parts(line(...winding), polygon(winding));
  expect(performance.now() - start).toBeLessThan(5000);
  for (const part of list) for (const [lon] of part) expect(Math.abs(lon)).toBeLessThanOrEqual(180);
});
