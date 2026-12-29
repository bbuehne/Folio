import './editor/monacoSizes.css';
import './editor/editor.css';
import './editor/diff.css';
import './history/history.css';
import './editor/changed.css';
import './editor/comments.css';
import './views/views.css';
import './render/preview.css';
import './image/image.css';
import './csv/csv.css';
import './log/log.css';
import './notebook/notebook.css';
import './outline/outline.css';
import './clipboard/clipboard.css';
import './find/find.css';
import './render/issueMarks.css';
import { BridgeClient, BridgeRequestError } from './bridge/client';
import { PROTOCOL } from './bridge/catalogue';
import { WEB_HOST } from './bridge/webHost';
import type { CommentsPassagePayload, CommentsPassageResult } from './bridge/protocol';
import { createBridgeTransport } from './bridge/guards';
import { PAGE_BUILD_ID } from './buildInfo';
import { installKeyboardRouter } from './editor/keyboard';
import { changedPlacesText, LiveAnnouncer } from './editor/liveAnnouncer';
import { MarkdownHelpers } from './editor/markdownHelpers';
import { TaskToggler } from './editor/taskToggle';
import { createMonacoEditorPort, createMonacoScrollSurface, editEditorPortOf } from './editor/monacoAdapter';
import { EditCommands, resolveEditPane } from './editor/editCommands';
import { DiffView } from './editor/diffView';
import { HistoryView } from './history/versionView';
import { RenderedVersion } from './history/renderedVersion';
import { WhatChanged } from './editor/whatChanged';
import { initMonaco } from './editor/monacoSetup';
import { usedByInputMethod } from './editor/composing';
import { takenByEditor } from './editor/takenByEditor';
import { EditorSession, hasRenderedView, type EmitFn } from './editor/session';
import { createTableWorkerBackend } from './csv/tableBackend';
import { bridgeEmitter, startPageHost } from './host/pageHost';
import { isMac } from './platform';
import { classifyHandshakeFailure, showBridgeProblem } from './host/bridgeProblem';
import { AsyncBlockHost } from './render/asyncBlockHost';
import { blobToDataUrl } from './export/css';
import { EXPORT_RENDER_LIMIT_MS, HtmlExporter } from './export/exporter';
import { COPY_RICH_TEXT_COMMAND, RichCopy } from './clipboard/richCopy';
import { ADD_COMMENT_COMMAND } from './editor/commentMarks';
import { createDataReader } from './render/chartData';
import { warmPreviewFontsWhenIdle } from './render/fontWarmup';
import { MapBlocks } from './render/map';
import { MermaidBlocks } from './render/mermaid';
import { CodeTools, mathFontsRenderer } from './render/pageBlocks';
import { LivePreview } from './render/preview';
import { UserCssLayer } from './render/userCss';
import { VegaBlocks } from './render/vega';
import { createChartWorkerBackend } from './render/vegaBackend';
import { createWorkerBackend } from './render/workerBackend';
import { PageRenderTracker, setRenderState } from './renderState';
import { outlineKindFor } from './outline/extract';
import { revealFragment } from './outline/fragment';
import { navigateToEntry } from './outline/navigate';
import { OutlinePanel, combineObservers } from './outline/outlinePanel';
import { focusRegion, forwardedArgs, regionsAnswer, type RegionTargets } from './views/focusRegions';
import { TypingNote } from './views/typingNote';
import { keepPaneKeyboard } from './views/macPaneKeyboard';
import { createViewLayout } from './views/viewLayout';
import { windowErrorReport } from './host/pageErrors';
import { createEditorFind } from './find/editorFind';
import { PreviewFindBar } from './find/findBar';
import { FindRouter, parseFindAction } from './find/findCommands';

/** The host's command for the raw view (`CommandIds.ViewRaw`). */
const RAW_VIEW_COMMAND = 'view.raw';

/** Sequence number of the page boot (no document yet). Each `doc.open` gets the next seq. */
const BOOT_SEQ = 0;

const root = document.documentElement;
// Editor and preview both feed the page's render state (ARCHITECTURE 10.1, ADR 0215).
const renderState = new PageRenderTracker((state, seq) => {
  setRenderState(root, state, seq);
});
renderState.editor('pending', BOOT_SEQ);

const container = document.getElementById('app');
if (container === null) throw new Error('editor.html has no #app element.');

// Editor pane (Monaco) and the preview pane, laid out by the tab's view mode (ADR 0170).
const layout = createViewLayout(container);

const transport = createBridgeTransport(window);
const client = transport === undefined ? undefined : new BridgeClient(transport, { buildId: PAGE_BUILD_ID });

// Outside WebView2 (no transport) the page shows an empty editor and sends nothing (ARCHITECTURE 6.4).
const emit: EmitFn = client === undefined ? () => undefined : bridgeEmitter(client);
const monaco = initMonaco();
const editorPort = createMonacoEditorPort(monaco, layout.editorPane);

