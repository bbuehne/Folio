/**
 * The diff view (folio-e33.6, ADR 0350, 0351): Monaco's diff editor with the text on disk on the left (read-only
 * original, a model of its own) and the page's live model on the right (the same model the Raw editor shows, never a
 * copy). Because the modified side is the live model, typing, undo and the `doc.changed` stream keep working while the
 * view is open, and accepting a change is one undoable `pushEditOperations` batch that reaches the host through the
 * session's ordinary model-event path (origin `user`).
 *
 * The view replaces the editor and preview panes while it is open (in every view mode) and gives them back on close.
 * The accept logic is the pure module `diffHunks.ts`; this file only wires Monaco, the toolbar and the keyboard.
 * Kind `history` (ADR 0868) is the same view with an older version from local history on the left.
 * It sets no `eval`-style option and creates no worker of its own (Monaco's one editor worker computes the diff).
 */
import type { editor as MonacoEditor, IDisposable } from 'monaco-editor/editor/editor.api';
import { BridgeRequestError } from '../bridge/client';
import type { DiffCloseReason, DiffKind, DiffOpenPayload, DiffOpenResult, DiffStatePayload } from '../bridge/protocol';
import { shownKeys } from '../platform';
import type { ViewLayout } from '../views/viewLayout';
import { editCalls, hunkAtLine, hunkCaption, hunkEdit, hunkEdits, hunkLine, stepHunk, type LineChange } from './diffHunks';
import { keepLeftSideWrap } from './diffWrap';
import type { Monaco } from './monacoSetup';
import { takenByEditor } from './takenByEditor';

/** What the diff view needs from the page; `main.ts` wires it. */
export interface DiffViewOptions {
  monaco: Monaco;
  /** The Raw editor. Its model is the document's live model. */
  editor: MonacoEditor.IStandaloneCodeEditor;
  layout: Pick<ViewLayout, 'diffPane' | 'setDiffOpen'>;
  /** Sends `diff.state` to the host. */
  emitState: (state: DiffStatePayload) => void;
  /** The open document's id and page version (`EditorSession.current`). */
  currentDocument: () => { docId: string; version: number } | undefined;
  /** Runs before a diff is shown: the page closes the read-only version view, which would cover it (ADR 0868). */
  beforeShow?: () => void;
  /** The longest wait for the diff editor's answer after an edit before the last answer is used, in milliseconds. */
  diffWaitMs?: number;
}

const DEFAULT_DIFF_WAIT_MS = 4000;
const DEFAULT_DISK_LABEL = 'On disk';
const BUFFER_LABEL = 'Your buffer';
const HISTORY_LABEL = 'Older version';
const RELOAD_LABEL = 'Before the reload';

interface KindText {
  readonly title: string;
  /** The accessible name of the pane. */
  readonly pane: string;
  readonly accept: readonly [label: string, title: string];
  readonly acceptAll: readonly [label: string, title: string];
}

/** Wording of the kinds (ADR 0354, 0868): the left side goes into the buffer either way; with an older text on the left that reverts. */
const KIND_TEXT: Record<DiffKind, KindText> = {
  disk: {
    title: 'Changes',
    pane: 'Changes on disk compared with your buffer',
    accept: ['Accept change', `Take the disk version of the current change into your buffer (${shownKeys('Alt+Enter')})`],
    acceptAll: ['Accept all', `Take the disk version of every change into your buffer (${shownKeys('Alt+Shift+Enter')})`],
  },
  reload: {
    title: 'What changed',
    pane: 'The text before the reload compared with your buffer',
    accept: ['Revert change', `Put the text from before the reload back into your buffer for the current change; you can undo it (${shownKeys('Alt+Enter')})`],
    acceptAll: ['Revert all', `Put the text from before the reload back into your buffer for every change; you can undo it (${shownKeys('Alt+Shift+Enter')})`],
  },
  history: {
    title: 'Compare with your buffer',
    pane: 'An older version compared with your buffer',
    accept: ['Revert change', `Put the text of the older version (left) back into your buffer for the current change; you can undo it (${shownKeys('Alt+Enter')})`],
    acceptAll: ['Revert all', `Put the text of the older version (left) back into your buffer for every change; you can undo it (${shownKeys('Alt+Shift+Enter')})`],
  },
};

interface Button {
  readonly element: HTMLButtonElement;
}

