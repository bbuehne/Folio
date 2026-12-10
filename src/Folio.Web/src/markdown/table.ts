/**
 * GFM table formatting (folio-7aq.15, ADR 0243): pads the cells of the table around a position so the
 * pipes line up. Pure, like the rest of the Markdown module.
 *
 * Rules:
 * - A table is a header row, a delimiter row (`| --- | :-: |`) with as many cells as the header, and the
 *   rows after it up to the first line without an unescaped pipe (a blank line ends it, and so does a line
 *   that GFM would still treat as a one-cell row: that line is left alone).
 * - Cells split on unescaped `|` only. A `\|` stays inside its cell, code span or not, as in GFM.
 * - Output always has the outer pipes. Rows are indented like the header row.
 * - A body row with fewer cells is padded with empty cells. Extra cells beyond the header are dropped when
 *   empty and otherwise widen the whole table, so no text is lost.
 * - Alignment follows the delimiter row (`:---` left, `---:` right, `:-:` centre, `---` none, which pads like
 *   left). The delimiter cells are rewritten to fill the column, at least three characters wide.
 * - Width is the display width in monospace cells: East Asian wide and fullwidth characters and emoji count 2,
 *   combining marks, variation selectors and zero-width joiners count 0, a joined emoji sequence counts as one
 *   emoji. This matches an editor font with double-width CJK glyphs; a font that does not draw them that way
 *   shifts the pipes visually but not the text.
 */
import type { EditPlan, LineSource, Pos, SelectionLike } from './editing';

export type Alignment = 'none' | 'left' | 'right' | 'center';

/** Splits a row into trimmed cells on unescaped pipes; one outer pipe at each end is optional. */
export function splitRow(line: string): string[] {
  const text = line.trim();
  const cells: string[] = [];
  let current = '';
  let backslashes = 0;
  for (const ch of text) {
    if (ch === '|' && backslashes % 2 === 0) {
      cells.push(current);
      current = '';
    } else {
      current += ch;
    }

    backslashes = ch === '\\' ? backslashes + 1 : 0;
  }

  cells.push(current);
  if (text.startsWith('|')) cells.shift();
  if (cells.length > 0 && hasUnescapedTrailingPipe(text)) cells.pop();
  return cells.map((c) => c.trim());
}

function hasUnescapedTrailingPipe(text: string): boolean {
  if (!text.endsWith('|')) return false;
  let backslashes = 0;
  for (let i = text.length - 2; i >= 0 && text.charAt(i) === '\\'; i--) backslashes++;
  return backslashes % 2 === 0;
}

function hasUnescapedPipe(line: string): boolean {
  let backslashes = 0;
  for (const ch of line) {
    if (ch === '|' && backslashes % 2 === 0) return true;
    backslashes = ch === '\\' ? backslashes + 1 : 0;
  }

  return false;
}

const DELIMITER_CELL = /^:?-+:?$/;

function alignmentOf(cell: string): Alignment | undefined {
  if (!DELIMITER_CELL.test(cell)) return undefined;
  const left = cell.startsWith(':');
  const right = cell.endsWith(':');
  return left && right ? 'center' : left ? 'left' : right ? 'right' : 'none';
}

/** The alignments of a delimiter row, or undefined when the line is not one. */
export function parseDelimiterRow(line: string): Alignment[] | undefined {
  if (!hasUnescapedPipe(line) && !/^\s*:?-+:?\s*$/.test(line)) return undefined;
  const cells = splitRow(line);
  if (cells.length === 0) return undefined;
  const result: Alignment[] = [];
  for (const cell of cells) {
    const a = alignmentOf(cell);
    if (a === undefined) return undefined;
    result.push(a);
  }

  return result;
}

// ---- Display width -------------------------------------------------------------------------------

const ZWJ = 0x200d;

function isWide(cp: number): boolean {
  return (
    (cp >= 0x1100 && cp <= 0x115f) ||
    cp === 0x2329 ||
    cp === 0x232a ||
    (cp >= 0x2e80 && cp <= 0x303e) ||
    (cp >= 0x3041 && cp <= 0x33ff) ||
    (cp >= 0x3400 && cp <= 0x4dbf) ||
    (cp >= 0x4e00 && cp <= 0xa4cf) ||
    (cp >= 0xa960 && cp <= 0xa97f) ||
    (cp >= 0xac00 && cp <= 0xd7a3) ||
    (cp >= 0xf900 && cp <= 0xfaff) ||
    (cp >= 0xfe10 && cp <= 0xfe19) ||
    (cp >= 0xfe30 && cp <= 0xfe6f) ||
    (cp >= 0xff00 && cp <= 0xff60) ||
    (cp >= 0xffe0 && cp <= 0xffe6) ||
    (cp >= 0x1f300 && cp <= 0x1f64f) ||
    (cp >= 0x1f900 && cp <= 0x1f9ff) ||
    (cp >= 0x20000 && cp <= 0x3fffd)
  );
}

