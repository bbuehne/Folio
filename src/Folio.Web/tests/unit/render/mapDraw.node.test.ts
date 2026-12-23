// The DOM-free half of map blocks (folio-7aq.9; ADR 0330 to 0332): parsing and checking GeoJSON and TopoJSON
// fences, the reader-facing errors, the limits, the projection and fit, the graticule, the text of feature
// properties, and the map scope allowlist the drawing must pass.
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { describe, expect, it } from 'vitest';
import { drawMap, MAP_LIMITS, MAP_WIDTH, MapError, parseMap, describeProperties, type MapDrawing } from '../../../src/render/mapDraw';
import { isMapLanguage, mapAttributeNames, mapAttributeValue, MAP_TAGS } from '../../../src/render/mapPolicy';
import { blockKindOf, isScopedTag, scopedAttributeValue, scopedStyleText, sanitizeScopedStyle } from '../../../src/render/blockPolicy';

const ROOT = resolve(import.meta.dirname, '../../../../..');
const fixture = (...parts: string[]): string => readFileSync(resolve(ROOT, 'fixtures', ...parts), 'utf8');

/** The fences of `language` in a Markdown text. */
function fences(markdown: string, language: string): string[] {
  const out: string[] = [];
  const re = new RegExp('^```' + language + '\\r?\\n([\\s\\S]*?)\\r?\\n```', 'gm');
  for (const m of markdown.matchAll(re)) out.push(m[1] ?? '');
  return out;
}

const draw = (text: string, language: 'geojson' | 'topojson' = 'geojson'): MapDrawing => drawMap(parseMap(text, language));
const error = (text: string, language: 'geojson' | 'topojson' = 'geojson'): string => {
  try {
    parseMap(text, language);
  } catch (e) {
    expect(e).toBeInstanceOf(MapError);
    return (e as Error).message;
  }

  throw new Error('expected a MapError');
};

const NUMBERS = /-?\d+(?:\.\d+)?/g;

/** Every number of the drawing's path data and circles lies inside the frame. */
function expectInFrame(d: MapDrawing): void {
  const coordinates = (path: string): number[][] => {
    const pairs: number[][] = [];
    for (const segment of path.split(/[MLZ]/).map((s) => s.trim()).filter((s) => s.length > 0)) {
      const [x, y] = (segment.match(NUMBERS) ?? []).map(Number);
      pairs.push([x ?? NaN, y ?? NaN]);
    }

    return pairs;
  };
  for (const shape of [...d.areas, ...d.lines]) {
    for (const [x, y] of coordinates(shape.d)) {
      expect(x).toBeGreaterThanOrEqual(0);
      expect(x).toBeLessThanOrEqual(d.width);
      expect(y).toBeGreaterThanOrEqual(0);
      expect(y).toBeLessThanOrEqual(d.height);
    }
  }

  for (const p of d.points) {
    expect(Number(p.cx)).toBeGreaterThanOrEqual(0);
    expect(Number(p.cx)).toBeLessThanOrEqual(d.width);
    expect(Number(p.cy)).toBeGreaterThanOrEqual(0);
    expect(Number(p.cy)).toBeLessThanOrEqual(d.height);
  }
}

/** The drawing's values pass the map scope's attribute grammar unchanged. */
function expectAllowed(d: MapDrawing): void {
  const ok = (tag: string, name: string, value: string): void => {
    expect(mapAttributeValue(tag, name, value, false), `${tag} ${name}="${value.slice(0, 60)}"`).toBe(value);
  };
  ok('svg', 'viewBox', `0 0 ${String(d.width)} ${String(d.height)}`);
  ok('svg', 'width', String(d.width));
  ok('svg', 'height', String(d.height));
  ok('svg', 'aria-label', d.label);
  ok('path', 'd', d.graticule);
  ok('path', 'd', d.land);
  for (const a of d.areas) ok('path', 'd', a.d);
  for (const l of d.lines) ok('path', 'd', l.d);
  for (const p of d.points) {
    ok('circle', 'cx', p.cx);
    ok('circle', 'cy', p.cy);
  }
}

