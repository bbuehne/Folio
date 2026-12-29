/**
 * `EditorPort` over a real Monaco standalone editor (monaco-editor 0.58.0). Thin on purpose:
 * every rule about versions, EOLs and echoes lives in `session.ts`; this file only translates.
 */
import type { editor as MonacoEditor, IDisposable } from 'monaco-editor/editor/editor.api';
import type { CommentMark, EolKind, Selection as WireSelection, TextEdit, TextRange, ThemeInfo } from '../bridge/protocol';
import type { EditorScrollSurface } from '../render/preview';
import { intersectsLines } from './changedRegions';
import { describeMarks, isEmptyRange } from './commentMarks';
import type { EditEditorPort } from './editCommands';
import type { ChangeMarksDrawing, ContentChangeEvent, Disposable, EditorPort, ModelSpec, TextModelPort, ViewOptions, ViewSnapshot } from './ports';
import { READ_ONLY_MESSAGE } from './session';
import type { Monaco } from './monacoSetup';
import { applyFolioThemes, themeNameOf } from './themes';

/** The part of a Monaco editor {@link revealRangeIn} uses (a fake in the unit tests). */
export type RangeRevealEditor = Pick<MonacoEditor.ICodeEditor, 'setSelection' | 'revealRangeInCenter' | 'focus'> & {
  getModel(): Pick<MonacoEditor.ITextModel, 'validatePosition'> | null;
};

/**
 * `view.reveal` with an end (folio-y2u.11, ADR 0532): selects the range and centers it. Both ends are clamped to the model (a
 * file changed since a search may be shorter now), an end before the start selects nothing and leaves the caret at the start,
 * and the caret ends at the range's end (Monaco's direction for a plain range), as after a Ctrl+F match. `scroll` is
 * `ScrollType.Immediate`: Monaco glides by default, and when the pane gets its width meanwhile (a document just opened in Split)
 * it puts the view back to the line then at the top, which stops the glide halfway.
 */
export function revealRangeIn(editor: RangeRevealEditor, range: TextRange, scroll: MonacoEditor.ScrollType): void {
  const model = editor.getModel();
  if (model === null) return;
  const start = model.validatePosition({ lineNumber: range.startLine, column: range.startColumn });
  let end = model.validatePosition({ lineNumber: range.endLine, column: range.endColumn });
  if (end.lineNumber < start.lineNumber || (end.lineNumber === start.lineNumber && end.column < start.column)) end = start;
  const selection = { startLineNumber: start.lineNumber, startColumn: start.column, endLineNumber: end.lineNumber, endColumn: end.column };
  editor.setSelection(selection);
  editor.revealRangeInCenter(selection, scroll);
  editor.focus();
}

class MonacoModelPort implements TextModelPort {
  constructor(
    private readonly monaco: Monaco,
    readonly model: MonacoEditor.ITextModel,
  ) {}

  getLineCount(): number {
    return this.model.getLineCount();
  }

  getLineMaxColumn(line: number): number {
    return this.model.getLineMaxColumn(line);
  }

  getLineContent(line: number): string {
    return this.model.getLineContent(line);
  }

  getText(): string {
    return this.model.getValue();
  }

  getLfText(): string {
    return this.model.getValue(this.monaco.editor.EndOfLinePreference.LF);
  }

  getAlternativeVersionId(): number {
    return this.model.getAlternativeVersionId();
  }

  onDidChangeContent(listener: (e: ContentChangeEvent) => void): Disposable {
    return this.model.onDidChangeContent(listener);
  }

  applyEdits(edits: readonly TextEdit[]): TextRange[] {
    const ranges: TextRange[] = [];
    this.model.pushStackElement();
    this.model.pushEditOperations(
      [],
      edits.map((e) => ({
        range: new this.monaco.Range(e.range.startLine, e.range.startColumn, e.range.endLine, e.range.endColumn),
        text: e.text,
        forceMoveMarkers: true,
      })),
      (inverse) => {
        // The inverse operations' ranges are where the new text now sits.
        for (const op of inverse) {
          ranges.push({ startLine: op.range.startLineNumber, startColumn: op.range.startColumn, endLine: op.range.endLineNumber, endColumn: op.range.endColumn });
        }

        return null;
      },
    );
    this.model.pushStackElement();
    return ranges;
  }

  setLanguage(languageId: string): void {
    this.monaco.editor.setModelLanguage(this.model, languageId);
  }

