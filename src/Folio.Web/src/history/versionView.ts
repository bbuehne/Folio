/**
 * The read-only version views of local history (folio-d64.1.3, ADR 0833): two versions of the open document in Monaco's diff
 * editor, or one version rendered by the preview's own renderer, or one version as read-only text.
 *
 * Read-only is built in three layers, none of which is the host's goodwill:
 * 1. The versions live in models of their own (`monaco.editor.createModel`), created for this view and disposed with it. The
 *    document's live model, the Raw editor and the existing diff view are never passed to anything here.
 * 2. Every Monaco editor here is created with `readOnly: true` (the diff editor also `originalEditable: false`), and the view
 *    sets it again on each sub-editor, so no typing, paste, cut, drop or undo can change a model.
 * 3. There is nothing that writes: no accept or revert button, no key for it, and no code path from this view to the
 *    session, the bridge's edit messages or the live model.
 *
 * The view replaces every other pane while it is open (`ViewLayout.setHistoryOpen` only hides them) and gives them back on
 * close, so the mode, the splitter, an open diff view and the scroll positions are exactly as they were. Focus goes back to the
 * element that had it when the view opened.
 */
import type { editor as MonacoEditor, IDisposable } from 'monaco-editor/editor/editor.api';
import type {
  DiffCloseReason,
  HistoryOpenDiffPayload,
  HistoryOpenResult,
  HistoryOpenVersionPayload,
  HistoryStatePayload,
  HistoryVersion,
  HistoryViewKind,
} from '../bridge/protocol';
import { BridgeRequestError } from '../bridge/client';
import { hunkAtLine, hunkLine, stepHunk, type LineChange } from '../editor/diffHunks';
import { keepLeftSideWrap } from '../editor/diffWrap';
import { carryEditorColours } from '../editor/monacoAdapter';
import type { Monaco } from '../editor/monacoSetup';
import { takenByEditor } from '../editor/takenByEditor';
import { exceedsUtf8Bytes } from '../render/preview';
import type { ViewLayout } from '../views/viewLayout';
import type { RenderedVersionPort } from './renderedVersion';
import { diffStatus, hasPageRenderedView, MAX_COMPARE_BYTES, MAX_COMPARE_MEGABYTES, singleStatus, tooLargeSide, type TooLarge } from './versionStatus';

export interface HistoryViewOptions {
  monaco: Monaco;
  /** The Raw editor: read for its font and wrapping only; never its model. */
  editor: MonacoEditor.IStandaloneCodeEditor;
  layout: Pick<ViewLayout, 'historyPane' | 'setHistoryOpen'>;
  /**
   * Makes the rendered view inside `root` (an empty scroll container the view owns). Called once, on the first rendered version. The
   * `data-folio-history-render` attribute on `root` is `pending` or `complete`; `setRenderPending` keeps it.
   */
  createRendered: (root: HTMLElement, setRenderPending: (pending: boolean) => void) => RenderedVersionPort;
  /** Sends `history.state` to the host. */
  emitState: (state: HistoryStatePayload) => void;
  /** The open document's id (`EditorSession.current`). */
  currentDocument: () => { docId: string } | undefined;
  /** Runs before a view opens, once the document is known to be open: the page closes a comparison with the buffer (ADR 0868). */
  beforeOpen?: () => void;
  /** Gives the keyboard back to the page's editor or diff view when the element focused before the view opened cannot take it. */
  restoreFocus: () => void;
  /** Versions above this many UTF-8 bytes are shown without a comparison (default {@link MAX_COMPARE_BYTES}). */
  maxCompareBytes?: number;
}

const TITLE_DIFF = 'Compare versions';
const TITLE_VERSION = 'Viewing version';

