/**
 * The page end of one tab's document session (folio-7aq.3). Owns the Monaco model for the open
 * document and turns bridge requests into model operations and model events into bridge events.
 *
 * Rules (ADR 0120, 0122):
 * - Core owns the text and every line terminator (ADR 0014, 0034). Monaco keeps one EOL per model,
 *   so the model is a *view* of Core's lines: same line structure, terminators not represented.
 *   The page only ever reports line/column ranges plus inserted text, so lines the user did not
 *   touch keep their original terminators in Core.
 * - The page's `version` starts at `doc.open.version` and goes up by exactly one per forwarded
 *   content event. It is not Monaco's version id: EOL switches and flushes, which are never
 *   forwarded, would move that one.
 * - Monaco EOL changes (`isEolChange`) are never forwarded: Monaco reports them as one change that
 *   replaces the whole document with itself, which Core would apply as "rewrite every terminator".
 *   The page switches EOL after `doc.open` only when the host sends `doc.setOptions.eol` (Change Line Endings,
 *   ADR 0221); if Monaco does it anyway, it is reported as an error.
 * - Flushes (`isFlush`, a `setValue`) are never forwarded either. The page never calls `setValue`
 *   (a new `doc.open` creates a new model); if one happens it is reported and the next
 *   `doc.flush` hash check catches the difference (ARCHITECTURE 4.3 resync).
 * - Edits the host sends with `doc.applyEdits` come back as one `doc.changed` with origin `host`
 *   (the version must advance in one ordered stream). Core must not re-apply that event's text: it
 *   already holds the exact edits, terminators included (ADR 0122).
 */
import { BridgeRequestError } from '../bridge/client';
import { fromMonacoChanges } from '../bridge/monaco';
import type {
  ChangeOrigin,
  ChangeMarksCountPayload,
  CommentMark,
  CommentsActivatedPayload,
  ContentDataFilesPayload,
  CommentsMarksPayload,
  ViewUserActivePayload,
  CommandInvokePayload,
  CommandTypedAheadPayload,
  DocApplyEditsPayload,
  DocApplyEditsResult,
  DocChangedPayload,
  DocFlushResult,
  DocGetTextResult,
  DocOpenPayload,
  DocOpenResult,
  DocSavedPayload,
  DiffStatePayload,
  HistoryStatePayload,
  DocSetOptionsPayload,
  EditorSettings,
  EditorEditState,
  EditorViewState,
  ErrorReportPayload,
  EolKind,
  LogWritePayload,
  RenderCompletedPayload,
  Selection,
  TextEdit,
  ThemeInfo,
  ViewReadyPayload,
  ViewMode,
  ViewRevealPayload,
  ViewRevealPreviewPayload,
  ViewSetModePayload,
  ViewSetZoomPayload,
  ViewStatePayload,
} from '../bridge/protocol';
import { lfSha256 } from '../bridge/text';
import { changedLineRanges, type LineRange, mapLineThroughEdits } from './changedRegions';
import { ChangeMarkTracker, DEFAULT_CHANGE_MARKS_MODE, type MarksState, stepRun } from './changeMarks';
import { acceptMarks, inDocumentOrder, type Passage, passageOfLines, passageOfSelection } from './commentMarks';
import type { RenderState } from '../renderState';
import { sameEditState } from './editCommands';
import { clampZoom, stepZoom, type ZoomKey } from './keyboard';
import { resolveLanguageId } from './languageIds';
import { logKindOf } from '../log/logIndex';
import type { ContentChangeEvent, Disposable, EditorPort, TextModelPort, ViewOptions } from './ports';

/** The page events the editor page sends (all but the bridge's own). */
export interface SessionEvents {
  'doc.changed': DocChangedPayload;
  'view.state': ViewStatePayload;
  'view.ready': ViewReadyPayload;
  'error.report': ErrorReportPayload;
  'command.invoke': CommandInvokePayload;
  'command.typedAhead': CommandTypedAheadPayload;
  /** Sent by the live preview (folio-7aq.14), through the same emitter. */
  'render.completed': RenderCompletedPayload;
  /** Sent by the diff view (folio-e33.6), through the same emitter. */
  'diff.state': DiffStatePayload;
  /** Sent by the history view (folio-d64.1.3, ADR 0833), through the same emitter. */
  'history.state': HistoryStatePayload;
  /** Page diagnostics for the Folio log (task clicks that did not become an edit, folio-6e8), through the same emitter. */
  'log.write': LogWritePayload;
  /** Sent by the outline for an HTML document (folio-y2u.7, ADR 0533), through the same emitter. */
  'view.revealPreview': ViewRevealPreviewPayload;
  /** How many places the change marks cover (folio-d64.2.1, ADR 0834). */
  'changeMarks.count': ChangeMarksCountPayload;
  /** A comment mark was clicked, or Enter was pressed on it (ADR 0869). */
  'comments.activated': CommentsActivatedPayload;
  /** The data files the preview's charts use, sent by the live preview (folio-dw5, ADR 0310 addendum), through the same emitter. */
  'content.dataFiles': ContentDataFilesPayload;
  /** The user works in the page (wheel, keys, pointer): follow mode's hold (ADR 0835). */
  'view.userActive': ViewUserActivePayload;
}

