/**
 * Folio bridge protocol v1: the single source of truth (ADR 0023, ARCHITECTURE 6).
 *
 * `pnpm run gen:bridge` turns this file into `generated/bridge.schema.json` and then into the
 * C# records in `src/Folio.Core/Bridge/Generated/`. Never edit those by hand.
 *
 * Authoring subset (BridgeGen fails loudly on anything else):
 * - exported interfaces with plain properties, optional properties allowed;
 * - string-literal unions only as named exported type aliases (they become C# enums);
 * - `Int` for integers (C# `long`), `number` for doubles, `string`, `boolean`, arrays;
 * - `Record<string, string>` for string maps, `Record<string, unknown>` only for `BridgeError.details`;
 * - `unknown` only for `Envelope.payload`;
 * - no generics, intersections, non-literal unions or nullable types.
 *
 * Versioning (ARCHITECTURE 6.3): additive changes (new optional fields, new message types) keep
 * `v: 1`. Removing or renaming a field, changing a meaning or making an optional field required
 * is a major change. Every message is tagged with the milestone that introduced it; later
 * milestones add their messages here (ARCHITECTURE 6.6 lists the planned M2/M3 messages).
 */

// ---- Primitives ------------------------------------------------------------------------------

/**
 * An integer. JSON numbers without a fraction; BridgeGen maps this definition to C# `long`.
 * @asType integer
 */
export type Int = number;

// ---- Constants shared by both ends -----------------------------------------------------------

/**
 * Protocol constants. Literal types so BridgeGen can emit them as C# constants; the page reads the
 * same values from `PROTOCOL` in `catalogue.ts`, which the compiler checks against this interface.
 */
export interface ProtocolConstants {
  /** Major protocol version carried in every envelope (`v`) and in `bridge.hello`. */
  protocolVersion: 1;
  /** Maximum UTF-8 size of one serialized envelope (ADR 0024). Larger payloads are chunked. */
  maxMessageBytes: 1048576;
  /**
   * Maximum UTF-16 code units of payload JSON per `transfer.chunk` (ADR 0045). 128 Ki units stay
   * under `maxMessageBytes` even if every unit is escaped as `\uXXXX` (6 bytes).
   */
  chunkChars: 131072;
  /** Maximum UTF-16 code units of one chunked payload (256 Mi). Larger transfers are refused. */
  maxTransferChars: 268435456;
  /** Maximum number of incomplete transfers a receiver keeps at once. */
  maxConcurrentTransfers: 16;
  /** A transfer with no new chunk for this long fails with `timeout`. */
  transferIdleTimeoutMs: 10000;
  /** Request timeout when the catalogue entry does not set one. */
  defaultTimeoutMs: 10000;
  /** Longest accepted envelope `id`, `correlationId` and transfer id. */
  maxIdLength: 64;
}

// ---- Envelope --------------------------------------------------------------------------------

/** Envelope kinds. */
export type Kind = 'request' | 'response' | 'event';

/** Every bridge message, both directions (ARCHITECTURE 6.2). */
export interface Envelope {
  /** Protocol major version. */
  v: 1;
  /** Unique per sender: `h-<n>` from the host, `w-<n>` from the page. */
  id: string;
  kind: Kind;
  /** `domain.action`, for example `doc.open`. A response repeats its request's type. */
  type: string;
  /** Response only: the id of the request it answers. */
  correlationId?: string;
  /** Request params, response result or event data. Absent when `error` or `transfer` is set. */
  payload?: unknown;
  /** Response only. When present, `payload` is absent. */
  error?: BridgeError;
  /**
   * The payload JSON travels in `transfer.chunk` events instead of inline (ADR 0045). The
   * receiver reassembles it, checks length and SHA-256, then handles this envelope as if the
   * payload had been inline.
   */
  transfer?: TransferRef;
}

/**
 * Error codes (ARCHITECTURE 6.2). Unknown codes from a newer peer are read as `internal`.
 * @fallback "internal"
 */
export type ErrorCode =
  | 'bad_request'
  | 'unknown_type'
  | 'version_mismatch'
  | 'not_found'
  | 'conflict'
  | 'too_large'
  | 'timeout'
  | 'cancelled'
  | 'forbidden'
  | 'internal';

/** Error reply of a failed request. */
export interface BridgeError {
  code: ErrorCode;
  /** For logs, not for end users. */
  message: string;
  retryable?: boolean;
  /** Extra machine-readable facts, for example `currentVersion` on `conflict`. */
  details?: Record<string, unknown>;
}

/** Reference to a payload sent as chunks (ADR 0024, ADR 0045). */
export interface TransferRef {
  /** Unique per sender: `ht-<n>` from the host, `wt-<n>` from the page. */
  transferId: string;
  /** Length of the payload JSON in UTF-16 code units. */
  totalLength: Int;
  chunkCount: Int;
  /** SHA-256 of the UTF-8 bytes of the payload JSON, 64 lowercase hex characters. */
  sha256: string;
}

// ---- Shared value types ----------------------------------------------------------------------

/** 1-based line and column; columns count UTF-16 code units (ADR 0015). */
export interface Position {
  line: Int;
  column: Int;
}

/** A range in Monaco terms: 1-based, end exclusive, UTF-16 columns (ADR 0015). */
export interface TextRange {
  startLine: Int;
  startColumn: Int;
  endLine: Int;
  endColumn: Int;
}

/** Replace `range` with `text`. Line breaks in `text` (`\r\n`, `\n`, `\r`) mean "new line". */
export interface TextEdit {
  range: TextRange;
  text: string;
}

/** A selection; `anchor` is where it started, `active` is the caret. */
export interface Selection {
  anchor: Position;
  active: Position;
}

export type ViewMode = 'raw' | 'rendered' | 'split';

/** Editor view state kept by Core for the session and restored on `doc.open`. */
export interface EditorViewState {
  cursor: Position;
  selections: Selection[];
  firstVisibleLine: Int;
  scrollTop: number;
  zoom: number;
  viewMode: ViewMode;
}

/** `highContrast` is the dark contrast theme and `highContrastLight` the light one; the host picks by the brightness of Windows' window colour (ADR 0879). */
export type ThemeMode = 'light' | 'dark' | 'highContrast' | 'highContrastLight';

/** Theme the page must apply. */
export interface ThemeInfo {
  mode: ThemeMode;
  /** CSS color, for example `#0078d4`. */
  accent: string;
  reducedMotion: boolean;
}

/** The settings the page uses (subset of Core's settings schema). */
export interface EditorSettings {
  wordWrap: boolean;
  minimap: boolean;
  lineNumbers: boolean;
  fontFamily: string;
  fontSize: Int;
  tabSize: Int;
  insertSpaces: boolean;
  /**
   * `largeFile.previewThresholdBytes` (M2, ADR 0215): above this UTF-8 size of the text the live preview is off
   * and the preview pane shows a notice (SPEC 5.10). Optional so the M1 shape stays valid; the page uses 5 MiB
   * (Core's default) when it is absent.
   */
  previewThresholdBytes?: Int;
  /**
   * `editor.zoom` (M7, folio-4x5.16, ADR 0734): the content zoom a view starts at and Ctrl+0 returns to. Optional so older
   * hosts stay valid; the page uses 1 when it is absent.
   */
  defaultZoom?: number;
  /**
   * The effective interface scale (M7, ADR 0734): `display.interfaceScale`, times the Windows text size when followed. The
   * page's own bars (outline, "What changed", the diff toolbar) are drawn at this scale; documents are not. Absent: 1.
   */
  interfaceScale?: number;
  /**
   * `editor.changeMarks` (M9, folio-d64.2.1, ADR 0834): how long the marks of what an outside write changed stay. Optional so
   * older hosts stay valid; the page uses `untilNextWrite` when it is absent.
   */
  changeMarks?: ChangeMarksMode;
}