describe('map fences in the fixtures', () => {
  it('geojson.md: a FeatureCollection (point, polygon, line) and a bare geometry draw', () => {
    const [collection, bare] = fences(fixture('markdown', 'geojson.md'), 'geojson');
    const d = draw(collection ?? '');
    expect(d.areas).toHaveLength(1);
    expect(d.lines).toHaveLength(1);
    expect(d.points).toHaveLength(1);
    expect(d.width).toBe(MAP_WIDTH);
    expect(d.label).toBe('Map of 3 features: 1 area, 1 line, 1 point. Dallas; A rough box; A line');
    expect(d.points[0]?.title).toBe('name: Dallas');
    expect(d.areas[0]?.d.startsWith('M')).toBe(true);
    expect(d.areas[0]?.d.endsWith('Z')).toBe(true);
    expect(d.graticule.length).toBeGreaterThan(0);
    expectInFrame(d);
    expectAllowed(d);

    const point = draw(bare ?? '');
    expect(point.points).toEqual([{ cx: '320', cy: String(point.height / 2), title: null }]);
    expect(point.label).toBe('Map of 1 feature: 1 point.');
    expectAllowed(point);
  });

  it('topojson.md: shared arcs decode into two adjoining polygons', () => {
    const [topology] = fences(fixture('markdown', 'topojson.md'), 'topojson');
    const features = parseMap(topology ?? '', 'topojson');
    expect(features.map((f) => f.name)).toEqual(['West', 'East']);
    const d = drawMap(features);
    expect(d.areas).toHaveLength(2);
    // The shared edge (arc 1, x = 10) is in both rings: the East ring walks it reversed.
    const xs = d.areas.map((a) => new Set((a.d.match(/[ML](-?[\d.]+)/g) ?? []).map((s) => s.slice(1))));
    const shared = [...(xs[0] ?? [])].filter((x) => xs[1]?.has(x));
    expect(shared).toHaveLength(1);
    expectInFrame(d);
    expectAllowed(d);
  });

  it('kitchen-sink.md: its GeoJSON and TopoJSON fences draw', () => {
    const md = fixture('markdown', 'kitchen-sink.md');
    expect(draw(fences(md, 'geojson')[0] ?? '').areas).toHaveLength(1);
    expect(draw(fences(md, 'topojson')[0] ?? '', 'topojson').areas).toHaveLength(1);
  });

  it('geojson-malformed.md: every fence is a reader-facing error', () => {
    const md = fixture('broken', 'geojson-malformed.md');
    const geo = fences(md, 'geojson');
    expect(geo).toHaveLength(3);
    expect(error(geo[0] ?? '')).toMatch(/^The map is not valid JSON: /);
    expect(error(geo[1] ?? '')).toContain('"Teleporter" is not a GeoJSON geometry type');
    expect(error(geo[2] ?? '')).toBe('The position [500,0] is outside the longitude/latitude range; GeoJSON positions are WGS 84 degrees, [longitude, latitude].');
    expect(error(fences(md, 'topojson')[0] ?? '', 'topojson')).toBe('The TopoJSON arc index 7 is out of range (the topology has 0 arcs).');
  });
});