// Math and code blocks (folio-7aq.6, .10, ADR 0260): the page side waits for KaTeX fonts and adds the code toolbar.
const codeTools = new CodeTools({ root: layout.previewPane, clipboard: navigator.clipboard, storage: localStorageOrUndefined() });
// Mermaid (folio-7aq.7, ADR 0290): drawn on the page; Mermaid itself is a chunk loaded by the first diagram.
const mermaidBlocks = new MermaidBlocks();
// Charts (folio-7aq.8, ADR 0300): Vega renders in its own worker and the SVG is sanitized on the page. Data files next
// to the document (and remote data when allowed) are read by the host (`content.readData`, folio-7aq.20, ADR 0310).
// `deps` is filled in below: the preview and the session are created after the chart blocks.
const deps: { preview?: LivePreview; session?: EditorSession } = {};
const vegaBlocks = new VegaBlocks({
  root: layout.previewPane,
  backend: createChartWorkerBackend(),
  dataReader: () => {
    const docId = deps.session?.current?.docId;
    if (docId === undefined || deps.preview === undefined) return undefined;
    return createDataReader(
      deps.preview.contentPolicy(docId),
      client === undefined ? undefined : async (url) => (await client.request('content.readData', { docId, url })).text,
    );
  },
});
// GeoJSON and TopoJSON maps (folio-7aq.9, ADR 0330): drawn on the page as SVG from inline data; the drawing code is a chunk
// loaded by the first map. No tiles, nothing fetched.
const mapBlocks = new MapBlocks();
const asyncBlocks = new AsyncBlockHost({ renderers: [mathFontsRenderer(), codeTools.renderer(), mermaidBlocks.renderer(), vegaBlocks.renderer(), mapBlocks.renderer()] });
// Set once the session exists; the preview and the session refer to each other through it (folio-7aq.12).
const tasks: { toggler?: TaskToggler } = {};

// The live preview (folio-7aq.14, .17): Markdown and the CSV/TSV table parse in workers, patch the pane, sync scrolling.
// Work that waits for the preview's next completed render (a link fragment revealed before the first render, folio-dz3).
const renderWaiters: (() => void)[] = [];

// One polite live region for what the page says without moving the focus (ADR 0834).
const liveAnnouncer = new LiveAnnouncer(document);

const preview = new LivePreview({
  root: layout.previewPane,
  activateComments: (ids) => {
    deps.session?.activateComments(ids);
  },
  announce: (text) => {
    liveAnnouncer.announce(text);
  },
  reportDataFiles: (docId, urls) => {
    emit('content.dataFiles', { docId, urls });
  },
  zoom: {
    relative: () => contentZoom / (deps.session?.defaultZoom ?? 1),
    by: (key) => {
      deps.session?.zoomBy(key);
    },
  },
  backend: createWorkerBackend(),
  tableBackend: createTableWorkerBackend(),
  emit: (payload) => {
    emit('render.completed', payload);
    for (const waiter of renderWaiters.splice(0)) waiter();
  },
  setPending: (pending) => {
    renderState.preview(pending);
  },
  editorScroll: createMonacoScrollSurface(editorPort.editor),
  storage: sessionStorageOrUndefined(),
  asyncBlocks,
  // Links and remote content go through the host (folio-7aq.5, ADR 0232, 0234); outside WebView2 nothing happens.
  openLink: (docId, href) => {
    client?.request('link.open', { docId, href }).then(
      (result) => {
        if (!result.opened) console.warn(`[link] not opened (${result.outcome})`);
      },
      (e: unknown) => {
        console.error('[link] link.open failed', e);
      },
    );
  },
  requestRemote: async (docId) => {
    if (client === undefined) return false;
    const result = await client.request('content.requestRemote', { docId });
    return result.allowed;
  },
  // A clicked task checkbox becomes a one-character edit in the Monaco model (folio-7aq.12, ADR 0280).
  toggleTask: (request) => tasks.toggler?.toggle(request) ?? { toggled: false, reason: 'no-document' },
  // A click that does not become an edit says why in the Folio log (folio-6e8).
  reportTaskClick: (message) => {
    emit('log.write', { level: 'warn', message });
  },
});
// The preview's fonts are looked up once while the page is idle, not in the first frame of the first render (folio-3h5).
void warmPreviewFontsWhenIdle(layout.previewPane);

// The diff view follows the content zoom (ADR 0734); it is created after the session, which reports the zoom from the start.
const zoomed: { diff?: DiffView; history?: HistoryView } = {};

// The read-only version views of local history (folio-d64.1.3, ADR 0833); created below, after the session whose document they follow.
const versions: { view?: HistoryView } = {};