/** Owns the diff editor, its disk-side model and the toolbar. At most one diff is open at a time. */
export class DiffView {
  readonly #monaco: Monaco;
  readonly #editor: MonacoEditor.IStandaloneCodeEditor;
  readonly #layout: DiffViewOptions['layout'];
  readonly #emitState: (state: DiffStatePayload) => void;
  readonly #currentDocument: DiffViewOptions['currentDocument'];
  readonly #beforeShow: () => void;
  readonly #diffWaitMs: number;

  readonly #root: HTMLElement;
  readonly #sides: HTMLElement;
  readonly #status: HTMLElement;
  readonly #title: HTMLElement;
  readonly #editorHost: HTMLElement;
  readonly #buttons: { previous: Button; next: Button; accept: Button; acceptAll: Button; close: Button };

  #diffEditor: MonacoEditor.IStandaloneDiffEditor | undefined;
  #original: MonacoEditor.ITextModel | undefined;
  #modified: MonacoEditor.ITextModel | undefined;
  #docId: string | undefined;
  #changes: readonly LineChange[] = [];
  #current = -1;
  /** True from an edit of the buffer until the diff editor has recomputed. */
  #stale = false;
  #waiters: (() => void)[] = [];
  #lastReported = '';
  #subscriptions: IDisposable[] = [];
  #currentDecoration: MonacoEditor.IEditorDecorationsCollection | undefined;
  #closing = false;
  #kind: DiffKind = 'disk';
  /** The accessible names of the two sides (see #keepAriaLabel). */
  #ariaLabels = { left: `${DEFAULT_DISK_LABEL} (left, read-only)`, right: `${BUFFER_LABEL} (right)` };

  constructor(options: DiffViewOptions) {
    this.#monaco = options.monaco;
    this.#editor = options.editor;
    this.#layout = options.layout;
    this.#emitState = options.emitState;
    this.#currentDocument = options.currentDocument;
    this.#beforeShow = options.beforeShow ?? ((): void => undefined);
    this.#diffWaitMs = options.diffWaitMs ?? DEFAULT_DIFF_WAIT_MS;

    const doc = options.layout.diffPane.ownerDocument;
    const pane = options.layout.diffPane;
    pane.classList.add('folio-diff');
    pane.setAttribute('role', 'region');
    pane.setAttribute('aria-label', KIND_TEXT.disk.pane);

    const bar = doc.createElement('div');
    bar.className = 'folio-diff-bar';
    bar.setAttribute('role', 'toolbar');
    bar.setAttribute('aria-label', 'Diff actions');

    const title = doc.createElement('span');
    title.className = 'folio-diff-title';
    title.textContent = KIND_TEXT.disk.title;
    this.#title = title;
    this.#sides = doc.createElement('span');
    this.#sides.className = 'folio-diff-sides';
    this.#status = doc.createElement('span');
    this.#status.className = 'folio-diff-status';
    this.#status.setAttribute('role', 'status');
    this.#status.setAttribute('aria-live', 'polite');

    const makeButton = (id: string, label: string, title2: string, shortcuts: string, onClick: () => void): Button => {
      const element = doc.createElement('button');
      element.type = 'button';
      element.className = 'folio-diff-button';
      element.dataset['folioDiffAction'] = id;
      element.textContent = label;
      element.title = title2;
      element.setAttribute('aria-keyshortcuts', shortcuts);
      element.addEventListener('click', onClick);
      return { element };
    };

    this.#buttons = {
      previous: makeButton('previous', 'Previous change', 'Go to the previous change (Shift+F8)', 'Shift+F8', () => {
        this.previous();
      }),
      next: makeButton('next', 'Next change', 'Go to the next change (F8)', 'F8', () => {
        this.next();
      }),
      accept: makeButton('accept', ...KIND_TEXT.disk.accept, 'Alt+Enter', () => {
        void this.acceptCurrent();
      }),
      acceptAll: makeButton('acceptAll', ...KIND_TEXT.disk.acceptAll, 'Alt+Shift+Enter', () => {
        void this.acceptAll();
      }),
      close: makeButton('close', 'Close', 'Close the diff and go back to the editor (Escape)', 'Escape', () => {
        this.close('user');
      }),
    };