describe('parseMap', () => {
  it('accepts every geometry type, Features without geometry and nested collections', () => {
    const features = parseMap(
      JSON.stringify({
        type: 'FeatureCollection',
        features: [
          { type: 'Feature', properties: null, geometry: { type: 'MultiPoint', coordinates: [[0, 0], [1, 1]] } },
          { type: 'Feature', properties: {}, geometry: { type: 'MultiLineString', coordinates: [[[0, 0], [1, 0]], [[0, 1], [1, 1]]] } },
          { type: 'Feature', properties: { name: 'Hole' }, geometry: { type: 'Polygon', coordinates: [[[0, 0], [4, 0], [4, 4], [0, 4], [0, 0]], [[1, 1], [2, 1], [2, 2], [1, 1]]] } },
          { type: 'Feature', properties: { title: 'Two' }, geometry: { type: 'MultiPolygon', coordinates: [[[[0, 0], [1, 0], [1, 1], [0, 0]]], [[[2, 2], [3, 2], [3, 3], [2, 2]]]] } },
          { type: 'Feature', properties: { name: 'nowhere' }, geometry: null },
          { type: 'Feature', geometry: { type: 'GeometryCollection', geometries: [{ type: 'Point', coordinates: [5, 5, 120] }, { type: 'GeometryCollection', geometries: [{ type: 'LineString', coordinates: [[5, 5], [6, 6]] }] }] } },
        ],
      }),
      'geojson',
    );
    expect(features).toHaveLength(5); // the feature without geometry is not drawn
    expect(features[2]?.shapes[0]?.parts).toHaveLength(2); // outer ring and hole
    expect(features[3]?.name).toBe('Two');
    expect(features[3]?.shapes[0]?.parts).toHaveLength(2);
    expect(features[4]?.shapes.map((s) => s.kind)).toEqual(['point', 'line']);
    const d = drawMap(features);
    expect(d.label).toBe('Map of 5 features: 2 areas, 2 lines, 3 points. Hole; Two');
    expect(d.points).toHaveLength(3);
  });

  it('decodes quantized TopoJSON with a transform, and points', () => {
    const topology = {
      type: 'Topology',
      transform: { scale: [0.001, 0.001], translate: [-100, 30] },
      objects: {
        shape: { type: 'Polygon', arcs: [[0]], properties: { name: 'Quantized' } },
        spot: { type: 'Point', coordinates: [500, 500] },
      },
      arcs: [[[0, 0], [1000, 0], [0, 1000], [-1000, 0], [0, -1000]]],
    };
    const features = parseMap(JSON.stringify(topology), 'topojson');
    expect(features).toHaveLength(2);
    const ring = features[0]?.shapes[0]?.parts[0];
    expect(ring?.[0]).toEqual([-100, 30]);
    expect(ring?.[2]?.[0]).toBeCloseTo(-99, 9);
    expect(ring?.[2]?.[1]).toBeCloseTo(31, 9);
    expect(features[1]?.shapes[0]?.parts[0]?.[0]?.[0]).toBeCloseTo(-99.5, 9);
  });

  it.each([
    ['empty fence', '  \n', 'The map fence is empty.'],
    ['not JSON at all', '<script>window.__pwned=1</script>', /^The map is not valid JSON: /],
    ['a JSON array', '[1, 2]', 'The map must be a GeoJSON object (a FeatureCollection, a Feature or a geometry).'],
    ['a JSON string', '"FeatureCollection"', 'The map must be a GeoJSON object (a FeatureCollection, a Feature or a geometry).'],
    ['FeatureCollection without features', '{"type":"FeatureCollection"}', 'A FeatureCollection needs a "features" array.'],
    ['a member that is not a Feature', '{"type":"FeatureCollection","features":[{"type":"Point","coordinates":[0,0]}]}', /^Each member of "features" must be a Feature/],
    ['Feature without geometry member', '{"type":"Feature","properties":{}}', 'A Feature needs a "geometry" member (null for none).'],
    ['position as a string', '{"type":"Point","coordinates":"0,0"}', /^A position must be an array of two numbers/],
    ['position with one number', '{"type":"Point","coordinates":[1]}', /^A position must be an array of two numbers/],
    ['position with a string number', '{"type":"Point","coordinates":["1", 2]}', /^A position must be an array of two numbers/],
    ['huge coordinates', '{"type":"Point","coordinates":[1e308, 1e308]}', /is outside the longitude\/latitude range/],
    ['latitude out of range', '{"type":"LineString","coordinates":[[0, 0], [0, 91]]}', /is outside the longitude\/latitude range/],
    ['line with one position', '{"type":"LineString","coordinates":[[0, 0]]}', 'A LineString needs at least 2 positions; found 1.'],
    ['ring with two positions', '{"type":"Polygon","coordinates":[[[0, 0], [1, 1]]]}', 'A polygon ring needs at least 3 positions; found 2.'],
    ['GeometryCollection without geometries', '{"type":"GeometryCollection"}', 'A GeometryCollection needs a "geometries" array.'],
    ['nothing to draw', '{"type":"FeatureCollection","features":[]}', 'The map has nothing to draw (no geometry).'],
    ['a topojson fence holding GeoJSON', '{"type":"Point","coordinates":[0,0]}', 'A topojson fence must hold a TopoJSON object of type "Topology".'],
  ])('%s is a MapError', (_name, text, expected) => {
    const language = _name.startsWith('a topojson fence') ? 'topojson' : 'geojson';
    if (typeof expected === 'string') expect(error(text, language)).toBe(expected);
    else expect(error(text, language)).toMatch(expected);
  });

  it.each([
    ['no objects', '{"type":"Topology","arcs":[]}', 'A TopoJSON Topology needs an "objects" object.'],
    ['no arcs', '{"type":"Topology","objects":{}}', 'A TopoJSON Topology needs an "arcs" array.'],
    ['negative arc index out of range', '{"type":"Topology","objects":{"o":{"type":"LineString","arcs":[-3]}},"arcs":[[[0,0],[1,1]]]}', 'The TopoJSON arc index -3 is out of range (the topology has 1 arcs).'],
    ['fractional arc index', '{"type":"Topology","objects":{"o":{"type":"LineString","arcs":[0.5]}},"arcs":[[[0,0],[1,1]]]}', 'A TopoJSON arc index must be an integer; found 0.5.'],
    ['arcs of a polygon not nested', '{"type":"Topology","objects":{"o":{"type":"Polygon","arcs":[0]}},"arcs":[[[0,0],[1,1]]]}', 'The "arcs" of a TopoJSON Polygon must be an array.'],
    ['bad transform', '{"type":"Topology","transform":{"scale":[1],"translate":[0,0]},"objects":{},"arcs":[]}', 'The TopoJSON transform\'s "scale" must be two numbers.'],
    ['arc position not numbers', '{"type":"Topology","objects":{},"arcs":[[["a","b"]]]}', /^A TopoJSON arc position must be numbers/],
    ['unknown object type', '{"type":"Topology","objects":{"o":{"type":"Sphere"}},"arcs":[]}', '"Sphere" is not a TopoJSON geometry type.'],
    ['decoded positions out of range', '{"type":"Topology","transform":{"scale":[1,1],"translate":[0,0]},"objects":{"o":{"type":"LineString","arcs":[0]}},"arcs":[[[0,0],[1000,0]]]}', /is outside the longitude\/latitude range/],
  ])('TopoJSON with %s is a MapError', (_name, text, expected) => {
    if (typeof expected === 'string') expect(error(text, 'topojson')).toBe(expected);
    else expect(error(text, 'topojson')).toMatch(expected);
  });

  it('caps the source size, the positions, the features and the nesting', () => {
    expect(error(' '.repeat(MAP_LIMITS.source + 1))).toMatch(/too large to draw/);
    const many = Array.from({ length: MAP_LIMITS.positions + 1 }, (_, i) => [(i % 360) - 180, 0]);
    expect(error(JSON.stringify({ type: 'MultiPoint', coordinates: many }))).toBe('The map has more than 200,000 positions; it is too large to draw.');
    const features = Array.from({ length: MAP_LIMITS.features + 1 }, () => ({ type: 'Feature', properties: null, geometry: { type: 'Point', coordinates: [0, 0] } }));
    expect(error(JSON.stringify({ type: 'FeatureCollection', features }))).toBe('The map has more than 20,000 features; it is too large to draw.');
    let nested: unknown = { type: 'Point', coordinates: [0, 0] };
    for (let i = 0; i < MAP_LIMITS.depth + 1; i++) nested = { type: 'GeometryCollection', geometries: [nested] };
    expect(error(JSON.stringify(nested))).toBe('GeometryCollections are nested more than 8 deep.');
  });

  it('treats __proto__ and constructor keys as plain data and pollutes nothing', () => {
    const text = '{"type":"Feature","__proto__":{"type":"FeatureCollection","polluted":true},"properties":{"__proto__":{"isAdmin":true},"constructor":"x","name":"Proto"},"geometry":{"type":"Point","coordinates":[1,2],"__proto__":{"type":"Polygon"}}}';
    const features = parseMap(text, 'geojson');
    expect(features).toHaveLength(1);
    expect(features[0]?.shapes[0]?.kind).toBe('point');
    expect(features[0]?.title).toBe('__proto__: {"isAdmin":true}\nconstructor: x\nname: Proto');
    expect(({} as Record<string, unknown>)['polluted']).toBeUndefined();
    expect(({} as Record<string, unknown>)['isAdmin']).toBeUndefined();
    // A Topology whose objects include __proto__ decodes it as an ordinary object.
    const topo = parseMap('{"type":"Topology","objects":{"__proto__":{"type":"Point","coordinates":[3,4],"properties":{"name":"P"}}},"arcs":[]}', 'topojson');
    expect(topo.map((f) => f.name)).toEqual(['P']);
    expect(({} as Record<string, unknown>)['type']).toBeUndefined();
  });
});

