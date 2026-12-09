/**
 * Maps Monaco content changes to `doc.changed` edits (ADR 0049). Structural types only, so this
 * module does not import Monaco (folio-7aq.3 wires the editor).
 *
 * Checked against monaco-editor 0.58.0 `IModelContentChange`: `range` is "the old range that got
 * replaced", and the changes of one event are "ordered from the end of the document to the
 * beginning, so they should be safe to apply in sequence". Every range therefore refers to the
 * model before the event and the ranges do not overlap, which is the batch contract of the host's
 * `TextDocument.ApplyEdits` (1-based lines and UTF-16 columns, end exclusive).
 */
import type { TextEdit } from './protocol';

/** The fields of Monaco's `IRange` this mapping reads. */
export interface MonacoRange {
  readonly startLineNumber: number;
  readonly startColumn: number;
  readonly endLineNumber: number;
  readonly endColumn: number;
}

/** The fields of Monaco's `IModelContentChange` this mapping reads. */
export interface MonacoContentChange {
  readonly range: MonacoRange;
  readonly text: string;
}

/** Converts the `changes` of one `IModelContentChangedEvent`, keeping Monaco's order. */
export function fromMonacoChanges(changes: readonly MonacoContentChange[]): TextEdit[] {
  return changes.map((change) => ({
    range: {
      startLine: change.range.startLineNumber,
      startColumn: change.range.startColumn,
      endLine: change.range.endLineNumber,
      endColumn: change.range.endColumn,
    },
    text: change.text,
  }));
}

