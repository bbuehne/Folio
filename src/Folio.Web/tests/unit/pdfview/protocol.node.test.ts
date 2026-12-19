/**
 * The PDF view's message channel (folio-7kw.4, ADR 0203): the page accepts exactly the host messages of protocol v1 and refuses
 * everything else whole, and what it sends is always inside the host's ranges.
 */
import { describe, expect, it } from 'vitest';
import {
  documentPath,
  MAX_COORDINATE,
  MAX_NOTE_LENGTH,
  MAX_PAGE,
  MAX_QUERY_LENGTH,
  MAX_REVEAL_BOXES,
  MAX_ZOOM,
  MIN_ZOOM,
  parseBox,
  parseHostMessage,
  parsePosition,
  toWire,
} from '../../../src/pdfview/protocol';

const open = { v: 1, type: 'open', revision: 3, restore: { page: 2, top: 0.25, left: 0 }, zoom: 1, theme: 'dark' };

describe('parseHostMessage', () => {
  it('reads every message of protocol v1', () => {
    expect(parseHostMessage(open)).toEqual({ type: 'open', revision: 3, restore: { page: 2, top: 0.25, left: 0 }, zoom: 1, theme: 'dark' });
    expect(parseHostMessage({ ...open, restore: null })).toMatchObject({ type: 'open', restore: null });
    expect(parseHostMessage({ v: 1, type: 'clear', theme: 'dark', note: 'Compiling…' })).toEqual({ type: 'clear', theme: 'dark', note: 'Compiling…' });
    expect(parseHostMessage({ v: 1, type: 'zoom', zoom: 1.5 })).toEqual({ type: 'zoom', zoom: 1.5 });
    expect(parseHostMessage({ v: 1, type: 'theme', theme: 'light' })).toEqual({ type: 'theme', theme: 'light' });
    expect(parseHostMessage({ v: 1, type: 'find', op: 'next', query: 'needle', matchCase: true, wholeWord: false })).toEqual({
      type: 'find',
      op: 'next',
      query: 'needle',
      matchCase: true,
      wholeWord: false,
    });
  });

  it('refuses anything that is not an object of version 1 with a known type', () => {
    for (const bad of [null, undefined, 1, 'open', [], [open], { ...open, v: 2 }, { ...open, v: '1' }, { ...open, type: 'navigate' }, { v: 1 }]) {
      expect(parseHostMessage(bad)).toBeNull();
    }
  });

  it('refuses extra and missing fields', () => {
    expect(parseHostMessage({ ...open, url: 'https://example.com/x.pdf' })).toBeNull();
    const noTheme: Record<string, unknown> = { ...open };
    delete noTheme['theme'];
    expect(parseHostMessage(noTheme)).toBeNull();
    expect(parseHostMessage({ v: 1, type: 'clear', theme: 'dark', note: 'x', now: true })).toBeNull();
    expect(parseHostMessage({ v: 1, type: 'clear' })).toBeNull();
    expect(parseHostMessage({ v: 1, type: 'clear', theme: 'dark' })).toBeNull();
    expect(parseHostMessage({ v: 1, type: 'clear', theme: 'sepia', note: 'x' })).toBeNull();
    expect(parseHostMessage({ v: 1, type: 'clear', theme: 'light', note: 3 })).toBeNull();
    expect(parseHostMessage({ v: 1, type: 'clear', theme: 'light', note: 'x'.repeat(MAX_NOTE_LENGTH + 1) })).toBeNull();
    expect(parseHostMessage({ v: 1, type: 'clear', theme: 'light', note: 'x'.repeat(MAX_NOTE_LENGTH) })).not.toBeNull();
    expect(parseHostMessage({ ...open, restore: { page: 2, top: 0, left: 0, extra: 1 } })).toBeNull();
  });

  it('refuses numbers out of range and of the wrong kind', () => {
    expect(parseHostMessage({ ...open, revision: 0 })).toBeNull();
    expect(parseHostMessage({ ...open, revision: 1.5 })).toBeNull();
    expect(parseHostMessage({ ...open, revision: '3' })).toBeNull();
    expect(parseHostMessage({ ...open, zoom: MIN_ZOOM - 0.01 })).toBeNull();
    expect(parseHostMessage({ ...open, zoom: MAX_ZOOM + 0.01 })).toBeNull();
    expect(parseHostMessage({ ...open, zoom: Number.NaN })).toBeNull();
    expect(parseHostMessage({ v: 1, type: 'zoom', zoom: Number.POSITIVE_INFINITY })).toBeNull();
    expect(parseHostMessage({ ...open, restore: { page: 0, top: 0, left: 0 } })).toBeNull();
    expect(parseHostMessage({ ...open, restore: { page: MAX_PAGE + 1, top: 0, left: 0 } })).toBeNull();
    expect(parseHostMessage({ ...open, restore: { page: 1, top: 1.01, left: 0 } })).toBeNull();
    expect(parseHostMessage({ ...open, restore: { page: 1, top: 0, left: -0.1 } })).toBeNull();
    expect(parseHostMessage({ ...open, theme: 'blue' })).toBeNull();
  });

  it('refuses a find with a bad operation, a long query or non-boolean options', () => {
    const find = { v: 1, type: 'find', op: 'start', query: 'x', matchCase: false, wholeWord: false };
    expect(parseHostMessage({ ...find, op: 'replace' })).toBeNull();
    expect(parseHostMessage({ ...find, query: 'x'.repeat(MAX_QUERY_LENGTH + 1) })).toBeNull();
    expect(parseHostMessage({ ...find, query: 'x'.repeat(MAX_QUERY_LENGTH) })).not.toBeNull();
    expect(parseHostMessage({ ...find, query: 5 })).toBeNull();
    expect(parseHostMessage({ ...find, matchCase: 'yes' })).toBeNull();
  });
});