describe('describeProperties', () => {
  it('keeps markup as text, flattens values and caps the length', () => {
    const { title, name } = describeProperties({
      name: '<img src=x onerror=window.__pwned=1>',
      link: 'javascript:window.__pwned=1',
      nested: { a: [1, 2], b: null },
      flag: true,
      nothing: null,
      control: 'a\u0000b\u2028c',
    });
    expect(name).toBe('<img src=x onerror=window.__pwned=1>');
    expect(title).toBe('name: <img src=x onerror=window.__pwned=1>\nlink: javascript:window.__pwned=1\nnested: {"a":[1,2],"b":null}\nflag: true\nnothing: null\ncontrol: a b c');
    const many = describeProperties(Object.fromEntries(Array.from({ length: 20 }, (_, i) => [`k${String(i)}`, 'v'.repeat(500)])));
    const lines = many.title?.split('\n') ?? [];
    expect(lines).toHaveLength(13);
    expect(lines.at(-1)).toBe('(8 more)');
    expect(lines[0]?.length).toBe('k0: '.length + 200 + 1);
    expect(describeProperties('text')).toEqual({ title: null, name: null });
    expect(describeProperties([1, 2])).toEqual({ title: null, name: null });
    expect(describeProperties({})).toEqual({ title: null, name: null });
  });
});