  setEol(eol: EolKind): void {
    this.model.setEOL(eol === 'crlf' ? this.monaco.editor.EndOfLineSequence.CRLF : this.monaco.editor.EndOfLineSequence.LF);
  }

  setIndentation(tabSize: number, insertSpaces: boolean, detect: boolean): void {
    if (detect) this.model.detectIndentation(insertSpaces, tabSize);
    else this.model.updateOptions({ tabSize, insertSpaces });
  }

  dispose(): void {
    this.model.dispose();
  }
}

export interface MonacoEditorPort extends EditorPort {
  readonly editor: MonacoEditor.IStandaloneCodeEditor;
}

/**
 * Lets the theme's colours reach what Monaco puts beside the editor in `container`. With `fixedOverflowWidgets` that is the
 * right-click menu (microsoft/monaco-editor issue 5511), and Monaco declares its colours only on elements of its own classes.
 * The diff editor needs no help: its menus stay inside it.
 */
export function carryEditorColours(container: HTMLElement): void {
  container.classList.add('monaco-component');
}

/** Creates the editor in `container` and returns the port the session drives. */
export function createMonacoEditorPort(monaco: Monaco, container: HTMLElement): MonacoEditorPort {
  applyFolioThemes(monaco, { mode: 'light', accent: '#0078d4', reducedMotion: false });
  carryEditorColours(container);
  const editor = monaco.editor.create(container, {
    model: null,
    automaticLayout: true,
    // SPEC 5.3: never change bytes the user did not edit. The contribution that removes
    // U+2028/U+2029 is not bundled; this keeps it off should it ever be.
    unusualLineTerminators: 'off',
    readOnlyMessage: { value: READ_ONLY_MESSAGE },
    mouseWheelZoom: false,
    // The app owns the context of links; Monaco must not open anything.
    links: false,
    renderControlCharacters: true,
    renderFinalNewline: 'on',
    accessibilitySupport: 'auto',
    fixedOverflowWidgets: true,
    'semanticHighlighting.enabled': false,
    wordBasedSuggestions: 'off',
    quickSuggestions: false,
    suggestOnTriggerCharacters: false,
  });

  const highlights = editor.createDecorationsCollection();
  // Comment marks (ADR 0869): the passages, and one margin mark for each, in the same order.
  const passages = editor.createDecorationsCollection();
  const commentGlyphs = editor.createDecorationsCollection();
  let commentIds: string[] = [];
  // The margin for them is there only while there are any: it is one line height wide, and most documents have no comments.
  const showCommentMargin = (on: boolean): void => {
    if (editor.getOption(monaco.editor.EditorOption.glyphMargin) !== on) editor.updateOptions({ glyphMargin: on });
  };

  // Before going to a line: `automaticLayout` measures the pane only later. In a pane shown a moment ago the editor would still have
  // no height, and the middle of the view would be its top edge.
  const measure = (): void => {
    editor.layout();
  };

  const port: MonacoEditorPort = {
    editor,

    createModel(spec: ModelSpec): TextModelPort {
      const model = monaco.editor.createModel(spec.text, spec.languageId);
      // Monaco picks the EOL from the content; inserted line breaks must use the document's
      // dominant EOL (ADR 0034). Set it before the session subscribes, so no event is seen.
      model.setEOL(spec.eol === 'crlf' ? monaco.editor.EndOfLineSequence.CRLF : monaco.editor.EndOfLineSequence.LF);
      return new MonacoModelPort(monaco, model);
    },

    setModel(model: TextModelPort | undefined): void {
      highlights.clear();
      passages.clear();
      commentGlyphs.clear();
      commentIds = [];
      showCommentMargin(false);
      editor.setModel(model instanceof MonacoModelPort ? model.model : null);
    },

    updateOptions(o: ViewOptions): void {
      editor.updateOptions({
        readOnly: o.readOnly,
        wordWrap: o.wordWrap ? 'on' : 'off',
        minimap: { enabled: o.minimap },
        lineNumbers: o.lineNumbers ? 'on' : 'off',
        fontFamily: o.fontFamily,
        fontSize: o.fontSize,
        ariaLabel: o.ariaLabel,
        cursorBlinking: o.reducedMotion ? 'solid' : 'blink',
        smoothScrolling: !o.reducedMotion,
        cursorSmoothCaretAnimation: o.reducedMotion ? 'off' : 'on',
      });
    },

    setTheme(theme: ThemeInfo): void {
      applyFolioThemes(monaco, theme);
      monaco.editor.setTheme(themeNameOf(theme.mode));
      document.documentElement.dataset['folioTheme'] = theme.mode;
      // The change highlight's fade is CSS; the host's reduced-motion flag turns it off like the OS preference does.
      if (theme.reducedMotion) document.documentElement.dataset['folioReducedMotion'] = 'true';
      else delete document.documentElement.dataset['folioReducedMotion'];
    },

    getViewSnapshot(): ViewSnapshot {
      const selections: WireSelection[] = (editor.getSelections() ?? []).map((s) => ({
        anchor: { line: s.selectionStartLineNumber, column: s.selectionStartColumn },
        active: { line: s.positionLineNumber, column: s.positionColumn },
      }));
      // Where the view is going, not the frame it is at (folio-a8y): a keyboard reveal (Ctrl+End, PageDown, Find) scrolls
      // smoothly, and that animation only advances in animation frames, while view.state goes out on a timer. A page whose
      // frames stall (busy, hidden or occluded) would report the old position with the new caret, and a tab moved to another
      // window or restored from the session would open there. saveViewState() reads the scroll target (Monaco's
      // viewLayout.saveState uses the scrollable's future position); without a model it is null and the view is at the top.
      const view = editor.saveViewState()?.viewState;
      if (view === undefined) return { selections, firstVisibleLine: 1, scrollTop: 0, firstVisibleOffset: 0 };
      const firstVisibleLine = view.firstPosition.lineNumber;
      const scrollTop = editor.getTopForPosition(view.firstPosition.lineNumber, view.firstPosition.column) - view.firstPositionDeltaTop;
      return { selections, firstVisibleLine, scrollTop, firstVisibleOffset: scrollTop - editor.getTopForLineNumber(firstVisibleLine) };
    },

    restoreView(selections: readonly WireSelection[], scrollTop: number | undefined): void {
      const model = editor.getModel();
      if (model === null) return;
      const valid = selections.map((s) => {
        const anchor = model.validatePosition({ lineNumber: s.anchor.line, column: s.anchor.column });
        const active = model.validatePosition({ lineNumber: s.active.line, column: s.active.column });
        return new monaco.Selection(anchor.lineNumber, anchor.column, active.lineNumber, active.column);
      });
      if (valid.length > 0) editor.setSelections(valid);
      if (scrollTop !== undefined && Number.isFinite(scrollTop)) editor.setScrollTop(scrollTop);
    },

    scrollToLine(line: number, offsetPx: number): void {
      const model = editor.getModel();
      if (model === null) return;
      const n = Math.min(model.getLineCount(), Math.max(1, Math.floor(line)));
      editor.setScrollTop(Math.max(0, editor.getTopForLineNumber(n) + (Number.isFinite(offsetPx) ? offsetPx : 0)));
    },

    isScrolledToEnd(): boolean {
      const model = editor.getModel();
      if (model === null) return true;
      const ranges = editor.getVisibleRanges();
      const last = ranges[ranges.length - 1];
      // No layout yet (a page not shown): judge by the scroll position instead.
      if (last === undefined) return editor.getScrollTop() + editor.getLayoutInfo().height >= editor.getScrollHeight() - 1;
      return last.endLineNumber >= model.getLineCount();
    },

    scrollToEnd(): void {
      const model = editor.getModel();
      if (model === null) return;
      editor.revealLine(model.getLineCount(), monaco.editor.ScrollType.Immediate);
    },

    reveal(line: number, column: number): void {
      const model = editor.getModel();
      if (model === null) return;
      const p = model.validatePosition({ lineNumber: line, column });
      measure();
      editor.setPosition(p);
      editor.revealPositionInCenter(p, monaco.editor.ScrollType.Immediate); // see revealRangeIn
      editor.focus();
    },

    revealRange(range: TextRange): void {
      measure();
      revealRangeIn(editor, range, monaco.editor.ScrollType.Immediate);
    },

    setChangeMarks(marks: ChangeMarksDrawing): void {
      const model = editor.getModel();
      if (model === null || marks.runs.length === 0) {
        highlights.clear();
        return;
      }

      // Whole lines, merged (ADR 0355). The 1.8 s fade is CSS (changed.css). `fade` mode is the flash alone
      // (`folio-host-change`); otherwise a steady mark (`folio-host-mark`) that a new write plays the fade on first.
      const last = model.getLineCount();
      highlights.set(
        marks.runs
          .filter((run) => run.start <= last)
          .map((run) => {
            const fresh = intersectsLines(marks.fresh, run.start, run.end);
            return {
              range: new monaco.Range(run.start, 1, Math.min(run.end, last), 1),
              options: {
                isWholeLine: true,
                className: marks.fade ? 'folio-host-change' : fresh ? 'folio-host-mark folio-host-mark-new' : 'folio-host-mark',
                linesDecorationsClassName: 'folio-host-change-margin',
                stickiness: monaco.editor.TrackedRangeStickiness.NeverGrowsWhenTypingAtEdges,
              },
            };
          }),
      );
    },

    revealChangeMark(line: number, jump: boolean): void {
      const model = editor.getModel();
      if (model === null) return;
      const n = Math.min(model.getLineCount(), Math.max(1, Math.floor(line)));
      if (jump) measure();
      editor.setPosition({ lineNumber: n, column: 1 });
      editor.revealLineInCenterIfOutsideViewport(n, jump ? monaco.editor.ScrollType.Immediate : monaco.editor.ScrollType.Smooth); // see revealRangeIn
      editor.focus();
    },

    setCommentMarks(marks: readonly CommentMark[]): void {
      if (editor.getModel() === null) return;
      commentIds = marks.map((m) => m.id);
      showCommentMargin(marks.length > 0);
      const stickiness = monaco.editor.TrackedRangeStickiness.NeverGrowsWhenTypingAtEdges;
      const byLine = new Map<number, CommentMark[]>();
      for (const m of marks) byLine.set(m.range.startLine, [...(byLine.get(m.range.startLine) ?? []), m]);
      passages.set(
        marks.map(({ range: r, kind, uncertain }) => ({
          range: new monaco.Range(r.startLine, r.startColumn, r.endLine, r.endColumn),
          options: { stickiness, ...(isEmptyRange(r) ? {} : { className: `folio-comment-passage${kind === 'changed' || uncertain ? ' folio-comment-passage-changed' : ''}` }) },
        })),
      );
      // The mark hangs on the passage's first character: on the whole passage Monaco would repeat it on every line.
      commentGlyphs.set(
        marks.map((mark) => {
          const { range: r, kind, uncertain } = mark;
          const onLine = byLine.get(r.startLine) ?? [];
          const look = uncertain ? ' folio-comment-glyph-uncertain' : kind === 'changed' ? ' folio-comment-glyph-changed' : '';
          return {
            range: new monaco.Range(r.startLine, r.startColumn, r.startLine, isEmptyRange(r) ? r.startColumn : r.startColumn + 1),
            options: {
              stickiness,
              glyphMarginClassName: `folio-comment-glyph${look}`,
              // One hover text for the line, not one for each comment on it.
              ...(onLine[0] === mark ? { glyphMarginHoverMessage: { value: `${describeMarks(onLine)}. Click to show ${onLine.length === 1 ? 'it' : 'them'}.` } } : {}),
            },
          };
        }),
      );
    },

    commentRanges(): TextRange[] {
      return passages.getRanges().map((r) => ({ startLine: r.startLineNumber, startColumn: r.startColumn, endLine: r.endLineNumber, endColumn: r.endColumn }));
    },

    onDidClickCommentMark(listener: (ids: string[]) => void): Disposable {
      return editor.onMouseDown((e) => {
        if (e.target.type !== monaco.editor.MouseTargetType.GUTTER_GLYPH_MARGIN || !e.event.leftButton) return;
        const line = e.target.position.lineNumber;
        const ids = commentIds.filter((_, i) => commentGlyphs.getRange(i)?.startLineNumber === line);
        if (ids.length === 0) return;
        e.event.preventDefault();
        listener(ids);
      });
    },

    whenRendered(): Promise<void> {
      // Monaco renders view lines on the next animation frame after a model or layout change;
      // the second frame runs after that paint.
      return new Promise((resolve) => {
        requestAnimationFrame(() => {
          requestAnimationFrame(() => {
            resolve();
          });
        });
      });
    },

    onDidChangeView(listener: () => void): Disposable {
      const subs: IDisposable[] = [editor.onDidChangeCursorSelection(listener), editor.onDidScrollChange(listener)];
      return {
        dispose(): void {
          for (const s of subs) s.dispose();
        },
      };
    },
  };
  return port;
}

