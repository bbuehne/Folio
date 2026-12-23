/**
 * Review comments in the page (folio-d64.6.2, ADR 0869): the rules that need neither Monaco nor the DOM. The host finds the
 * passages and sends their places (`comments.marks`); the page draws them, moves them with the text until the next set, and says
 * which passage a new comment would be about (`comments.passage`).
 */
import type { CommentMark, CommentMarkKind, CommentPassageNone, Selection, TextRange } from '../bridge/protocol';
import type { TextModelPort } from './ports';

/** The host command of both context menus' Add Comment (`CommandIds.EditAddComment`); the host then asks for the passage. */
export const ADD_COMMENT_COMMAND = 'edit.addComment';

/** The most marks one document gets (`CommentLimits.MaxCommentsPerFile` in Core). */
export const MAX_COMMENT_MARKS = 200;
/** Longer ids are not Folio's (they are 12 characters). */
const MAX_ID_LENGTH = 64;

/** The part of a model the rules below read. */
export type CommentTextModel = Pick<TextModelPort, 'getLineCount' | 'getLineMaxColumn' | 'getLineContent'>;

/** A passage, or why there is none. */
export type Passage = { readonly range: TextRange } | { readonly none: CommentPassageNone };

/** True when `range` is a place in the model: whole numbers, inside the text, the start not after the end. */
export function isRangeIn(model: CommentTextModel, range: TextRange): boolean {
  const lineCount = model.getLineCount();
  const inside = (line: number, column: number): boolean =>
    Number.isSafeInteger(line) && Number.isSafeInteger(column) && line >= 1 && line <= lineCount && column >= 1 && column <= model.getLineMaxColumn(line);
  return inside(range.startLine, range.startColumn) && inside(range.endLine, range.endColumn) && comparePositions(range, range) <= 0;
}

/** Start of `a` against end of `b`. */
function comparePositions(a: TextRange, b: TextRange): number {
  return a.startLine - b.endLine || a.startColumn - b.endColumn;
}

/**
 * The marks of a `comments.marks` the page takes: at most {@link MAX_COMMENT_MARKS}, each id once, each range inside the text;
 * in document order. What does not fit is left out (the host's list says where every comment is; a mark is only a pointer).
 */
export function acceptMarks(model: CommentTextModel, marks: readonly CommentMark[]): CommentMark[] {
  const seen = new Set<string>();
  const accepted: CommentMark[] = [];
  for (const mark of marks) {
    if (accepted.length >= MAX_COMMENT_MARKS) break;
    if (mark.id.length === 0 || mark.id.length > MAX_ID_LENGTH || seen.has(mark.id) || !isRangeIn(model, mark.range)) continue;
    seen.add(mark.id);
    const kind: CommentMarkKind = mark.kind === 'found' ? 'found' : 'changed';
    accepted.push({ id: mark.id, range: mark.range, kind, uncertain: mark.uncertain });
  }

  return inDocumentOrder(accepted);
}

export function inDocumentOrder(marks: readonly CommentMark[]): CommentMark[] {
  return [...marks].sort((a, b) => a.range.startLine - b.range.startLine || a.range.startColumn - b.range.startColumn);
}

export function isEmptyRange(range: TextRange): boolean {
  return range.startLine === range.endLine && range.startColumn === range.endColumn;
}

/** The last line that holds text of `range`: an end before the first character of a line belongs to the line above. */
export function lastLineOf(range: TextRange): number {
  return range.endColumn === 1 && range.endLine > range.startLine ? range.endLine - 1 : range.endLine;
}

/**
 * The passage of the editor's selection: exactly what is selected, whichever way it was made. Nothing selected: the caret's
 * whole line without its line break; a line with nothing but white space has no passage.
 */
export function passageOfSelection(model: CommentTextModel, selection: Selection | undefined): Passage {
  const { anchor, active } = selection ?? { anchor: { line: 1, column: 1 }, active: { line: 1, column: 1 } };
  if (anchor.line === active.line && anchor.column === active.column) return passageOfLines(model, active.line, active.line);
  const forward = anchor.line < active.line || (anchor.line === active.line && anchor.column < active.column);
  const [start, end] = forward ? [anchor, active] : [active, anchor];
  return { range: { startLine: start.line, startColumn: start.column, endLine: end.line, endColumn: end.column } };
}

/** The passage of whole lines, without blank lines at its start and end and without the last line break. */
export function passageOfLines(model: CommentTextModel, first: number, last: number): Passage {
  const blank = (line: number): boolean => model.getLineContent(line).trim() === '';
  let start = Math.max(1, first);
  let end = Math.min(model.getLineCount(), last);
  while (start <= end && blank(start)) start++;
  while (end > start && blank(end)) end--;
  if (start > end) return { none: 'emptyLine' };
  return { range: { startLine: start, startColumn: 1, endLine: end, endColumn: model.getLineMaxColumn(end) } };
}

/** What a mark says about its comments, for its accessible name: "Comment", "3 comments, 1 on changed text, 1 place not certain". */
export function describeMarks(marks: readonly Pick<CommentMark, 'kind' | 'uncertain'>[]): string {
  const changed = marks.filter((m) => m.kind === 'changed').length;
  const uncertain = marks.filter((m) => m.uncertain).length;
  if (marks.length === 1) return `Comment${changed > 0 ? ', text changed' : ''}${uncertain > 0 ? ', place not certain' : ''}`;
  const parts = [`${String(marks.length)} comments`];
  if (changed > 0) parts.push(`${String(changed)} on changed text`);
  if (uncertain > 0) parts.push(uncertain === 1 ? '1 place not certain' : `${String(uncertain)} places not certain`);
  return parts.join(', ');
}
