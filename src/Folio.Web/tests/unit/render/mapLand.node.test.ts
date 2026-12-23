// The land under a map (folio-fms; ADR 0878): the right places are land and sea, on every turn of the world, nothing
// runs across the map, and a small view has none.
import { describe, expect, it } from 'vitest';
import { drawMap, parseMap, type MapDrawing } from '../../../src/render/mapDraw';

type Point = readonly [number, number];

/** A map whose view is the box, and the pixel of a place in it (from the box's own drawn corners). */
function view(west: number, south: number, east: number, north: number): { map: MapDrawing; at: (lon: number, lat: number) => Point } {
  const map = drawMap(parseMap(JSON.stringify({ type: 'LineString', coordinates: [[west, south], [(west + east) / 2, north], [east, south]] }), 'geojson'));
  const [a, , b] = (map.lines[0]?.d ?? '').split(/[ML]/).filter((s) => s !== '').map((s) => s.trim().split(' ').map(Number));
  const y = (lat: number): number => Math.log(Math.tan(Math.PI / 4 + (lat * Math.PI) / 360));
  const scale = ((b?.[0] ?? 0) - (a?.[0] ?? 0)) / (((east - west) * Math.PI) / 180);
  return { map, at: (lon, lat) => [(a?.[0] ?? 0) + (((lon - west) * Math.PI) / 180) * scale, (a?.[1] ?? 0) - (y(lat) - y(south)) * scale] };
}

const rings = (path: string): Point[][] =>
  path.split('Z').filter((s) => s !== '').map((s) => s.slice(1).split('L').map((p) => p.split(' ').map(Number) as unknown as Point));

/** Even-odd: whether a pixel is on land. */
function isLand(path: string, [x, y]: Point): boolean {
  let inside = false;
  for (const ring of rings(path)) {
    ring.forEach((p, i) => {
      const q = ring.at(i - 1) ?? p;
      if (p[1] > y !== q[1] > y && x < ((q[0] - p[0]) * (y - p[1])) / (q[1] - p[1]) + p[0]) inside = !inside;
    });
  }

  return inside;
}

describe('the land under a map', () => {
  it('is where the land is, on a map of the world', () => {
    const { map, at } = view(-179, -60, 179, 75);
    for (const [name, lon, lat] of [['Dallas', -97, 33], ['Berlin', 13.4, 52.5], ['Alice Springs', 133.9, -23.7], ['Nairobi', 36.8, -1.3], ['Chukotka', 172, 67]] as const) {
      expect(isLand(map.land, at(lon, lat)), name).toBe(true);
    }

    for (const [name, lon, lat] of [['Atlantic', -40, 30], ['Pacific', -150, 0], ['Indian Ocean', 80, -30], ['Caspian Sea', 50.5, 42], ['north of Fiji', 178, -5]] as const) {
      expect(isLand(map.land, at(lon, lat)), name).toBe(false);
    }
  });

  it('continues across the antimeridian, however the longitudes are written', () => {
    for (const [west, turn] of [[165, 0], [-195, -360]] as const) {
      const { map, at } = view(west, 55, west + 35, 72);
      expect(isLand(map.land, at(178 + turn, 67)), 'Chukotka').toBe(true);
      expect(isLand(map.land, at(195 + turn, 65)), 'Seward Peninsula').toBe(true);
      expect(isLand(map.land, at(182 + turn, 60)), 'Bering Sea').toBe(false);
    }
  });

  it('has no edge that runs across the map', () => {
    // Coasts that cross the line (Chukotka, Fiji) would leave one when read as plain numbers.
    const { map } = view(-179, -60, 179, 75);
    for (const ring of rings(map.land)) {
      ring.forEach((p, i) => {
        const q = ring.at(i - 1) ?? p;
        // Where the land is cut, above or below the frame.
        const isUnseen = (p[1] < 0 && q[1] < 0) || (p[1] > map.height && q[1] > map.height);
        if (!isUnseen) expect(Math.abs(p[0] - q[0]), `${String(p)} to ${String(q)}`).toBeLessThan(40);
      });
    }
  });

  it('stays at the frame and is no longer than the drawing needs', () => {
    for (const [west, south, east, north] of [[-179, -80, 179, 80], [-10, 35, 30, 60], [10, 53, 14, 57]] as const) {
      const { map } = view(west, south, east, north);
      expect(map.land.length).toBeGreaterThan(100);
      expect(map.land.length).toBeLessThan(120_000);
      for (const [x, y] of rings(map.land).flat()) {
        expect(x).toBeGreaterThanOrEqual(-3);
        expect(x).toBeLessThanOrEqual(map.width + 3);
        expect(y).toBeGreaterThanOrEqual(-3);
        expect(y).toBeLessThanOrEqual(map.height + 3);
      }
    }
  });

  it('is left out of a view of a town, and is empty on the open sea', () => {
    expect(drawMap(parseMap('{"type":"Point","coordinates":[13.4,52.5]}', 'geojson')).land).toBe('');
    expect(view(-35, 25, -30, 30).map.land).toBe('');
  });

  it('covers the whole view far from any coast', () => {
    const { map, at } = view(80, 45, 90, 50);
    expect(isLand(map.land, at(85, 47))).toBe(true);
  });
});
