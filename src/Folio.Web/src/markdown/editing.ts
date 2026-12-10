/**
 * Markdown editing helpers as pure functions over lines of text (folio-7aq.15, ADR 0240-0242):
 * bold and italic toggling, link insertion and "paste a URL over a selection".
 *
 * No DOM, no Monaco, no bridge (this module is part of the isolated Markdown module, ARCHITECTURE 3.1).
 * A function takes a `LineSource` and the selections of the editor and returns an `EditPlan`: the edits
 * to apply (all in the coordinates of the unedited text, non-overlapping) and the selections the editor
 * should have afterwards. The Monaco glue in `editor/markdownHelpers.ts` applies a plan as one undoable
 * `executeEdits`. Columns are Monaco's: 1-based UTF-16 offsets. New text uses `\n` for line breaks.
 */

/** A 1-based position, as in Monaco. */
export interface Pos {
  readonly line: number;
  readonly column: number;
}

/** A selection; `anchor` is where it started, `active` is the caret. Equal positions are a caret. */
export interface SelectionLike {
  readonly anchor: Pos;
  readonly active: Pos;
}

/** The lines of the document, read lazily so a helper never copies a large file. */
export interface LineSource {
  readonly lineCount: number;
  /** The content of 1-based line `n` without its line break. */
  line(n: number): string;
}

/** One replacement; the range is in the coordinates of the unedited document. */
export interface PlannedEdit {
  readonly startLine: number;
  readonly startColumn: number;
  readonly endLine: number;
  readonly endColumn: number;
  readonly text: string;
}

/** What a helper wants done. `edits` may be empty when only the selection changes. */
export interface EditPlan {
  readonly edits: readonly PlannedEdit[];
  /** The selections after the edits, in the coordinates of the edited document. */
  readonly selections: readonly SelectionLike[];
}

// ---- Plan assembly ----------------------------------------------------------------------------

/** Where a selection end goes: an offset into the text of one planned edit, or an unedited position. */
type Anchor = { readonly edit: number; readonly offset: number } | { readonly original: Pos };

interface DraftEdit extends PlannedEdit {
  readonly id: number;
}

/** What one source selection turned into. Its edits are accepted or dropped together. */
interface Group {
  readonly edits: readonly DraftEdit[];
  readonly anchor: Anchor;
  readonly active: Anchor;
  /** The original selection, used for the position of an `original` anchor and to order groups. */
  readonly from: Pos;
  readonly to: Pos;
}

function comparePos(a: Pos, b: Pos): number {
  return a.line !== b.line ? a.line - b.line : a.column - b.column;
}

function endOfText(start: Pos, text: string): Pos {
  const lastBreak = text.lastIndexOf('\n');
  if (lastBreak < 0) return { line: start.line, column: start.column + text.length };
  let lines = 0;
  for (const ch of text) if (ch === '\n') lines++;
  return { line: start.line + lines, column: text.length - lastBreak };
}

/**
 * Turns groups into a plan: drops groups that overlap an earlier one (two cursors in the same word),
 * orders the edits and maps every selection end into the edited document.
 */