// The "What changed" bar (folio-e33.7, ADR 0356) hears about reloads and user edits from the session; it is created below,
// after the diff view it opens.
const changes: { whatChanged?: WhatChanged; typingNote?: TypingNote } = {};

// The outline of headings (folio-y2u.2, ADR 0530, 0531): Markdown and HTML only. Picking an entry moves the editor and the
// Markdown preview, or asks the host to scroll an HTML document's isolated rendered view (folio-y2u.7, ADR 0533); the panel
// follows the session through the observer slot, next to the preview.
const outline = new OutlinePanel({
  host: container,
  storage: localStorageOrUndefined(),
  navigate: (entry, index, kind) => {
    navigateToEntry(entry, index, kind, {
      mode: () => layout.mode,
      editor: editorPort,
      preview,
      revealHtmlPreview: (headingIndex, line) => {
        const docId = deps.session?.current?.docId;
        if (docId !== undefined) emit('view.revealPreview', { docId, headingIndex, line });
      },
    });
  },
});

// The find bar of the rendered view (folio-6ov, ADR 0824): it searches what the preview pane shows and paints matches with
// the CSS Custom Highlight API, so the rendered DOM is never changed. A document of another id closes it.
const findBar = new PreviewFindBar({ root: layout.previewPane });
let findDocId: string | undefined;
const findObserver = {
  opened: (doc: { readonly docId: string }) => {
    if (doc.docId !== findDocId) findBar.close();
    findDocId = doc.docId;
  },
  changed: () => undefined,
  languageChanged: () => undefined,
  closed: () => undefined,
};

// The view's content zoom (ADR 0734) as last applied: Copy as Rich Text pastes pictures at 100 % (folio-u6y.6).
let contentZoom = 1;

// The Edit menu's commands (folio-tdo, ADR 0851); created below, after the views they act on.
const editing: { commands?: EditCommands } = {};

const session = new EditorSession(editorPort, {
  emit,
  editState: () => editing.commands?.state(),
  onChangeMarksWritten: (places) => {
    liveAnnouncer.announce(changedPlacesText(places));
  },
  hostChanges: {
    reloaded: (info) => {
      // No bar while a diff is already open: the diff shows the buffer as it is.
      if (!diffView.isOpen) changes.whatChanged?.reloaded(info);
    },
    edited: () => {
      changes.whatChanged?.edited();
    },
    closed: () => {
      changes.whatChanged?.closed();
    },
  },
  onViewMode: (mode) => {
    layout.setMode(mode);
    preview.setMode(mode);
    changes.typingNote?.viewChanged(mode);
  },
  setRenderState: (state, seq) => {
    renderState.editor(state, seq);
  },
  mark: (name) => performance.mark(name),
  observer: combineObservers(preview.observer, outline, findObserver, {
    // A version view belongs to the document it was opened for: a replaced or closed document ends it (ADR 0833).
    opened: () => {
      changes.typingNote?.hide();
    },
    changed: () => undefined,
    languageChanged: () => undefined,
    closed: () => {
      changes.typingNote?.hide();
      versions.view?.close('documentReplaced');
    },
  }),
  // Content zoom (ADR 0734): the preview and the CSV table are drawn at the view's zoom through a CSS variable (views.css),
  // the diff view gets the zoomed font size like the editor. The editor applies it itself.
  onZoom: (zoom) => {
    contentZoom = zoom;
    applyContentZoom(container, zoom);
    preview.zoomChanged();
    zoomed.diff?.setFontSize(editorPort.editor.getRawOptions().fontSize);
    zoomed.history?.setFontSize(editorPort.editor.getRawOptions().fontSize);
  },
});

// The diff view (folio-e33.6, ADR 0350, 0351): disk text against the live model, replacing the panes while open.
const diffView = new DiffView({
  monaco,
  editor: editorPort.editor,
  layout,
  emitState: (state) => {
    emit('diff.state', state);
    session.noteEditState(); // the diff's editor stands in for the editor while open
  },
  currentDocument: () => session.current,
  // A version view covers every pane, the diff's too: whoever asks for a diff wants to see it (ADR 0868).
  beforeShow: () => {
    versions.view?.close('host');
  },
});
zoomed.diff = diffView;