/**
 * How the marks of an outside write behave (ADR 0834): `untilNextWrite` keeps them until the next outside write replaces them,
 * `untilCleared` lets them add up until the user clears them, `fade` is the 1.8 s flash only.
 */
export type ChangeMarksMode = 'untilNextWrite' | 'untilCleared' | 'fade';

/**
 * A key chord the page forwards as `command.invoke` instead of handling it (ADR 0025).
 * `chord` is `[Ctrl+][Alt+][Shift+]<KeyboardEvent.code>`, for example `Ctrl+Shift+KeyP`. On a Mac `Ctrl` is the Command key, and
 * `Win+` for its Control key can come before the code (ADR 0871).
 * An empty `commandId` leaves the chord to the editor: a zoom key of the page whose command the user gave another shortcut (ADR 0866).
 */
export interface ForwardedShortcut {
  chord: string;
  commandId: string;
  /** The command takes the keyboard to another page or window, and the host puts there what is typed behind it: `command.typedAhead` (ADR 0887). */
  holdTyping?: boolean;
}

// ---- M1: handshake ---------------------------------------------------------------------------

export type PageKind = 'editor';

/** `bridge.hello` (W->H request, M1): the page's first message. */
export interface HelloPayload {
  protocolVersion: Int;
  buildId: string;
  page: PageKind;
}

/** `bridge.hello` result: the host's version and the initial app state. */
export interface HelloResult {
  protocolVersion: Int;
  buildId: string;
  theme: ThemeInfo;
  settings: EditorSettings;
  forwardedShortcuts: ForwardedShortcut[];
  /** BCP 47 tag, for example `en-US`. */
  locale: string;
  /** The user's preview stylesheet (ADR 0271), so the first render is already styled. Absent or empty: none. */
  customCss?: string;
}

/** `theme.customCss` (H->W event, M2): the user's preview stylesheet changed. An empty string removes it. */
export interface ThemeCustomCssPayload {
  css: string;
}

/**
 * `shortcuts.changed` (H->W event, M9): the user changed keyboard shortcuts (ADR 0866). Carries the whole table and replaces the one
 * from `bridge.hello`, so it can be applied twice or after a newer hello without harm.
 */
export interface ShortcutsChangedPayload {
  forwardedShortcuts: ForwardedShortcut[];
}

// ---- M1: document ----------------------------------------------------------------------------

/** End-of-line sequence Monaco uses for line breaks the user types (the document's dominant EOL). */
export type EolKind = 'lf' | 'crlf';

/** `doc.open` (H->W request, M1): load a document into the page. Large content is chunked. */
export interface DocOpenPayload {
  docId: string;
  displayName: string;
  /** Monaco language id, for example `markdown`. */
  languageId: string;
  newLineEol: EolKind;
  content: string;
  version: Int;
  readOnly: boolean;
  viewState?: EditorViewState;
  /** What the preview may load (M2, ADR 0233, 0234). Absent: no document folder, no remote content. */
  contentPolicy?: ContentPolicy;
  /**
   * Follow end (M9, ADR 0846): the tab keeps the end of a growing file in view. Without `viewState` the page opens scrolled to
   * the end. Absent: false.
   */
  followEnd?: boolean;
}

/** `doc.open` result. */
export interface DocOpenResult {
  /** The page's model version after loading; equals `DocOpenPayload.version`. */
  version: Int;
}

export type ChangeOrigin = 'user' | 'undo' | 'redo' | 'host';

/**
 * `doc.changed` (W->H event, M1, ADR 0014/0015): one Monaco content change event.
 *
 * Range semantics are Monaco's `IModelContentChangedEvent.changes` (checked against
 * monaco-editor 0.58.0 `monaco.d.ts`, ADR 0049): every range is the old range in the text
 * *before* this event, ranges do not overlap, and they are ordered from the end of the document
 * to the beginning. Core applies `changes` as one batch against its pre-event snapshot
 * (`TextDocument.ApplyEdits`); applying them one by one in array order gives the same text.
 */
export interface DocChangedPayload {
  docId: string;
  baseVersion: Int;
  version: Int;
  /** Monaco's alternative version id, used to clear the dirty marker on undo-to-saved. */
  altVersionId: Int;
  /** Ranges refer to the text before this event; non-overlapping; end of document first. */
  changes: TextEdit[];
  origin: ChangeOrigin;
}

/** `doc.flush` (H->W request, M1): sent before every save; the page first sends pending `doc.changed`. */
export interface DocFlushPayload {
  docId: string;
}

/** `doc.flush` result: the pre-save consistency check (ARCHITECTURE 4.2). */
export interface DocFlushResult {
  version: Int;
  /** SHA-256 of the UTF-8 bytes of the model text with every line break written as LF. */
  lfSha256: string;
  /** Length of that LF text in UTF-16 code units. */
  length: Int;
}

/** `replaceInFiles`: Replace in Files changed the open document's text as one undoable edit (ADR 0825). */
export type ApplyEditsReason = 'reload' | 'revert' | 'eolChange' | 'acceptHunk' | 'replaceInFiles';

/**
 * `doc.applyEdits` (H->W request, M1): host-initiated edits against `baseVersion`. If the page's
 * model is at another version it answers error `conflict` with `details.currentVersion`.
 */
export interface DocApplyEditsPayload {
  docId: string;
  baseVersion: Int;
  /** Ranges refer to the model at `baseVersion` and do not overlap (one `pushEditOperations` batch). */
  edits: TextEdit[];
  reason: ApplyEditsReason;
  highlight: boolean;
  keepScroll: boolean;
  /**
   * Follow end (M9, ADR 0846): when the last line was in view before the edits, the page scrolls to the new end after them
   * instead of keeping the scroll position. A view the user scrolled up away from the end keeps `keepScroll`. Absent: false.
   */
  followEnd?: boolean;
}

/** `doc.applyEdits` result: the model version after applying (the page also sends `doc.changed`). */
export interface DocApplyEditsResult {
  version: Int;
}

/** `doc.getText` (H->W request, M1): resync after a failed flush check. */
export interface DocGetTextPayload {
  docId: string;
}

/** `doc.getText` result. Large content is chunked. */
export interface DocGetTextResult {
  version: Int;
  content: string;
}

/** `doc.saved` (H->W event, M1). */
export interface DocSavedPayload {
  docId: string;
  version: Int;
  altVersionId: Int;
}

/** `doc.setOptions` (H->W event, M1): only the present fields change. */
export interface DocSetOptionsPayload {
  docId: string;
  languageId?: string;
  wordWrap?: boolean;
  minimap?: boolean;
  lineNumbers?: boolean;
  fontSize?: Int;
  tabSize?: Int;
  readOnly?: boolean;
  /** The EOL Monaco writes for typed breaks and clipboard text; sent after "Change Line Endings" (ADR 0221). */
  eol?: EolKind;
  /** The document's new name after a rename or Save As, for screen readers and exports. */
  displayName?: string;
}

// ---- M1: view --------------------------------------------------------------------------------

/** `view.state` (W->H event, M1): throttled; feeds the status bar and the session. */
export interface ViewStatePayload {
  docId: string;
  state: EditorViewState;
  /**
   * M9 (folio-tdo, ADR 0851): what the Edit menu's commands can do in the page now. Older pages leave it out (the host then
   * keeps Undo, Redo, Cut, Copy and Paste off for the page). A page also sends `view.state` when only this changed, at most
   * once per view-state delay; never while it is unchanged.
   */
  edit?: EditorEditState;
}

