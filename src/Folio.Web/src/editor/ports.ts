/**
 * The slice of Monaco the editor session uses. `monacoAdapter.ts` implements it with the real
 * editor (tested in Playwright); Vitest drives `EditorSession` with an in-memory fake. Keeping the
 * session behind this seam is what lets the version, EOL and echo rules be unit tested.
 */
import type { MonacoContentChange } from '../bridge/monaco';
import type { CommentMark, EolKind, Selection, TextEdit, TextRange, ThemeInfo } from '../bridge/protocol';
import type { LineRange } from './changedRegions';

/** What the raw view draws for the change marks. */
export interface ChangeMarksDrawing {
  readonly runs: readonly LineRange[];
  readonly fresh: readonly LineRange[];
  readonly fade: boolean;
}

export interface Disposable {
  dispose(): void;
}

/** The fields of Monaco's `IModelContentChangedEvent` the session reads. */
export interface ContentChangeEvent {
  readonly changes: readonly MonacoContentChange[];
  readonly isUndoing: boolean;
  readonly isRedoing: boolean;
  readonly isFlush: boolean;
  readonly isEolChange: boolean;
}

export interface TextModelPort {
  getLineCount(): number;
  /** 1 + the UTF-16 length of the line's content (Monaco's `getLineMaxColumn`). */
  getLineMaxColumn(line: number): number;
  /** The line's text without its break. */
  getLineContent(line: number): string;
  /** The text with the model's single EOL (Monaco `getValue()`). */
  getText(): string;
  /** The text with every line break as LF (Monaco `getValue(EndOfLinePreference.LF)`). */
  getLfText(): string;
  getAlternativeVersionId(): number;
  onDidChangeContent(listener: (e: ContentChangeEvent) => void): Disposable;
  /**
   * Applies non-overlapping edits (ranges in the current model) as one undoable batch, which
   * Monaco reports as one content change event. Returns the ranges the inserted text occupies
   * afterwards (for highlighting).
   */
  applyEdits(edits: readonly TextEdit[]): TextRange[];
  setLanguage(languageId: string): void;
  /**
   * Sets the model's single EOL (typed breaks, clipboard text). Monaco reports it as one `isEolChange`
   * content event, synchronously and not undoable; the session ignores that one event (ADR 0221).
   */
  setEol(eol: EolKind): void;
  /** Tab size and spaces; `detect` lets Monaco override them from the content (VS Code default). */
  setIndentation(tabSize: number, insertSpaces: boolean, detect: boolean): void;
  dispose(): void;
}

/** What `doc.open` needs to create a model. */
export interface ModelSpec {
  text: string;
  languageId: string;
  /** The EOL Monaco writes for line breaks the user types (ADR 0034: the document's dominant EOL). */
  eol: EolKind;
}

/** Editor options derived from settings, `doc.setOptions` and the zoom. */
export interface ViewOptions {
  readOnly: boolean;
  wordWrap: boolean;
  minimap: boolean;
  lineNumbers: boolean;
  fontFamily: string;
  /** Already multiplied by the zoom factor. */
  fontSize: number;
  ariaLabel: string;
  reducedMotion: boolean;
}

/** Caret, selections and scroll of the visible editor. */
export interface ViewSnapshot {
  selections: Selection[];
  firstVisibleLine: number;
  scrollTop: number;
  /** Pixels the view is scrolled past the top of `firstVisibleLine` (0 when that line starts at the top edge). Absent: 0. */
  firstVisibleOffset?: number;
}

export interface EditorPort {
  /** Creates a model. The port must not attach it or emit content events for the initial text. */
  createModel(spec: ModelSpec): TextModelPort;
  /** Shows `model` (undefined: none). */
  setModel(model: TextModelPort | undefined): void;
  updateOptions(options: ViewOptions): void;
  setTheme(theme: ThemeInfo): void;
  getViewSnapshot(): ViewSnapshot;
  /** Restores selections (validated against the model) and the scroll position. */
  restoreView(selections: readonly Selection[], scrollTop: number | undefined): void;
  /** Scrolls so that `line` starts `offsetPx` above the top edge of the view (ADR 0357: keeps the same text in view after a reload). */
  scrollToLine(line: number, offsetPx: number): void;
  /** True when the last line of the model is in view (Follow end, ADR 0846). */
  isScrolledToEnd(): boolean;
  /** Scrolls the least amount that brings the last line into view, without moving the caret (Follow end, ADR 0846). */
  scrollToEnd(): void;
  /** Moves the caret to the position and centers it. */
  reveal(line: number, column: number): void;
  /**
   * Selects `range` (clamped to the model; the caret ends at the range's end) and centers it: `view.reveal` with an end
   * (folio-y2u.11, ADR 0532).
   */
  revealRange(range: TextRange): void;
  /**
   * Draws the change marks of the raw view (ADR 0834): a whole-line decoration for each run of `runs`; `fresh` are the runs
   * of the newest outside write while its fade plays; `fade` is the 1.8 s flash only (no steady mark). No runs: none drawn.
   */
  setChangeMarks(marks: ChangeMarksDrawing): void;
  /** Puts the caret at the start of `line` and scrolls only when the line is outside the view (F8, ADR 0834): at once with `jump`, else it may glide. */
  revealChangeMark(line: number, jump: boolean): void;
  /**
   * Draws the comment marks of the raw view (ADR 0869): a mark in the glyph margin and a tint of the passage. Replaces the set
   * before; the marks move with the text. `setModel` removes them.
   */
  setCommentMarks(marks: readonly CommentMark[]): void;
  /** Where the passages of the last `setCommentMarks` are now, in the same order. */
  commentRanges(): TextRange[];
  /** The person clicked a mark in the margin; the ids are those of the comments whose passage starts on that line. */
  onDidClickCommentMark(listener: (ids: string[]) => void): Disposable;
  /** Resolves once the current model's first lines are laid out and painted. */
  whenRendered(): Promise<void>;
  /** Cursor, selection or scroll changes (feeds the throttled `view.state`). */
  onDidChangeView(listener: () => void): Disposable;
}