export type EmitFn = <K extends keyof SessionEvents>(type: K, payload: SessionEvents[K]) => void;

export interface SessionOptions {
  emit: EmitFn;
  setRenderState: (state: RenderState, seq: number) => void;
  /** Delay of the trailing `view.state` event after cursor or scroll changes. */
  viewStateDelayMs?: number;
  /** Called when the host sets the tab's view mode (`view.setMode`); the page lays itself out (ADR 0170). */
  onViewMode?: (mode: ViewMode) => void;
  /** Optional timing marks (`performance.mark`), for the 50 MB measurement. */
  mark?: (name: string) => void;
  /** Follows the open document (the live preview, folio-7aq.14). Called synchronously. */
  observer?: DocumentObserver;
  /** Hears about reloads the host applied and about the user's own edits ("What changed", folio-e33.7). Called synchronously. */
  hostChanges?: HostChangeListener;
  /**
   * Called with the view's content zoom whenever it changes (Ctrl+wheel and the zoom keys, `view.setZoom`, a restored zoom in
   * `doc.open`), and once at construction. The preview, the CSV table and the diff view follow it (ADR 0734).
   */
  onZoom?: (zoom: number) => void;
  /** An outside write marked `places` places (ADR 0834): the live announcement, once per write. Not called for 0. */
  onChangeMarksWritten?: (places: number) => void;
  /** What the Edit menu's commands can do now (`view.state.edit`, folio-tdo, ADR 0851); without it `view.state` carries none. */
  editState?: () => EditorEditState | undefined;
}

/** A reload the host applied with `highlight: true` (ADR 0352): what "What changed" needs to open its diff. */
export interface ReloadInfo {
  readonly docId: string;
  /** The page version after the reload. */
  readonly version: number;
  /** The model text just before the reload (model EOL), the left side of the diff. */
  readonly previousText: string;
  /** The lines the reload changed, in the text after it. */
  readonly lineRanges: readonly LineRange[];
}

export interface HostChangeListener {
  /** After a `doc.applyEdits` with `reason: 'reload'` and `highlight: true` changed the text. */
  reloaded(info: ReloadInfo): void;
  /** After any content change that did not come from the host (typing, paste, undo, redo, accepted hunks). */
  edited(docId: string): void;
  /** The document was closed (replaced by another `doc.open` or the session disposed). */
  closed(): void;
}

/** The open document as an observer sees it; `getText` reads the live model (model EOL). */
export interface ObservedDocument {
  readonly docId: string;
  /** The `doc.open` number of this page (the seq of `view.ready`). */
  readonly seq: number;
  readonly version: number;
  readonly languageId: string;
  /** The document's read-only state now (`doc.open`, `doc.setOptions`); the task toggles follow it. */
  readonly readOnly: boolean;
  /** Follow end is on for the document, as the host said last (`doc.open`, a reload; ADR 0846). Absent: off. */
  readonly followEnd?: boolean;
  getText(): string;
}

export interface DocumentObserver {
  /** After every `doc.open`, once the model is set. */
  opened(doc: ObservedDocument): void;
  /** After every forwarded content change (the page version went up by one). */
  changed(doc: ObservedDocument): void;
  /** `doc.setOptions` changed the language. */
  languageChanged(doc: ObservedDocument): void;
  /** `doc.setOptions` changed the read-only state. */
  readOnlyChanged?(doc: ObservedDocument): void;
  /**
   * The change marks changed (ADR 0834, 0355): an outside write marked lines, a later edit moved or dropped marks, or they were
   * cleared. Follows `changed`; the line numbers are those of the text as it is now.
   */
  marksChanged?(doc: ObservedDocument, state: MarksState): void;
  /** The comment marks changed or moved with an edit (ADR 0869). Follows `changed`; the ranges are those in the text as it is now. */
  commentMarksChanged?(doc: ObservedDocument, marks: readonly CommentMark[]): void;
  /** The document was closed (replaced by another `doc.open` or the session disposed). */
  closed(): void;
}

/** Defaults until `bridge.hello` delivers the host's settings (mirror Core's defaults, ADR 0050). */
export const DEFAULT_SETTINGS: EditorSettings = {
  wordWrap: true,
  minimap: false,
  lineNumbers: true,
  fontFamily: "'Cascadia Mono', Consolas, 'Courier New', monospace",
  fontSize: 14,
  tabSize: 4,
  insertSpaces: true,
};

export const DEFAULT_THEME: ThemeInfo = { mode: 'light', accent: '#0078d4', reducedMotion: false };

/** Message shown when the user tries to type into a read-only document. */
export const READ_ONLY_MESSAGE = 'This document is read-only. Folio will not change this file.';