// The history view (folio-d64.1.3, ADR 0833): two versions in a read-only diff, or one version rendered by a second LivePreview
// (the preview's own class: same worker, sanitizer and block renderers) or shown as read-only text. It never touches the live model.
const historyView = new HistoryView({
  monaco,
  editor: editorPort.editor,
  layout,
  createRendered: (root, setRenderPending) => {
    // Its own code toolbar (clicks are delegated on the root) and block host; the diagram, chart and map renderers are shared.
    const historyCodeTools = new CodeTools({ root, clipboard: navigator.clipboard, storage: localStorageOrUndefined() });
    const historyBlocks = new AsyncBlockHost({
      renderers: [mathFontsRenderer(), historyCodeTools.renderer(), mermaidBlocks.renderer(), vegaBlocks.renderer(), mapBlocks.renderer()],
    });
    const historyPreview = new LivePreview({
      root,
      backend: createWorkerBackend(),
      tableBackend: createTableWorkerBackend(),
      // Nothing is reported to the host: the page's render state and `render.completed` belong to the live document.
      emit: () => undefined,
      setPending: setRenderPending,
      asyncBlocks: historyBlocks,
      // A version never loads remote content and never hands a link to the host.
      requestRemote: () => Promise.resolve(false),
    });
    historyPreview.setThresholdBytes(preview.thresholdBytes);
    return new RenderedVersion(historyPreview, (docId) => preview.contentPolicy(docId));
  },
  emitState: (state) => {
    emit('history.state', state);
    session.noteEditState(); // a version view's read-only editor stands in for the editor while open
  },
  currentDocument: () => session.current,
  // A comparison with the buffer and a version view are the History panel's: one at a time (ADR 0868). A diff against the disk or the
  // text before a reload stays underneath and comes back (ADR 0833).
  beforeOpen: () => {
    if (diffView.kind === 'history') diffView.close('host');
  },
  restoreFocus: () => {
    if (!diffView.focus()) editorPort.editor.focus();
  },
});
versions.view = historyView;
zoomed.history = historyView;

// Find, Find Next, Find Previous and Replace from the host (folio-6ov, ADR 0824): Monaco's find widget (the diff view's right
// side while a diff is open) or the rendered view's find bar, by the pane the host named or the one the keyboard was in last.
const findRouter = new FindRouter({
  mode: () => layout.mode,
  diffOpen: () => diffView.isOpen || historyView.showsEditor,
  editor: createEditorFind(() => historyView.modifiedEditor ?? diffView.modifiedEditor ?? editorPort.editor),
  // A log has only the rows on screen in the page, so Find goes to its filter, which sees every line (ADR 0874).
  preview: {
    get open() {
      return findBar.open;
    },
    get query() {
      return findBar.query;
    },
    show: (query) => {
      if (preview.log !== undefined) preview.log.focusFilter(query);
      else findBar.show(query);
    },
    step: (forward, query) => {
      const log = preview.log;
      if (log === undefined) findBar.step(forward, query);
      else if (log.filtering && query === undefined) log.step(forward);
      else log.focusFilter(query);
    },
  },
});
container.addEventListener('focusin', (e) => {
  const target = e.target;
  if (!(target instanceof Node)) return;
  if (layout.previewPane.contains(target)) findRouter.noteFocus('preview');
  else if (layout.editorPane.contains(target) || layout.diffPane.contains(target) || layout.historyPane.contains(target)) findRouter.noteFocus('editor');
  session.noteEditState(); // the Edit menu acts on the pane the keyboard is in (ADR 0851)
});

// Edit > Undo, Redo, Cut, Copy, Paste and Select All (folio-tdo, ADR 0851): the pane find would act on (the keyboard's last pane in
// Split), Monaco there (the diff's or version view's editor while one is shown) or the rendered view. Keys never come here: Monaco and
// the views keep handling Ctrl+Z, Ctrl+C and the rest themselves.
/** The selection, when both its ends are inside the rendered view. */
function previewSelection(): globalThis.Selection | undefined {
  const selection = window.getSelection();
  if (selection === null || selection.isCollapsed || selection.rangeCount === 0) return undefined;
  const pane = layout.previewPane;
  return pane.contains(selection.anchorNode) && pane.contains(selection.focusNode) ? selection : undefined;
}
const editCommands = new EditCommands({
  docId: () => session.current?.docId,
  pane: () => resolveEditPane(layout.mode, diffView.isOpen || historyView.showsEditor, findRouter.lastPane),
  editor: () => editEditorPortOf(monaco, historyView.modifiedEditor ?? diffView.modifiedEditor ?? editorPort.editor),
  preview: {
    hasSelection: () => previewSelection() !== undefined,
    selectedText: () => preview.log?.selectedText() ?? previewSelection()?.toString(),
    copiesRichText: () => richCopy.hasArticleSelection(),
    selectAll: () => {
      if (preview.log !== undefined) {
        preview.log.selectAll();
        return;
      }

      // The rendered Markdown, else the CSV/TSV table: whichever the pane shows (never the find bar or the notices).
      const shown = [...layout.previewPane.children].find((el) => el instanceof HTMLElement && !el.hidden && el.matches('article.folio-markdown, .folio-csv'));
      if (shown?.matches('article.folio-markdown') === true && richCopy.selectAll()) return;
      const selection = window.getSelection();
      if (shown === undefined || selection === null) return;
      const range = document.createRange();
      range.selectNodeContents(shown);
      selection.removeAllRanges();
      selection.addRange(range);
    },
  },
  forceCrlf: WEB_HOST.windows, // as Monaco copies there
});
editing.commands = editCommands;

