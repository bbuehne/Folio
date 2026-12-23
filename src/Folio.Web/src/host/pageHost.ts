/**
 * Wires the editor session to the bridge (folio-7aq.3; replaces the pre-Monaco
 * `PlainTextDocument` of folio-7aq.2, ADR 0092).
 *
 * Handler registration order stays as ADR 0092 fixed it: every handler first, then `connect()`,
 * because the host may send `doc.open` right behind its hello reply (first load, reload, renderer
 * crash recovery).
 */
import type { BridgeClient } from '../bridge/client';
import type {
  CommentsPassagePayload,
  CommentsPassageResult,
  ContentPolicy,
  DiffClosePayload,
  DiffOpenPayload,
  DiffOpenResult,
  EditorActionPayload,
  ImageShowPayload,
  IssuesMarksPayload,
  EditorEditPayload,
  EditorEditResult,
  HistoryClosePayload,
  HistoryOpenDiffPayload,
  HistoryOpenResult,
  HistoryOpenVersionPayload,
  EditorSettings,
  ExportHtmlPayload,
  ExportHtmlResult,
  ClipboardCaptureDonePayload,
  ClipboardRichSelectionPayload,
  ClipboardRichSelectionResult,
  RenderReportPayload,
  RenderReportResult,
  HelloResult,
  ViewFocusRegionPayload,
  ViewRegionsPayload,
  ViewRegionsResult,
  ViewToggleOutlinePayload,
} from '../bridge/protocol';
import type { EditorSession, EmitFn } from '../editor/session';

/** Sends a page event, reporting (not throwing) when the bridge cannot take it. */
export function bridgeEmitter(client: BridgeClient): EmitFn {
  return (type, payload) => {
    try {
      client.emit(type, payload).catch((e: unknown) => {
        console.error(`[bridge] could not send '${type}'`, e);
      });
    } catch (e) {
      console.error(`[bridge] could not send '${type}'`, e);
    }
  };
}

/** Registers the document and app-state handlers on `client`. Call before `client.connect()`. */
export function registerDocumentHandlers(client: BridgeClient, session: EditorSession, options: PageHostOptions = {}): void {
  client.handle('doc.open', (payload) => {
    // The policy first: the preview renders the document as soon as the session opens it.
    try {
      options.onContentPolicy?.(payload.docId, payload.contentPolicy);
    } catch (e) {
      console.error('[preview] the content policy could not be applied', e); // the document opens all the same (ADR 0854); the host enforces the policy
    }

    return session.open(payload);
  });
  client.on('content.policy', (payload) => {
    options.onContentPolicy?.(payload.docId, payload.policy);
  });
  client.on('image.show', (payload) => {
    options.onImage?.(payload);
  });
  client.on('content.dataChanged', (payload) => {
    options.onDataChanged?.(payload.docId, payload.urls);
  });
  client.handle('doc.getText', ({ docId }) => session.getText(docId));
  client.handle('doc.flush', ({ docId }) => session.flush(docId));
  client.handle('doc.applyEdits', (payload) => session.applyEdits(payload));
  client.on('doc.saved', (payload) => {
    session.saved(payload);
  });
  client.on('doc.setOptions', (payload) => {
    session.setOptions(payload);
  });
  client.on('view.reveal', (payload) => {
    session.reveal(payload);
  });
  client.on('view.setMode', (payload) => {
    session.setViewMode(payload);
  });
  client.on('view.setZoom', (payload) => {
    session.setZoom(payload);
  });
  client.on('editor.action', (payload) => {
    options.onEditorAction?.(payload);
  });
  client.on('view.toggleOutline', (payload) => {
    options.onToggleOutline?.(payload);
  });
  const regions = options.regions;
  if (regions !== undefined) {
    client.handle('view.regions', (payload) => regions.answer(payload));
    client.on('view.focusRegion', (payload) => {
      regions.focus(payload);
    });
  }
  const diff = options.diff;
  if (diff !== undefined) {
    client.handle('diff.open', (payload) => diff.open(payload));
    client.on('diff.close', (payload) => {
      diff.close(payload);
    });
  }
  const history = options.history;
  if (history !== undefined) {
    client.handle('history.openDiff', (payload) => history.openDiff(payload));
    client.handle('history.openVersion', (payload) => history.openVersion(payload));
    client.on('history.close', (payload) => {
      history.close(payload);
    });
  }
  const exportHtml = options.exportHtml;
  if (exportHtml !== undefined) {
    client.handle('export.html', (payload) => exportHtml(payload));
  }
  const richSelection = options.richSelection;
  if (richSelection !== undefined) {
    client.handle('clipboard.richSelection', (payload) => richSelection(payload));
    client.on('clipboard.captureDone', (payload) => {
      options.captureDone?.(payload);
    });
  }
  const edit = options.edit;
  if (edit !== undefined) {
    client.handle('editor.edit', (payload) => edit(payload));
  }
  client.on('comments.marks', (payload) => {
    session.setCommentMarks(payload);
  });
  client.on('issues.marks', (payload) => {
    options.onIssues?.(payload);
  });
  const commentPassage = options.commentPassage;
  if (commentPassage !== undefined) {
    client.handle('comments.passage', (payload) => commentPassage(payload));
  }
  const renderReport = options.renderReport;
  if (renderReport !== undefined) {
    client.handle('render.report', (payload) => renderReport(payload));
  }
  client.on('theme.changed', (payload) => {
    session.setTheme(payload);
  });
  client.on('theme.customCss', (payload) => {
    options.onCustomCss?.(payload.css);
  });
  client.on('shortcuts.changed', (payload) => {
    options.onShortcuts?.(payload.forwardedShortcuts);
  });
  client.on('settings.changed', (payload) => {
    session.setSettings(payload);
    options.onSettings?.(payload);
  });
}