const PICTOGRAPHIC = /^\p{Extended_Pictographic}$/u;
const COMBINING = /^[\p{M}\p{Cf}]$/u;
const REGIONAL_INDICATOR = /^[\u{1f1e6}-\u{1f1ff}]$/u;

/** The width of `text` in monospace cells (see the file comment for the rule). */
export function displayWidth(text: string): number {
  let width = 0;
  let joined = false; // The previous code point was a ZWJ: the next pictograph is part of the same glyph.
  let regional = false; // One regional indicator is waiting for its partner.
  for (const ch of text) {
    const cp = ch.codePointAt(0) as number;
    if (cp === ZWJ) {
      joined = true;
      continue;
    }

    if (REGIONAL_INDICATOR.test(ch)) {
      if (regional) {
        regional = false;
      } else {
        regional = true;
        width += 2;
      }

      joined = false;
      continue;
    }

    regional = false;
    if (COMBINING.test(ch)) continue;
    if (PICTOGRAPHIC.test(ch)) {
      if (!joined) width += 2;
      joined = false;
      continue;
    }

    joined = false;
    width += isWide(cp) ? 2 : 1;
  }

  return width;
}

// ---- Formatting ----------------------------------------------------------------------------------

export interface TableBlock {
  /** 1-based line of the header row and of the last row. */
  readonly firstLine: number;
  readonly lastLine: number;
  readonly delimiterLine: number;
}

/** Finds the table containing `line`, or undefined when that line is not in one. */
export function findTable(src: LineSource, line: number): TableBlock | undefined {
  if (line < 1 || line > src.lineCount || !hasUnescapedPipe(src.line(line))) return undefined;
  let blockStart = line;
  while (blockStart > 1 && hasUnescapedPipe(src.line(blockStart - 1))) blockStart--;
  let blockEnd = line;
  while (blockEnd < src.lineCount && hasUnescapedPipe(src.line(blockEnd + 1))) blockEnd++;

  for (let d = blockStart + 1; d <= blockEnd; d++) {
    const aligns = parseDelimiterRow(src.line(d));
    if (aligns === undefined || aligns.length !== splitRow(src.line(d - 1)).length) continue;
    // The first valid delimiter row in the block starts the table; text above it is not part of it.
    return line >= d - 1 ? { firstLine: d - 1, lastLine: blockEnd, delimiterLine: d } : undefined;
  }

  return undefined;
}

function padCell(text: string, width: number, align: Alignment): string {
  const gap = Math.max(0, width - displayWidth(text));
  switch (align) {
    case 'right':
      return ' '.repeat(gap) + text;
    case 'center': {
      const left = Math.floor(gap / 2);
      return ' '.repeat(left) + text + ' '.repeat(gap - left);
    }
    default:
      return text + ' '.repeat(gap);
  }
}

function delimiterCell(width: number, align: Alignment): string {
  switch (align) {
    case 'left':
      return `:${'-'.repeat(width - 1)}`;
    case 'right':
      return `${'-'.repeat(width - 1)}:`;
    case 'center':
      return `:${'-'.repeat(width - 2)}:`;
    default:
      return '-'.repeat(width);
  }
}

interface Formatted {
  readonly lines: string[];
  /** Per row, the start column (0-based, within the formatted line) and original start of each cell. */
  readonly cellStarts: number[][];
}