function assemble(groups: readonly Group[]): EditPlan | undefined {
  const accepted: Group[] = [];
  const taken: DraftEdit[] = [];
  const ordered = [...groups].sort((a, b) => comparePos(a.from, b.from) || comparePos(a.to, b.to));
  for (const group of ordered) {
    const clash = group.edits.some((e) =>
      taken.some((t) => comparePos({ line: e.startLine, column: e.startColumn }, { line: t.endLine, column: t.endColumn }) < 0
        && comparePos({ line: t.startLine, column: t.startColumn }, { line: e.endLine, column: e.endColumn }) < 0),
    );
    const touches = group.edits.some((e) =>
      taken.some((t) => t.startLine === e.startLine && t.startColumn === e.startColumn && t.startLine === t.endLine && t.startColumn === t.endColumn),
    );
    if (clash || touches) continue;
    accepted.push(group);
    taken.push(...group.edits);
  }

  if (accepted.length === 0) return undefined;
  const edits = [...taken].sort((a, b) => comparePos({ line: a.startLine, column: a.startColumn }, { line: b.startLine, column: b.startColumn }));

  // New position of the start and end of each edit, walking the document in order.
  const newStart = new Map<number, Pos>();
  const newEnd = new Map<number, Pos>();
  let lineShift = 0;
  let carried: { line: number; oldEndColumn: number; newEnd: Pos } | undefined;
  for (const e of edits) {
    const oldStart: Pos = { line: e.startLine, column: e.startColumn };
    const start: Pos =
      carried !== undefined && carried.line === oldStart.line
        ? { line: carried.newEnd.line, column: carried.newEnd.column + (oldStart.column - carried.oldEndColumn) }
        : { line: oldStart.line + lineShift, column: oldStart.column };
    const end = endOfText(start, e.text);
    newStart.set(e.id, start);
    newEnd.set(e.id, end);
    lineShift = end.line - e.endLine;
    carried = { line: e.endLine, oldEndColumn: e.endColumn, newEnd: end };
  }

  const mapOriginal = (p: Pos): Pos => {
    let last: DraftEdit | undefined;
    for (const e of edits) {
      if (comparePos({ line: e.endLine, column: e.endColumn }, p) <= 0) last = e;
      else break;
    }

    if (last === undefined) return p;
    const end = newEnd.get(last.id) as Pos;
    return last.endLine === p.line
      ? { line: end.line, column: end.column + (p.column - last.endColumn) }
      : { line: p.line + (end.line - last.endLine), column: p.column };
  };
  const resolve = (a: Anchor): Pos => {
    if ('original' in a) return mapOriginal(a.original);
    const start = newStart.get(a.edit) as Pos;
    const edit = edits.find((e) => e.id === a.edit) as DraftEdit;
    return endOfText(start, edit.text.slice(0, a.offset));
  };

  return {
    edits: edits.map(({ startLine, startColumn, endLine, endColumn, text }) => ({ startLine, startColumn, endLine, endColumn, text })),
    selections: accepted.map((g) => ({ anchor: resolve(g.anchor), active: resolve(g.active) })),
  };
}

interface Range1 {
  readonly start: Pos;
  readonly end: Pos;
}

function orderedRange(s: SelectionLike): Range1 {
  return comparePos(s.anchor, s.active) <= 0 ? { start: s.anchor, end: s.active } : { start: s.active, end: s.anchor };
}

// ---- Words and URLs -----------------------------------------------------------------------------

function isWordChar(ch: string): boolean {
  if (ch === '') return false;
  const code = ch.charCodeAt(0);
  return (code >= 0xd800 && code <= 0xdfff) || /[\p{L}\p{N}\p{M}_]/u.test(ch);
}

/** The word touching 0-based index `i` of `text` as `[start, end)`, or undefined. */
function wordAround(text: string, i: number): [number, number] | undefined {
  let start = i;
  while (start > 0 && isWordChar(text.charAt(start - 1))) start--;
  let end = i;
  while (end < text.length && isWordChar(text.charAt(end))) end++;
  return start === end ? undefined : [start, end];
}

const URL_PATTERN = /^(?:https?:\/\/[^\s<>]+|mailto:[^\s<>]+)$/i;

/** True for a single http(s) or mailto URL (surrounding whitespace is ignored). */
export function isPasteableUrl(text: string): boolean {
  return URL_PATTERN.test(text.trim());
}

// ---- Bold and italic ----------------------------------------------------------------------------

const MAX_RUN = 3;

function trailingStars(s: string): number {
  let n = 0;
  while (n < MAX_RUN && s.charAt(s.length - 1 - n) === '*') n++;
  return n;
}

function leadingStars(s: string): number {
  let n = 0;
  while (n < MAX_RUN && s.charAt(n) === '*') n++;
  return n;
}

/**
 * Whether two runs of asterisks around text carry `marker` (1 = italic, 2 = bold). A run of one star
 * is italic, two is bold, three is both; so italic needs an odd run and bold at least two.
 */