/**
 * `comments.passage` (ADR 0869): the passage a new comment would be about, in the view the Edit menu would act on too. A diff or an
 * older version covers the document, and its lines are not the document's: no passage.
 */
function commentPassage({ docId }: CommentsPassagePayload): CommentsPassageResult {
  const view = resolveEditPane(layout.mode, diffView.isOpen || historyView.showsEditor, findRouter.lastPane);
  const { version, passage: inEditor } = session.selectedPassage(docId);
  if (historyView.isOpen) return { version, view, none: 'versionOpen' };
  if (diffView.isOpen) return { version, view, none: 'diffOpen' };
  if (view === 'editor') return { version, view, ...inEditor };
  const selection = window.getSelection();
  const lines = preview.passageLines(selection !== null && selection.rangeCount > 0 ? selection.getRangeAt(0) : undefined);
  return { version, view, ...('none' in lines ? lines : session.linePassage(docId, lines.first, lines.last)) };
}
// A selection made or cleared in the rendered view changes what Edit > Copy can do there.
document.addEventListener('selectionchange', () => {
  session.noteEditState();
});

changes.whatChanged = new WhatChanged({
  host: container,
  openDiff: (docId, previousText) => diffView.openReload(docId, previousText),
  restoreFocus: () => {
    if (layout.mode === 'rendered') layout.previewPane.focus();
    else editorPort.editor.focus();
  },
});

// Someone types in the rendered view, where nothing takes text (folio-u9nm, ADR 0908).
changes.typingNote = new TypingNote({
  host: container,
  applies: () => {
    const doc = session.currentKind;
    if (layout.mode !== 'rendered' || diffView.isOpen || historyView.isOpen || doc === undefined || doc.readOnly) return false;
    // A picture has no raw view, a drawing (SVG) has. HTML and LaTeX are shown by views of the host over this page.
    return hasRenderedView(doc.languageId) || (preview.image !== undefined && doc.languageId !== 'image');
  },
  goToRaw: () => {
    emit('command.invoke', { commandId: RAW_VIEW_COMMAND });
  },
  focusEditor: () => {
    editorPort.editor.focus();
  },
  restoreFocus: () => {
    layout.previewPane.focus();
  },
});

deps.preview = preview;
deps.session = session;
tasks.toggler = new TaskToggler(monaco, editorPort.editor, () => session.current);

// Ctrl+B/I/K, paste URL/image and the table formatter (folio-7aq.15). The image comes from the host, which reads
// the clipboard itself: only the document id crosses the bridge.
const markdownHelpers = new MarkdownHelpers(monaco, editorPort.editor, layout.editorPane, {
  docId: () => session.current?.docId,
  pasteImage:
    client === undefined
      ? undefined
      : async (docId) => {
          try {
            return (await client.request('clipboard.pasteImage', { docId })).relativePath;
          } catch (e) {
            // The host explains refusals itself (untitled or read-only document, write failure).
            if (!(e instanceof BridgeRequestError)) console.error('[bridge] clipboard.pasteImage failed', e);
            return undefined;
          }
        },
});

// The user's preview stylesheet (ADR 0271), applied after every built-in style.
const userCss = new UserCssLayer(document);

// Export to self-contained HTML (folio-u6y.2, ADR 0600 to 0602): a separate off-screen render with its own worker and
// block host over the same page renderers; the stylesheets are a chunk loaded on the first export.
const exporter = new HtmlExporter({
  document,
  createBackend: () => createWorkerBackend({ maxLimitMs: EXPORT_RENDER_LIMIT_MS }),
  renderers: [mathFontsRenderer(), mermaidBlocks.renderer(), vegaBlocks.renderer(), mapBlocks.renderer()],
  styles: async () => (await import('./export/styles')).EXPORT_STYLES,
  loadFont: loadAppFont,
  userCss: () => userCss.css,
  thresholdBytes: () => preview.thresholdBytes,
});

/** A font of the app's own bundle as a `data:` URL (same origin only; the page CSP allows `connect-src 'self'`). */
async function loadAppFont(url: string): Promise<string> {
  const resolved = new URL(url, document.baseURI);
  if (resolved.origin !== location.origin) throw new Error(`The font ${url} is not part of the app.`);
  const response = await fetch(resolved);
  if (!response.ok) throw new Error(`The font ${url} could not be read (${String(response.status)}).`);
  return blobToDataUrl(new Blob([await response.arrayBuffer()], { type: 'font/woff2' }));
}