interface OpenDocument {
  docId: string;
  displayName: string;
  model: TextModelPort;
  subscription: Disposable;
  version: number;
  /** Monaco alternative version id -> page version, so undo back to a state reports its version. */
  altToVersion: Map<number, number>;
  readOnly: boolean;
  followEnd: boolean;
  overrides: DocSetOptionsPayload;
  /** The host's language id (as sent, before `resolveLanguageId`). */
  languageId: string;
  seq: number;
}

export class EditorSession {
  readonly #editor: EditorPort;
  readonly #emit: EmitFn;
  readonly #setRenderState: (state: RenderState, seq: number) => void;
  readonly #viewStateDelayMs: number;
  readonly #mark: (name: string) => void;
  readonly #onViewMode: (mode: ViewMode) => void;
  readonly #observer: DocumentObserver | undefined;
  readonly #hostChanges: HostChangeListener | undefined;
  #viewMode: ViewMode = 'raw';
  #doc: OpenDocument | undefined;
  #settings: EditorSettings = DEFAULT_SETTINGS;
  #theme: ThemeInfo = DEFAULT_THEME;
  #zoom = 1;
  /** `editor.zoom` from the settings: what Ctrl+0 returns to (ADR 0734). */
  #defaultZoom = 1;
  readonly #onZoom: (zoom: number) => void;
  #seq = 0;
  /** Set while the page applies `doc.applyEdits`, so the resulting event is tagged `host`. */
  #applyingHostEdits = false;
  #lastSaved: DocSavedPayload | undefined;
  #hostEventCount = 0;
  /** Set while the page switches the model EOL on the host's request, so the resulting event is not an error. */
  #settingEol = false;
  #viewStateTimer: ReturnType<typeof setTimeout> | undefined;
  readonly #viewSubscription: Disposable;
  /** The change marks of the open document (ADR 0834). */
  readonly #marks: ChangeMarkTracker;
  /** The comment marks of the open document, where they are now, in document order as the host sent them (ADR 0869). */
  #comments: readonly CommentMark[] = [];
  readonly #commentClicks: Disposable;
  /** The count last sent in `changeMarks.count`. */
  #sentMarkCount = 0;
  readonly #editState: () => EditorEditState | undefined;
  /** The `view.state.edit` last sent for the open document (ADR 0851). */
  #sentEditState: EditorEditState | undefined;