/** The Edit menu's view of a Monaco editor (folio-tdo, ADR 0851); see `editCommands.ts`. */
export function editEditorPortOf(monaco: Monaco, editor: MonacoEditor.ICodeEditor): EditEditorPort {
  const SOURCE = 'folio.editMenu';
  return {
    hasModel: () => editor.getModel() !== null,
    readOnly: () => editor.getOption(monaco.editor.EditorOption.readOnly),
    canUndo: () => editor.getModel()?.canUndo() ?? false,
    canRedo: () => editor.getModel()?.canRedo() ?? false,
    undo: () => {
      void editor.getModel()?.undo();
    },
    redo: () => {
      void editor.getModel()?.redo();
    },
    selectAll: () => {
      const model = editor.getModel();
      if (model === null) return;
      // As Monaco's Select All (coreCommands.js): an undo stop, then the whole model selected.
      model.pushStackElement();
      editor.setSelection(model.getFullModelRange());
    },
    selections: () =>
      (editor.getSelections() ?? []).map((s) => ({ startLine: s.startLineNumber, startColumn: s.startColumn, endLine: s.endLineNumber, endColumn: s.endColumn })),
    lineContent: (line) => editor.getModel()?.getLineContent(line) ?? '',
    lineMaxColumn: (line) => editor.getModel()?.getLineMaxColumn(line) ?? 1,
    valueInRange: (r, crlf) =>
      editor
        .getModel()
        ?.getValueInRange(
          new monaco.Range(r.startLine, r.startColumn, r.endLine, r.endColumn),
          crlf ? monaco.editor.EndOfLinePreference.CRLF : monaco.editor.EndOfLinePreference.TextDefined,
        ) ?? '',
    eol: () => editor.getModel()?.getEOL() ?? '\n',
    emptySelectionClipboard: () => editor.getOption(monaco.editor.EditorOption.emptySelectionClipboard),
    paste: (text, pasteOnNewLine, multicursorText) => {
      editor.trigger(SOURCE, 'paste', { text, pasteOnNewLine, multicursorText: multicursorText === null ? null : [...multicursorText] });
    },
    type: (text) => {
      // One character at a time, as they came: Monaco closes brackets and indents after a line break only then.
      for (const character of text.replace(/\r\n?/g, '\n')) {
        if (character === '\t') editor.trigger('keyboard', 'tab', null);
        else editor.trigger('keyboard', 'type', { text: character });
      }
    },
    cut: () => {
      editor.trigger(SOURCE, 'cut', null);
    },
    focus: () => {
      editor.focus();
    },
  };
}