describe('drawMap', () => {
  it('fits a wide shape to the width and a tall one to the maximum height, centred', () => {
    const wide = draw('{"type":"LineString","coordinates":[[-100, 40], [-80, 40.1]]}');
    expect(wide.width).toBe(640);
    expect(wide.height).toBe(200); // the minimum height
    expect(wide.lines[0]?.d).toMatch(/^M20 /);
    const tall = draw('{"type":"LineString","coordinates":[[10, -40], [10.5, 40]]}');
    expect(tall.height).toBe(440);
    const [first, second] = (tall.lines[0]?.d.match(/[ML](-?[\d.]+) (-?[\d.]+)/g) ?? []).map((s) => s.slice(1).split(' ').map(Number));
    expect(first?.[1]).toBe(420); // 20 px padding at the bottom
    expect(second?.[1]).toBe(20);
    expectInFrame(tall);
  });

  it('draws a world-wide polygon with a coarse graticule, and drops repeated points after rounding', () => {
    const d = draw('{"type":"Polygon","coordinates":[[[-180,-80],[180,-80],[180,80],[-180,80],[-180,-80]]]}');
    expectInFrame(d);
    expectAllowed(d);
    const lines = d.graticule.split('M').filter((s) => s.length > 0);
    expect(lines.length).toBeGreaterThan(4);
    expect(lines.length).toBeLessThanOrEqual(80);
    const dense = draw(JSON.stringify({ type: 'LineString', coordinates: [[0, 0], [0.0000001, 0], [0.0000002, 0], [10, 10]] }));
    expect(dense.lines[0]?.d.split('L')).toHaveLength(2);
  });

  it('writes no exponent, no -0 and at most one decimal', () => {
    const d = draw('{"type":"MultiPoint","coordinates":[[0.000001,0],[-0.000001,0],[179.99,85],[-179.99,-85]]}');
    for (const value of [d.graticule, ...d.points.flatMap((p) => [p.cx, p.cy])]) {
      expect(value).not.toMatch(/e|-0(?![.\d])|\.\d\d/);
    }

    expectAllowed(d);
  });
});