/** Owns the history pane, its toolbar, its models and its editors. At most one view is open at a time. */
export class HistoryView {
  readonly #monaco: Monaco;
  readonly #editor: MonacoEditor.IStandaloneCodeEditor;
  readonly #layout: HistoryViewOptions['layout'];
  readonly #emitState: (state: HistoryStatePayload) => void;
  readonly #currentDocument: HistoryViewOptions['currentDocument'];
  readonly #beforeOpen: () => void;
  readonly #restoreFocus: () => void;
  readonly #maxBytes: number;
  readonly #createRendered: HistoryViewOptions['createRendered'];
  /** Made on the first rendered version, so a page that never shows one has no second preview in its DOM (and no second worker). */
  #rendered: RenderedVersionPort | undefined;
  #thresholdBytes: number | undefined;

  readonly #pane: HTMLElement;
  readonly #title: HTMLElement;
  readonly #sides: HTMLElement;
  readonly #status: HTMLElement;
  readonly #previous: HTMLButtonElement;
  readonly #next: HTMLButtonElement;
  readonly #close: HTMLButtonElement;
  readonly #editorHost: HTMLElement;
  readonly #renderedRoot: HTMLElement;

  #docId: string | undefined;
  #kind: HistoryViewKind | undefined;
  #previousFocus: Element | undefined;
  #diffEditor: MonacoEditor.IStandaloneDiffEditor | undefined;
  #textEditor: MonacoEditor.IStandaloneCodeEditor | undefined;
  #models: MonacoEditor.ITextModel[] = [];
  #subscriptions: IDisposable[] = [];
  #changes: readonly LineChange[] = [];
  #current = -1;
  #computing = false;
  #differsOnlyInEncoding = false;
  #tooLarge: TooLarge;
  #lastReported = '';
  #singleLanguage = '';
  #closing = false;
  #ariaLabels = { left: '', right: '' };