// Copy as rich text (folio-u6y.3, ADR 0620 to 0622): Ctrl+C and the context menu in the preview end in the host command,
// which asks for the cleaned selection (`clipboard.richSelection`) and writes CF_HTML, RTF and text itself.
const richCopy = new RichCopy({
  window,
  previewRoot: layout.previewPane,
  currentDocId: () => session.current?.docId,
  policy: (docId) => preview.contentPolicy(docId),
  contentZoom: () => contentZoom,
  ...(client === undefined
    ? {}
    : {
        invokeHostCopy: () => {
          emit('command.invoke', { commandId: COPY_RICH_TEXT_COMMAND });
        },
        addComment: () => {
          emit('command.invoke', { commandId: ADD_COMMENT_COMMAND });
        },
      }),
});

// Add Comment in the source view's own context menu (ADR 0869). The host asks for the passage and has the shortcut.
if (client !== undefined) {
  editorPort.editor.addAction({
    id: 'folio.comments.add',
    label: 'Add Comment',
    contextMenuGroupId: '9_folio_comments', // a group of its own below Cut, Copy and Paste
    run: () => {
      emit('command.invoke', { commandId: ADD_COMMENT_COMMAND });
    },
  });
}

// Diagrams draw with the theme's colours (ADR 0293): a theme switch or a new user stylesheet draws them again.
new MutationObserver(() => {
  preview.refreshThemedBlocks();
  historyView.refreshThemedBlocks();
}).observe(root, { attributes: true, attributeFilter: ['data-folio-theme'] });

// Region cycling (folio-1nw, ADR 0821): the host owns the order across the window; the page names its regions. The editor
// pane holds the splitter too (it belongs to the editor's edge), and the diff view stands in for the editor while it is open.
const regionTargets: RegionTargets = {
  whatChanged: {
    isShown: () => changes.whatChanged?.visible === true && !diffView.isOpen && !historyView.isOpen, // CSS hides the bar behind a diff or a version view (ADR 0356, 0833)
    contains: (element) => changes.whatChanged?.element.contains(element) === true,
    focus: () => {
      changes.whatChanged?.focus();
    },
  },
  editor: {
    isShown: () => historyView.isOpen || diffView.isOpen || !layout.editorPane.hidden,
    contains: (element) =>
      layout.editorPane.contains(element) || layout.splitter.contains(element) || layout.diffPane.contains(element) || layout.historyPane.contains(element),
    focus: () => {
      if (!historyView.focus() && !diffView.focus()) editorPort.editor.focus();
    },
  },
  preview: {
    isShown: () => !layout.previewPane.hidden,
    contains: (element) => layout.previewPane.contains(element),
    focus: () => {
      if (preview.image !== undefined) preview.image.focus();
      else layout.previewPane.focus(); // a tab stop with a focus outline (ADR 0815)
    },
  },
  outline: {
    isShown: () => outline.shown,
    contains: (element) => outline.element.contains(element),
    focus: () => {
      outline.focus();
    },
  },
};

// Change marks (folio-d64.2.1, ADR 0834): F8 / Shift+F8 go to the next / previous mark in the view that has the focus, Escape
// clears them. The diff and version views keep their own F8 (they take it in their own capture phase, so this stays out while
// one is open); Escape waits for whatever else wants it (Monaco's widgets and multi-cursor, the find bar, the "What changed" bar).
/** Goes to the next (1) / previous (-1) change mark in the view that has the focus; false when there is none or a diff or version view is open. */
function stepChangeMark(dir: 1 | -1): boolean {
  if (diffView.isOpen || historyView.isOpen) return false;
  const active = document.activeElement;
  const inPreview = active !== null && layout.previewPane.contains(active);
  const inEditor = active !== null && layout.editorPane.contains(active);
  const rendered = inPreview || (!inEditor && layout.mode === 'rendered');
  return rendered ? preview.goToMark(dir) : session.goToChangeMark(dir);
}

window.addEventListener(
  'keydown',
  (e) => {
    if (e.isComposing || e.key !== 'F8' || e.ctrlKey || e.altKey || e.metaKey) return;
    if (stepChangeMark(e.shiftKey ? -1 : 1)) {
      e.preventDefault();
      e.stopPropagation();
    }
  },
  { capture: true },
);
const clearMarksOnEscape = (e: KeyboardEvent): void => {
  if (takenByEditor(e) || usedByInputMethod(e) || e.key !== 'Escape' || e.ctrlKey || e.altKey || e.metaKey || e.shiftKey) return;
  if (changes.typingNote?.visible === true) return; // Escape hides the note first
  if (session.clearChangeMarks()) {
    e.preventDefault();
    e.stopPropagation();
  }
};
layout.editorPane.addEventListener('keydown', clearMarksOnEscape);
layout.previewPane.addEventListener('keydown', clearMarksOnEscape);
if (isMac) keepPaneKeyboard(layout.previewPane);

