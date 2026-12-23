import { describe, expect, it } from 'vitest';
import { stepHunk } from '../../../src/editor/diffHunks';
import { diffStatus, hasPageRenderedView, MAX_COMPARE_BYTES, MAX_COMPARE_MEGABYTES, singleStatus, tooLargeSide } from '../../../src/history/versionStatus';

const base = { computing: false, count: 0, current: -1, differsOnlyInEncoding: false, tooLarge: undefined } as const;

describe('version diff status (ADR 0833)', () => {
  it('names the current change of the total', () => {
    expect(diffStatus({ ...base, count: 5, current: 1 })).toBe('Change 2 of 5');
    expect(diffStatus({ ...base, count: 1, current: 0 })).toBe('Change 1 of 1');
    expect(diffStatus({ ...base, count: 3, current: -1 })).toBe('Change 1 of 3');
  });

  it('says there are no differences', () => {
    expect(diffStatus(base)).toBe('No differences');
  });

  it('says when the versions differ only in line endings or encoding, but only when no change is shown', () => {
    expect(diffStatus({ ...base, differsOnlyInEncoding: true })).toBe('Differs only in line endings or encoding');
    expect(diffStatus({ ...base, differsOnlyInEncoding: true, count: 2, current: 0 })).toBe('Change 1 of 2');
  });

  it('says it is comparing until the diff editor answers', () => {
    expect(diffStatus({ ...base, computing: true })).toBe('Comparing...');
    expect(diffStatus({ ...base, computing: true, count: 2, current: 0 })).toBe('Change 1 of 2');
  });

  it('says which side is too large and that nothing was compared', () => {
    const limit = String(MAX_COMPARE_MEGABYTES);
    expect(diffStatus({ ...base, tooLarge: 'left' })).toBe(`The left version is over ${limit} MB: shown without comparing`);
    expect(diffStatus({ ...base, tooLarge: 'right', computing: true })).toBe(`The right version is over ${limit} MB: shown without comparing`);
    expect(diffStatus({ ...base, tooLarge: 'both' })).toBe(`Both versions are over ${limit} MB: shown without comparing`);
  });

  it('maps the two size checks to a side', () => {
    expect(tooLargeSide(false, false)).toBeUndefined();
    expect(tooLargeSide(true, false)).toBe('left');
    expect(tooLargeSide(false, true)).toBe('right');
    expect(tooLargeSide(true, true)).toBe('both');
  });

  it('uses the same 50 MB limit as the existing diff view', () => {
    expect(MAX_COMPARE_BYTES).toBe(50 * 1024 * 1024);
  });
});

describe('next and previous change (F8 / Shift+F8)', () => {
  it('wrap in both directions, starting from no current change', () => {
    expect(stepHunk(-1, 3, 'next')).toBe(0);
    expect(stepHunk(-1, 3, 'previous')).toBe(2);
    expect(stepHunk(2, 3, 'next')).toBe(0);
    expect(stepHunk(0, 3, 'previous')).toBe(2);
    expect(stepHunk(1, 3, 'next')).toBe(2);
    expect(stepHunk(0, 0, 'next')).toBe(-1);
  });
});

describe('single version status and format choice', () => {
  it('says read-only, and why an HTML version is text', () => {
    expect(singleStatus('rendered', 'markdown')).toBe('Read-only rendered version');
    expect(singleStatus('text', 'plaintext')).toBe('Read-only text');
    expect(singleStatus('text', 'HTML')).toBe('Read-only text (an HTML version is shown as source)');
  });

  it('renders the formats the preview renders in the page, and no other', () => {
    for (const language of ['markdown', 'Markdown', ' csv ', 'tsv', 'log', 'jsonl']) expect(hasPageRenderedView(language)).toBe(true);
    for (const language of ['html', 'latex', 'plaintext', 'json', '']) expect(hasPageRenderedView(language)).toBe(false);
  });
});
