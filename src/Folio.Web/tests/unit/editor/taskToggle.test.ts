// The editor side of a task toggle (folio-7aq.12, ADR 0281) against a minimal fake of the Monaco calls it makes.
// Real Monaco (undo, cursors, CRLF) is covered in tests/e2e/tasks.spec.ts.
import { describe, expect, it } from 'vitest';
import { TaskToggler } from '../../../src/editor/taskToggle';
import type { Monaco } from '../../../src/editor/monacoSetup';

interface Edit {
  readonly range: { startLineNumber: number; startColumn: number; endLineNumber: number; endColumn: number };
  readonly text: string;
}

function harness(text: string, options: { readOnly?: boolean; version?: number } = {}): {
  toggler: TaskToggler;
  edits: Edit[];
  stops: number[];
  text: () => string;
} {
  let value = text;
  const edits: Edit[] = [];
  const stops: number[] = [];
  const positionAt = (offset: number): { lineNumber: number; column: number } => {
    const before = value.slice(0, offset);
    const lines = before.split(/\r\n|\n/);
    return { lineNumber: lines.length, column: (lines.at(-1)?.length ?? 0) + 1 };
  };
  const monaco = {
    editor: { EditorOption: { readOnly: 92 } },
    Range: class {
      constructor(
        readonly startLineNumber: number,
        readonly startColumn: number,
        readonly endLineNumber: number,
        readonly endColumn: number,
      ) {}
    },
  } as unknown as Monaco;
  const editor = {
    getModel: () => ({ getValue: () => value, getPositionAt: positionAt }),
    getOption: () => options.readOnly === true,
    pushUndoStop: () => stops.push(edits.length),
    executeEdits: (_source: string, list: Edit[]) => {
      for (const e of list) {
        edits.push(e);
        // Single-line, single-character replacements only: that is all the toggler makes.
        const lines = value.split(/(?<=\n)/);
        const line = lines[e.range.startLineNumber - 1] ?? '';
        const at = e.range.startColumn - 1;
        lines[e.range.startLineNumber - 1] = line.slice(0, at) + e.text + line.slice(e.range.endColumn - 1);
        value = lines.join('');
      }

      return true;
    },
  };
  const toggler = new TaskToggler(monaco, editor as never, () => ({ docId: 'd1', version: options.version ?? 3 }));
  return { toggler, edits, stops, text: () => value };
}

describe('TaskToggler', () => {
  it('replaces the one character between the brackets, between two undo stops', () => {
    const h = harness('# T\r\n\r\n- [ ] one\r\n- [x] two\r\n');
    const result = h.toggler.toggle({ docId: 'd1', version: 3, offset: '# T\r\n\r\n- '.length, checked: false });
    expect(result).toEqual({ toggled: true, checked: true });
    expect(h.text()).toBe('# T\r\n\r\n- [x] one\r\n- [x] two\r\n');
    expect(h.edits).toEqual([{ range: { startLineNumber: 3, startColumn: 4, endLineNumber: 3, endColumn: 5 }, text: 'x', forceMoveMarkers: false }]);
    expect(h.stops).toEqual([0, 1]);
  });

  it('refuses a read-only editor, another document, a stale version and a wrong state, editing nothing', () => {
    const marker = '- '.length;
    const readOnly = harness('- [ ] a', { readOnly: true });
    expect(readOnly.toggler.toggle({ docId: 'd1', version: 3, offset: marker, checked: false })).toEqual({ toggled: false, reason: 'read-only' });
    expect(readOnly.edits).toEqual([]);

    const other = harness('- [ ] a');
    expect(other.toggler.toggle({ docId: 'other', version: 3, offset: marker, checked: false })).toEqual({ toggled: false, reason: 'no-document' });
    expect(other.toggler.toggle({ docId: 'd1', version: 2, offset: marker, checked: false })).toEqual({ toggled: false, reason: 'stale-preview' });
    expect(other.toggler.toggle({ docId: 'd1', version: 3, offset: marker, checked: true })).toEqual({ toggled: false, reason: 'state-mismatch' });
    expect(other.toggler.toggle({ docId: 'd1', version: 3, offset: 0, checked: false })).toEqual({ toggled: false, reason: 'no-marker' });
    expect(other.edits).toEqual([]);
    expect(other.stops).toEqual([]);
  });
});