/** The Edit menu's commands (folio-tdo, ADR 0851), and `type`, which no menu has (folio-kgc.26, ADR 0850). */
export type EditCommand = 'undo' | 'redo' | 'cut' | 'copy' | 'paste' | 'selectAll' | 'type';

/**
 * The part of the editor page the Edit menu acts on: Monaco (the diff's or version view's editor while one is open) or the rendered view.
 * @fallback "editor"
 */
export type EditPane = 'editor' | 'preview';

/**
 * Where an `editor.edit` ran; `none`: nowhere (another document, nothing to do, read-only, a changed selection).
 * @fallback "none"
 */
export type EditTarget = 'editor' | 'preview' | 'none';

/** `view.state.edit` (M9, ADR 0851). */
export interface EditorEditState {
  /** The pane the keyboard is in, or was in last (the rendered view in Rendered mode, the editor in Raw mode). */
  pane: EditPane;
  /** The editor's model has something to undo / redo (always false for a read-only editor, where Monaco does neither). */
  canUndo: boolean;
  canRedo: boolean;
  /** The editor (or the diff's or version view's editor) is read-only: no Cut, Paste, Undo or Redo. */
  readOnly: boolean;
  /** In `pane`: a non-empty selection (the editor) or selected text (the rendered view). */
  hasSelection: boolean;
}

/**
 * `editor.edit` (H->W request, M9, folio-tdo, ADR 0851): Edit > Undo, Redo, Cut, Copy, Paste or Select All from the host's menu
 * or palette, for the pane of `view.state.edit`. The page never touches the system clipboard (a host menu gives the page no
 * user activation): `copy` answers the text Monaco would copy (or, in the Markdown rendered view, `richCopy` for the host's
 * Copy as Rich Text); `cut` deletes what `copy` answered only while that still equals `expectText` (the host put it on the
 * clipboard first); `paste` inserts `text` (the host read it from the clipboard) through Monaco's own paste. Keyboard
 * shortcuts never come here: Monaco and the views handle them as before. `type` enters `text` in the editor as if it were typed
 * now: the host kept it while the page was still opening the document.
 */
export interface EditorEditPayload {
  docId: string;
  command: EditCommand;
  /** `paste`: the clipboard text. `type`: what was typed. */
  text?: string;
  /** `cut`: the text the host put on the clipboard; the page cuts only while its copy text still equals it. */
  expectText?: string;
}

/** `editor.edit` result. */
export interface EditorEditResult {
  target: EditTarget;
  /** `copy` in the editor or the CSV/plain rendered view: the text for the clipboard. Absent: nothing to copy. */
  text?: string;
  /** `copy` in the Markdown rendered view with a selection: the host runs Copy as Rich Text (`clipboard.richSelection`). */
  richCopy?: boolean;
}

/**
 * `view.reveal` (H->W event, M1): CLI `--line`, Find in Files. Without an end the caret goes to `line`/`column` and the line is
 * centred. With `endLine` (M5, folio-y2u.11, ADR 0532) the range from `line`/`column` to `endLine`/`endColumn` (exclusive,
 * 1-based UTF-16 columns, the Monaco convention) is selected and centred; the caret ends at the range's end. An `endColumn`
 * without `endLine` is ignored. Positions outside the document are clamped by the page.
 */
export interface ViewRevealPayload {
  docId: string;
  line: Int;
  column?: Int;
  /** M5: the line of the range's end (the position just after its last character). Older pages ignore it and only move the caret. */
  endLine?: Int;
  /** M5: the column just after the last character (exclusive); absent means the end of `endLine`. */
  endColumn?: Int;
}

/**
 * `view.revealPreview` (W->H event, M5, folio-y2u.7, ADR 0533): an outline entry of an HTML document was picked, and the
 * document's rendered view (the host's isolated WebView2, which has no bridge, ADR 0400) should scroll its `headingIndex`-th
 * `h1`-`h6` element, counted from 0 in document order (the outline's order), to the top. Sent only for HTML documents; the host
 * ignores it while the tab shows no rendered view.
 */
export interface ViewRevealPreviewPayload {
  docId: string;
  /** 0-based position of the heading among the document's `h1`-`h6` elements, in document order. */
  headingIndex: Int;
  /** 1-based source line of the heading (for the log; the user page has no source map). */
  line: Int;
}

/**
 * `view.toggleOutline` (H->W event, M5, folio-y2u.7, ADR 0534): the View > Outline command. Without `open` the page toggles its
 * outline panel; with it the panel is opened or closed. Ignored for another document or a language without an outline.
 */
export interface ViewToggleOutlinePayload {
  docId: string;
  open?: boolean;
}

/**
 * A part of the editor page that keyboard focus can be moved to with Focus Next Region / Focus Previous Region (F6, Shift+F6;
 * folio-1nw, ADR 0821), in the page's own order: the What changed bar, the editor (Monaco, or the diff view while it is open),
 * the preview pane and the outline panel.
 */
export type PageRegion = 'whatChanged' | 'editor' | 'preview' | 'outline';

/** `view.regions` (H->W request, M8, folio-1nw, ADR 0821): which page regions are shown now, and which one has the keyboard. */
export interface ViewRegionsPayload {
  docId: string;
}

/** `view.regions` result. */
export interface ViewRegionsResult {
  /** The regions shown now that can take the keyboard, in page order (`whatChanged`, `editor`, `preview`, `outline`). */
  regions: PageRegion[];
  /** The region of the page's focused element (`document.activeElement`), when it is in one; whether the page itself has the system focus is the host's to know. */
  focused?: PageRegion;
}

/**
 * `view.focusRegion` (H->W event, M8, folio-1nw, ADR 0821): give `region` the keyboard. The host has already given the page
 * itself the focus. A region that is not shown (it closed meanwhile) moves focus nowhere. Ignored for another document.
 */
export interface ViewFocusRegionPayload {
  docId: string;
  region: PageRegion;
}

/** `view.setMode` (H->W event, M2, ADR 0170): the tab's view mode changed; the page lays itself out to match. */
export interface ViewSetModePayload {
  docId: string;
  mode: ViewMode;
}

/**
 * `view.setZoom` (H->W event, M7, folio-4x5.16, ADR 0734): the shell changed the tab's content zoom (View > Zoom In, Zoom Out,
 * Reset Zoom, the status bar, a zoom of the isolated HTML view, a new `editor.zoom` for a tab not zoomed on its own). The page
 * applies it to the editor, the preview and the diff view and reports it in `view.state`. Ignored for another document.
 */
export interface ViewSetZoomPayload {
  docId: string;
  zoom: number;
}

export type Surface = 'editor' | 'preview';

/** `view.ready` (W->H event, M1): render-complete signal for `seq` (ARCHITECTURE 10.1). */
export interface ViewReadyPayload {
  docId: string;
  surface: Surface;
  seq: Int;
}

/**
 * `render.completed` (W->H event, M2, ADR 0215): the preview pane shows page document `version` of the load's
 * `doc.open` number `seq` (the same seq as `view.ready`), fully patched into the DOM. Also sent when the pane
 * shows a notice instead of a rendering (large file, a format without a preview yet). Never sent in raw mode.
 */
export interface RenderCompletedPayload {
  docId: string;
  seq: Int;
  version: Int;
  /** Milliseconds from the first change the render covers (or the render request) to the patched DOM. */
  durationMs: number;
  /** Blocks that failed to render (an inline error is shown in their place). */
  blockErrors: Int;
}