// Follow mode (folio-d64.3.2, ADR 0835): after the host showed a file another program changed, go to the first mark of the document
// in every view that is shown (the editor and the preview of a split tab), without needing the page's focus. The reload that made
// the marks may still be on its way when the action arrives, so a missing mark is looked for again for a short while.
const FIRST_MARK_RETRY_MS = 150;
const FIRST_MARK_TRIES = 20;
function goToFirstChangeMark(docId: string, tries = FIRST_MARK_TRIES): void {
  if (session.current?.docId !== docId || diffView.isOpen || historyView.isOpen) return;
  const editorShown = !layout.editorPane.hidden;
  const previewShown = !layout.previewPane.hidden;
  const inEditor = editorShown && session.goToChangeMark(1, true);
  const inPreview = previewShown && preview.goToMark(1, true);
  if (inEditor || inPreview || tries <= 1) return;
  window.setTimeout(() => {
    goToFirstChangeMark(docId, tries - 1);
  }, FIRST_MARK_RETRY_MS);
}

// The user is working in the page (ADR 0835): the host holds follow mode's switches for a few seconds after it. Only the user's own
// input counts (wheel, keys, pointer, touch); a scroll the host or the page itself makes (a reload keeping its place, a go-to-mark)
// raises none of these. Throttled; carries no key, position or content.
const USER_ACTIVE_THROTTLE_MS = 1000;
let lastUserActive = Number.NEGATIVE_INFINITY;
const reportUserActive = (): void => {
  const docId = session.current?.docId;
  if (docId === undefined) return;
  const now = performance.now();
  if (now - lastUserActive < USER_ACTIVE_THROTTLE_MS) return;
  lastUserActive = now;
  emit('view.userActive', { docId });
};
for (const type of ['wheel', 'pointerdown', 'keydown', 'touchmove'] as const) {
  container.addEventListener(type, reportUserActive, { capture: true, passive: true });
}

const keyboard = installKeyboardRouter(window, {
  onCommand: (commandId) => {
    const args = forwardedArgs(commandId, regionTargets, document.activeElement);
    emit('command.invoke', args === undefined ? { commandId } : { commandId, args });
  },
  onTypedAhead: (commandId, text) => {
    emit('command.typedAhead', { commandId, text });
  },
  onZoom: (key) => {
    session.zoomBy(key);
  },
});

/** The view's content zoom for the preview pane (views.css, ADR 0734). The pane itself is not zoomed: only what it shows. */
function applyContentZoom(host: HTMLElement, zoom: number): void {
  host.style.setProperty('--folio-content-zoom', String(zoom));
  host.dataset['folioZoom'] = String(zoom);
}

/** The interface scale for the page's own bars (ADR 0734); 1 when the host sends none. */
function applyInterfaceScale(target: HTMLElement, scale: number | undefined): void {
  const value = scale !== undefined && Number.isFinite(scale) && scale > 0 ? scale : 1;
  target.style.setProperty('--folio-ui-scale', String(value));
  target.dataset['folioUiScale'] = String(value);
}

function localStorageOrUndefined(): Storage | undefined {
  try {
    return window.localStorage;
  } catch {
    return undefined;
  }
}

function sessionStorageOrUndefined(): Storage | undefined {
  try {
    return window.sessionStorage;
  } catch {
    return undefined;
  }
}

/** `editor.action` prefix of a link fragment to reveal as a heading (folio-dz3, ADR 0284); `EditorActions.RevealFragmentPrefix` on the host. */
const CLEAR_CHANGE_MARKS_ACTION = 'clearChangeMarks';
/** `editor.action` of View, Next change / Previous change: the same steps as F8 / Shift+F8 (ADR 0834); `EditorActions.NextChange` / `PreviousChange` on the host. */
const NEXT_CHANGE_ACTION = 'nextChange';
const PREVIOUS_CHANGE_ACTION = 'previousChange';
/** `editor.action` of follow mode: go to the first change mark (ADR 0835); `EditorActions.FirstChange` on the host. */
const FIRST_CHANGE_ACTION = 'firstChange';
const REVEAL_FRAGMENT_PREFIX = 'revealFragment:';

/** Reveals the heading a link fragment names, in the editor and the preview, like picking it in the outline. No match: nothing moves. */
async function revealLinkFragment(docId: string, fragment: string): Promise<void> {
  try {
    await revealFragment(docId, fragment, {
      textOf: (id) => {
        if (session.current?.docId !== id) return undefined;
        const snapshot = session.exportSnapshot(id);
        return outlineKindFor(snapshot.languageId) === 'markdown' ? snapshot.text : undefined;
      },
      isOpen: (id) => session.current?.docId === id,
      goTo: ({ line, column }) => {
        let shown = true; // false only when the preview is visible but has no rendering to scroll yet
        navigateToEntry({ depth: 1, level: 0, text: '', line, column }, 0, 'markdown', {
          mode: () => layout.mode,
          editor: editorPort,
          preview: {
            revealLine: (l) => {
              shown = preview.revealLine(l);
              return shown;
            },
          },
          revealHtmlPreview: () => undefined,
        });
        return shown;
      },
      afterNextRender: (fn) => {
        renderWaiters.push(fn);
      },
    });
  } catch (e) {
    console.error('[link] revealing a fragment failed', e);
  }
}

