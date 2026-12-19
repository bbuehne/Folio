// The capture surface's messages (folio-5ct, ADR 0621 second amendment): what the page accepts from the host, and the marker
// colour per step (the host's CaptureMarker has the same palette).
import { describe, expect, it } from 'vitest';
import { MARKER_PALETTE, markerColor } from '../../../src/capture/marker';
import { MAX_CAPTURE_BLOCKS, MAX_CAPTURE_SOURCE, parseHostMessage } from '../../../src/capture/protocol';

describe('capture surface protocol', () => {
  it('accepts a render with blocks and a text column width', () => {
    const blocks = [
      { kind: 'math', source: 'x^2', display: false },
      { kind: 'vega', source: '{}', display: true, language: 'vega-lite' },
    ];
    expect(parseHostMessage({ type: 'render', seq: 3, contentWidth: 712.5, blocks })).toEqual({ type: 'render', seq: 3, contentWidth: 712.5, blocks });
    expect(parseHostMessage({ type: 'render', seq: 1, blocks: [] })).toEqual({ type: 'render', seq: 1, blocks: [] });
  });

  it('refuses a malformed render', () => {
    const ok = { kind: 'math', source: 'x', display: true };
    for (const bad of [
      { type: 'render', seq: 0, blocks: [] },
      { type: 'render', seq: 1.5, blocks: [] },
      { type: 'render', seq: 1, blocks: {} },
      { type: 'render', seq: 1, blocks: Array.from({ length: MAX_CAPTURE_BLOCKS + 1 }, () => ok) },
      { type: 'render', seq: 1, contentWidth: 0, blocks: [] },
      { type: 'render', seq: 1, contentWidth: Number.POSITIVE_INFINITY, blocks: [] },
      { type: 'render', seq: 1, blocks: [{ ...ok, kind: 'html' }] },
      { type: 'render', seq: 1, blocks: [{ ...ok, display: 'yes' }] },
      { type: 'render', seq: 1, blocks: [{ ...ok, source: 'x'.repeat(MAX_CAPTURE_SOURCE + 1) }] },
      { type: 'render', seq: 1, blocks: [{ ...ok, language: 'javascript' }] },
      { type: 'navigate', seq: 1 },
      'render',
      null,
    ]) {
      expect(parseHostMessage(bad)).toBeUndefined();
    }
  });

  it('accepts a show and refuses one out of range', () => {
    expect(parseHostMessage({ type: 'show', seq: 2, index: 0, step: 9 })).toEqual({ type: 'show', seq: 2, index: 0, step: 9 });
    expect(parseHostMessage({ type: 'show', seq: 2, index: -1, step: 0 })).toBeUndefined();
    expect(parseHostMessage({ type: 'show', seq: 2, index: MAX_CAPTURE_BLOCKS, step: 0 })).toBeUndefined();
    expect(parseHostMessage({ type: 'show', seq: 2, index: 0, step: -1 })).toBeUndefined();
  });

  it('gives consecutive steps different marker colours, none white or black', () => {
    expect(MARKER_PALETTE).toHaveLength(8);
    for (let step = 0; step < 20; step++) {
      expect(markerColor(step)).not.toBe(markerColor(step + 1));
      expect(markerColor(step)).not.toMatch(/^rgb\((0, 0, 0|255, 255, 255)\)$/);
    }

    expect(markerColor(0)).toBe('rgb(230, 25, 75)');
    expect(markerColor(9)).toBe(markerColor(1));
  });
});
