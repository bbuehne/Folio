/**
 * The Explorer preview pane page (folio-4x5.4, ADR 0736), loaded by Folio.PreviewHandler.exe in its own WebView2 under
 * https://app.folio.invalid/explorer-preview.html. It is the editor page's live preview alone, read-only: the same render
 * worker, sanitizer (ADR 0230), themes and async blocks (math, code, Mermaid, charts with inline data, maps), with no
 * bridge, no editor, no links that open anything and no remote content. The handler posts one `show` message per document
 * (protocol.ts); the page answers `rendered` once that seq is drawn, and marks the render state on <html> like the editor
 * page (ARCHITECTURE 10.1) so tests can wait for it.
 */
import '../views/views.css';
import '../render/preview.css';
import '../csv/csv.css';
import './explorerPreview.css';
import { AsyncBlockHost } from '../render/asyncBlockHost';
import { MapBlocks } from '../render/map';
import { MermaidBlocks } from '../render/mermaid';
import { CodeTools, mathFontsRenderer } from '../render/pageBlocks';
import { LivePreview, type PreviewDocument } from '../render/preview';
import { VegaBlocks } from '../render/vega';
import { createChartWorkerBackend } from '../render/vegaBackend';
import { createWorkerBackend } from '../render/workerBackend';
import { setRenderState } from '../renderState';
import { type ExplorerPreviewRendered, type ExplorerPreviewShow, parseShow } from './protocol';

/** What this page needs of `window.chrome.webview` (present only inside WebView2). */
interface WebViewChannel {
  addEventListener(type: 'message', listener: (e: { readonly data: unknown }) => void): void;
  postMessage(message: unknown): void;
}

const DOC_ID = 'explorer';
const root = document.documentElement;
const app = document.getElementById('app');
if (app === null) throw new Error('explorer-preview.html has no #app element.');
setRenderState(root, 'pending', 0);

const pane = document.createElement('div');
pane.id = 'folio-preview';
pane.className = 'folio-pane folio-pane-preview';
pane.dataset['folioPreviewRoot'] = '';
app.append(pane);

const notice = document.createElement('div');
notice.className = 'folio-explorer-notice';
notice.setAttribute('role', 'status');
notice.hidden = true;
app.prepend(notice);

const webview = (window as unknown as { chrome?: { webview?: WebViewChannel } }).chrome?.webview;
let current: ExplorerPreviewShow | undefined;
let docSeq = 0;

function rendered(seq: number, blockErrors: number): void {
  if (current?.seq !== seq) return; // a newer document replaced it
  setRenderState(root, 'complete', seq);
  const message: ExplorerPreviewRendered = { type: 'rendered', seq, blockErrors };
  webview?.postMessage(message);
}

const codeTools = new CodeTools({ root: pane, clipboard: navigator.clipboard, storage: undefined });
const vegaBlocks = new VegaBlocks({ root: pane, backend: createChartWorkerBackend() }); // inline data only: no data reader
const asyncBlocks = new AsyncBlockHost({
  renderers: [mathFontsRenderer(), codeTools.renderer(), new MermaidBlocks().renderer(), vegaBlocks.renderer(), new MapBlocks().renderer()],
});
const preview = new LivePreview({
  root: pane,
  backend: createWorkerBackend(),
  asyncBlocks,
  emit: (payload) => {
    if (current?.text !== undefined) rendered(current.seq, payload.blockErrors);
  },
  setPending: (pending) => {
    if (pending && current !== undefined) setRenderState(root, 'pending', current.seq);
  },
  // No openLink and no requestRemote: a click on a link does nothing (the handler also refuses every navigation), and
  // remote images stay blocked (the bar is hidden by explorerPreview.css).
});
preview.setMode('rendered');

function show(message: ExplorerPreviewShow): void {
  current = message;
  setRenderState(root, 'pending', message.seq);
  root.dataset['folioTheme'] = message.theme;
  if (message.text === undefined) {
    preview.closed();
    pane.hidden = true;
    notice.textContent = message.notice ?? '';
    notice.hidden = false;
    rendered(message.seq, 0);
    return;
  }

  notice.hidden = true;
  pane.hidden = false;
  docSeq++;
  const text = message.text;
  const doc: PreviewDocument = { docId: DOC_ID, seq: docSeq, version: 1, languageId: 'markdown', readOnly: true, getText: () => text };
  preview.setContentPolicy(DOC_ID, { remoteAllowed: false, ...(message.resourceBase === undefined ? {} : { resourceBase: message.resourceBase }) });
  // Every file has the same document id here, so what the last one needed (a stopped render, ADR 0862) must not count for it.
  preview.closed();
  // The handler applies its own size limit before reading; the page renders whatever it was given.
  preview.setThresholdBytes(Number.MAX_SAFE_INTEGER);
  preview.open(doc);
}

webview?.addEventListener('message', (e) => {
  const message = parseShow(e.data);
  if (message !== undefined) show(message);
});