describe('the map scope allowlist (mapPolicy.ts, ADR 0332)', () => {
  it('opens for the map kind and the fence languages only', () => {
    expect(blockKindOf('map')).toBe('map');
    expect(isMapLanguage('geojson')).toBe(true);
    expect(isMapLanguage('topojson')).toBe(true);
    expect(isMapLanguage('GeoJSON')).toBe(false);
    expect(isMapLanguage('json')).toBe(false);
  });

  it('allows only presentational SVG tags', () => {
    expect([...MAP_TAGS].sort()).toEqual(['circle', 'div', 'g', 'path', 'pre', 'rect', 'svg', 'title']);
    for (const tag of ['a', 'image', 'use', 'style', 'script', 'foreignObject', 'animate', 'set', 'filter', 'iframe', 'img', 'text']) expect(isScopedTag('map', tag)).toBe(false);
  });

  it('refuses handlers, styles, URLs, ids and values outside the grammars', () => {
    const refused: [string, string, string][] = [
      ['svg', 'onload', 'x()'],
      ['circle', 'onmouseover', 'x()'],
      ['path', 'style', 'fill:red'],
      ['path', 'href', 'https://evil.test/'],
      ['path', 'xlink:href', '#x'],
      ['path', 'id', 'x'],
      ['path', 'fill', 'url(https://evil.test/)'],
      ['path', 'd', 'M0 0 L1 1 url(x)'],
      ['path', 'd', 'M0,0 C1 1 2 2 3 3'],
      ['path', 'fill-rule', 'nonzero'],
      ['circle', 'r', '1e9'],
      ['circle', 'cx', 'calc(1px)'],
      ['rect', 'x', '-0.25'],
      ['svg', 'viewBox', '0 0 640 480 1'],
      ['svg', 'role', 'button'],
      ['svg', 'aria-label', 'x'.repeat(4097)],
      ['svg', 'class', 'folio-preview evil'],
      ['title', 'class', 'x'],
    ];
    for (const [tag, name, value] of refused) expect(mapAttributeValue(tag, name, value, false), `${tag} ${name}`).toBeNull();
    expect(mapAttributeValue('path', 'd', 'M'.repeat(4_000_001), false)).toBeNull();
    expect(sanitizeScopedStyle('map', 'fill: red')).toBeNull();
    expect(scopedStyleText('map', 'path { fill: red }')).toBeNull();
    for (const name of mapAttributeNames()) expect(name).not.toMatch(/^(?:on|href|src|xlink|style$|id$)/);
  });

  it('keeps the root attributes on the root only', () => {
    expect(scopedAttributeValue('map', 'div', 'data-folio-block', 'map', true)).toBe('map');
    expect(scopedAttributeValue('map', 'div', 'data-folio-block', 'vega', true)).toBeNull();
    expect(scopedAttributeValue('map', 'svg', 'data-folio-block', 'map', false)).toBeNull();
    expect(scopedAttributeValue('map', 'div', 'data-folio-lang', 'topojson', true)).toBe('topojson');
    expect(scopedAttributeValue('map', 'div', 'data-folio-lang', 'vega', true)).toBeNull();
    expect(scopedAttributeValue('map', 'div', 'data-source-start', '12', true)).toBe('12');
    expect(scopedAttributeValue('map', 'div', 'data-source-start', '12', false)).toBeNull();
    expect(scopedAttributeValue('map', 'div', 'width', '12', true)).toBeNull();
    expect(scopedAttributeValue('map', 'div', 'class', 'folio-map folio-vega', true)).toBe('folio-map');
  });
});