// ---- M3: diff view (folio-e33.6) -------------------------------------------------------------

/**
 * `diff.open` (H->W request, M3, ADR 0350): show the Monaco diff editor for the open document, the text on disk
 * (original, read-only) against the page's live model (modified). The page keeps its model: edits, undo and
 * `doc.changed` work as usual, and accepting a change is an ordinary undoable edit that comes back as `doc.changed`
 * (origin `user`). Opening again replaces the shown disk text. A large `diskText` is chunked like `doc.open` content (ADR 0045).
 * Errors: `not_found` (the document is not open in this page), `bad_request` (`kind` is `reload`).
 */
export interface DiffOpenPayload {
  docId: string;
  /** The file's text on disk as Core decoded it (same form as `doc.open` content: any line terminators). */
  diskText: string;
  /** Short caption for the disk side, for example `On disk, changed 14:03`. Absent: the page says `On disk`. */
  diskLabel?: string;
  /**
   * What `diskText` is (ADR 0868). Absent: `disk`. `history`: an older version from local history, with `diskLabel` naming it; the
   * page words its actions as reverting. `reload` is the page's own view and is refused with `bad_request`.
   */
  kind?: DiffKind;
}

/** `diff.open` result. The diff itself is computed afterwards; `diff.state` reports the hunk count. */
export interface DiffOpenResult {
  /** The page's model version when the diff opened. */
  version: Int;
}

/** `diff.close` (H->W event, M3, ADR 0350): hide the diff view and show the editor or preview again. Ignored when none is open. */
export interface DiffClosePayload {
  docId: string;
}

/** Why the diff view closed: the user (Close, Escape), the host (`diff.close`) or a new `doc.open` replaced the document. */
export type DiffCloseReason = 'user' | 'host' | 'documentReplaced';

/**
 * What a shown diff compares (ADR 0352): `disk` is the host's `diff.open` (the file on disk against the buffer);
 * `reload` is the page's own "What changed" view after an automatic reload (the text before the reload against the
 * buffer), opened by the page without a host round trip; `history` is the host's `diff.open` with an older version from
 * local history (ADR 0868).
 */
export type DiffKind = 'disk' | 'reload' | 'history';

/**
 * `diff.state` (W->H event, M3, ADR 0350): the diff view opened, its number of changes changed (the user accepted one,
 * or the buffer changed) or it closed. `hunkCount` is the number of changed blocks the diff editor computed; it is 0 once
 * the buffer equals the disk text, and while a closed view reports 0 with `closeReason` set.
 */
export interface DiffStatePayload {
  docId: string;
  open: boolean;
  hunkCount: Int;
  closeReason?: DiffCloseReason;
  /** What the diff compares (ADR 0352). Absent: `disk` (the only value before `reload` was added). */
  kind?: DiffKind;
}

// ---- M9: local history, read-only version views (folio-d64.1.3, ADR 0833) ---------------------

/**
 * One version of the document as the history views show it (ADR 0833): the text as Core decoded it (any line
 * terminators), a caption such as `14:02 · agent` and the language of its format. The page keeps it in models of its
 * own; the live document model is never used or changed.
 */
export interface HistoryVersion {
  text: string;
  /** Short caption naming the version, for example `14:02 · agent`. */
  label: string;
  /** Language id of the version's format (`markdown`, `html`, `plaintext`, ...), as in `doc.open`. */
  languageId: string;
}

/**
 * What a history view shows (ADR 0833 addendum): `diff` is two versions in Monaco's diff editor, both sides read-only;
 * `rendered` is one version drawn by the preview's own renderer (Markdown, CSV, TSV); `text` is one version as read-only
 * text in Monaco (every format without a page-side rendered view; for HTML the rendered view is the host's isolated one).
 */
export type HistoryViewKind = 'diff' | 'rendered' | 'text';

/**
 * `history.openDiff` (H->W request, M9, ADR 0833): show the read-only diff of two versions of the open document, `left`
 * (older) against `right` (newer). Neither side can be edited and nothing is accepted. Opening again replaces what is shown.
 * Errors: `not_found` (the document is not open in this page).
 */
export interface HistoryOpenDiffPayload {
  docId: string;
  left: HistoryVersion;
  right: HistoryVersion;
  /** True when Core found the two versions equal after decoding but different as bytes (line endings, BOM or encoding). */
  differsOnlyInEncoding?: boolean;
}

/**
 * `history.openVersion` (H->W request, M9, ADR 0833): show one version of the open document read-only, rendered when its
 * format has a page-side rendered view, else as text. The page answers with what it chose. Errors: `not_found`.
 */
export interface HistoryOpenVersionPayload {
  docId: string;
  version: HistoryVersion;
}

/** `history.openDiff` and `history.openVersion` result: what the page shows now. */
export interface HistoryOpenResult {
  kind: HistoryViewKind;
}

/** `history.close` (H->W event, M9, ADR 0833): hide the history view and give back the layout and focus it replaced. Ignored when none is open. */
export interface HistoryClosePayload {
  docId: string;
}

/**
 * `history.state` (W->H event, M9, ADR 0833): a history view opened, moved to another change or closed. `changeCount` and
 * `currentChange` (1-based, 0 for none) are set for a diff; a closed view carries `closeReason`.
 */
export interface HistoryStatePayload {
  docId: string;
  open: boolean;
  kind?: HistoryViewKind;
  changeCount?: Int;
  currentChange?: Int;
  closeReason?: DiffCloseReason;
}

// ---- M2: Markdown editing helpers ------------------------------------------------------------

/**
 * `clipboard.pasteImage` (W->H request, M2, ADR 0244): the page saw an image and no text on the clipboard
 * during a paste. The host reads the clipboard image itself (no pixels cross the bridge), saves it as a new
 * file under `assets/` beside the document and answers with the path. Errors: `not_found` (no image on the
 * clipboard any more), `forbidden` (untitled or read-only document; the host has already told the user),
 * `too_large`, `internal` (the file could not be written; the host has told the user).
 */
export interface ClipboardPasteImagePayload {
  docId: string;
}

/** `clipboard.pasteImage` result. */
export interface ClipboardPasteImageResult {
  /** Path of the saved image relative to the document's folder, with `/` separators, for example `assets/image-20261210-101500.png`. */
  relativePath: string;
}

/** `editor.action` (H->W event, M2, ADR 0243): the host asks the page to run a named editor action. */
export interface EditorActionPayload {
  docId: string;
  /**
   * `formatTable`: format the Markdown table at the caret. `clearChangeMarks`: remove the marks of outside writes (ADR 0834).
   * `nextChange` / `previousChange`: go to the next / previous change mark, like F8 / Shift+F8 (ADR 0834).
   * `firstChange`: go to the first change mark of the document in the shown view(s), whatever was visited before; follow mode asks it
   * after it showed the file (ADR 0835). Unknown actions are ignored.
   */
  action: string;
}

/**
 * Why `comments.passage` names no passage (ADR 0869). `noSelection`: nothing is selected in the rendered view; `emptyLine`: the
 * caret is on a line with no text; `noSource`: the selected text has no place in the document's source; `notSupported`: the
 * view has no passages (the CSV table, a notice instead of a rendering); `diffOpen` / `versionOpen`: a diff or an older version
 * covers the document; `pending`: the rendered view does not show the newest text yet, ask again.
 * @fallback "notSupported"
 */