function carries(marker: 1 | 2, a: number, b: number): boolean {
  const run = Math.min(a, b);
  return marker === 1 ? run % 2 === 1 : run >= 2;
}

/** Start of the text after a list, quote, heading or task marker, so a bulleted line is not wrapped as `**- x**`. */
const BLOCK_PREFIX = /^\s*(?:>\s*)*(?:(?:[-+*]|\d{1,9}[.)])\s+)?(?:#{1,6}\s+)?(?:\[[ xX]\]\s+)?/;

interface Segment {
  readonly line: number;
  /** 0-based, `[start, end)` within the line, already trimmed of whitespace. */
  readonly start: number;
  readonly end: number;
  /** For a caret turned into its word: the caret's offset within the segment. */
  readonly caret?: number;
}

function segmentsOf(src: LineSource, range: Range1): Segment[] {
  const { start, end } = range;
  if (start.line === end.line && start.column === end.column) {
    const text = src.line(start.line);
    const i = start.column - 1;
    const word = wordAround(text, i);
    return word === undefined
      ? [{ line: start.line, start: i, end: i, caret: 0 }]
      : [{ line: start.line, start: word[0], end: word[1], caret: i - word[0] }];
  }

  const segments: Segment[] = [];
  for (let line = start.line; line <= end.line; line++) {
    const text = src.line(line);
    let from = line === start.line ? start.column - 1 : 0;
    let to = line === end.line ? end.column - 1 : text.length;
    const prefix = BLOCK_PREFIX.exec(text)?.[0].length ?? 0;
    if (from <= prefix) from = Math.min(prefix, to);

    while (from < to && /\s/.test(text.charAt(from))) from++;
    while (to > from && /\s/.test(text.charAt(to - 1))) to--;
    if (from < to) segments.push({ line, start: from, end: to });
  }

  // A selection of only whitespace behaves like a caret at its end.
  if (segments.length === 0) return [{ line: end.line, start: end.column - 1, end: end.column - 1, caret: 0 }];
  return segments;
}

type Wrapped = 'outer' | 'inner' | undefined;

function wrappedState(text: string, seg: Segment, marker: 1 | 2): Wrapped {
  const before = text.slice(0, seg.start);
  const after = text.slice(seg.end);
  if (carries(marker, trailingStars(before), leadingStars(after))) return 'outer';
  const inner = text.slice(seg.start, seg.end);
  if (inner.length > 2 * marker && carries(marker, leadingStars(inner), trailingStars(inner))) return 'inner';
  return undefined;
}

/**
 * Toggles `**bold**` (`marker` 2) or `*italic*` (`marker` 1) around every selection. A caret in a word
 * affects the word; a caret elsewhere inserts an empty pair with the caret between. Text already
 * wrapped, with the markers inside or just outside the selection, is unwrapped. Each non-blank line of
 * a multi-line selection is wrapped on its own (emphasis cannot cross a blank line), skipping list,
 * quote and heading markers; the selection is unwrapped only if every line is wrapped.
 */
export function planToggleEmphasis(src: LineSource, selections: readonly SelectionLike[], marker: 1 | 2): EditPlan | undefined {
  const stars = '*'.repeat(marker);
  const groups: Group[] = [];
  let nextId = 0;
  for (const selection of selections) {
    const range = orderedRange(selection);
    const segments = segmentsOf(src, range);
    const states = segments.map((s) => wrappedState(src.line(s.line), s, marker));
    const unwrapAll = states.every((s) => s !== undefined);
    const edits: DraftEdit[] = [];
    const selStart: Anchor[] = [];
    const selEnd: Anchor[] = [];
    segments.forEach((seg, i) => {
      const text = src.line(seg.line);
      const core = text.slice(seg.start, seg.end);
      const id = nextId++;
      let from = seg.start;
      let to = seg.end;
      let out: string;
      let coreAt: number;
      const state = states[i];
      if (unwrapAll && state === 'outer') {
        from -= marker;
        to += marker;
        out = core;
        coreAt = 0;
      } else if (unwrapAll && state === 'inner') {
        out = core.slice(marker, core.length - marker);
        coreAt = 0;
      } else if (state !== undefined) {
        // Mixed selection: this line is already emphasised and stays as it is.
        out = core;
        coreAt = 0;
      } else if (core === '') {
        out = stars + stars;
        coreAt = marker;
      } else {
        out = stars + core + stars;
        coreAt = marker;
      }

      edits.push({ id, startLine: seg.line, startColumn: from + 1, endLine: seg.line, endColumn: to + 1, text: out });
      const coreLength = unwrapAll && state === 'inner' ? out.length : core.length;
      if (seg.caret !== undefined) {
        const caret = Math.min(out.length, coreAt + seg.caret);
        selStart.push({ edit: id, offset: caret });
        selEnd.push({ edit: id, offset: caret });
      } else {
        selStart.push({ edit: id, offset: coreAt });
        selEnd.push({ edit: id, offset: coreAt + coreLength });
      }
    });

    const first = edits[0] as DraftEdit;
    const last = edits[edits.length - 1] as DraftEdit;
    groups.push({
      edits,
      anchor: selStart[0] as Anchor,
      active: selEnd[selEnd.length - 1] as Anchor,
      from: { line: first.startLine, column: first.startColumn },
      to: { line: last.endLine, column: last.endColumn },
    });
  }

  return assemble(groups);
}

// ---- Links --------------------------------------------------------------------------------------

/** What Ctrl+K puts where the address goes. */
export const LINK_PLACEHOLDER = 'url';

const LINK_PATTERN = /!?\[([^\]\n]*)\]\(([^)\n]*)\)/g;

