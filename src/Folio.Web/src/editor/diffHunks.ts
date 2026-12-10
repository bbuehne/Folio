/**
 * Pure hunk logic of the diff view (folio-e33.6, ADR 0351). No Monaco and no DOM: the diff editor hands over its
 * line changes (`ILineChange`) and the two models' lines; this module turns them into the edits that make the buffer
 * (the modified side) take the disk text (the original side) for one hunk or for all of them.
 *
 * `ILineChange` conventions (monaco-editor 0.58.0 `IChange`, 1-based inclusive line numbers):
 * - a changed or replaced block has `originalEndLineNumber >= originalStartLineNumber` and the same for modified;
 * - a pure insertion in the buffer has `originalEndLineNumber === 0` and `originalStartLineNumber` is the original line
 *   *before* the insertion point (0 when it sits before line 1);
 * - a pure deletion from the buffer (text only the disk has) has `modifiedEndLineNumber === 0` and
 *   `modifiedStartLineNumber` is the buffer line *before* it (0 before line 1).
 *
 * Accepting a hunk means "the buffer takes the disk's lines for this block", expressed as whole-line edits so every
 * untouched line keeps its bytes (and, in Core, its terminator, ADR 0120). Inserted text uses `\n`; Monaco normalizes
 * it to the model's EOL when applying.
 */
import type { TextEdit } from '../bridge/protocol';

/** The fields of Monaco's `ILineChange` this module reads. */
export interface LineChange {
  readonly originalStartLineNumber: number;
  readonly originalEndLineNumber: number;
  readonly modifiedStartLineNumber: number;
  readonly modifiedEndLineNumber: number;
}

/** The slice of a text model the mapping reads. */
export interface LineSource {
  getLineCount(): number;
  /** 1 + the length of the line's content. */
  getLineMaxColumn(line: number): number;
  /** The line's content without its terminator. */
  getLineContent(line: number): string;
}

function originalText(original: LineSource, from: number, to: number): string {
  const lines: string[] = [];
  for (let line = from; line <= to; line++) lines.push(original.getLineContent(line));
  return lines.join('\n');
}

/**
 * The edit that makes the modified model take the original's lines for `change`. The range refers to the modified model
 * as it is now; edits of different hunks never overlap, so a batch of them applies as one operation.
 */
export function hunkEdit(change: LineChange, original: LineSource, modified: LineSource): TextEdit {
  const hasOriginal = change.originalEndLineNumber > 0;
  const hasModified = change.modifiedEndLineNumber > 0;
  const lineCount = modified.getLineCount();

  if (hasOriginal && hasModified) {
    // Replace the buffer's lines with the disk's lines.
    const end = change.modifiedEndLineNumber;
    return {
      range: { startLine: change.modifiedStartLineNumber, startColumn: 1, endLine: end, endColumn: modified.getLineMaxColumn(end) },
      text: originalText(original, change.originalStartLineNumber, change.originalEndLineNumber),
    };
  }

  if (hasOriginal) {
    // The disk has lines the buffer lacks: insert them after the buffer line `modifiedStartLineNumber`.
    const text = originalText(original, change.originalStartLineNumber, change.originalEndLineNumber);
    const after = change.modifiedStartLineNumber;
    if (after >= 1) {
      const line = Math.min(after, lineCount);
      const column = modified.getLineMaxColumn(line);
      return { range: { startLine: line, startColumn: column, endLine: line, endColumn: column }, text: `\n${text}` };
    }

    return { range: { startLine: 1, startColumn: 1, endLine: 1, endColumn: 1 }, text: `${text}\n` };
  }

  // The buffer has lines the disk lacks: delete them, together with one line break so no empty line is left.
  const start = change.modifiedStartLineNumber;
  const end = change.modifiedEndLineNumber;
  if (!hasModified) throw new RangeError('A line change must cover lines on at least one side.');
  if (end < lineCount) {
    return { range: { startLine: start, startColumn: 1, endLine: end + 1, endColumn: 1 }, text: '' };
  }

  if (start > 1) {
    return { range: { startLine: start - 1, startColumn: modified.getLineMaxColumn(start - 1), endLine: end, endColumn: modified.getLineMaxColumn(end) }, text: '' };
  }

  return { range: { startLine: 1, startColumn: 1, endLine: end, endColumn: modified.getLineMaxColumn(end) }, text: '' };
}

/**
 * The edits for several hunks (given in document order) as one non-overlapping batch. Two insertions that land on the same
 * point (an insertion before an empty first line followed by one after it) are merged into one, because the order of equal
 * insertions is not something `validateHostEdits` or the batch contract leaves open (ADR 0351).
 */
export function hunkEdits(changes: readonly LineChange[], original: LineSource, modified: LineSource): TextEdit[] {
  const edits: TextEdit[] = [];
  for (const change of changes) {
    const edit = hunkEdit(change, original, modified);
    const last = edits[edits.length - 1];
    if (last !== undefined && isInsertionAtSamePoint(last, edit)) edits[edits.length - 1] = { range: last.range, text: last.text + edit.text };
    else edits.push(edit);
  }

  return edits;
}

function isInsertionAtSamePoint(a: TextEdit, b: TextEdit): boolean {
  const empty = (e: TextEdit): boolean => e.range.startLine === e.range.endLine && e.range.startColumn === e.range.endColumn;
  return empty(a) && empty(b) && a.range.startLine === b.range.startLine && a.range.startColumn === b.range.startColumn;
}

/**
 * The line of the buffer a hunk is shown at, for navigation: its first buffer line, or the line the disk-only lines
 * would sit after (at least 1).
 */
export function hunkLine(change: LineChange): number {
  return Math.max(1, change.modifiedStartLineNumber);
}

/**
 * Index of the hunk `line` (a buffer line) belongs to: the one covering it, otherwise the first one after it, otherwise
 * the last one. -1 when there are no hunks.
 */
export function hunkAtLine(changes: readonly LineChange[], line: number): number {
  if (changes.length === 0) return -1;
  for (let i = 0; i < changes.length; i++) {
    const change = changes[i];
    if (change === undefined) continue;
    const start = hunkLine(change);
    const end = change.modifiedEndLineNumber > 0 ? change.modifiedEndLineNumber : start;
    if (line <= end) return i;
  }

  return changes.length - 1;
}

/** `next` and `previous` wrap around; -1 stays -1 when there are no hunks. */
export function stepHunk(current: number, count: number, direction: 'next' | 'previous'): number {
  if (count <= 0) return -1;
  if (current < 0) return direction === 'next' ? 0 : count - 1;
  return direction === 'next' ? (current + 1) % count : (current - 1 + count) % count;
}

/** The caption of the toolbar: `No differences`, `Change 2 of 5`. */
export function hunkCaption(current: number, count: number): string {
  if (count <= 0) return 'No differences';
  return `Change ${String(current < 0 ? 1 : current + 1)} of ${String(count)}`;
}