export type CommentPassageNone = 'noSelection' | 'emptyLine' | 'noSource' | 'notSupported' | 'diffOpen' | 'versionOpen' | 'pending';

/** `comments.passage` (H->W request, M9, ADR 0869): the passage a new comment would be about. */
export interface CommentsPassagePayload {
  docId: string;
}

/** `comments.passage` result: exactly one of `range` and `none` is present. */
export interface CommentsPassageResult {
  /** The page version the range refers to (as in `doc.changed`). */
  version: Int;
  /** The view the person used last: the editor (exact selection, or the caret's line) or the rendered view (whole source lines). */
  view: EditPane;
  range?: TextRange;
  none?: CommentPassageNone;
}

/**
 * How a comment's passage was found: `found` as it was, `changed` where its old surroundings stand (the range may be empty:
 * the passage was deleted).
 * @fallback "changed"
 */
export type CommentMarkKind = 'found' | 'changed';

/** One mark of `comments.marks`. */
export interface CommentMark {
  /** The comment's id; the page only gives it back in `comments.activated`. */
  id: string;
  range: TextRange;
  kind: CommentMarkKind;
  /** The place is a guess (several equal passages, or little of the surroundings left). */
  uncertain: boolean;
}

/**
 * `comments.marks` (H->W event, M9, ADR 0869): the comment marks of the document. Replaces the set before; an empty list clears.
 * A list for another version than the page's is ignored (the host sends a new one after every change), and at most 200 marks
 * are taken. Until the next list the marks move with the text.
 */
export interface CommentsMarksPayload {
  docId: string;
  /** The page version the ranges refer to. */
  version: Int;
  marks: CommentMark[];
}

/** `comments.activated` (W->H event, M9, ADR 0869): the person clicked a comment mark, or pressed Enter on it. */
export interface CommentsActivatedPayload {
  docId: string;
  /** The comments of the mark, in document order; never empty. */
  ids: string[];
}

/**
 * The state of an issue. `other`: one Folio does not know; none is shown.
 * @fallback "other"
 */
export type IssueInfoState = 'open' | 'inProgress' | 'blocked' | 'deferred' | 'closed' | 'other';

/** One issue of `issues.marks`. */
export interface IssueInfo {
  /** The id as it stands in the document. */
  id: string;
  /** Untrusted text on one line. */
  title: string;
  state: IssueInfoState;
  /** With `other`: the source's own word for the state. Untrusted text on one line. */
  stateText?: string;
}

/**
 * `issues.marks` (H->W event, M9, ADR 0880): the issues whose ids stand in the document; the page marks the ids it finds in the rendered
 * view and explains them. Replaces the list before; an empty one clears. It names no places, so it holds for every version of the text.
 */
export interface IssuesMarksPayload {
  docId: string;
  issues: IssueInfo[];
  /** Where the list comes from and as of when, in words. */
  source: string;
}

/**
 * Why an image file has no address to show it from (ADR 0875). `unreadable`: its first bytes are none of the formats Folio shows;
 * `tooManyPixels`, `tooLarge`: above Folio's limits; `notServed`: its folder cannot be served to the page.
 * @fallback "unreadable"
 */
export type ImageProblem = 'unreadable' | 'tooManyPixels' | 'tooLarge' | 'notServed';

/**
 * `image.show` (H->W event, M9, ADR 0875): the image file of the open document as it is on disk now. A document of an image file has no text
 * (`doc.open` carries an empty one, language `image`); this says what to show. Sent after the document opened and whenever the
 * file, its path or the content policy changed.
 */
export interface ImageShowPayload {
  docId: string;
  /** The file name, for the picture's text alternative. */
  name: string;
  /** Under the content policy's `resourceBase`, with a query that is another one for other content. Absent when `problem` is set. */
  url?: string;
  /** What the content is, whatever the extension says: PNG, JPEG, GIF or WebP. */
  format?: string;
  /** Pixels as the file's header says. */
  width?: Int;
  height?: Int;
  /** The size of the file. */
  bytes: Int;
  /** The largest file Folio shows. */
  maxBytes: Int;
  /** False when the end of the file is missing, most often because it is being written. */
  complete: boolean;
  problem?: ImageProblem;
}

/**
 * `changeMarks.count` (W->H event, M9, ADR 0834): how many places the change marks of the open document cover now (0: none).
 * Sent when the count changes, so the status bar can show it while marks are shown.
 */
export interface ChangeMarksCountPayload {
  docId: string;
  count: Int;
}

/**
 * `view.userActive` (W->H event, M9, ADR 0835): the user is working in the page (wheel, keys, pointer or touch in the editor or the
 * preview). Throttled to at most one per second. Follow mode holds its switches for a few seconds after it, so the user's own
 * scrolling and navigation win. Carries no content, key or position.
 */
export interface ViewUserActivePayload {
  docId: string;
}

// ---- M2: preview content and links (folio-7aq.5) ---------------------------------------------

/**
 * What the preview of a document may load (ADR 0233, 0234). The host applies it to the page's WebView2
 * (document-folder virtual host, request filter) before the page learns it, so the page never asks for
 * something the host still refuses.
 */
export interface ContentPolicy {
  /**
   * `https://doc-<16 hex>.folio.invalid/`: the document's folder, whose images the host serves read-only.
   * Relative images resolve against it. Absent for an untitled document (it has no folder).
   */
  resourceBase?: string;
  /** True when remote (http, https) images may load: the per-document "Load" or `markdown.allowRemoteContent`. */
  remoteAllowed: boolean;
}

/** `content.policy` (H->W event, M2): the document's content policy changed (Save As, "Load", the setting). */
export interface ContentPolicyPayload {
  docId: string;
  policy: ContentPolicy;
}

/** `content.requestRemote` (W->H request, M2): the user clicked "Load remote content" for this document. */
export interface ContentRequestRemotePayload {
  docId: string;
}

/** `content.requestRemote` result. The new policy arrives as `content.policy` before this result. */
export interface ContentRequestRemoteResult {
  allowed: boolean;
}

/** `link.open` (W->H request, M2): the user clicked a link in the preview. The page never navigates itself. */
export interface LinkOpenPayload {
  docId: string;
  /** The link target as written in the document (relative to the document's folder, or absolute). */
  href: string;
}

/**
 * What the host did with a link (ADR 0232): `external` opened in the system browser or mail client,
 * `document` opened (or activated) in Folio, `refused` not allowed (scheme, target outside what Folio
 * opens), `notFound` a local file that does not exist.
 * @fallback "refused"
 */
export type LinkOpenOutcome = 'external' | 'document' | 'refused' | 'notFound';

/** `link.open` result. */
export interface LinkOpenResult {
  opened: boolean;
  outcome: LinkOpenOutcome;
}

/**
 * `content.readData` (W->H request, M2, folio-7aq.20, ADR 0310): a chart (or map) of the preview reads its data.
 * The host checks again under the document's current content policy: a relative path is read from the document's
 * folder with the ADR 0233 rules (data extensions only, 20 MiB); an http(s) URL is fetched only when remote content
 * is allowed, and only from a public address. Errors: `not_found`, `forbidden`, `too_large`, with a reader-facing
 * message.
 */
export interface ContentReadDataPayload {
  docId: string;
  /**
   * A percent-encoded path relative to the document's folder, `/`-separated, without a leading `/`, query or
   * fragment (`data/my%20cars.csv`), or an absolute http or https URL.
   */
  url: string;
}

/** `content.readData` result. */
export interface ContentReadDataResult {
  /** The data as text (decoded by byte order mark, the HTTP charset, else UTF-8). */
  text: string;
}