async function boot(): Promise<void> {
  await document.fonts.ready;
  // A doc.open that arrived meanwhile owns the render state now.
  if (session.seq === BOOT_SEQ) renderState.editor('complete', BOOT_SEQ);
}

async function connectHost(): Promise<void> {
  if (client === undefined) return;
  try {
    await startPageHost(client, session, {
      regions: {
        answer: ({ docId }) => {
          if (session.current?.docId !== docId) throw new BridgeRequestError({ code: 'not_found', message: `The document ${docId} is not open in this page.` });
          return regionsAnswer(regionTargets, document.activeElement);
        },
        focus: ({ docId, region }) => {
          if (session.current?.docId === docId) focusRegion(regionTargets, region);
        },
      },
      diff: {
        open: (payload) => diffView.open(payload),
        close: (payload) => {
          if (session.current?.docId === payload.docId) diffView.close('host');
        },
      },
      history: {
        openDiff: (payload) => historyView.openDiff(payload),
        openVersion: (payload) => historyView.openVersion(payload),
        close: (payload) => {
          if (session.current?.docId === payload.docId) historyView.close('host');
        },
      },
      exportHtml: ({ docId, theme }) => {
        const snapshot = session.exportSnapshot(docId);
        return exporter.export({ docId, ...snapshot, policy: preview.contentPolicy(docId), theme });
      },
      richSelection: ({ docId, pictures, offscreen }) => (pictures === true ? richCopy.selectionWithPictures(docId, offscreen === true) : richCopy.selection(docId)),
      captureDone: ({ docId }) => {
        richCopy.captureDone(docId);
      },
      edit: (payload) => editCommands.run(payload),
      commentPassage,
      renderReport: ({ docId }) => {
        if (session.current?.docId !== docId) throw new BridgeRequestError({ code: 'not_found', message: `The document ${docId} is not open in this page.` });
        return preview.report(docId);
      },
      onShortcuts: (shortcuts) => {
        keyboard.setShortcuts(shortcuts);
      },
      onEditorAction: ({ docId, action }) => {
        if (session.current?.docId !== docId) return;
        const find = parseFindAction(action);
        if (find !== undefined) findRouter.run(find);
        else if (action === 'formatTable') markdownHelpers.formatTable();
        else if (action === CLEAR_CHANGE_MARKS_ACTION) session.clearChangeMarks();
        else if (action === NEXT_CHANGE_ACTION) stepChangeMark(1);
        else if (action === PREVIOUS_CHANGE_ACTION) stepChangeMark(-1);
        else if (action === FIRST_CHANGE_ACTION) goToFirstChangeMark(docId);
        else if (action.startsWith(REVEAL_FRAGMENT_PREFIX)) void revealLinkFragment(docId, action.slice(REVEAL_FRAGMENT_PREFIX.length));
      },
      onToggleOutline: ({ docId, open }) => {
        outline.toggleFromHost(docId, open);
      },
      onSettings: (settings) => {
        preview.setThresholdBytes(settings.previewThresholdBytes);
        historyView.setThresholdBytes(settings.previewThresholdBytes);
        applyInterfaceScale(root, settings.interfaceScale);
      },
      onContentPolicy: (docId, policy) => {
        preview.setContentPolicy(docId, policy);
      },
      onIssues: (issues) => {
        preview.setIssues(issues);
      },
      onImage: (file) => {
        preview.setImage(file);
      },
      onDataChanged: (docId, urls) => {
        preview.dataFilesChanged(docId, urls);
      },
      onCustomCss: (css) => {
        userCss.set(css);
        preview.refreshThemedBlocks(); // its --folio-md-* values may differ (ADR 0293)
      },
    });
  } catch (e) {
    console.error('[bridge] handshake failed', e);
    const problem = classifyHandshakeFailure(e, PROTOCOL.protocolVersion);
    if (problem !== undefined) showBridgeProblem(document, container, problem);
    return;
  }

  window.addEventListener('error', (e) => {
    const report = windowErrorReport(e);
    if (report !== undefined) emit('error.report', report);
  });
  window.addEventListener('unhandledrejection', (e) => {
    const reason: unknown = e.reason;
    emit('error.report', { message: reason instanceof Error ? reason.message : String(reason), source: 'unhandledRejection' });
  });
}

void boot();
void connectHost();
