/**
 * Delimited-text parser for the CSV/TSV table view (folio-7aq.17, ADR 0250). DOM-free; runs in the table
 * worker and in Vitest.
 *
 * CSV follows RFC 4180 with the usual leniencies:
 * - A field is quoted only when it STARTS with `"`. Inside, `""` is a quote and a lone `"` closes the field.
 *   Delimiters, CR, LF and CRLF inside quotes are data.
 * - Text after a closing quote up to the next delimiter or line end is kept literally (`"ab"cd` is `abcd`).
 * - An unterminated quote runs to the end of the file (what Excel does).
 * - A quote in the middle of an unquoted field is data (`a"b` is `a"b`).
 * - Record separators are CRLF, LF or a lone CR (the editor model breaks lines the same way, so source line
 *   numbers agree). Embedded line breaks in quoted fields are normalised to LF in the value.
 * - Blank lines are skipped. A trailing line break does not start a record. A trailing delimiter makes a
 *   trailing empty field. Records may have different numbers of fields (ragged); nothing is padded here.
 *
 * TSV (ADR 0250): tab-separated with NO quoting. `"` is an ordinary character and fields never span lines
 * (the IANA text/tab-separated-values convention, what most tools write). A TSV exported by a program that
 * quotes multi-line cells therefore splits those cells over several rows.
 *
 * Every record remembers the source line it starts on and the line it ends on (1-based, inclusive; a quoted
 * multi-line field makes a record span lines). That is the mapping scroll sync uses.
 */

export type DelimitedFormat = 'csv' | 'tsv';

export interface ParsedTable {
  readonly delimiter: string;
  readonly rows: string[][];
  /** Source line (1-based) each record starts on. */
  readonly startLines: number[];
  /** Source line each record ends on (inclusive). */
  readonly endLines: number[];
  /** Lines the editor shows for this text: line breaks + 1 (only meaningful without `maxRecords`). */
  readonly lineCount: number;
}

export interface ParseOptions {
  /** Stop after this many records (sniffing only). */
  readonly maxRecords?: number;
}

const QUOTE = 0x22;
const CR = 0x0d;
const LF = 0x0a;
const BOM = 0xfeff;

/** The delimiter for a document of `format`: tab for TSV, sniffed (`,` or `;`) for CSV. */
export function resolveDelimiter(text: string, format: DelimitedFormat): string {
  return format === 'tsv' ? '\t' : sniffCsvDelimiter(text);
}

const SNIFF_CANDIDATES = [',', ';'] as const;
const SNIFF_RECORDS = 20;
const SNIFF_CHARS = 64 * 1024;

/**
 * `,` unless `;` clearly fits better (ADR 0250): parse the first records with each candidate and keep the one
 * whose records have the same width as the first, with a width of at least two. A tie keeps the comma.
 */
export function sniffCsvDelimiter(text: string): string {
  const sample = text.length > SNIFF_CHARS ? text.slice(0, SNIFF_CHARS) : text;
  let best = ',';
  let bestScore = 0;
  for (const candidate of SNIFF_CANDIDATES) {
    const { rows } = parseWith(sample, candidate, true, { maxRecords: SNIFF_RECORDS });
    const first = rows[0]?.length ?? 0;
    if (first < 2) continue;
    let same = 0;
    for (const row of rows) if (row.length === first) same++;
    const score = same / rows.length;
    if (score > bestScore) {
      best = candidate;
      bestScore = score;
    }
  }

  return best;
}

/** Parses `text` as `format`; the CSV delimiter is sniffed, see {@link resolveDelimiter}. */
export function parseDelimited(text: string, format: DelimitedFormat, options: ParseOptions = {}): ParsedTable {
  const delimiter = resolveDelimiter(text, format);
  return parseWith(text, delimiter, format === 'csv', options);
}

/** Parses with an explicit delimiter and quoting mode (exported for tests). */
export function parseWith(text: string, delimiter: string, quoting: boolean, options: ParseOptions = {}): ParsedTable {
  const delim = delimiter.charCodeAt(0);
  const max = options.maxRecords ?? Infinity;
  const n = text.length;
  const rows: string[][] = [];
  const startLines: number[] = [];
  const endLines: number[] = [];
  let pos = text.charCodeAt(0) === BOM ? 1 : 0; // Core strips the BOM; a stray one never becomes data
  let line = 1;

  while (pos < n && rows.length < max) {
    const c = text.charCodeAt(pos);
    if (c === CR || c === LF) {
      // Blank line: no record.
      pos += c === CR && text.charCodeAt(pos + 1) === LF ? 2 : 1;
      line++;
      continue;
    }

    const startLine = line;
    const fields: string[] = [];
    for (;;) {
      let value: string;
      if (quoting && text.charCodeAt(pos) === QUOTE) {
        pos++;
        let acc = '';
        let closed = false;
        while (pos < n) {
          const q = text.indexOf('"', pos);
          const stop = q < 0 ? n : q;
          if (stop > pos) {
            const piece = text.slice(pos, stop);
            line += countBreaks(piece);
            acc += piece;
          }

          if (q < 0) {
            pos = n;
            break;
          }

          if (text.charCodeAt(q + 1) === QUOTE) {
            acc += '"';
            pos = q + 2;
            continue;
          }

          pos = q + 1;
          closed = true;
          break;
        }

        if (acc.indexOf('\r') >= 0) acc = acc.replace(/\r\n?/g, '\n');
        // Literal text between the closing quote and the next delimiter or line end.
        if (closed) {
          const tailStart = pos;
          while (pos < n) {
            const t = text.charCodeAt(pos);
            if (t === delim || t === CR || t === LF) break;
            pos++;
          }

          if (pos > tailStart) acc += text.slice(tailStart, pos);
        }

        value = acc;
      } else {
        const fieldStart = pos;
        while (pos < n) {
          const t = text.charCodeAt(pos);
          if (t === delim || t === CR || t === LF) break;
          pos++;
        }

        value = text.slice(fieldStart, pos);
      }

      fields.push(value);
      if (pos < n && text.charCodeAt(pos) === delim) {
        pos++;
        continue; // another field follows (possibly an empty one at the end of the file)
      }

      break;
    }

    rows.push(fields);
    startLines.push(startLine);
    endLines.push(line);
    if (pos < n) {
      // At a line break (the field loop only stops there or at the end).
      pos += text.charCodeAt(pos) === CR && text.charCodeAt(pos + 1) === LF ? 2 : 1;
      line++;
    }
  }

  return { delimiter, rows, startLines, endLines, lineCount: pos >= n ? line : line + countBreaks(text.slice(pos)) };
}

/** Line breaks in `s`, CRLF counted once. */
function countBreaks(s: string): number {
  let count = 0;
  for (let i = 0; i < s.length; i++) {
    const c = s.charCodeAt(i);
    if (c === LF) count++;
    else if (c === CR) {
      count++;
      if (s.charCodeAt(i + 1) === LF) i++;
    }
  }

  return count;
}

/** Spreadsheet-style column label: 0 -> A, 25 -> Z, 26 -> AA. */
export function columnLabel(index: number): string {
  let n = index;
  let label = '';
  do {
    label = String.fromCharCode(65 + (n % 26)) + label;
    n = Math.floor(n / 26) - 1;
  } while (n >= 0);
  return label;
}
