/**
 * Pure helpers for the changed-region highlight (folio-e33.7, ADR 0353, 0355): turns the ranges a host edit
 * occupies afterwards into merged line ranges, and tests blocks against them. No Monaco, no DOM, no bridge.
 */
import type { TextRange } from '../bridge/protocol';

/** A run of lines, 1-based, both ends included. */
export interface LineRange {
  readonly start: number;
  readonly end: number;
}

/** How long the highlight stays before it is removed, in milliseconds (the fade runs over the same time, changed.css). */
export const CHANGE_HIGHLIGHT_MS = 1800;

/**
 * The lines the `ranges` touch, merged into sorted, non-adjacent runs and clamped to `[1, lineCount]`.
 * `ranges` are where the new text sits after the edit (the inverse operations of `pushEditOperations`).
 * - A range that ends at column 1 of a later line did not touch that last line (inserted text ending with a break).
 * - An empty range (a pure deletion) marks the line the deleted text used to start on.
 */
export function changedLineRanges(ranges: readonly TextRange[], lineCount: number): LineRange[] {
  const last = Math.max(1, Math.floor(lineCount));
  const clamp = (line: number): number => Math.min(last, Math.max(1, Math.floor(line)));
  const runs: LineRange[] = [];
  for (const r of ranges) {
    const start = clamp(r.startLine);
    const rawEnd = r.endLine > r.startLine && r.endColumn === 1 ? r.endLine - 1 : r.endLine;
    runs.push({ start, end: Math.max(start, clamp(rawEnd)) });
  }

  runs.sort((a, b) => a.start - b.start || a.end - b.end);
  const merged: LineRange[] = [];
  for (const run of runs) {
    const previous = merged[merged.length - 1];
    if (previous !== undefined && run.start <= previous.end + 1) merged[merged.length - 1] = { start: previous.start, end: Math.max(previous.end, run.end) };
    else merged.push(run);
  }

  return merged;
}

/** Where an old line is after a batch of edits (ADR 0357). */
export interface LineMapping {
  /** The line, in the text after the edits. */
  readonly line: number;
  /** True when the line's top edge is still where the old line began, so a scroll offset into it stays meaningful. */
  readonly exact: boolean;
}

function lineBreaks(text: string): number {
  let n = 0;
  for (let i = 0; i < text.length; i++) {
    const c = text.charCodeAt(i);
    if (c === 10) n++;
    else if (c === 13) {
      n++;
      if (text.charCodeAt(i + 1) === 10) i++;
    }
  }

  return n;
}

/**
 * Where `line` (1-based, in the text before) ends up after `edits` (ranges in the text before, not overlapping, any order).
 * Lines above every edit stay; lines below move by the lines the edits added or removed; a line an edit replaced
 * collapses onto the first line of the edit. Used to keep the same text in view after a reload.
 */
export function mapLineThroughEdits(line: number, edits: readonly { range: TextRange; text: string }[]): LineMapping {
  const sorted = [...edits].sort((a, b) => a.range.startLine - b.range.startLine || a.range.startColumn - b.range.startColumn);
  let shift = 0;
  for (const { range, text } of sorted) {
    const added = lineBreaks(text);
    if (range.endLine < line) {
      shift += added - (range.endLine - range.startLine);
      continue;
    }

    if (range.startLine > line) break;
    // The edit starts on or above `line` and ends on or below it.
    if (range.startLine === line) return { line: line + shift, exact: range.startColumn > 1 || (range.endLine === range.startLine && added === 0) };
    return { line: range.startLine + shift, exact: false };
  }

  return { line: line + shift, exact: true };
}

/** True when the source lines `start`..`end` (inclusive) share a line with any of the sorted `runs`. */
export function intersectsLines(runs: readonly LineRange[], start: number, end: number): boolean {
  const hi = Math.max(start, end);
  for (const run of runs) {
    if (run.start > hi) return false;
    if (run.end >= start) return true;
  }

  return false;
}
