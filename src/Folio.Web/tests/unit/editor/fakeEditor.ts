/**
 * In-memory stand-in for Monaco behind `EditorPort` / `TextModelPort`, modelled on the Monaco
 * 0.58.0 behaviour the session relies on (each verified against the real editor in
 * tests/e2e/editor.spec.ts):
 * - CRLF, lone CR and LF all break lines; the model keeps one EOL for `getText()`;
 * - one edit batch = one content event whose changes are old ranges, end of document first;
 * - the alternative version id equals the version id after an edit and goes back on undo.
 */
import type { MonacoContentChange } from '../../../src/bridge/monaco';
import type { CommentMark, EolKind, Selection, TextEdit, TextRange, ThemeInfo } from '../../../src/bridge/protocol';
import type { ChangeMarksDrawing, ContentChangeEvent, Disposable, EditorPort, ModelSpec, TextModelPort, ViewOptions, ViewSnapshot } from '../../../src/editor/ports';

interface UndoEntry {
  altBefore: number;
  /** Edits that restore the text before the entry, in the model after it. */
  inverse: TextEdit[];
}

function offsetOf(lines: readonly string[], line: number, column: number): number {
  let offset = 0;
  for (let i = 0; i < line - 1; i++) offset += (lines[i] ?? '').length + 1;
  return offset + column - 1;
}

function positionOf(text: string, offset: number): { line: number; column: number } {
  let line = 1;
  let start = 0;
  for (let i = 0; i < offset; i++) {
    if (text.charCodeAt(i) === 10) {
      line++;
      start = i + 1;
    }
  }

  return { line, column: offset - start + 1 };
}

export class FakeModel implements TextModelPort {
  /** Text with every line break as LF; the line structure is Monaco's. */
  #lf: string;
  #eol: EolKind;
  #versionId = 1;
  #alt = 1;
  readonly #listeners = new Set<(e: ContentChangeEvent) => void>();
  readonly #undo: UndoEntry[] = [];
  languageId: string;
  indentation: { tabSize: number; insertSpaces: boolean; detect: boolean } | undefined;
  disposed = false;

  constructor(spec: ModelSpec) {
    this.#lf = spec.text.replace(/\r\n?/g, '\n');
    this.#eol = spec.eol;
    this.languageId = spec.languageId;
  }

  get eol(): EolKind {
    return this.#eol;
  }

  getLineCount(): number {
    return this.#lines().length;
  }

