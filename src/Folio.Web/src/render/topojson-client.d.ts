/**
 * The part of topojson-client 3.1.0 (ISC; it ships no type declarations) that `mapDraw.ts` uses.
 * `feature(topology, object)` returns a GeoJSON Feature, or a FeatureCollection for a GeometryCollection
 * (https://github.com/topojson/topojson-client#feature). Typed `unknown` on purpose: `mapDraw.ts` checks the input
 * before the call and walks the result with the same checks as inline GeoJSON.
 */
declare module 'topojson-client' {
  export function feature(topology: unknown, object: unknown): unknown;
}
