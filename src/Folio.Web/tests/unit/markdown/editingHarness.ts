import type { EditPlan, LineSource, SelectionLike } from '../../../src/markdown/editing';

/**
 * Test notation for text with selections: `‹` marks the anchor and `›` the active end of a selection, `¦`
 * is a caret. Several selections are several marker pairs. `parse` strips the markers; `render` puts them
 * back, so an expectation reads like the editor shows it.
 */
export interface Doc {
  readonly text: string;
  readonly selections: SelectionLike[];
}

export function parse(marked: string): Doc {
  let text = '';
  let line = 1;
  let column = 1;
  const selections: SelectionLike[] = [];
  let anchor: { line: number; column: number } | undefined;
  for (const ch of marked) {
    if (ch === '‹') anchor = { line, column };
    else if (ch === '›') {
      selections.push({ anchor: anchor ?? { line, column }, active: { line, column } });
      anchor = undefined;
    } else if (ch === '¦') selections.push({ anchor: { line, column }, active: { line, column } });
    else {
      text += ch;
      if (ch === '\n') {
        line++;
        column = 1;
      } else column += ch.length;
    }
  }

  return { text, selections };
}

export function source(text: string): LineSource {
  const lines = text.split('\n');
  return { lineCount: lines.length, line: (n) => lines[n - 1] ?? '' };
}

function offsetOf(lines: readonly string[], line: number, column: number): number {
  let offset = 0;
  for (let i = 0; i < line - 1; i++) offset += (lines[i] as string).length + 1;
  return offset + column - 1;
}

/** Applies a plan's edits to `text` (all ranges refer to the unedited text). */
export function applyEdits(text: string, plan: EditPlan): string {
  const lines = text.split('\n');
  const edits = plan.edits
    .map((e) => ({ from: offsetOf(lines, e.startLine, e.startColumn), to: offsetOf(lines, e.endLine, e.endColumn), text: e.text }))
    .sort((a, b) => b.from - a.from);
  let out = text;
  for (const e of edits) out = out.slice(0, e.from) + e.text + out.slice(e.to);
  return out;
}

/** The edited text with the plan's selections drawn as markers. */
export function render(text: string, plan: EditPlan): string {
  const edited = applyEdits(text, plan);
  const lines = edited.split('\n');
  const marks: { at: number; mark: string }[] = [];
  for (const s of plan.selections) {
    const a = offsetOf(lines, s.anchor.line, s.anchor.column);
    const b = offsetOf(lines, s.active.line, s.active.column);
    if (a === b) marks.push({ at: a, mark: '¦' });
    else {
      marks.push({ at: a, mark: '‹' });
      marks.push({ at: b, mark: '›' });
    }
  }

  let out = edited;
  for (const m of marks.sort((x, y) => y.at - x.at)) out = out.slice(0, m.at) + m.mark + out.slice(m.at);
  return out;
}

/** Runs a helper on marked text and returns the marked result, or undefined when it declined. */
export function run(
  marked: string,
  helper: (src: LineSource, selections: SelectionLike[]) => EditPlan | undefined,
): string | undefined {
  const doc = parse(marked);
  const plan = helper(source(doc.text), doc.selections);
  return plan === undefined ? undefined : render(doc.text, plan);
}