    bar.append(
      title,
      this.#sides,
      this.#status,
      this.#buttons.previous.element,
      this.#buttons.next.element,
      this.#buttons.accept.element,
      this.#buttons.acceptAll.element,
      this.#buttons.close.element,
    );
    this.#editorHost = doc.createElement('div');
    this.#editorHost.className = 'folio-diff-editor';
    pane.replaceChildren(bar, this.#editorHost);
    this.#root = pane;
    // F8 and Alt+Enter are taken in the capture phase, before Monaco's own key handling can consume them; Escape bubbles, so
    // a widget that uses it (the find widget) keeps it.
    pane.addEventListener('keydown', this.#onKeyDownCapture, { capture: true });
    pane.addEventListener('keydown', this.#onKeyDown);

    // The Raw editor loses its model when a new document opens; the diff must let go of that model first.
    this.#editor.onDidChangeModel(() => {
      if (this.isOpen && this.#editor.getModel() !== this.#modified) this.close('documentReplaced');
    });
    this.#editor.onDidChangeConfiguration(() => {
      if (this.isOpen) this.#syncReadOnly();
    });
    this.#renderStatus();
  }

  get isOpen(): boolean {
    return this.#diffEditor !== undefined;
  }

  /** The open diff's right side (the buffer), or undefined: the find commands act on it while a diff is open (folio-6ov, ADR 0824). */
  get modifiedEditor(): MonacoEditor.ICodeEditor | undefined {
    return this.#diffEditor?.getModifiedEditor();
  }

  /** Gives the open diff's right side (the buffer) the keyboard (region cycling, ADR 0821). False when no diff is open. */
  focus(): boolean {
    const diffEditor = this.#diffEditor;
    if (diffEditor === undefined) return false;
    diffEditor.getModifiedEditor().focus();
    return true;
  }

  /** The editor's font size changed with the content zoom (ADR 0734): an open diff takes it too; a new one reads it at open. */
  setFontSize(fontSize: number | undefined): void {
    if (fontSize === undefined) return;
    this.#diffEditor?.updateOptions({ fontSize });
  }

  /** Number of changes the diff editor computed (0 when none is open). */
  get hunkCount(): number {
    return this.#changes.length;
  }

  /** `diff.open`: shows (or re-targets) the diff of the open document against `diskText`, the file on disk or an older version (`kind`). */
  open(payload: DiffOpenPayload): DiffOpenResult {
    const kind = payload.kind ?? 'disk';
    if (kind === 'reload') throw new BridgeRequestError({ code: 'bad_request', message: "diff.open does not take the kind 'reload': the page opens that view itself." });
    return this.#show(payload.docId, payload.diskText, payload.diskLabel ?? (kind === 'history' ? HISTORY_LABEL : DEFAULT_DISK_LABEL), kind);
  }

  /**
   * "What changed" after an automatic reload (folio-e33.7, ADR 0352, 0354): the text the page held before the reload on the
   * left, the live model on the right. The page opens it itself; the host is told through `diff.state` (`kind: 'reload'`).
   * Throws `BridgeRequestError` (`not_found`) when the document is not open.
   */
  openReload(docId: string, previousText: string): DiffOpenResult {
    return this.#show(docId, previousText, RELOAD_LABEL, 'reload');
  }

  /** What the shown diff compares (`disk` while none is open). */
  get kind(): DiffKind {
    return this.#kind;
  }

  #show(docId: string, leftText: string, leftLabel: string, kind: DiffKind): DiffOpenResult {
    const model = this.#editor.getModel();
    const current = this.#currentDocument();
    if (model === null || current?.docId !== docId) throw new BridgeRequestError({ code: 'not_found', message: `Document '${docId}' is not open in this page.` });
    this.#beforeShow();
    if (this.#diffEditor !== undefined && this.#docId !== docId) this.close('documentReplaced');

    const first = this.#diffEditor === undefined;
    if (first) this.#create(model, leftText);
    this.#docId = docId;
    this.#modified = model;
    if (kind !== this.#kind) this.#lastReported = '';
    this.#kind = kind;
    this.#applyKindText();
    this.#sides.textContent = `Left: ${leftLabel}   Right: ${BUFFER_LABEL}`;
    this.#ariaLabels.left = `${leftLabel} (left, read-only)`;
    this.#diffEditor?.getOriginalEditor().updateOptions({ ariaLabel: this.#ariaLabels.left });
    if (!first) this.#original?.setValue(leftText);
    this.#stale = true;
    this.#layout.setDiffOpen(true);
    this.#root.dataset['folioDiffState'] = 'computing';
    this.#syncReadOnly();
    this.#renderStatus();
    this.#diffEditor?.getModifiedEditor().focus();
    return { version: current.version };
  }

  /** `diff.close` and the Close button. Does nothing when no diff is open. */
  close(reason: DiffCloseReason): void {
    const diffEditor = this.#diffEditor;
    if (diffEditor === undefined || this.#closing) return;
    this.#closing = true;
    const docId = this.#docId ?? '';
    for (const s of this.#subscriptions) s.dispose();
    this.#subscriptions = [];
    this.#currentDecoration?.clear();
    this.#currentDecoration = undefined;
    // Detach before anything disposes the live model: the diff editor must not hold it.
    diffEditor.setModel(null);
    diffEditor.dispose();
    this.#original?.dispose();
    this.#diffEditor = undefined;
    this.#original = undefined;
    this.#modified = undefined;
    this.#docId = undefined;
    this.#changes = [];
    this.#current = -1;
    this.#stale = false;
    this.#lastReported = '';
    this.#flushWaiters();
    this.#editorHost.replaceChildren();
    delete this.#root.dataset['folioDiffState'];
    delete this.#root.dataset['folioDiffHunks'];
    this.#layout.setDiffOpen(false);
    this.#closing = false;
    if (reason !== 'documentReplaced') this.#editor.focus();
    const closedKind = this.#kindOnWire();
    this.#kind = 'disk';
    this.#applyKindText();
    this.#emitState({ docId, open: false, hunkCount: 0, closeReason: reason, ...closedKind });
  }

  next(): void {
    this.#goTo(stepHunk(this.#current, this.#changes.length, 'next'));
  }

  previous(): void {
    this.#goTo(stepHunk(this.#current, this.#changes.length, 'previous'));
  }

  /** Takes the disk version of the current change into the buffer as one undoable edit. Resolves when the diff recomputed. */
  async acceptCurrent(): Promise<void> {
    if (!this.#canEdit()) return;
    await this.#waitFresh();
    const change = this.#changes[this.#current < 0 ? 0 : this.#current];
    const original = this.#original;
    const modified = this.#modified;
    if (change === undefined || original === undefined || modified === undefined) return;
    this.#apply([hunkEdit(change, original, modified)]);
    await this.#waitFresh();
  }

  /** Takes the disk version of every change into the buffer as one undoable edit. */
  async acceptAll(): Promise<void> {
    if (!this.#canEdit()) return;
    await this.#waitFresh();
    const original = this.#original;
    const modified = this.#modified;
    if (original === undefined || modified === undefined || this.#changes.length === 0) return;
    this.#apply(hunkEdits(this.#changes, original, modified));
    await this.#waitFresh();
  }

  dispose(): void {
    this.close('host');
    this.#root.removeEventListener('keydown', this.#onKeyDownCapture, { capture: true });
    this.#root.removeEventListener('keydown', this.#onKeyDown);
  }

  // ---- Internals -------------------------------------------------------------------------------

  #create(model: MonacoEditor.ITextModel, diskText: string): void {
    const monaco = this.#monaco;
    const raw = this.#editor.getRawOptions();
    const diffEditor = monaco.editor.createDiffEditor(this.#editorHost, {
      automaticLayout: true,
      renderSideBySide: true,
      // Narrow panes fall back to the inline view on their own.
      useInlineViewWhenSpaceIsLimited: true,
      // Whitespace-only changes are real changes of the file: accepting all must make the buffer equal the disk text.
      ignoreTrimWhitespace: false,
      // Accept is Folio's own (one undoable edit, one batch for all); Monaco's gutter revert would be a second path.
      renderMarginRevertIcon: false,
      originalEditable: false,
      renderIndicators: true,
      hideUnchangedRegions: { enabled: true, contextLineCount: 3, minimumLineCount: 4, revealLineCount: 20 },
      readOnly: raw.readOnly ?? false,
      ...(raw.fontFamily === undefined ? {} : { fontFamily: raw.fontFamily }),
      ...(raw.fontSize === undefined ? {} : { fontSize: raw.fontSize }),
      wordWrap: raw.wordWrap ?? 'off',
      minimap: { enabled: false },
      unusualLineTerminators: 'off',
      links: false,
      mouseWheelZoom: false,
      fixedOverflowWidgets: true,
      accessibilitySupport: 'auto',
      ariaLabel: KIND_TEXT[this.#kind].pane,
      scrollBeyondLastLine: false,
    });
    // The disk side is its own model with the buffer's language; Monaco never writes it (`originalEditable: false`).
    this.#original = monaco.editor.createModel(diskText, model.getLanguageId());
    diffEditor.setModel({ original: this.#original, modified: model });
    this.#diffEditor = diffEditor;
    this.#currentDecoration = diffEditor.getModifiedEditor().createDecorationsCollection();
    this.#subscriptions = [
      diffEditor.onDidUpdateDiff(() => {
        this.#onDiffUpdated();
      }),
      model.onDidChangeContent(() => {
        this.#stale = true;
        this.#root.dataset['folioDiffState'] = 'computing';
      }),
      model.onDidChangeLanguage((e) => {
        if (this.#original !== undefined) monaco.editor.setModelLanguage(this.#original, e.newLanguage);
      }),
      keepLeftSideWrap(monaco, diffEditor.getOriginalEditor()),
      this.#keepAriaLabel(diffEditor.getOriginalEditor(), () => this.#ariaLabels.left),
      this.#keepAriaLabel(diffEditor.getModifiedEditor(), () => this.#ariaLabels.right),
      diffEditor.getModifiedEditor().onDidChangeCursorPosition((e) => {
        const at = hunkAtLine(this.#changes, e.position.lineNumber);
        if (at !== this.#current && this.#changes.length > 0) {
          this.#current = at;
          this.#renderStatus();
        }
      }),
    ];
  }

  /**
   * Gives one side's text box its name and keeps it. Monaco 0.58's diff editor re-applies the sub-editor options
   * whenever its layout changes and passes an empty ariaLabel each time (diffEditorEditors.js `_updateAriaLabel`), so
   * both boxes ended up nameless; `originalAriaLabel` is lost the same way (axe aria-input-field-name, folio-8gx.2).
   */
  #keepAriaLabel(editor: MonacoEditor.ICodeEditor, name: () => string): IDisposable {
    const option = this.#monaco.editor.EditorOption.ariaLabel;
    editor.updateOptions({ ariaLabel: name() });
    return editor.onDidChangeConfiguration((e) => {
      if (e.hasChanged(option) && editor.getOption(option) !== name()) editor.updateOptions({ ariaLabel: name() });
    });
  }

  #onDiffUpdated(): void {
    const diffEditor = this.#diffEditor;
    if (diffEditor === undefined) return;
    this.#stale = false;
    this.#changes = diffEditor.getLineChanges() ?? [];
    if (this.#changes.length === 0) this.#current = -1;
    else if (this.#current < 0) this.#current = 0;
    else this.#current = Math.min(this.#current, this.#changes.length - 1);
    this.#root.dataset['folioDiffState'] = 'ready';
    this.#root.dataset['folioDiffHunks'] = String(this.#changes.length);
    this.#renderStatus();
    this.#reportState();
    this.#flushWaiters();
  }

  #reportState(): void {
    const docId = this.#docId;
    if (docId === undefined) return;
    const key = `${docId}:${this.#kind}:${String(this.#changes.length)}`;
    if (key === this.#lastReported) return;
    this.#lastReported = key;
    this.#emitState({ docId, open: true, hunkCount: this.#changes.length, ...this.#kindOnWire() });
  }

  /** `disk` is left out of `diff.state`, as before the other kinds existed (ADR 0352). */
  #kindOnWire(): { kind?: DiffKind } {
    return this.#kind === 'disk' ? {} : { kind: this.#kind };
  }

  /** Title, pane name and accept wording follow the kind of diff (ADR 0354, 0868); the actions and their ids are the same. */
  #applyKindText(): void {
    const text = KIND_TEXT[this.#kind];
    this.#title.textContent = text.title;
    this.#root.setAttribute('aria-label', text.pane);
    this.#root.dataset['folioDiffKind'] = this.#kind;
    this.#buttons.accept.element.textContent = text.accept[0];
    this.#buttons.accept.element.title = text.accept[1];
    this.#buttons.acceptAll.element.textContent = text.acceptAll[0];
    this.#buttons.acceptAll.element.title = text.acceptAll[1];
  }

  #renderStatus(): void {
    const canEdit = this.#canEdit();
    const count = this.#changes.length;
    this.#status.textContent = this.isOpen && this.#stale && count === 0 ? 'Comparing...' : hunkCaption(this.#current, count);
    this.#buttons.previous.element.disabled = count === 0;
    this.#buttons.next.element.disabled = count === 0;
    this.#buttons.accept.element.disabled = count === 0 || !canEdit;
    this.#buttons.acceptAll.element.disabled = count === 0 || !canEdit;
    this.#decorateCurrent();
  }

  #decorateCurrent(): void {
    const collection = this.#currentDecoration;
    if (collection === undefined) return;
    const change = this.#changes[this.#current];
    if (change === undefined || change.modifiedEndLineNumber === 0) {
      collection.clear();
      return;
    }

    collection.set([
      {
        range: new this.#monaco.Range(change.modifiedStartLineNumber, 1, change.modifiedEndLineNumber, 1),
        options: { isWholeLine: true, className: 'folio-diff-current-line', linesDecorationsClassName: 'folio-diff-current-margin' },
      },
    ]);
  }

  #goTo(index: number): void {
    const change = this.#changes[index];
    const diffEditor = this.#diffEditor;
    if (change === undefined || diffEditor === undefined) return;
    this.#current = index;
    const modified = diffEditor.getModifiedEditor();
    const line = hunkLine(change);
    modified.setPosition({ lineNumber: line, column: 1 });
    modified.revealLineInCenterIfOutsideViewport(line);
    modified.focus();
    this.#renderStatus();
  }

  #canEdit(): boolean {
    return this.#diffEditor !== undefined && this.#modified !== undefined && this.#editor.getRawOptions().readOnly !== true;
  }

  #syncReadOnly(): void {
    this.#diffEditor?.updateOptions({ readOnly: this.#editor.getRawOptions().readOnly ?? false });
    this.#renderStatus();
  }

  #apply(edits: ReturnType<typeof hunkEdits>): void {
    const model = this.#modified;
    if (model === undefined || edits.length === 0) return;
    this.#stale = true;
    this.#root.dataset['folioDiffState'] = 'computing';
    model.pushStackElement();
    // Several calls between two stack elements are still one undo step.
    for (const call of editCalls(edits)) {
      model.pushEditOperations(
        null,
        call.map((e) => ({ range: new this.#monaco.Range(e.range.startLine, e.range.startColumn, e.range.endLine, e.range.endColumn), text: e.text })),
        () => null,
      );
    }

    model.pushStackElement();
  }

  /** Resolves once the diff editor's answer matches the buffer, or after `diffWaitMs` with whatever it last computed. */
  #waitFresh(): Promise<void> {
    if (!this.#stale) return Promise.resolve();
    return new Promise((resolve) => {
      const timer = setTimeout(() => {
        this.#stale = false;
        this.#changes = this.#diffEditor?.getLineChanges() ?? this.#changes;
        done();
      }, this.#diffWaitMs);
      const done = (): void => {
        clearTimeout(timer);
        resolve();
      };
      this.#waiters.push(done);
    });
  }

  #flushWaiters(): void {
    const waiters = this.#waiters;
    this.#waiters = [];
    for (const w of waiters) w();
  }

  readonly #onKeyDownCapture = (e: KeyboardEvent): void => {
    if (e.isComposing) return;
    let handled = true;
    if (e.key === 'F8' && !e.ctrlKey && !e.altKey) {
      if (e.shiftKey) this.previous();
      else this.next();
    } else if (e.key === 'Enter' && e.altKey && !e.ctrlKey) {
      if (e.shiftKey) void this.acceptAll();
      else void this.acceptCurrent();
    } else {
      handled = false;
    }

    if (handled) {
      e.preventDefault();
      e.stopPropagation();
    }
  };

  readonly #onKeyDown = (e: KeyboardEvent): void => {
    // Monaco handles its own Escape first (find widget, multiple cursors).
    if (takenByEditor(e) || e.isComposing) return;
    if (e.key === 'Escape' && !e.ctrlKey && !e.altKey && !e.shiftKey) {
      e.preventDefault();
      e.stopPropagation();
      this.close('user');
    }
  };
}