/** Formats the rows of a table; `rows[1]` is the delimiter row. Exposed for tests. */
export function formatRows(rows: readonly (readonly string[])[], aligns: readonly Alignment[], indent: string): Formatted {
  const header = rows[0] as readonly string[];
  // Excess cells that are empty are dropped; any other excess cell widens the table.
  let columns = header.length;
  rows.forEach((row, i) => {
    if (i === 1) return;
    for (let c = row.length - 1; c >= columns; c--) {
      if ((row[c] ?? '') !== '') {
        columns = c + 1;
        break;
      }
    }
  });

  const widths: number[] = [];
  for (let c = 0; c < columns; c++) {
    let w = 3;
    rows.forEach((row, i) => {
      if (i !== 1) w = Math.max(w, displayWidth(row[c] ?? ''));
    });
    widths.push(w);
  }

  const lines: string[] = [];
  const cellStarts: number[][] = [];
  rows.forEach((row, i) => {
    let line = `${indent}|`;
    const starts: number[] = [];
    for (let c = 0; c < columns; c++) {
      const align = aligns[c] ?? 'none';
      const width = widths[c] as number;
      line += ' ';
      starts.push(line.length);
      if (i === 1) {
        line += delimiterCell(width, align);
      } else {
        const text = row[c] ?? '';
        const padded = padCell(text, width, align);
        line += padded;
      }

      line += ' |';
    }

    lines.push(line);
    cellStarts.push(starts);
  });

  return { lines, cellStarts };
}

/**
 * Formats the table around the caret (the active end of the first selection). Returns undefined when the caret
 * is not in a table; returns a plan without edits when the table is already formatted. The caret stays in the
 * same cell at the same offset within the cell's text.
 */
export function planFormatTable(src: LineSource, selections: readonly SelectionLike[]): EditPlan | undefined {
  const caret = selections[0]?.active;
  if (caret === undefined) return undefined;
  const table = findTable(src, caret.line);
  if (table === undefined) return undefined;

  const original: string[] = [];
  for (let l = table.firstLine; l <= table.lastLine; l++) original.push(src.line(l));
  const indent = /^\s*/.exec(original[0] as string)?.[0] ?? '';
  const aligns = parseDelimiterRow(original[1] as string) as Alignment[];
  const rows = original.map((l) => splitRow(l));
  const { lines, cellStarts } = formatRows(rows, aligns, indent);

  // Where the caret was: cell index and offset within the cell's trimmed text.
  const rowIndex = caret.line - table.firstLine;
  const caretPos = mapCaret(original[rowIndex] as string, rowIndex === 1, caret.column - 1, lines[rowIndex] as string, cellStarts[rowIndex] as number[], rows[rowIndex] as string[]);
  const after: Pos = { line: caret.line, column: caretPos + 1 };
  const selectionsAfter = [{ anchor: after, active: after }];

  if (lines.every((l, i) => l === original[i])) return { edits: [], selections: selectionsAfter };
  const last = original[original.length - 1] as string;
  return {
    edits: [{ startLine: table.firstLine, startColumn: 1, endLine: table.lastLine, endColumn: last.length + 1, text: lines.join('\n') }],
    selections: selectionsAfter,
  };
}

/** Raw `[start, end)` indexes of each cell of a row in its line, matching the cells `splitRow` returns. */
function cellSpans(line: string): [number, number][] {
  const spans: [number, number][] = [];
  let start = 0;
  let backslashes = 0;
  for (let i = 0; i < line.length; i++) {
    const ch = line.charAt(i);
    if (ch === '|' && backslashes % 2 === 0) {
      spans.push([start, i]);
      start = i + 1;
    }

    backslashes = ch === '\\' ? backslashes + 1 : 0;
  }

  spans.push([start, line.length]);
  const trimmedStart = line.length - line.trimStart().length;
  if (line.charAt(trimmedStart) === '|') spans.shift();
  if (hasUnescapedTrailingPipe(line.trimEnd())) spans.pop();
  return spans;
}

/** The 0-based column in the formatted line for a caret at `oldColumn0` of the original line. */
function mapCaret(oldLine: string, isDelimiter: boolean, oldColumn0: number, newLine: string, starts: number[], cells: string[]): number {
  if (isDelimiter) return Math.min(newLine.length, Math.max(oldColumn0, 0));
  const spans = cellSpans(oldLine);
  let index = spans.findIndex(([, end]) => oldColumn0 <= end);
  if (index < 0) index = spans.length - 1;
  const span = spans[index];
  if (span === undefined || index >= starts.length) return newLine.length;
  const cellStart = starts[index] as number;
  const raw = oldLine.slice(span[0], span[1]);
  const text = cells[index] ?? '';
  if (text === '') return cellStart;
  const textStart = span[0] + (raw.length - raw.trimStart().length);
  const offset = Math.min(text.length, Math.max(0, oldColumn0 - textStart));
  const segment = newLine.slice(cellStart);
  const leading = segment.length - segment.trimStart().length;
  return cellStart + leading + offset;
}
