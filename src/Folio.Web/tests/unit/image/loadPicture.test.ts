import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { loadPicture, MAX_PIXELS, svgAddress } from '../../../src/image/loadPicture';

/** An `<img>` that answers its address with `outcome`, and counts how often it was decoded. */
function documentWith(outcome: { event: 'load' | 'error'; width: number; height: number; decodes: boolean }): { doc: Document; decoded: () => number } {
  let decoded = 0;
  const doc = {
    createElement: () => {
      const listeners = new Map<string, () => void>();
      return {
        naturalWidth: outcome.width,
        naturalHeight: outcome.height,
        addEventListener: (type: string, listener: () => void) => listeners.set(type, listener),
        removeAttribute: vi.fn(),
        set src(_: string) {
          queueMicrotask(() => listeners.get(outcome.event)?.());
        },
        decode: () => {
          decoded++;
          return outcome.decodes ? Promise.resolve() : Promise.reject(new Error('broken'));
        },
      };
    },
  };
  return { doc: doc as unknown as Document, decoded: () => decoded };
}

afterEach(() => {
  vi.restoreAllMocks();
});

describe('loadPicture', () => {
  it('has the same limit as the host', () => {
    const core = readFileSync(resolve(import.meta.dirname, '../../../../Folio.Core/Documents/RasterImage.cs'), 'utf8');
    expect(Number(/MaxPixels = ([\d_]+);/.exec(core)?.[1]?.replaceAll('_', ''))).toBe(MAX_PIXELS);
  });

  it('gives a picture of exactly the limit', async () => {
    const { doc, decoded } = documentWith({ event: 'load', width: 10_000, height: 10_000, decodes: true });
    expect(await loadPicture(doc, 'x')).toMatchObject({ width: 10_000, height: 10_000 });
    expect(decoded()).toBe(1);
  });

  it('refuses a larger one without decoding it', async () => {
    const { doc, decoded } = documentWith({ event: 'load', width: 10_001, height: 10_000, decodes: true });
    expect(await loadPicture(doc, 'x')).toEqual({ failure: 'tooManyPixels', width: 10_001, height: 10_000 });
    expect(decoded()).toBe(0);
  });

  it.each([
    { event: 'error', width: 0, height: 0, decodes: true },
    { event: 'load', width: 0, height: 5, decodes: true },
    { event: 'load', width: 5, height: 5, decodes: false },
  ] as const)('says when a file is broken: %j', async (outcome) => {
    expect(await loadPicture(documentWith(outcome).doc, 'x')).toEqual({ failure: 'broken' });
  });
});

describe('svgAddress', () => {
  it('is a data address that holds the text and nothing that ends it early', () => {
    const text = '<svg xmlns="http://www.w3.org/2000/svg"><text>#1 100% "é" 中</text></svg>';
    const address = svgAddress(text);
    expect(address).toMatch(/^data:image\/svg\+xml;charset=utf-8,[^#"<>\s]*$/);
    expect(decodeURIComponent(address.slice(address.indexOf(',') + 1))).toBe(text);
  });

  it('takes text with half a character in it', () => {
    expect(svgAddress('<svg>\ud83d</svg>')).toContain(encodeURIComponent('\ufffd'));
  });
});