/**
 * `content.dataChanged` (H->W event, M9, folio-dw5, ADR 0310 addendum): data files the host served to this page through
 * `content.readData` changed on disk (also: were created or deleted). The page draws the blocks that used them again, and only
 * those. Sent in Live only, joined while a file is being written.
 */
export interface ContentDataChangedPayload {
  docId: string;
  /** The files, each as the page spelled it in `content.readData`. */
  urls: string[];
}

/**
 * `content.dataFiles` (W->H event, M9, folio-dw5, ADR 0310 addendum): the data files the shown preview uses. The host stops
 * watching the others. It only narrows what the host watches: a name the host did not serve is ignored.
 */
export interface ContentDataFilesPayload {
  docId: string;
  /** Each as the page spelled it in `content.readData`; remote URLs are left out. */
  urls: string[];
}

// ---- M6: export (folio-u6y.2) ----------------------------------------------------------------

/**
 * `export.html` (H->W request, M6, folio-u6y.2, ADR 0600 to 0602): the page renders the open Markdown document again,
 * off screen, with its current content policy and theme (or the `theme` asked for), and returns one self-contained HTML file: styles inlined,
 * KaTeX fonts as `data:` URLs, Mermaid, Vega and map output as inline SVG, highlighted code, no script. The images the
 * preview would load are not read by the page: each one's `src` is a token (`folio-export-image-<nonce>-<n>`) that the
 * host replaces with a `data:` URL after it has read the file (document folder, ADR 0233) or fetched it (remote, only
 * when allowed, ADR 0407). A large `html` is chunked like `doc.getText` content (ADR 0045).
 * Errors: `not_found` (the document is not open in this page), `forbidden` (not a Markdown document, or larger than the
 * preview threshold), `internal` (the render failed).
 */
export interface ExportHtmlPayload {
  docId: string;
  /**
   * The theme to write the file in (M6, folio-pq3, ADR 0614): the page renders off screen in it, diagrams and charts are drawn
   * in it, and the file's root declares it; the live preview keeps the app's theme. Absent: the theme the page shows now
   * (the behaviour before this field). The host sends `light` for a light print of a dark document (`print.theme`).
   */
  theme?: ThemeMode;
}

/** One image of an `export.html` result whose bytes the host embeds. */
export interface ExportImage {
  /** The exact text that stands for the image in `html`: only as `src="<token>"` on an `img`. */
  token: string;
  /** The URL the preview would load: under the policy's `resourceBase`, or (remote allowed) an https URL. */
  url: string;
}

/** `export.html` result. */
export interface ExportHtmlResult {
  /** The whole file, starting with `<!DOCTYPE html>`. */
  html: string;
  /** The images to embed, one entry per token. */
  images: ExportImage[];
  /** The model version that was exported. */
  version: Int;
  /** Diagrams, charts, maps or formulas that rendered as an inline error box (they are in the file as such). */
  blockErrors: Int;
}

/**
 * `clipboard.richSelection` (H->W request, M6, folio-u6y.3, ADR 0620 to 0622): the page returns what is selected in the
 * rendered Markdown preview of the document, cleaned like the export (`prepareContent`: no script, no app UI, no handlers)
 * and in three forms the host puts on the clipboard: an HTML fragment (the host wraps it as CF_HTML), RTF and plain text.
 * Math, diagrams, charts and maps are their source text (ADR 0621). The images the preview loads are tokens
 * (`folio-export-image-<nonce>-<n>`): in `html` as `src="<token>"`, in `rtf` as the group `{\*\folioimage <token>}`; the
 * host resolves them (ADR 0622). An empty selection (or one outside the preview) is `empty: true` with empty strings.
 * The Ctrl+C / context-menu path of the page reaches the host as `command.invoke` with `markdown.copyRichText`.
 *
 * Pictures (folio-u6y.6, ADR 0621 amendment): when `pictures` is true the page also lists, as `blocks`, each formula, diagram,
 * chart or map of the selection that is rendered and wholly visible, with its rectangle. In `html` such a block is then
 * `<img src="<token>" alt="<source>">` (`folio-block-picture-<nonce>-<n>`), in `rtf` the group `{\*\folioblock <token>}`;
 * the host puts its picture (cut from a capture of the page) or its source there. Until `clipboard.captureDone` the page
 * hides the selection highlight and block controls on those blocks. `text` always carries the source. Errors: `not_found`
 * (the document is not open in this page).
 *
 * Light, off-screen pictures (folio-5ct, ADR 0621 second amendment): pictures are always of the light theme. A block carries a
 * rectangle only when it is drawn, wholly visible and the page shows the light theme (a capture of the page then gives the
 * light picture). When `offscreen` is also true the host can draw blocks again on its hidden capture surface (light theme), so
 * the page lists every formula, diagram, chart or map of the selection (up to 64) with what that surface renders it from
 * (`renderSource`, `language`), rectangle or not.
 */
export interface ClipboardRichSelectionPayload {
  docId: string;
  /** True when the host can capture the page, so the page lists `blocks` (folio-u6y.6). Absent means false. */
  pictures?: boolean;
  /** True when the host also has the off-screen capture surface (folio-5ct): list every block, not only visible ones. */
  offscreen?: boolean;
}

/**
 * A formula, diagram, chart or map of a `clipboard.richSelection` result that the host may put as a picture (folio-u6y.6).
 * The rectangle is in CSS pixels of the page's viewport (`getBoundingClientRect`); the host scales it by the capture's size
 * over `viewportWidth` and `viewportHeight`.
 */
export interface RichClipboardBlock {
  /** The token that stands for the block in `html` (`src="<token>"`) and in `rtf` (`{\*\folioblock <token>}`). */
  token: string;
  /** `math`, `mermaid`, `vega` or `map`. */
  kind: string;
  /** The block's clipboard source as `text` has it: `$tex$`, `$$` with the TeX on its own lines, or the diagram source. */
  source: string;
  /** True for display math and every diagram, chart or map (a paragraph of its own); false for inline math. */
  display: boolean;
  /**
   * What the off-screen capture surface renders the block from (folio-5ct): the TeX of a formula (no dollars), the fence text
   * of a diagram, chart or map. Absent unless the page was asked for `offscreen`.
   */
  renderSource?: string;
  /** The fence language of a chart or map (`vega`, `vega-lite`, `geojson`, `topojson`), when known (folio-5ct). */
  language?: string;
  /** Left edge in the viewport, CSS pixels. Absent, with `y`, `width` and `height`, when the block is not to be cut from the page. */
  x?: number;
  /** Top edge in the viewport, CSS pixels. */
  y?: number;
  /** Width on screen, CSS pixels (at the view's content zoom). */
  width?: number;
  /** Height on screen, CSS pixels (at the view's content zoom). */
  height?: number;
  /** The width to paste the picture at: CSS pixels at 100 % content zoom. Absent: the size the capture surface draws it at. */
  pasteWidth?: Int;
  /** The height to paste the picture at: CSS pixels at 100 % content zoom. Absent with `pasteWidth`. */
  pasteHeight?: Int;
}

/**
 * `clipboard.captureDone` (H->W event, M9, folio-u6y.6): the host has captured, or given up capturing, the blocks of the last
 * `clipboard.richSelection`; the page shows their selection highlight and controls again. Ignored for another document.
 */
export interface ClipboardCaptureDonePayload {
  docId: string;
}

