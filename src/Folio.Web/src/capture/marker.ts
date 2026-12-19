/**
 * The capture marker (folio-5ct, ADR 0621 second amendment): an 8 x 8 CSS-pixel square at the page's top left whose colour
 * changes with every `show` step. The host reads it in each capture; a capture that does not show the colour of the step it
 * asked for (a frame from before, a blank surface that is not drawn) gives no picture. The palette and the step rule are the
 * host's `CaptureMarker` (Folio.Core) too: change both together.
 */

/** Saturated colours far from each other, white and black: consecutive steps always differ. */
export const MARKER_PALETTE: readonly (readonly [number, number, number])[] = [
  [230, 25, 75],
  [60, 180, 75],
  [0, 130, 200],
  [245, 130, 48],
  [145, 30, 180],
  [70, 240, 240],
  [240, 50, 230],
  [128, 128, 0],
];

/** The marker's size, CSS pixels. */
export const MARKER_SIZE = 8;

/** The marker colour of `step` as `rgb(r, g, b)`. */
export function markerColor(step: number): string {
  const n = MARKER_PALETTE.length;
  const [r, g, b] = MARKER_PALETTE[((Math.trunc(step) % n) + n) % n] ?? [0, 0, 0];
  return `rgb(${String(r)}, ${String(g)}, ${String(b)})`;
}
