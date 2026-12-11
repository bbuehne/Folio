import { describe, expect, it } from 'vitest';
import { MAX_TEXT_CHARS, parseShow } from '../../../src/explorerPreview/protocol';

describe('Explorer preview protocol (folio-4x5.4, ADR 0736)', () => {
  it('accepts a document', () => {
    expect(parseShow({ type: 'show', seq: 1, theme: 'dark', text: '# Hi' })).toEqual({ type: 'show', seq: 1, theme: 'dark', text: '# Hi' });
  });

  it('accepts a notice and caps its length', () => {
    const shown = parseShow({ type: 'show', seq: 2, theme: 'light', notice: 'x'.repeat(5000) });
    expect(shown?.notice).toHaveLength(2000);
    expect(shown?.text).toBeUndefined();
  });

  it('keeps a document folder host and refuses any other base', () => {
    const base = 'https://doc-0123456789abcdef.folio.invalid/';
    expect(parseShow({ type: 'show', seq: 1, theme: 'light', text: '', resourceBase: base })?.resourceBase).toBe(base);
    for (const bad of ['https://example.com/', 'https://app.folio.invalid/', 'http://doc-0123456789abcdef.folio.invalid/', 'https://doc-0123456789ABCDEF.folio.invalid/', 7]) {
      expect(parseShow({ type: 'show', seq: 1, theme: 'light', text: '', resourceBase: bad })).toBeUndefined();
    }
  });

  it('ignores anything malformed', () => {
    const bad: unknown[] = [
      null,
      'show',
      [],
      { type: 'other', seq: 1, theme: 'light', text: '' },
      { type: 'show', seq: 0, theme: 'light', text: '' },
      { type: 'show', seq: 1.5, theme: 'light', text: '' },
      { type: 'show', seq: 1, theme: 'blue', text: '' },
      { type: 'show', seq: 1, theme: 'light' },
      { type: 'show', seq: 1, theme: 'light', text: 'a', notice: 'b' },
      { type: 'show', seq: 1, theme: 'light', text: 5 },
      { type: 'show', seq: 1, theme: 'light', text: 'x'.repeat(MAX_TEXT_CHARS + 1) },
    ];
    for (const message of bad) expect(parseShow(message)).toBeUndefined();
  });
});