function linkAt(text: string, from0: number, to0: number): { urlStart: number; urlEnd: number } | undefined {
  LINK_PATTERN.lastIndex = 0;
  for (let m = LINK_PATTERN.exec(text); m !== null; m = LINK_PATTERN.exec(text)) {
    const start = m.index;
    const end = start + m[0].length;
    if (from0 >= start && to0 <= end) {
      const urlEnd = end - 1;
      return { urlStart: urlEnd - (m[2] ?? '').length, urlEnd };
    }
  }

  return undefined;
}

/**
 * Ctrl+K: turns the selection (or the word at a caret) into `[text](url)` with `url` selected for typing.
 * A selected URL becomes `[](url)` with the caret between the brackets. Inside an existing link the
 * address is selected instead of nesting a second link. An empty caret outside a word inserts `[](url)`.
 */
export function planLink(src: LineSource, selections: readonly SelectionLike[]): EditPlan | undefined {
  const groups: Group[] = [];
  let nextId = 0;
  for (const selection of selections) {
    const range = orderedRange(selection);
    const single = range.start.line === range.end.line;
    const text = src.line(range.start.line);
    const from0 = range.start.column - 1;
    const to0 = range.end.column - 1;
    const from: Pos = range.start;
    const to: Pos = range.end;

    if (single) {
      const link = linkAt(text, from0, to0);
      if (link !== undefined) {
        groups.push({
          edits: [],
          anchor: { original: { line: from.line, column: link.urlStart + 1 } },
          active: { original: { line: from.line, column: link.urlEnd + 1 } },
          from,
          to,
        });
        continue;
      }
    }

    let editStart = from;
    let editEnd = to;
    let label: string;
    if (from.line === to.line && from.column === to.column) {
      const word = wordAround(text, from0);
      if (word === undefined) {
        label = '';
      } else {
        editStart = { line: from.line, column: word[0] + 1 };
        editEnd = { line: from.line, column: word[1] + 1 };
        label = text.slice(word[0], word[1]);
      }
    } else {
      // Not across a blank line: a link cannot contain a paragraph break.
      const lines: string[] = [];
      for (let line = from.line; line <= to.line; line++) {
        const l = src.line(line);
        lines.push(l.slice(line === from.line ? from0 : 0, line === to.line ? to0 : l.length));
      }

      if (lines.some((l) => l.trim() === '')) {
        if (single) lines.length = 0;
        else continue;
      }

      label = lines.join('\n');
      if (single) {
        const lead = label.length - label.trimStart().length;
        const trail = label.length - label.trimEnd().length;
        if (label === '') {
          editStart = to;
        } else {
          editStart = { line: from.line, column: from.column + lead };
          editEnd = { line: to.line, column: to.column - trail };
          label = label.trim();
        }
      }
    }

    const id = nextId++;
    const edit: DraftEdit = { id, startLine: editStart.line, startColumn: editStart.column, endLine: editEnd.line, endColumn: editEnd.column, text: '' };
    if (label !== '' && isPasteableUrl(label)) {
      groups.push(makeGroup(edit, `[](${label})`, 1, 1));
    } else if (label === '') {
      groups.push(makeGroup(edit, `[](${LINK_PLACEHOLDER})`, 1, 1));
    } else {
      const urlAt = label.length + 3;
      groups.push(makeGroup(edit, `[${label}](${LINK_PLACEHOLDER})`, urlAt, urlAt + LINK_PLACEHOLDER.length));
    }
  }

  return assemble(groups);

  function makeGroup(edit: DraftEdit, text: string, selFrom: number, selTo: number): Group {
    return {
      edits: [{ ...edit, text }],
      anchor: { edit: edit.id, offset: selFrom },
      active: { edit: edit.id, offset: selTo },
      from: { line: edit.startLine, column: edit.startColumn },
      to: { line: edit.endLine, column: edit.endColumn },
    };
  }
}