/** One image of a `clipboard.richSelection` result. */
export interface RichClipboardImage {
  /** The token that stands for the image in `html` (`src="<token>"`) and in `rtf` (`{\*\folioimage <token>}`). */
  token: string;
  /** The URL the preview loads: under the policy's `resourceBase`, or (remote allowed) an http(s) URL. */
  url: string;
  /** The image's alternative text (what RTF shows when the picture cannot be embedded). */
  alt: string;
  /** The width the preview draws the image at, in CSS pixels; absent when it was not laid out. */
  width?: Int;
  /** The height the preview draws the image at, in CSS pixels; absent when it was not laid out. */
  height?: Int;
}

/** `clipboard.richSelection` result. */
export interface ClipboardRichSelectionResult {
  /** True when nothing in the preview is selected (the strings are then empty and `images` too). */
  empty: boolean;
  /** One HTML fragment (a single `div`), without `<html>`/`<body>`: the host builds the CF_HTML context around it. */
  html: string;
  /** The selection as plain text (CRLF line ends are added by the host). */
  text: string;
  /** A complete RTF document (`{\rtf1 ...}`) with image groups as described above. */
  rtf: string;
  /** The images, one entry per token, in document order. */
  images: RichClipboardImage[];
  /** The blocks the host may put as pictures (only when `pictures` was asked for), one per token, in document order. */
  blocks?: RichClipboardBlock[];
  /** The page's viewport width in CSS pixels (`innerWidth`) when `blocks` were measured. */
  viewportWidth?: number;
  /** The page's viewport height in CSS pixels (`innerHeight`) when `blocks` were measured. */
  viewportHeight?: number;
  /**
   * The width of the preview's text column in CSS pixels at 100 % content zoom (folio-5ct): the capture surface lays blocks out
   * at this width, so wide diagrams and charts wrap and scale as in the preview.
   */
  contentWidth?: number;
}

// ---- M7: MCP render report (folio-8mi) --------------------------------------------------------

/**
 * `render.report` (H->W request, M7, folio-8mi, ADR 0713): what the preview of the open document shows now and what went
 * wrong in it, for `folio mcp`'s `render_report` tool. Read from the preview's DOM; nothing is rendered again or changed.
 * Errors: `not_found` (the document is not open in this page).
 */
export interface RenderReportPayload {
  docId: string;
}

/**
 * `complete`: the preview shows the document's newest version, fully rendered. `pending`: a render is still running (or the
 * shown render is of an older version). `notice`: a notice is shown instead of a rendering (large file, a render failure).
 * `hidden`: the tab is in raw mode, so nothing is rendered.
 */
export type RenderReportState = 'complete' | 'pending' | 'notice' | 'hidden';

/** One problem of a `render.report` result. */
export interface RenderReportProblem {
  /** `math`, `mermaid`, `vega`, `map`, `code`, `block`, `render`, `image` or `link`. */
  kind: string;
  /** 1-based source line of the element (or its nearest positioned ancestor), when known. */
  line?: Int;
  /** What the preview shows for it (whitespace collapsed, at most 2000 characters). */
  message: string;
  /** The failing formula, or the URL left out, when known (at most 2000 characters). */
  source?: string;
}

/** `render.report` result. */
export interface RenderReportResult {
  state: RenderReportState;
  /** The document version the preview shows; absent when nothing was shown yet. */
  version?: Int;
  /** Blocks shown as an inline error box (as in the last `render.completed`). */
  blockErrors: Int;
  /** Remote images left out because remote content is not allowed. */
  remoteBlocked: Int;
  /** The notice text when `state` is `notice`. */
  notice?: string;
  /** At most 200, sorted by line (problems without a line last). */
  problems: RenderReportProblem[];
  /** Problems beyond the 200 listed. */
  problemsOmitted: Int;
}

// ---- M1: app state, commands, diagnostics ----------------------------------------------------

/** `command.invoke` (W->H event, M1, ADR 0025): an app shortcut pressed while the page had focus. */
export interface CommandInvokePayload {
  commandId: string;
  args?: Record<string, string>;
}

/**
 * `command.typedAhead` (W->H event, M9, ADR 0887): typed behind a `holdTyping` shortcut while the page still had the keyboard. It
 * belongs where the command goes, so the page did not enter it.
 */
export interface CommandTypedAheadPayload {
  /** The command it was typed behind. */
  commandId: string;
  /** One key: a character, a line feed for Enter, a tab, or U+0008 for Backspace. */
  text: string;
}

export type LogLevel = 'debug' | 'info' | 'warn' | 'error';

/** `log.write` (W->H event, M1): written to the Folio log file. */
export interface LogWritePayload {
  level: LogLevel;
  message: string;
  context?: Record<string, string>;
}

export type ErrorSource = 'error' | 'unhandledRejection' | 'bridge';

/** `error.report` (W->H event, M1): unhandled page errors. */
export interface ErrorReportPayload {
  message: string;
  stack?: string;
  source: ErrorSource;
}

// ---- Catalogue -------------------------------------------------------------------------------

export type Direction = 'hostToPage' | 'pageToHost' | 'both';

export type Milestone = 'M1' | 'M2' | 'M3' | 'M5' | 'M6' | 'M7' | 'M8' | 'M9';

/**
 * Every message type with its kind, direction, milestone, payload and (requests) result type and
 * timeout. BridgeGen turns this into the C# `BridgeMessages` registry; `catalogue.ts` mirrors it
 * at run time for the page, checked by the compiler.
 */