/** The page end of the diff view (folio-e33.6, ADR 0350). `open` throws `BridgeRequestError` (`not_found`) when the document is not open. */
export interface DiffHandlers {
  open(payload: DiffOpenPayload): DiffOpenResult;
  close(payload: DiffClosePayload): void;
}

/** The page end of the read-only version views (folio-d64.1.3, ADR 0833). The opens throw `BridgeRequestError` (`not_found`) when the document is not open. */
export interface HistoryHandlers {
  openDiff(payload: HistoryOpenDiffPayload): HistoryOpenResult;
  openVersion(payload: HistoryOpenVersionPayload): HistoryOpenResult;
  close(payload: HistoryClosePayload): void;
}

/** The page end of region cycling (folio-1nw, ADR 0821). `answer` throws `BridgeRequestError` (`not_found`) for another document. */
export interface RegionHandlers {
  answer(payload: ViewRegionsPayload): ViewRegionsResult;
  focus(payload: ViewFocusRegionPayload): void;
}

export interface PageHostOptions {
  /** Handles `view.regions` and `view.focusRegion`; without it the page does not register them. */
  regions?: RegionHandlers;
  /** Handles `diff.open` and `diff.close`; without it the page does not register them. */
  diff?: DiffHandlers;
  /** Handles `history.openDiff`, `history.openVersion` and `history.close`; without it the page does not register them. */
  history?: HistoryHandlers;
  /** Handles `export.html` (folio-u6y.2, ADR 0600); without it the page does not register it (the host gets `unknown_type`). */
  exportHtml?: (payload: ExportHtmlPayload) => Promise<ExportHtmlResult>;
  /** Handles `clipboard.richSelection` (folio-u6y.3, ADR 0620); without it the page does not register it. */
  richSelection?: (payload: ClipboardRichSelectionPayload) => ClipboardRichSelectionResult | Promise<ClipboardRichSelectionResult>;
  /** `clipboard.captureDone` (folio-u6y.6): the host captured the blocks of the last `clipboard.richSelection`. */
  captureDone?: (payload: ClipboardCaptureDonePayload) => void;
  /** Handles `editor.edit`, the Edit menu's commands (folio-tdo, ADR 0851); without it the page does not register it. */
  edit?: (payload: EditorEditPayload) => EditorEditResult;
  /** Handles `comments.passage` (ADR 0869); without it the page does not register it. Throws `not_found` for another document. */
  commentPassage?: (payload: CommentsPassagePayload) => CommentsPassageResult;
  /** Handles `render.report` (folio-8mi, ADR 0713); without it the page does not register it. Throws `not_found` for another document. */
  renderReport?: (payload: RenderReportPayload) => RenderReportResult;
  /** Receives the whole forwarded-shortcut table from `bridge.hello` and every `shortcuts.changed` (ADR 0866); it replaces the one before. */
  onShortcuts?: (shortcuts: HelloResult['forwardedShortcuts']) => void;
  /** Receives `editor.action` events (the Markdown table formatter, ADR 0243). */
  onEditorAction?: (payload: EditorActionPayload) => void;
  /** Receives `view.toggleOutline` (the shell's View > Outline command, folio-y2u.7, ADR 0534). */
  onToggleOutline?: (payload: ViewToggleOutlinePayload) => void;
  /** Receives the settings from `bridge.hello` and every `settings.changed` (the live preview's threshold). */
  onSettings?: (settings: EditorSettings) => void;
  /** Receives a document's content policy from `doc.open` (before the session opens it) and `content.policy` (ADR 0233, 0234). */
  onContentPolicy?: (docId: string, policy: ContentPolicy | undefined) => void;
  /** Receives the issues whose ids stand in the document (`issues.marks`, ADR 0880). */
  onIssues?: (payload: IssuesMarksPayload) => void;
  /** Receives what to show of an image file (`image.show`, ADR 0875). */
  onImage?: (payload: ImageShowPayload) => void;
  /** Receives the data files that changed on disk (`content.dataChanged`, folio-dw5, ADR 0310 addendum). */
  onDataChanged?: (docId: string, urls: readonly string[]) => void;
  /** Receives the user's preview stylesheet from `bridge.hello` (empty when none) and every `theme.customCss` (ADR 0271). */
  onCustomCss?: (css: string) => void;
}

/** Registers the handlers, performs the handshake, then applies the host's theme and settings. */
export async function startPageHost(client: BridgeClient, session: EditorSession, options: PageHostOptions = {}): Promise<HelloResult> {
  // A table that arrives before the lines below ran is newer than the one in hello (ADR 0866).
  const newer: { table?: HelloResult['forwardedShortcuts'] } = {};
  const onShortcuts: PageHostOptions['onShortcuts'] = (shortcuts) => {
    newer.table = shortcuts;
    options.onShortcuts?.(shortcuts);
  };
  registerDocumentHandlers(client, session, { ...options, onShortcuts });
  const hello = await client.connect();
  session.setTheme(hello.theme);
  session.setSettings(hello.settings);
  options.onSettings?.(hello.settings);
  if (newer.table === undefined) options.onShortcuts?.(hello.forwardedShortcuts);
  options.onCustomCss?.(hello.customCss ?? '');
  return hello;
}
