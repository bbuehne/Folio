/**
 * `revealRangeIn` (folio-y2u.11, ADR 0532): what the Monaco adapter does for `view.reveal` with an end. The editor is a fake that
 * records calls and clamps positions like Monaco's `validatePosition` (lines 1..lineCount, columns 1..maxColumn of the line); the
 * real Monaco behaviour is covered by the Playwright test in monaco.spec.ts.
 */
import { describe, expect, it } from 'vitest';
import type { IPosition, IRange } from 'monaco-editor/editor/editor.api';
import { revealRangeIn, type RangeRevealEditor } from '../../../src/editor/monacoAdapter';

function fakeEditor(lines: readonly string[] | null): { editor: RangeRevealEditor; calls: string[] } {
  const calls: string[] = [];
  const fmt = (r: IRange): string => `${String(r.startLineNumber)}:${String(r.startColumn)}-${String(r.endLineNumber)}:${String(r.endColumn)}`;
  const model =
    lines === null
      ? null
      : {
          validatePosition(p: IPosition) {
            const lineNumber = Math.min(lines.length, Math.max(1, Math.floor(p.lineNumber)));
            const max = (lines[lineNumber - 1] ?? '').length + 1;
            return { lineNumber, column: Math.min(max, Math.max(1, Math.floor(p.column))) };
          },
        };
  const editor = {
    getModel: () => model,
    setSelection: (r: IRange) => calls.push(`setSelection ${fmt(r)}`),
    revealRangeInCenter: (r: IRange, scroll?: number) => calls.push(`revealRangeInCenter ${fmt(r)} scroll ${String(scroll)}`),
    focus: () => calls.push('focus'),
  } as unknown as RangeRevealEditor;
  return { editor, calls };
}

// `editor.ScrollType.Immediate`; the enum itself comes with all of Monaco.
const IMMEDIATE = 1 as unknown as Parameters<typeof revealRangeIn>[2];

const doc = ['# A', '', 'first line', '  the needle is here'];

describe('revealRangeIn', () => {
  it('selects the match range, centres it at once and focuses the editor', () => {
    const { editor, calls } = fakeEditor(doc);
    revealRangeIn(editor, { startLine: 4, startColumn: 7, endLine: 4, endColumn: 13 }, IMMEDIATE);
    expect(calls).toEqual(['setSelection 4:7-4:13', 'revealRangeInCenter 4:7-4:13 scroll 1', 'focus']);
  });

  it('selects across lines', () => {
    const { editor, calls } = fakeEditor(doc);
    revealRangeIn(editor, { startLine: 3, startColumn: 7, endLine: 4, endColumn: 4 }, IMMEDIATE);
    expect(calls[0]).toBe('setSelection 3:7-4:4');
  });

  it('clamps both ends to a document that got shorter since the search', () => {
    const { editor, calls } = fakeEditor(doc);
    revealRangeIn(editor, { startLine: 4, startColumn: 15, endLine: 9, endColumn: 99 }, IMMEDIATE);
    expect(calls[0]).toBe('setSelection 4:15-4:21');
    const { editor: e2, calls: c2 } = fakeEditor(doc);
    revealRangeIn(e2, { startLine: 2, startColumn: 1, endLine: 3, endColumn: Number.MAX_SAFE_INTEGER }, IMMEDIATE);
    expect(c2[0]).toBe('setSelection 2:1-3:11');
  });

  it('an end before the start leaves an empty selection at the start', () => {
    const { editor, calls } = fakeEditor(doc);
    revealRangeIn(editor, { startLine: 4, startColumn: 7, endLine: 4, endColumn: 3 }, IMMEDIATE);
    expect(calls[0]).toBe('setSelection 4:7-4:7');
    const { editor: e2, calls: c2 } = fakeEditor(doc);
    revealRangeIn(e2, { startLine: 4, startColumn: 7, endLine: 2, endColumn: 9 }, IMMEDIATE);
    expect(c2[0]).toBe('setSelection 4:7-4:7');
  });

  it('does nothing without a model', () => {
    const { editor, calls } = fakeEditor(null);
    revealRangeIn(editor, { startLine: 1, startColumn: 1, endLine: 1, endColumn: 2 }, IMMEDIATE);
    expect(calls).toEqual([]);
  });
});