/**
 * The editor side of Split-mode scroll sync (folio-7aq.14, ADR 0217): fractional source lines
 * against Monaco's vertical layout, word wrap included (`getTopForLineNumber` /
 * `getBottomForLineNumber` give a source line's whole wrapped extent).
 */
export function createMonacoScrollSurface(editor: MonacoEditor.IStandaloneCodeEditor): EditorScrollSurface {
  const lineCount = (): number => editor.getModel()?.getLineCount() ?? 1;
  return {
    scrollTop: () => editor.getScrollTop(),
    maxScrollTop: () => Math.max(0, editor.getScrollHeight() - editor.getLayoutInfo().height),
    setScrollTop(top: number): number {
      editor.setScrollTop(top); // ScrollType.Immediate is the default (codeEditorWidget.js)
      return editor.getScrollTop();
    },
    lineAt(top: number): number {
      // Last line whose top is at or above `top`.
      let lo = 1;
      let hi = lineCount();
      while (lo < hi) {
        const mid = (lo + hi + 1) >> 1;
        if (editor.getTopForLineNumber(mid) <= top) lo = mid;
        else hi = mid - 1;
      }

      const lineTop = editor.getTopForLineNumber(lo);
      const height = editor.getBottomForLineNumber(lo) - lineTop;
      return lo + (height > 0 ? Math.min(1, Math.max(0, (top - lineTop) / height)) : 0);
    },
    topForLine(line: number): number {
      const n = Math.min(lineCount(), Math.max(1, Math.floor(line)));
      const lineTop = editor.getTopForLineNumber(n);
      return lineTop + Math.min(1, Math.max(0, line - n)) * (editor.getBottomForLineNumber(n) - lineTop);
    },
    onDidScroll(listener: () => void): Disposable {
      return editor.onDidScrollChange((e) => {
        if (e.scrollTopChanged) listener();
      });
    },
  };
}