describe('parsePosition', () => {
  it('accepts a page and fractions', () => {
    expect(parsePosition({ page: 4, top: 1, left: 0.5 })).toEqual({ page: 4, top: 1, left: 0.5 });
    expect(parsePosition({ page: 4, top: 0.5 })).toBeUndefined();
  });
});

describe('toWire', () => {
  it('adds the version and keeps numbers inside the host ranges', () => {
    expect(toWire({ type: 'ready' })).toEqual({ v: 1, type: 'ready' });
    expect(toWire({ type: 'position', revision: 2, page: 3, top: 1.0000004, left: -1e-9 })).toEqual({ v: 1, type: 'position', revision: 2, page: 3, top: 1, left: 0 });
    expect(toWire({ type: 'zoomRequest', zoom: 99 })).toEqual({ v: 1, type: 'zoomRequest', zoom: MAX_ZOOM });
    expect(toWire({ type: 'pointer', revision: 1, page: 1, x: -3, y: 1e9 })).toEqual({ v: 1, type: 'pointer', revision: 1, page: 1, x: 0, y: MAX_COORDINATE });
    expect(toWire({ type: 'failed', revision: 1, reason: 'invalid' })).toEqual({ v: 1, type: 'failed', revision: 1, reason: 'invalid' });
  });
});

describe('documentPath', () => {
  it('is the only document the page can load: a revision number under document/', () => {
    expect(documentPath(17)).toBe('document/17.pdf');
  });
});

describe('failureReason', () => {
  it('maps pdf.js errors to a fixed reason and never forwards their text', async () => {
    const { failureReason } = await import('../../../src/pdfview/viewer');
    expect(failureReason({ name: 'InvalidPDFException', message: 'quoted from the PDF' })).toBe('invalid');
    expect(failureReason({ name: 'ResponseException', status: 404 })).toBe('missing');
    expect(failureReason({ name: 'PasswordException' })).toBe('password');
    expect(failureReason(new Error('anything'))).toBe('unexpected');
    expect(failureReason('text')).toBe('unexpected');
  });
});

describe('reveal (Jump to PDF, folio-7kw.5)', () => {
  const reveal = { v: 1, type: 'reveal', revision: 2, page: 3, boxes: [{ x: 72, y: 100.5, w: 300, h: 12 }] };

  it('reads a reveal with its boxes', () => {
    expect(parseHostMessage(reveal)).toEqual({ type: 'reveal', revision: 2, page: 3, boxes: [{ x: 72, y: 100.5, w: 300, h: 12 }] });
    const many = Array.from({ length: MAX_REVEAL_BOXES }, (_, i) => ({ x: i, y: i, w: 1, h: 1 }));
    expect(parseHostMessage({ ...reveal, boxes: many })).toMatchObject({ type: 'reveal', boxes: many });
  });

  it('refuses a reveal that is not exactly one', () => {
    const bad: unknown[] = [
      { ...reveal, extra: 1 },
      { ...reveal, revision: 0 },
      { ...reveal, page: MAX_PAGE + 1 },
      { ...reveal, boxes: [] },
      { ...reveal, boxes: 'x' },
      { ...reveal, boxes: Array.from({ length: MAX_REVEAL_BOXES + 1 }, () => ({ x: 0, y: 0, w: 1, h: 1 })) },
      { ...reveal, boxes: [{ x: -1, y: 0, w: 1, h: 1 }] },
      { ...reveal, boxes: [{ x: 0, y: MAX_COORDINATE + 1, w: 1, h: 1 }] },
      { ...reveal, boxes: [{ x: 0, y: 0, w: Number.NaN, h: 1 }] },
      { ...reveal, boxes: [{ x: 0, y: 0, w: 1 }] },
      { ...reveal, boxes: [{ x: 0, y: 0, w: 1, h: 1, z: 1 }] },
      { ...reveal, boxes: [null] },
      { ...reveal, v: 2 },
    ];
    for (const message of bad) expect(parseHostMessage(message)).toBeNull();
  });

  it('a box is parsed on its own with the same rules', () => {
    expect(parseBox({ x: 1, y: 2, w: 3, h: 4 })).toEqual({ x: 1, y: 2, w: 3, h: 4 });
    expect(parseBox([1, 2, 3, 4])).toBeUndefined();
  });
});