// ---- Paste a URL over a selection ---------------------------------------------------------------

/**
 * Pasting a single http(s) or mailto URL while every selection holds single-line text turns each selection
 * into `[text](url)` with the caret after it. Returns undefined (a normal paste) for anything else: a
 * caret, a multi-line selection, a selection that is itself a URL or contains brackets, or pasted text
 * that is not exactly one URL.
 */
export function planPasteUrl(src: LineSource, selections: readonly SelectionLike[], clipboardText: string): EditPlan | undefined {
  const url = clipboardText.trim();
  if (!isPasteableUrl(url) || selections.length === 0) return undefined;
  // A destination with unbalanced parentheses must be wrapped in <...> to stay one destination.
  let depth = 0;
  let balanced = true;
  for (const ch of url) {
    if (ch === '(') depth++;
    else if (ch === ')' && --depth < 0) balanced = false;
  }

  const destination = balanced && depth === 0 ? url : `<${url}>`;
  const groups: Group[] = [];
  let nextId = 0;
  for (const selection of selections) {
    const range = orderedRange(selection);
    if (range.start.line !== range.end.line || range.start.column === range.end.column) return undefined;
    const text = src.line(range.start.line);
    const raw = text.slice(range.start.column - 1, range.end.column - 1);
    const core = raw.trim();
    if (core === '' || /[[\]]/.test(core) || isPasteableUrl(core)) return undefined;
    const lead = raw.length - raw.trimStart().length;
    const id = nextId++;
    const newText = `[${core}](${destination})`;
    groups.push({
      edits: [
        {
          id,
          startLine: range.start.line,
          startColumn: range.start.column + lead,
          endLine: range.start.line,
          endColumn: range.start.column + lead + core.length,
          text: newText,
        },
      ],
      anchor: { edit: id, offset: newText.length },
      active: { edit: id, offset: newText.length },
      from: range.start,
      to: range.end,
    });
  }

  return assemble(groups);
}

/** The Markdown for an inserted image; spaces and parentheses in the path are percent-encoded. */
export function imageMarkdown(alt: string, relativePath: string): string {
  const path = relativePath.replace(/ /g, '%20').replace(/\(/g, '%28').replace(/\)/g, '%29');
  const safeAlt = alt.replace(/[[\]\n\r]/g, ' ').trim();
  return `![${safeAlt}](${path})`;
}