  constructor(editor: EditorPort, options: SessionOptions) {
    this.#editor = editor;
    this.#emit = options.emit;
    this.#setRenderState = options.setRenderState;
    this.#viewStateDelayMs = options.viewStateDelayMs ?? 200;
    this.#mark = options.mark ?? ((): void => undefined);
    this.#onViewMode = options.onViewMode ?? ((): void => undefined);
    this.#observer = options.observer;
    this.#hostChanges = options.hostChanges;
    this.#onZoom = options.onZoom ?? ((): void => undefined);
    this.#editState = options.editState ?? ((): undefined => undefined);
    const written = options.onChangeMarksWritten;
    this.#marks = new ChangeMarkTracker({
      onChange: (state) => {
        this.#marksChanged(state);
      },
      onWrite: (places) => {
        if (places > 0) written?.(places);
      },
    });
    this.#viewSubscription = editor.onDidChangeView(() => {
      this.#scheduleViewState();
    });
    this.#commentClicks = editor.onDidClickCommentMark((ids) => {
      this.activateComments(ids);
    });
    this.#applyView();
    editor.setTheme(this.#theme);
    this.#onZoom(this.#zoom);
  }

  /** The open document's language and whether it is read-only. */
  get currentKind(): { languageId: string; readOnly: boolean } | undefined {
    const doc = this.#doc;
    return doc === undefined ? undefined : { languageId: doc.languageId, readOnly: doc.readOnly };
  }

  /** The open document's id and page version, for tests and diagnostics. */
  get current(): { docId: string; version: number } | undefined {
    const doc = this.#doc;
    return doc === undefined ? undefined : { docId: doc.docId, version: doc.version };
  }

  get zoom(): number {
    return this.#zoom;
  }

  get seq(): number {
    return this.#seq;
  }

  /** The view mode the host last set (`raw` until it sends one). The host owns it; the page only lays out. */
  get viewMode(): ViewMode {
    return this.#viewMode;
  }

  // ---- Host requests ---------------------------------------------------------------------------

  /**
   * `doc.open`: replaces any open document with a new model. When it throws, no document is open and the editor is read-only:
   * the host hears an error, so nothing may be left that takes typing the host does not expect (ADR 0854).
   */
  open(payload: DocOpenPayload): DocOpenResult {
    try {
      return this.#open(payload);
    } catch (e) {
      this.#close();
      this.#applyView();
      throw e;
    }
  }

  #open(payload: DocOpenPayload): DocOpenResult {
    this.#mark('folio:doc.open:start');
    const seq = ++this.#seq;
    this.#setRenderState('pending', seq);
    this.#close();

    const model = this.#editor.createModel({ text: payload.content, languageId: resolveLanguageId(payload.languageId), eol: payload.newLineEol });
    model.setIndentation(this.#settings.tabSize, this.#settings.insertSpaces, true);
    const doc: OpenDocument = {
      docId: payload.docId,
      displayName: payload.displayName,
      model,
      subscription: { dispose: (): void => undefined },
      version: payload.version,
      altToVersion: new Map([[model.getAlternativeVersionId(), payload.version]]),
      readOnly: payload.readOnly,
      followEnd: payload.followEnd === true,
      overrides: { docId: payload.docId },
      languageId: payload.languageId,
      seq,
    };
    doc.subscription = model.onDidChangeContent((e) => {
      this.#onContentChanged(doc, e);
    });
    this.#doc = doc;
    this.#mark('folio:doc.open:model');

    const viewState = payload.viewState;
    const zoomBefore = this.#zoom;
    if (viewState !== undefined) this.#zoom = clampZoom(viewState.zoom);
    this.#applyView();
    if (this.#zoom !== zoomBefore) this.#onZoom(this.#zoom);
    this.#editor.setModel(model);
    if (viewState !== undefined) this.#editor.restoreView(viewState.selections, viewState.scrollTop);
    else if (payload.followEnd === true) this.#editor.scrollToEnd(); // Follow end opens at the end (ADR 0846)

    this.#notify(() => this.#observer?.opened(observed(doc)));
    void this.#completeRender(doc.docId, seq);
    return { version: doc.version };
  }

  /** `doc.getText`: the model text with its single EOL (Core's resync path, ARCHITECTURE 4.3). */
  getText(docId: string): DocGetTextResult {
    const doc = this.#require(docId);
    return { version: doc.version, content: doc.model.getText() };
  }

  /**
   * What `export.html` renders (folio-u6y.2): the live model's text, version, host language id and display name. Throws
   * `BridgeRequestError` (`not_found`) when `docId` is not the open document.
   */
  exportSnapshot(docId: string): { text: string; version: number; languageId: string; displayName: string } {
    const doc = this.#require(docId);
    return { text: doc.model.getText(), version: doc.version, languageId: doc.languageId, displayName: doc.displayName };
  }

  /**
   * `doc.flush`: version plus the SHA-256 of the text with LF breaks. Every `doc.changed` is sent
   * synchronously from the model event, so nothing is pending; the client's send queue puts this
   * reply after them.
   */
  async flush(docId: string): Promise<DocFlushResult> {
    const doc = this.#require(docId);
    const version = doc.version;
    const hash = await lfSha256(doc.model.getLfText());
    return { version, ...hash };
  }

  /** `doc.applyEdits`: host edits against `baseVersion`, or `conflict`. */
  applyEdits(payload: DocApplyEditsPayload): DocApplyEditsResult {
    const doc = this.#require(payload.docId);
    if (payload.baseVersion !== doc.version) {
      throw new BridgeRequestError({
        code: 'conflict',
        message: `Model is at version ${String(doc.version)}, not ${String(payload.baseVersion)}.`,
        details: { currentVersion: doc.version },
      });
    }

    validateHostEdits(doc.model, payload.edits);
    if (payload.edits.length === 0) return { version: doc.version };

    // The text the reload replaces, for "What changed" (read before the edit, only when something will use it).
    const previousText = payload.reason === 'reload' && payload.highlight && this.#hostChanges !== undefined ? doc.model.getText() : undefined;
    // keepScroll (ADR 0357): the same text stays in view. Monaco keeps the pixel position and moves the carets with the text;
    // when the edits add or remove lines above the view, the pixel position would show other text, so scroll to where the
    // first visible line went.
    const view = payload.keepScroll ? this.#editor.getViewSnapshot() : undefined;
    // Follow end (ADR 0846): a view that showed the last line keeps showing it; one scrolled away from the end keeps its place.
    const follow = payload.followEnd === true && this.#editor.isScrolledToEnd();
    if (payload.reason === 'reload') doc.followEnd = payload.followEnd === true; // before the edit: the log view hears of it with the text
    this.#applyingHostEdits = true;
    this.#hostEventCount = 0;
    let ranges;
    try {
      ranges = doc.model.applyEdits(payload.edits);
    } finally {
      this.#applyingHostEdits = false;
    }

    if (this.#hostEventCount > 1) {
      this.#report(`doc.applyEdits produced ${String(this.#hostEventCount)} content events; expected one.`);
    }

    if (follow) {
      this.#editor.scrollToEnd();
    } else if (view !== undefined && view.scrollTop > 0) {
      const mapped = mapLineThroughEdits(view.firstVisibleLine, payload.edits);
      if (mapped.line !== view.firstVisibleLine || !mapped.exact) this.#editor.scrollToLine(mapped.line, mapped.exact ? (view.firstVisibleOffset ?? 0) : 0);
    }

    if (payload.reason === 'revert') {
      this.#marks.clear(); // the text is the disk's again: nothing to point at (ADR 0834)
    } else if (payload.highlight) {
      const lineRanges = changedLineRanges(ranges, doc.model.getLineCount());
      this.#marks.hostWrite(lineRanges, payload.edits);
      if (previousText !== undefined) this.#hostChanges?.reloaded({ docId: doc.docId, version: doc.version, previousText, lineRanges });
    } else {
      this.#marks.hostEdit(payload.edits);
    }

    return { version: doc.version };
  }

  // ---- Host events -----------------------------------------------------------------------------

  /** The last `doc.saved` (diagnostics only: Core owns the dirty state, ARCHITECTURE 4.2). */
  get lastSaved(): DocSavedPayload | undefined {
    return this.#lastSaved;
  }

  /** `doc.saved`: recorded; the editor itself has nothing to change. */
  saved(payload: DocSavedPayload): void {
    if (this.#doc?.docId === payload.docId) this.#lastSaved = payload;
  }

  /** `doc.setOptions`: per-document overrides; only present fields change. */
  setOptions(payload: DocSetOptionsPayload): void {
    const doc = this.#doc;
    if (doc?.docId !== payload.docId) return;
    const { docId, languageId, readOnly, eol, displayName, ...rest } = payload;
    if (doc.docId !== docId) return;
    if (languageId !== undefined) {
      doc.model.setLanguage(resolveLanguageId(languageId));
      if (languageId !== doc.languageId) {
        doc.languageId = languageId;
        this.#notify(() => this.#observer?.languageChanged(observed(doc)));
      }
    }

    if (readOnly !== undefined && readOnly !== doc.readOnly) {
      doc.readOnly = readOnly;
      this.#notify(() => this.#observer?.readOnlyChanged?.(observed(doc)));
    }

    if (displayName !== undefined) doc.displayName = displayName;
    if (eol !== undefined) this.#setEol(doc, eol);
    if (rest.tabSize !== undefined) doc.model.setIndentation(rest.tabSize, this.#settings.insertSpaces, false);
    doc.overrides = { ...doc.overrides, ...rest };
    this.#applyView();
    if (readOnly !== undefined) this.noteEditState(); // after Monaco got the new readOnly option
  }

  /**
   * The host converted the document's line endings (ADR 0221): the text is the same lines, so only the model's EOL
   * (typed breaks, clipboard text) follows. Monaco reports the switch as one `isEolChange` event while `setEol` runs;
   * that one event is expected and dropped, anything later is still reported (see `#onContentChanged`).
   */
  #setEol(doc: OpenDocument, eol: EolKind): void {
    this.#settingEol = true;
    const state = doc.altToVersion.get(doc.model.getAlternativeVersionId()) ?? doc.version;
    try {
      doc.model.setEol(eol);
      // The switch gives the same state a new alternative id: it keeps its name, so undo back to here still reports it (ADR 0853).
      doc.altToVersion.set(doc.model.getAlternativeVersionId(), state);
    } finally {
      this.#settingEol = false;
    }
  }

  /** `settings.changed` and the `bridge.hello` settings. */
  setSettings(settings: EditorSettings): void {
    const previous = this.#settings;
    this.#settings = settings;
    this.#defaultZoom = clampZoom(settings.defaultZoom ?? 1);
    this.#marks.setMode(settings.changeMarks ?? DEFAULT_CHANGE_MARKS_MODE);
    const doc = this.#doc;
    if (doc !== undefined && doc.overrides.tabSize === undefined && (previous.tabSize !== settings.tabSize || previous.insertSpaces !== settings.insertSpaces)) {
      doc.model.setIndentation(settings.tabSize, settings.insertSpaces, false);
    }

    this.#applyView();
  }

  /** `theme.changed` and the `bridge.hello` theme. */
  setTheme(theme: ThemeInfo): void {
    this.#theme = theme;
    this.#editor.setTheme(theme);
    this.#applyView();
  }

  /**
   * `view.reveal`: the caret to `line`/`column`, or, with `endLine` (M5, ADR 0532), the range up to `endLine`/`endColumn`
   * selected. An absent `endColumn` means the end of `endLine` (the port clamps the huge column).
   */
  reveal(payload: ViewRevealPayload): void {
    if (this.#doc?.docId !== payload.docId) return;
    const column = payload.column ?? 1;
    if (payload.endLine === undefined) {
      this.#editor.reveal(payload.line, column);
      return;
    }

    this.#editor.revealRange({
      startLine: payload.line,
      startColumn: column,
      endLine: payload.endLine,
      endColumn: payload.endColumn ?? Number.MAX_SAFE_INTEGER,
    });
  }

  /**
   * `view.setMode`: the tab's view mode changed. A stale docId (another document's page state) is
   * ignored, like `view.reveal`. The mode stays across `doc.open`: the host re-sends it after every
   * open (`raw` included), and a reloaded page starts at `raw` (ADR 0170).
   */
  setViewMode(payload: ViewSetModePayload): void {
    if (this.#doc?.docId !== payload.docId) return;
    if (payload.mode === this.#viewMode) return;
    this.#viewMode = payload.mode;
    this.#onViewMode(payload.mode);
    this.#scheduleViewState();
  }

  /**
   * Ctrl+wheel, Ctrl+=, Ctrl+-, Ctrl+0 (SPEC 5.2: zoom per view; ADR 0734): the next step up or down, or back to
   * `editor.zoom`. The host hears it in `view.state`.
   */
  zoomBy(key: ZoomKey): void {
    this.#setZoom(stepZoom(this.#zoom, key, this.#defaultZoom));
  }

  /** `view.setZoom` (ADR 0734): the shell set the tab's zoom. Ignored for another document. */
  setZoom(payload: ViewSetZoomPayload): void {
    if (this.#doc?.docId !== payload.docId) return;
    this.#setZoom(clampZoom(payload.zoom));
  }

  /** The `editor.zoom` setting as last received (what Ctrl+0 returns to). */
  get defaultZoom(): number {
    return this.#defaultZoom;
  }

  /**
   * What the Edit menu can do may have changed (an edit, the read-only state, the pane with the keyboard, a selection in the rendered
   * view; ADR 0851): when it differs from what was last sent, a `view.state` goes out after the usual delay. Nothing is sent while
   * it is unchanged, so this may be called often.
   */
  noteEditState(): void {
    if (this.#doc === undefined) return;
    const state = this.#editState();
    if (state === undefined || sameEditState(state, this.#sentEditState)) return;
    this.#scheduleViewState();
  }

  dispose(): void {
    this.#close();
    this.#viewSubscription.dispose();
    this.#commentClicks.dispose();
    if (this.#viewStateTimer !== undefined) clearTimeout(this.#viewStateTimer);
  }

  // ---- Internals -------------------------------------------------------------------------------

  #require(docId: string): OpenDocument {
    const doc = this.#doc;
    if (doc?.docId !== docId) {
      throw new BridgeRequestError({ code: 'not_found', message: `Document '${docId}' is not open in this page.` });
    }

    return doc;
  }

  #close(): void {
    const doc = this.#doc;
    if (doc === undefined) return;
    this.#notify(() => {
      this.#marks.reset(); // while the document is still current: the count event names it
    });
    this.#comments = []; // the model that goes takes the drawn marks with it, `closed` those of the preview
    this.#doc = undefined;
    this.#lastSaved = undefined;
    this.#sentEditState = undefined;
    doc.subscription.dispose();
    this.#editor.setModel(undefined);
    doc.model.dispose();
    this.#notify(() => this.#observer?.closed());
    this.#notify(() => this.#hostChanges?.closed());
  }

  /** Calls a listener (preview, outline, find bar, "What changed"). One that throws is reported and never stops the editing itself. */
  #notify(call: () => void): void {
    try {
      call();
    } catch (e) {
      this.#report(`A view of the document failed: ${e instanceof Error ? (e.stack ?? e.message) : String(e)}`);
    }
  }

  #onContentChanged(doc: OpenDocument, e: ContentChangeEvent): void {
    if (this.#doc !== doc) return;
    if (e.isEolChange) {
      if (this.#settingEol) return;
      this.#report('Monaco switched the model EOL after doc.open; not forwarded (ADR 0120).');
      return;
    }

    if (e.isFlush) {
      this.#report('Monaco replaced the whole model (flush); not forwarded, the next doc.flush check will fail (ADR 0120).');
      return;
    }

    if (e.changes.length === 0) return;
    if (this.#applyingHostEdits) this.#hostEventCount++;
    const origin: ChangeOrigin = this.#applyingHostEdits ? 'host' : e.isUndoing ? 'undo' : e.isRedoing ? 'redo' : 'user';
    const baseVersion = doc.version;
    doc.version = baseVersion + 1;
    const alt = doc.model.getAlternativeVersionId();
    // After an undo Monaco restores an earlier alternative id; report the version it stood for.
    const altVersionId = doc.altToVersion.get(alt) ?? doc.version;
    if (!doc.altToVersion.has(alt)) doc.altToVersion.set(alt, doc.version);
    const changes = fromMonacoChanges(e.changes);
    this.#emit('doc.changed', {
      docId: doc.docId,
      baseVersion,
      version: doc.version,
      altVersionId,
      changes,
      origin,
    });
    this.#notify(() => this.#observer?.changed(observed(doc)));
    this.#moveComments(doc);
    this.noteEditState(); // Undo and Redo follow the model's stacks
    if (origin !== 'host') {
      // The user's own edit: the raw marks go, the rendered view keeps the marks of blocks it did not touch (ADR 0834).
      this.#marks.userEdit(changes, hasRenderedView(doc.languageId));
      this.#hostChanges?.edited(doc.docId);
    }
  }

  /** The marks changed: the raw view, the preview and the host (the count) follow. */
  #marksChanged(state: MarksState): void {
    const doc = this.#doc;
    if (doc === undefined) return;
    const raw = state.rawVisible && state.runs.length > 0;
    this.#editor.setChangeMarks({ runs: raw ? state.runs : [], fresh: raw ? state.fresh : [], fade: state.mode === 'fade' });
    this.#notify(() => this.#observer?.marksChanged?.(observed(doc), state));
    const count = this.#marks.count;
    if (count !== this.#sentMarkCount) {
      this.#sentMarkCount = count;
      this.#emit('changeMarks.count', { docId: doc.docId, count });
    }
  }

  // ---- Review comments (ADR 0869) --------------------------------------------------------------

  /**
   * `comments.marks`: replaces the comment marks. A set for another document or another version of the text is ignored: its places
   * would be wrong, and the host sends a new one after every change; until then the marks shown move with the text. An empty set
   * has no places, so it always clears.
   */
  setCommentMarks(payload: CommentsMarksPayload): void {
    const doc = this.#doc;
    if (doc?.docId !== payload.docId) return;
    if (payload.marks.length > 0 && payload.version !== doc.version) return;
    this.#comments = acceptMarks(doc.model, payload.marks);
    this.#editor.setCommentMarks(this.#comments);
    this.#notify(() => this.#observer?.commentMarksChanged?.(observed(doc), this.#comments));
  }

  /** The comment marks where they are now. */
  get commentMarks(): readonly CommentMark[] {
    return this.#comments;
  }

  /** An edit moved the marks: the editor's decorations know where to; the preview gets the new places. */
  #moveComments(doc: OpenDocument): void {
    if (this.#comments.length === 0) return;
    const ranges = this.#editor.commentRanges();
    this.#comments = this.#comments.map((mark, i) => ({ ...mark, range: ranges[i] ?? mark.range }));
    this.#notify(() => this.#observer?.commentMarksChanged?.(observed(doc), this.#comments));
  }

  /** A mark was activated in one of the views: tells the host which comments, in document order. */
  activateComments(ids: readonly string[]): void {
    const doc = this.#doc;
    if (doc === undefined) return;
    const wanted = new Set(ids);
    const known = inDocumentOrder(this.#comments.filter((m) => wanted.has(m.id))).map((m) => m.id);
    if (known.length > 0) this.#emit('comments.activated', { docId: doc.docId, ids: known });
  }

  /** The passage a new comment in the editor would be about (`comments.passage`). Throws `not_found` for another document. */
  selectedPassage(docId: string): { version: number; passage: Passage } {
    const doc = this.#require(docId);
    return { version: doc.version, passage: passageOfSelection(doc.model, this.#editor.getViewSnapshot().selections[0]) };
  }

  /** The passage of whole lines, for a selection in the rendered view. Throws `not_found` for another document. */
  linePassage(docId: string, first: number, last: number): Passage {
    return passageOfLines(this.#require(docId).model, first, last);
  }

  /** How many places the change marks cover (0 in `fade` mode and when there are none). */
  get changeMarkCount(): number {
    return this.#marks.count;
  }

  /** The marks as the views draw them. */
  get changeMarks(): MarksState {
    return this.#marks.state;
  }

  /** Escape and "Clear change marks": removes every mark. True when there was one. */
  clearChangeMarks(): boolean {
    const had = this.#marks.state.runs.length > 0;
    this.#marks.clear();
    return had;
  }

  /**
   * F8 / Shift+F8 in the raw view: the caret to the start of the next / previous marked run, wrapping; the view scrolls only
   * when the line is out of view. False (nothing done) when the raw view has no marks. `first` goes to the first marked run of
   * the document wherever the caret is (follow mode, ADR 0835).
   */
  goToChangeMark(dir: 1 | -1, first = false): boolean {
    const state = this.#marks.state;
    if (this.#doc === undefined || !state.rawVisible || state.runs.length === 0) return false;
    const line = first ? 0 : (this.#editor.getViewSnapshot().selections[0]?.active.line ?? 1);
    const run = stepRun(state.runs, line, dir);
    if (run === undefined) return false;
    this.#editor.revealChangeMark(run.start, first); // follow mode may just be showing the page, in a new size
    return true;
  }

  async #completeRender(docId: string, seq: number): Promise<void> {
    try {
      await this.#editor.whenRendered();
    } catch (e) {
      this.#report(`Editor render failed: ${e instanceof Error ? e.message : String(e)}`);
    }

    // A newer doc.open superseded this one: it never reports complete (ARCHITECTURE 10.1).
    if (seq !== this.#seq || this.#doc?.docId !== docId) return;
    this.#mark('folio:doc.open:rendered');
    // One view.state straight away (not throttled) so the host knows the restored or initial caret
    // before the user moves it: the status bar shows Ln/Col at once (folio-72m.26). It goes out
    // before view.ready and after the doc.open reply. Every doc.open, including a resync reopen,
    // passes through here.
    this.#sendViewState();
    this.#setRenderState('complete', seq);
    this.#emit('view.ready', { docId, surface: 'editor', seq });
  }

  #viewOptions(): ViewOptions {
    const doc = this.#doc;
    const o: Partial<DocSetOptionsPayload> = doc?.overrides ?? {};
    const baseFontSize = o.fontSize ?? this.#settings.fontSize;
    return {
      readOnly: doc?.readOnly ?? true,
      wordWrap: o.wordWrap ?? this.#settings.wordWrap,
      minimap: o.minimap ?? this.#settings.minimap,
      lineNumbers: o.lineNumbers ?? this.#settings.lineNumbers,
      fontFamily: this.#settings.fontFamily,
      fontSize: Math.max(4, Math.round(baseFontSize * this.#zoom * 10) / 10),
      ariaLabel: doc === undefined ? 'Editor' : `${doc.displayName} (${doc.readOnly ? 'read-only ' : ''}editor)`,
      reducedMotion: this.#theme.reducedMotion,
    };
  }

  #applyView(): void {
    this.#editor.updateOptions(this.#viewOptions());
  }

  #setZoom(next: number): void {
    if (next === this.#zoom) return;
    this.#zoom = next;
    this.#applyView();
    this.#onZoom(next);
    this.#scheduleViewState();
  }

  #scheduleViewState(): void {
    if (this.#doc === undefined) return;
    if (this.#viewStateTimer !== undefined) clearTimeout(this.#viewStateTimer);
    this.#viewStateTimer = setTimeout(() => {
      this.#viewStateTimer = undefined;
      this.#sendViewState();
    }, this.#viewStateDelayMs);
  }

  #sendViewState(): void {
    const doc = this.#doc;
    if (doc === undefined) return;
    // A trailing event scheduled by an earlier cursor change is superseded by this snapshot.
    if (this.#viewStateTimer !== undefined) {
      clearTimeout(this.#viewStateTimer);
      this.#viewStateTimer = undefined;
    }

    const snap = this.#editor.getViewSnapshot();
    const first: Selection | undefined = snap.selections[0];
    const state: EditorViewState = {
      cursor: first?.active ?? { line: 1, column: 1 },
      selections: snap.selections,
      firstVisibleLine: snap.firstVisibleLine,
      scrollTop: snap.scrollTop,
      zoom: this.#zoom,
      viewMode: this.#viewMode,
    };
    const edit = this.#editState();
    this.#sentEditState = edit;
    this.#emit('view.state', edit === undefined ? { docId: doc.docId, state } : { docId: doc.docId, state, edit });
  }

  #report(message: string): void {
    this.#emit('error.report', { message, source: 'error' });
  }
}

/** True for the documents the rendered view draws (Markdown, notebooks, CSV/TSV and logs): the only ones whose marks outlive the user's typing. */
export function hasRenderedView(languageId: string): boolean {
  const id = languageId.trim().toLowerCase();
  return id === 'markdown' || id === 'csv' || id === 'tsv' || id === 'ipynb' || logKindOf(id) !== undefined;
}

/** A snapshot of the open document for the observer; the text is read from the model on demand. */
function observed(doc: OpenDocument): ObservedDocument {
  const model = doc.model;
  return {
    docId: doc.docId,
    seq: doc.seq,
    version: doc.version,
    languageId: doc.languageId,
    readOnly: doc.readOnly,
    followEnd: doc.followEnd,
    getText: () => model.getText(),
  };
}

/**
 * Rejects host edits Monaco would silently clamp or reorder: positions outside the model, start
 * after end, overlapping ranges, or two inserts at the same point (their order is ambiguous).
 */
export function validateHostEdits(model: Pick<TextModelPort, 'getLineCount' | 'getLineMaxColumn'>, edits: readonly TextEdit[]): void {
  const lineCount = model.getLineCount();
  const bad = (i: number, why: string): never => {
    throw new BridgeRequestError({ code: 'bad_request', message: `Edit ${String(i)}: ${why}.` });
  };
  const valid = (line: number, column: number): boolean =>
    Number.isSafeInteger(line) && Number.isSafeInteger(column) && line >= 1 && line <= lineCount && column >= 1 && column <= model.getLineMaxColumn(line);

  const sorted = edits.map((edit, index) => ({ edit, index }));
  for (const { edit, index } of sorted) {
    const r = edit.range;
    if (!valid(r.startLine, r.startColumn) || !valid(r.endLine, r.endColumn)) bad(index, 'position outside the document');
    if (r.startLine > r.endLine || (r.startLine === r.endLine && r.startColumn > r.endColumn)) bad(index, 'start after end');
  }

  const before = (a: TextEdit['range'], b: TextEdit['range']): number => a.startLine - b.startLine || a.startColumn - b.startColumn;
  sorted.sort((a, b) => before(a.edit.range, b.edit.range));
  for (let i = 1; i < sorted.length; i++) {
    const prev = sorted[i - 1];
    const next = sorted[i];
    if (prev === undefined || next === undefined) continue;
    const p = prev.edit.range;
    const n = next.edit.range;
    const endAfterStart = p.endLine > n.startLine || (p.endLine === n.startLine && p.endColumn > n.startColumn);
    const samePointInserts = p.startLine === p.endLine && p.startColumn === p.endColumn && n.startLine === n.endLine && n.startColumn === n.endColumn && p.startLine === n.startLine && p.startColumn === n.startColumn;
    if (endAfterStart || samePointInserts) bad(next.index, `overlaps edit ${String(prev.index)}`);
  }
}