  constructor(options: HistoryViewOptions) {
    this.#monaco = options.monaco;
    this.#editor = options.editor;
    this.#layout = options.layout;
    this.#emitState = options.emitState;
    this.#currentDocument = options.currentDocument;
    this.#beforeOpen = options.beforeOpen ?? ((): void => undefined);
    this.#restoreFocus = options.restoreFocus;
    this.#maxBytes = options.maxCompareBytes ?? MAX_COMPARE_BYTES;

    const doc = options.layout.historyPane.ownerDocument;
    const pane = options.layout.historyPane;
    pane.classList.add('folio-history');
    pane.setAttribute('role', 'region');
    pane.setAttribute('aria-label', 'Version of the document, read-only');

    const bar = doc.createElement('div');
    bar.className = 'folio-history-bar';
    bar.setAttribute('role', 'toolbar');
    bar.setAttribute('aria-label', 'Version actions');
    this.#title = doc.createElement('span');
    this.#title.className = 'folio-history-title';
    this.#sides = doc.createElement('span');
    this.#sides.className = 'folio-history-sides';
    this.#status = doc.createElement('span');
    this.#status.className = 'folio-history-status';
    this.#status.setAttribute('role', 'status');
    this.#status.setAttribute('aria-live', 'polite');
    const button = (id: string, label: string, title: string, shortcuts: string, onClick: () => void): HTMLButtonElement => {
      const element = doc.createElement('button');
      element.type = 'button';
      element.className = 'folio-history-button';
      element.dataset['folioHistoryAction'] = id;
      element.textContent = label;
      element.title = title;
      element.setAttribute('aria-keyshortcuts', shortcuts);
      element.addEventListener('click', onClick);
      return element;
    };
    this.#previous = button('previous', 'Previous change', 'Go to the previous change (Shift+F8)', 'Shift+F8', () => {
      this.previous();
    });
    this.#next = button('next', 'Next change', 'Go to the next change (F8)', 'F8', () => {
      this.next();
    });
    this.#close = button('close', 'Close', 'Close the version and go back (Escape)', 'Escape', () => {
      this.close('user');
    });
    bar.append(this.#title, this.#sides, this.#status, this.#previous, this.#next, this.#close);

    this.#editorHost = doc.createElement('div');
    this.#editorHost.className = 'folio-history-editor';
    this.#renderedRoot = doc.createElement('div');
    this.#renderedRoot.className = 'folio-pane-preview folio-history-rendered';
    this.#renderedRoot.setAttribute('role', 'region');
    this.#renderedRoot.setAttribute('aria-label', 'Rendered version, read-only');
    this.#renderedRoot.tabIndex = 0; // a tab stop, like the preview pane (axe scrollable-region-focusable, ADR 0815)
    this.#renderedRoot.hidden = true;
    this.#editorHost.hidden = true;
    pane.replaceChildren(bar, this.#editorHost, this.#renderedRoot);
    this.#pane = pane;

    this.#createRendered = options.createRendered;

    pane.addEventListener('keydown', this.#onKeyDownCapture, { capture: true });
    pane.addEventListener('keydown', this.#onKeyDown);
    this.#renderStatus();
  }

  get isOpen(): boolean {
    return this.#kind !== undefined;
  }

  /** What is shown, or undefined. */
  get kind(): HistoryViewKind | undefined {
    return this.#kind;
  }

  /** True while a Monaco editor (diff or text) is what the view shows: the find commands act on it then. */
  get showsEditor(): boolean {
    return this.#diffEditor !== undefined || this.#textEditor !== undefined;
  }

  /** The Monaco editor to search in while a diff or a text version is shown (the newer side of a diff). */
  get modifiedEditor(): MonacoEditor.ICodeEditor | undefined {
    return this.#diffEditor?.getModifiedEditor() ?? this.#textEditor;
  }

  /** Number of changes of a shown diff (0 otherwise). */
  get changeCount(): number {
    return this.#changes.length;
  }

  /** The app theme changed. */
  refreshThemedBlocks(): void {
    if (this.#kind === 'rendered') this.#rendered?.refreshThemedBlocks();
  }

  /** `largeFile.previewThresholdBytes` from the host's settings. */
  setThresholdBytes(bytes: number | undefined): void {
    this.#thresholdBytes = bytes;
    this.#rendered?.setThresholdBytes(bytes);
  }

  /** Gives the open view the keyboard (region cycling, ADR 0821). False when none is open. */
  focus(): boolean {
    if (this.#kind === undefined) return false;
    this.#focusContent();
    return true;
  }

  /** The editor's font size changed with the content zoom (ADR 0734). */
  setFontSize(fontSize: number | undefined): void {
    if (fontSize === undefined) return;
    this.#diffEditor?.updateOptions({ fontSize });
    this.#textEditor?.updateOptions({ fontSize });
  }

  /** `history.openDiff`. Throws `BridgeRequestError` (`not_found`) when the document is not open. */
  openDiff(payload: HistoryOpenDiffPayload): HistoryOpenResult {
    this.#begin(payload.docId);
    this.#teardownContent();
    const { left, right } = payload;
    const leftBig = exceedsUtf8Bytes(left.text, this.#maxBytes);
    const rightBig = exceedsUtf8Bytes(right.text, this.#maxBytes);
    this.#tooLarge = tooLargeSide(leftBig, rightBig);
    this.#differsOnlyInEncoding = payload.differsOnlyInEncoding === true;
    this.#kind = 'diff';
    this.#title.textContent = TITLE_DIFF;
    this.#sides.textContent = `Left: ${left.label}   Right: ${right.label}`;
    this.#ariaLabels = { left: `${left.label} (left, read-only)`, right: `${right.label} (right, read-only)` };
    this.#pane.setAttribute('aria-label', `Versions compared: ${left.label} and ${right.label}, read-only`);
    this.#showEditorHost();
    this.#createDiff(left, right);
    this.#computing = this.#tooLarge === undefined;
    this.#pane.dataset['folioHistoryKind'] = 'diff';
    this.#pane.dataset['folioHistoryState'] = this.#computing ? 'computing' : 'ready';
    if (!this.#computing) this.#pane.dataset['folioHistoryChanges'] = '0';
    this.#renderStatus();
    this.#focusContent();
    this.#reportState(); // a diff that is still computing is reported when it answers
    return { kind: 'diff' };
  }

  /** `history.openVersion`. Throws `BridgeRequestError` (`not_found`) when the document is not open. */
  openVersion(payload: HistoryOpenVersionPayload): HistoryOpenResult {
    this.#begin(payload.docId);
    this.#teardownContent();
    const version = payload.version;
    this.#singleLanguage = version.languageId;
    const rendered = hasPageRenderedView(version.languageId);
    this.#kind = rendered ? 'rendered' : 'text';
    this.#title.textContent = TITLE_VERSION;
    this.#sides.textContent = version.label;
    this.#pane.setAttribute('aria-label', `Version ${version.label}, read-only`);
    this.#pane.dataset['folioHistoryKind'] = this.#kind;
    this.#pane.dataset['folioHistoryState'] = 'ready';
    if (rendered) {
      this.#editorHost.hidden = true;
      this.#renderedRoot.hidden = false;
      this.#renderedRoot.dataset['folioHistoryRender'] = 'pending';
      this.#renderedPort().show(payload.docId, version.languageId, version.text);
    } else {
      this.#showEditorHost();
      this.#createText(version);
    }

    this.#renderStatus();
    this.#focusContent();
    this.#reportState();
    return { kind: this.#kind };
  }

  /** `history.close`, the Close button and Escape. Does nothing when no view is open. */
  close(reason: DiffCloseReason): void {
    if (this.#kind === undefined || this.#closing) return;
    this.#closing = true;
    const docId = this.#docId ?? '';
    this.#teardownContent();
    this.#kind = undefined;
    this.#docId = undefined;
    this.#tooLarge = undefined;
    delete this.#pane.dataset['folioHistoryKind'];
    delete this.#pane.dataset['folioHistoryState'];
    delete this.#pane.dataset['folioHistoryChanges'];
    this.#layout.setHistoryOpen(false);
    const previous = this.#previousFocus;
    this.#previousFocus = undefined;
    this.#closing = false;
    if (reason !== 'documentReplaced') this.#giveFocusBack(previous);
    this.#lastReported = '';
    this.#emitState({ docId, open: false, closeReason: reason });
  }

  next(): void {
    this.#goTo(stepHunk(this.#current, this.#changes.length, 'next'));
  }

  previous(): void {
    this.#goTo(stepHunk(this.#current, this.#changes.length, 'previous'));
  }

  dispose(): void {
    this.close('host');
    this.#pane.removeEventListener('keydown', this.#onKeyDownCapture, { capture: true });
    this.#pane.removeEventListener('keydown', this.#onKeyDown);
  }

  // ---- Internals -------------------------------------------------------------------------------

  /** Checks the document, remembers the focus and shows the pane. A view that is open already keeps the first focus. */
  #begin(docId: string): void {
    const current = this.#currentDocument();
    if (current?.docId !== docId) throw new BridgeRequestError({ code: 'not_found', message: `Document '${docId}' is not open in this page.` });
    this.#beforeOpen();
    if (this.#kind === undefined) {
      const active = this.#pane.ownerDocument.activeElement;
      this.#previousFocus = active === null || this.#pane.contains(active) ? undefined : active;
    }

    this.#docId = docId;
    this.#layout.setHistoryOpen(true);
  }

  #renderedPort(): RenderedVersionPort {
    if (this.#rendered === undefined) {
      this.#rendered = this.#createRendered(this.#renderedRoot, (pending) => {
        this.#renderedRoot.dataset['folioHistoryRender'] = pending ? 'pending' : 'complete';
      });
      if (this.#thresholdBytes !== undefined) this.#rendered.setThresholdBytes(this.#thresholdBytes);
    }

    return this.#rendered;
  }

  #showEditorHost(): void {
    this.#renderedRoot.hidden = true;
    this.#editorHost.hidden = false;
  }

  /** Disposes editors, models and the rendered DOM of what was shown; leaves the layout and the remembered focus alone. */
  #teardownContent(): void {
    for (const s of this.#subscriptions) s.dispose();
    this.#subscriptions = [];
    // Detach the models before anything disposes them: an editor must not hold a disposed model.
    this.#diffEditor?.setModel(null);
    this.#diffEditor?.dispose();
    this.#textEditor?.setModel(null);
    this.#textEditor?.dispose();
    this.#diffEditor = undefined;
    this.#textEditor = undefined;
    for (const m of this.#models) m.dispose();
    this.#models = [];
    this.#editorHost.replaceChildren();
    if (this.#kind === 'rendered') this.#rendered?.clear();
    this.#changes = [];
    this.#current = -1;
    this.#computing = false;
    this.#lastReported = '';
    this.#editorHost.hidden = true;
    this.#renderedRoot.hidden = true;
    delete this.#renderedRoot.dataset['folioHistoryRender'];
    delete this.#pane.dataset['folioHistoryChanges'];
  }

  #fontOptions(): MonacoEditor.IEditorOptions {
    const raw = this.#editor.getRawOptions();
    return {
      ...(raw.fontFamily === undefined ? {} : { fontFamily: raw.fontFamily }),
      ...(raw.fontSize === undefined ? {} : { fontSize: raw.fontSize }),
      wordWrap: raw.wordWrap ?? 'off',
    };
  }

  #createDiff(left: HistoryVersion, right: HistoryVersion): void {
    const monaco = this.#monaco;
    const diffEditor = monaco.editor.createDiffEditor(this.#editorHost, {
      automaticLayout: true,
      renderSideBySide: true,
      useInlineViewWhenSpaceIsLimited: true,
      // Whitespace-only changes are real changes of a version (as in the existing diff view, ADR 0351).
      ignoreTrimWhitespace: false,
      renderMarginRevertIcon: false,
      // Both sides read-only: the original through originalEditable, the modified through readOnly.
      originalEditable: false,
      readOnly: true,
      renderIndicators: true,
      hideUnchangedRegions: { enabled: true, contextLineCount: 3, minimumLineCount: 4, revealLineCount: 20 },
      maxFileSize: MAX_COMPARE_MEGABYTES,
      ...this.#fontOptions(),
      minimap: { enabled: false },
      unusualLineTerminators: 'off',
      links: false,
      mouseWheelZoom: false,
      fixedOverflowWidgets: true,
      accessibilitySupport: 'auto',
      ariaLabel: 'Versions compared',
      scrollBeyondLastLine: false,
    });
    const original = monaco.editor.createModel(left.text, left.languageId);
    const modified = monaco.editor.createModel(right.text, right.languageId);
    this.#models = [original, modified];
    diffEditor.setModel({ original, modified });
    // Belt and braces: the diff widget derives the sub-editors' options itself; state the read-only ones here too.
    diffEditor.getOriginalEditor().updateOptions({ readOnly: true, domReadOnly: true });
    diffEditor.getModifiedEditor().updateOptions({ readOnly: true, domReadOnly: true });
    this.#diffEditor = diffEditor;
    this.#subscriptions = [
      diffEditor.onDidUpdateDiff(() => {
        this.#onDiffUpdated();
      }),
      keepLeftSideWrap(monaco, diffEditor.getOriginalEditor()),
      this.#keepAriaLabel(diffEditor.getOriginalEditor(), () => this.#ariaLabels.left),
      this.#keepAriaLabel(diffEditor.getModifiedEditor(), () => this.#ariaLabels.right),
      diffEditor.getModifiedEditor().onDidChangeCursorPosition((e) => {
        const at = hunkAtLine(this.#changes, e.position.lineNumber);
        if (at !== this.#current && this.#changes.length > 0) {
          this.#current = at;
          this.#renderStatus();
          this.#reportState();
        }
      }),
    ];
  }

  #createText(version: HistoryVersion): void {
    const monaco = this.#monaco;
    const model = monaco.editor.createModel(version.text, version.languageId);
    this.#models = [model];
    carryEditorColours(this.#editorHost);
    const editor = monaco.editor.create(this.#editorHost, {
      model,
      readOnly: true,
      domReadOnly: true,
      automaticLayout: true,
      ...this.#fontOptions(),
      minimap: { enabled: false },
      unusualLineTerminators: 'off',
      links: false,
      mouseWheelZoom: false,
      fixedOverflowWidgets: true,
      accessibilitySupport: 'auto',
      ariaLabel: `${version.label} (read-only)`,
      scrollBeyondLastLine: false,
    });
    this.#textEditor = editor;
  }

  /**
   * Gives one side's text box its name and keeps it: Monaco 0.58's diff editor re-applies the sub-editor options when its
   * layout changes and passes an empty ariaLabel (see DiffView, folio-8gx.2).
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
    this.#computing = false;
    this.#changes = diffEditor.getLineChanges() ?? [];
    if (this.#changes.length === 0) this.#current = -1;
    else if (this.#current < 0) this.#current = 0;
    else this.#current = Math.min(this.#current, this.#changes.length - 1);
    this.#pane.dataset['folioHistoryState'] = 'ready';
    this.#pane.dataset['folioHistoryChanges'] = String(this.#changes.length);
    this.#renderStatus();
    this.#reportState();
  }

  #renderStatus(): void {
    const count = this.#changes.length;
    if (this.#kind === 'diff') {
      this.#status.textContent = diffStatus({
        computing: this.#computing,
        count,
        current: this.#current,
        differsOnlyInEncoding: this.#differsOnlyInEncoding,
        tooLarge: this.#tooLarge,
      });
    } else if (this.#kind !== undefined) {
      this.#status.textContent = singleStatus(this.#kind, this.#singleLanguage);
    } else {
      this.#status.textContent = '';
    }

    const diff = this.#kind === 'diff';
    this.#previous.hidden = !diff;
    this.#next.hidden = !diff;
    this.#previous.disabled = count === 0;
    this.#next.disabled = count === 0;
  }

  /** Tells the host what is open, when that differs from what it was last told. */
  #reportState(): void {
    const docId = this.#docId;
    const kind = this.#kind;
    if (docId === undefined || kind === undefined) return;
    const count = kind === 'diff' ? this.#changes.length : undefined;
    const current = kind === 'diff' ? (this.#changes.length === 0 ? 0 : this.#current + 1) : undefined;
    // A diff that has not answered yet is reported when it does; a version at once.
    if (kind === 'diff' && this.#computing) return;
    const key = `${docId}:${kind}:${String(count)}:${String(current)}`;
    if (key === this.#lastReported) return;
    this.#lastReported = key;
    this.#emitState({
      docId,
      open: true,
      kind,
      ...(count === undefined ? {} : { changeCount: count }),
      ...(current === undefined ? {} : { currentChange: current }),
    });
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
    this.#reportState();
  }

  #focusContent(): void {
    if (this.#diffEditor !== undefined) this.#diffEditor.getModifiedEditor().focus();
    else if (this.#textEditor !== undefined) this.#textEditor.focus();
    else this.#renderedRoot.focus();
  }

  /** Focus returns to the element that had it when the view opened; the page's own editor takes it when that cannot. */
  #giveFocusBack(previous: Element | undefined): void {
    const doc = this.#pane.ownerDocument;
    const usable = previous instanceof HTMLElement && previous.isConnected && previous !== doc.body && previous !== doc.documentElement;
    if (usable) previous.focus();
    if (!usable || doc.activeElement !== previous) this.#restoreFocus();
  }

  readonly #onKeyDownCapture = (e: KeyboardEvent): void => {
    if (e.isComposing || this.#kind !== 'diff') return;
    if (e.key === 'F8' && !e.ctrlKey && !e.altKey) {
      if (e.shiftKey) this.previous();
      else this.next();
      e.preventDefault();
      e.stopPropagation();
    }
  };

  readonly #onKeyDown = (e: KeyboardEvent): void => {
    // Monaco handles its own Escape first (the find widget).
    if (takenByEditor(e) || e.isComposing) return;
    if (e.key === 'Escape' && !e.ctrlKey && !e.altKey && !e.shiftKey) {
      e.preventDefault();
      e.stopPropagation();
      this.close('user');
    }
  };
}