export interface ProtocolMap {
  'bridge.hello': {
    kind: 'request';
    direction: 'pageToHost';
    milestone: 'M1';
    timeoutMs: 10000;
    payload: HelloPayload;
    result: HelloResult;
  };
  'transfer.chunk': {
    kind: 'event';
    direction: 'both';
    milestone: 'M1';
    payload: TransferChunk;
  };
  'doc.open': {
    kind: 'request';
    direction: 'hostToPage';
    milestone: 'M1';
    timeoutMs: 60000;
    payload: DocOpenPayload;
    result: DocOpenResult;
  };
  'doc.changed': {
    kind: 'event';
    direction: 'pageToHost';
    milestone: 'M1';
    payload: DocChangedPayload;
  };
  'doc.flush': {
    kind: 'request';
    direction: 'hostToPage';
    milestone: 'M1';
    timeoutMs: 5000;
    payload: DocFlushPayload;
    result: DocFlushResult;
  };
  'doc.applyEdits': {
    kind: 'request';
    direction: 'hostToPage';
    milestone: 'M1';
    timeoutMs: 10000;
    payload: DocApplyEditsPayload;
    result: DocApplyEditsResult;
  };
  'doc.getText': {
    kind: 'request';
    direction: 'hostToPage';
    milestone: 'M1';
    timeoutMs: 60000;
    payload: DocGetTextPayload;
    result: DocGetTextResult;
  };
  'doc.saved': {
    kind: 'event';
    direction: 'hostToPage';
    milestone: 'M1';
    payload: DocSavedPayload;
  };
  'doc.setOptions': {
    kind: 'event';
    direction: 'hostToPage';
    milestone: 'M1';
    payload: DocSetOptionsPayload;
  };
  'view.state': {
    kind: 'event';
    direction: 'pageToHost';
    milestone: 'M1';
    payload: ViewStatePayload;
  };
  'view.reveal': {
    kind: 'event';
    direction: 'hostToPage';
    milestone: 'M1';
    payload: ViewRevealPayload;
  };
  'view.ready': {
    kind: 'event';
    direction: 'pageToHost';
    milestone: 'M1';
    payload: ViewReadyPayload;
  };
  'view.revealPreview': {
    kind: 'event';
    direction: 'pageToHost';
    milestone: 'M5';
    payload: ViewRevealPreviewPayload;
  };
  'view.toggleOutline': {
    kind: 'event';
    direction: 'hostToPage';
    milestone: 'M5';
    payload: ViewToggleOutlinePayload;
  };
  'view.regions': {
    kind: 'request';
    direction: 'hostToPage';
    milestone: 'M8';
    timeoutMs: 2000;
    payload: ViewRegionsPayload;
    result: ViewRegionsResult;
  };
  'view.focusRegion': {
    kind: 'event';
    direction: 'hostToPage';
    milestone: 'M8';
    payload: ViewFocusRegionPayload;
  };
  'view.setMode': {
    kind: 'event';
    direction: 'hostToPage';
    milestone: 'M2';
    payload: ViewSetModePayload;
  };
  'view.setZoom': {
    kind: 'event';
    direction: 'hostToPage';
    milestone: 'M7';
    payload: ViewSetZoomPayload;
  };
  'render.completed': {
    kind: 'event';
    direction: 'pageToHost';
    milestone: 'M2';
    payload: RenderCompletedPayload;
  };
  'content.policy': {
    kind: 'event';
    direction: 'hostToPage';
    milestone: 'M2';
    payload: ContentPolicyPayload;
  };
  'content.requestRemote': {
    kind: 'request';
    direction: 'pageToHost';
    milestone: 'M2';
    timeoutMs: 10000;
    payload: ContentRequestRemotePayload;
    result: ContentRequestRemoteResult;
  };
  'link.open': {
    kind: 'request';
    direction: 'pageToHost';
    milestone: 'M2';
    timeoutMs: 30000;
    payload: LinkOpenPayload;
    result: LinkOpenResult;
  };
  'content.readData': {
    kind: 'request';
    direction: 'pageToHost';
    milestone: 'M2';
    timeoutMs: 30000;
    payload: ContentReadDataPayload;
    result: ContentReadDataResult;
  };
  'theme.changed': {
    kind: 'event';
    direction: 'hostToPage';
    milestone: 'M1';
    /** `theme.changed` (H->W event, M1). */
    payload: ThemeInfo;
  };
  'shortcuts.changed': {
    kind: 'event';
    direction: 'hostToPage';
    milestone: 'M9';
    payload: ShortcutsChangedPayload;
  };
  'theme.customCss': {
    kind: 'event';
    direction: 'hostToPage';
    milestone: 'M2';
    payload: ThemeCustomCssPayload;
  };
  'settings.changed': {
    kind: 'event';
    direction: 'hostToPage';
    milestone: 'M1';
    /** `settings.changed` (H->W event, M1). */
    payload: EditorSettings;
  };
  'command.invoke': {
    kind: 'event';
    direction: 'pageToHost';
    milestone: 'M1';
    payload: CommandInvokePayload;
  };
  'command.typedAhead': {
    kind: 'event';
    direction: 'pageToHost';
    milestone: 'M9';
    payload: CommandTypedAheadPayload;
  };
  'clipboard.pasteImage': {
    kind: 'request';
    direction: 'pageToHost';
    milestone: 'M2';
    timeoutMs: 30000;
    payload: ClipboardPasteImagePayload;
    result: ClipboardPasteImageResult;
  };
  'editor.action': {
    kind: 'event';
    direction: 'hostToPage';
    milestone: 'M2';
    payload: EditorActionPayload;
  };
  'editor.edit': {
    kind: 'request';
    direction: 'hostToPage';
    milestone: 'M9';
    timeoutMs: 10000;
    payload: EditorEditPayload;
    result: EditorEditResult;
  };
  'diff.open': {
    kind: 'request';
    direction: 'hostToPage';
    milestone: 'M3';
    timeoutMs: 60000;
    payload: DiffOpenPayload;
    result: DiffOpenResult;
  };
  'diff.close': {
    kind: 'event';
    direction: 'hostToPage';
    milestone: 'M3';
    payload: DiffClosePayload;
  };
  'diff.state': {
    kind: 'event';
    direction: 'pageToHost';
    milestone: 'M3';
    payload: DiffStatePayload;
  };
  'history.openDiff': {
    kind: 'request';
    direction: 'hostToPage';
    milestone: 'M9';
    timeoutMs: 60000;
    payload: HistoryOpenDiffPayload;
    result: HistoryOpenResult;
  };
  'history.openVersion': {
    kind: 'request';
    direction: 'hostToPage';
    milestone: 'M9';
    timeoutMs: 60000;
    payload: HistoryOpenVersionPayload;
    result: HistoryOpenResult;
  };
  'history.close': {
    kind: 'event';
    direction: 'hostToPage';
    milestone: 'M9';
    payload: HistoryClosePayload;
  };
  'content.dataChanged': {
    kind: 'event';
    direction: 'hostToPage';
    milestone: 'M9';
    payload: ContentDataChangedPayload;
  };
  'content.dataFiles': {
    kind: 'event';
    direction: 'pageToHost';
    milestone: 'M9';
    payload: ContentDataFilesPayload;
  };
  'comments.passage': {
    kind: 'request';
    direction: 'hostToPage';
    milestone: 'M9';
    timeoutMs: 10000;
    payload: CommentsPassagePayload;
    result: CommentsPassageResult;
  };
  'comments.marks': {
    kind: 'event';
    direction: 'hostToPage';
    milestone: 'M9';
    payload: CommentsMarksPayload;
  };
  'issues.marks': {
    kind: 'event';
    direction: 'hostToPage';
    milestone: 'M9';
    payload: IssuesMarksPayload;
  };
  'image.show': {
    kind: 'event';
    direction: 'hostToPage';
    milestone: 'M9';
    payload: ImageShowPayload;
  };
  'comments.activated': {
    kind: 'event';
    direction: 'pageToHost';
    milestone: 'M9';
    payload: CommentsActivatedPayload;
  };
  'changeMarks.count': {
    kind: 'event';
    direction: 'pageToHost';
    milestone: 'M9';
    payload: ChangeMarksCountPayload;
  };
  'view.userActive': {
    kind: 'event';
    direction: 'pageToHost';
    milestone: 'M9';
    payload: ViewUserActivePayload;
  };
  'history.state': {
    kind: 'event';
    direction: 'pageToHost';
    milestone: 'M9';
    payload: HistoryStatePayload;
  };
  'export.html': {
    kind: 'request';
    direction: 'hostToPage';
    milestone: 'M6';
    timeoutMs: 120000;
    payload: ExportHtmlPayload;
    result: ExportHtmlResult;
  };
  'clipboard.richSelection': {
    kind: 'request';
    direction: 'hostToPage';
    milestone: 'M6';
    timeoutMs: 30000;
    payload: ClipboardRichSelectionPayload;
    result: ClipboardRichSelectionResult;
  };
  'clipboard.captureDone': {
    kind: 'event';
    direction: 'hostToPage';
    milestone: 'M9';
    payload: ClipboardCaptureDonePayload;
  };
  'render.report': {
    kind: 'request';
    direction: 'hostToPage';
    milestone: 'M7';
    timeoutMs: 10000;
    payload: RenderReportPayload;
    result: RenderReportResult;
  };
  'log.write': {
    kind: 'event';
    direction: 'pageToHost';
    milestone: 'M1';
    payload: LogWritePayload;
  };
  'error.report': {
    kind: 'event';
    direction: 'pageToHost';
    milestone: 'M1';
    payload: ErrorReportPayload;
  };
}

/** `transfer.chunk` (both directions, event, M1): one slice of a chunked payload. */
export interface TransferChunk {
  transferId: string;
  /** 0-based. */
  index: Int;
  data: string;
}