  getLineMaxColumn(line: number): number {
    return (this.#lines()[line - 1] ?? '').length + 1;
  }

  getLineContent(line: number): string {
    return this.#lines()[line - 1] ?? '';
  }

  getText(): string {
    return this.#lf.replace(/\n/g, this.#eol === 'crlf' ? '\r\n' : '\n');
  }

  getLfText(): string {
    return this.#lf;
  }

  getAlternativeVersionId(): number {
    return this.#alt;
  }

  onDidChangeContent(listener: (e: ContentChangeEvent) => void): Disposable {
    this.#listeners.add(listener);
    return { dispose: () => this.#listeners.delete(listener) };
  }

  applyEdits(edits: readonly TextEdit[]): TextRange[] {
    return this.#edit(edits);
  }

  /** A user edit (typing, paste); one undo entry, one event. */
  userEdit(edits: readonly TextEdit[]): void {
    this.#edit(edits);
  }

  /** Undoes the last entry like Monaco: one event with isUndoing, alt id restored. */
  undo(): void {
    const entry = this.#undo.pop();
    if (entry === undefined) return;
    this.#apply(entry.inverse, { isUndoing: true, isRedoing: false }, entry.altBefore);
  }

  /** What `model.setEOL` does after open: one event replacing everything with itself. */
  switchEol(eol: EolKind): void {
    this.#eol = eol;
    this.#versionId++;
    this.#alt = this.#versionId;
    this.#fire({ changes: [this.#fullRangeChange(this.getText())], isUndoing: false, isRedoing: false, isFlush: false, isEolChange: true });
  }

  /** `TextModelPort.setEol`: the real model reports the switch as one `isEolChange` event, synchronously. */
  setEol(eol: EolKind): void {
    this.switchEol(eol);
  }

  /** What `model.setValue` does: one flush event. */
  flushValue(text: string): void {
    const change = this.#fullRangeChange(text);
    this.#lf = text.replace(/\r\n?/g, '\n');
    this.#versionId++;
    this.#alt = this.#versionId;
    this.#fire({ changes: [change], isUndoing: false, isRedoing: false, isFlush: true, isEolChange: false });
  }

  setLanguage(languageId: string): void {
    this.languageId = languageId;
  }

  setIndentation(tabSize: number, insertSpaces: boolean, detect: boolean): void {
    this.indentation = { tabSize, insertSpaces, detect };
  }

  dispose(): void {
    this.disposed = true;
    this.#listeners.clear();
  }

  #edit(edits: readonly TextEdit[]): TextRange[] {
    const altBefore = this.#alt;
    const { ranges, inverse } = this.#apply(edits, { isUndoing: false, isRedoing: false }, undefined);
    this.#undo.push({ altBefore, inverse });
    return ranges;
  }

  #apply(edits: readonly TextEdit[], flags: { isUndoing: boolean; isRedoing: boolean }, restoreAlt: number | undefined): { ranges: TextRange[]; inverse: TextEdit[] } {
    const lines = this.#lines();
    // Monaco reports changes end of document first.
    const sorted = [...edits].sort((a, b) => b.range.startLine - a.range.startLine || b.range.startColumn - a.range.startColumn);
    const withOffsets = sorted.map((e) => ({
      e,
      start: offsetOf(lines, e.range.startLine, e.range.startColumn),
      end: offsetOf(lines, e.range.endLine, e.range.endColumn),
      text: e.text.replace(/\r\n?/g, '\n'),
    }));
    let lf = this.#lf;
    const removed: string[] = [];
    for (const w of withOffsets) {
      removed.push(lf.slice(w.start, w.end));
      lf = lf.slice(0, w.start) + w.text + lf.slice(w.end);
    }

    // New ranges, in document order: shift each start by the length change of earlier edits.
    const ascending = withOffsets.map((w, i) => ({ ...w, removed: removed[i] ?? '' })).reverse();
    let delta = 0;
    const ranges: TextRange[] = [];
    const inverse: TextEdit[] = [];
    for (const w of ascending) {
      const start = positionOf(lf, w.start + delta);
      const end = positionOf(lf, w.start + delta + w.text.length);
      const range = { startLine: start.line, startColumn: start.column, endLine: end.line, endColumn: end.column };
      ranges.push(range);
      inverse.push({ range, text: w.removed });
      delta += w.text.length - (w.end - w.start);
    }

    this.#lf = lf;
    this.#versionId++;
    this.#alt = restoreAlt ?? this.#versionId;
    const changes: MonacoContentChange[] = sorted.map((e) => ({
      range: { startLineNumber: e.range.startLine, startColumn: e.range.startColumn, endLineNumber: e.range.endLine, endColumn: e.range.endColumn },
      text: e.text,
    }));
    this.#fire({ changes, ...flags, isFlush: false, isEolChange: false });
    return { ranges, inverse };
  }

  #fullRangeChange(text: string): MonacoContentChange {
    const lines = this.#lines();
    return { range: { startLineNumber: 1, startColumn: 1, endLineNumber: lines.length, endColumn: (lines.at(-1) ?? '').length + 1 }, text };
  }

  #fire(e: ContentChangeEvent): void {
    for (const l of [...this.#listeners]) l(e);
  }

  #lines(): string[] {
    return this.#lf.split('\n');
  }
}

export class FakeEditor implements EditorPort {
  readonly models: FakeModel[] = [];
  model: FakeModel | undefined;
  options: ViewOptions | undefined;
  theme: ThemeInfo | undefined;
  snapshot: ViewSnapshot = { selections: [], firstVisibleLine: 1, scrollTop: 0 };
  restored: { selections: readonly Selection[]; scrollTop: number | undefined }[] = [];
  revealed: { line: number; column: number }[] = [];
  /** Every `setChangeMarks` call, in order. */
  marksDrawn: ChangeMarksDrawing[] = [];
  /** The lines `revealChangeMark` went to. */
  markReveals: number[] = [];
  /** Which of them were a jump. */
  markJumps: boolean[] = [];
  readonly #viewListeners = new Set<() => void>();
  #renderWaiters: (() => void)[] = [];
  /** When true, `whenRendered` resolves immediately. */
  autoRender = true;

  createModel(spec: ModelSpec): FakeModel {
    const model = new FakeModel(spec);
    this.models.push(model);
    return model;
  }

  setModel(model: TextModelPort | undefined): void {
    this.model = model as FakeModel | undefined;
  }

  updateOptions(options: ViewOptions): void {
    this.options = options;
  }

  setTheme(theme: ThemeInfo): void {
    this.theme = theme;
  }

  getViewSnapshot(): ViewSnapshot {
    return this.snapshot;
  }

  scrolledToLine: { line: number; offsetPx: number }[] = [];

  scrollToLine(line: number, offsetPx: number): void {
    this.scrolledToLine.push({ line, offsetPx });
  }

  /** What `isScrolledToEnd` answers (Follow end). */
  atEnd = true;

  /** How many times `scrollToEnd` ran. */
  scrolledToEnd = 0;

  isScrolledToEnd(): boolean {
    return this.atEnd;
  }

  scrollToEnd(): void {
    this.scrolledToEnd++;
  }

  restoreView(selections: readonly Selection[], scrollTop: number | undefined): void {
    this.restored.push({ selections, scrollTop });
  }

  reveal(line: number, column: number): void {
    this.revealed.push({ line, column });
  }

  revealedRanges: TextRange[] = [];

  revealRange(range: TextRange): void {
    this.revealedRanges.push(range);
  }

  setChangeMarks(marks: ChangeMarksDrawing): void {
    this.marksDrawn.push(marks);
  }

  revealChangeMark(line: number, jump: boolean): void {
    this.markReveals.push(line);
    this.markJumps.push(jump);
  }

  /** Every `setCommentMarks` call, in order. */
  commentsDrawn: (readonly CommentMark[])[] = [];
  /** What `commentRanges` answers instead of the ranges last set (Monaco moves them with the text). */
  movedComments: TextRange[] | undefined;
  #commentClick: ((ids: string[]) => void) | undefined;

  setCommentMarks(marks: readonly CommentMark[]): void {
    this.commentsDrawn.push(marks);
    this.movedComments = undefined;
  }

  commentRanges(): TextRange[] {
    return this.movedComments ?? (this.commentsDrawn.at(-1) ?? []).map((m) => m.range);
  }

  onDidClickCommentMark(listener: (ids: string[]) => void): Disposable {
    this.#commentClick = listener;
    return { dispose: () => (this.#commentClick = undefined) };
  }

  clickCommentMark(...ids: string[]): void {
    this.#commentClick?.(ids);
  }

  whenRendered(): Promise<void> {
    if (this.autoRender) return Promise.resolve();
    return new Promise((resolve) => this.#renderWaiters.push(resolve));
  }

  /** Completes every pending `whenRendered`. */
  render(): void {
    const waiters = this.#renderWaiters;
    this.#renderWaiters = [];
    for (const w of waiters) w();
  }

  onDidChangeView(listener: () => void): Disposable {
    this.#viewListeners.add(listener);
    return { dispose: () => this.#viewListeners.delete(listener) };
  }

  /** Simulates a cursor or scroll change. */
  fireView(): void {
    for (const l of this.#viewListeners) l();
  }
}
