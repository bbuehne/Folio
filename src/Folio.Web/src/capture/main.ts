/**
 * The Copy as Rich Text capture surface (folio-5ct, ADR 0621 second amendment), loaded by the host in a WebView2 that lives in a
 * window off every monitor, under https://app.folio.invalid/capture.html. It draws the formulas, diagrams, charts and maps the
 * host sends with the editor page's own pipeline (render worker, sanitizer, KaTeX, Mermaid, Vega, maps) in the light theme,
 * always, and shows them one at a time for the host to capture. No bridge, no editor, no links, no remote content, no data
 * files (a chart that reads one fails here and keeps its source). Messages: protocol.ts.
 */
import '../views/views.css';
import '../render/preview.css';
import './capture.css';
import { AsyncBlockHost } from '../render/asyncBlockHost';
import { MapBlocks } from '../render/map';
import { MermaidBlocks } from '../render/mermaid';
import { mathFontsRenderer } from '../render/pageBlocks';
import { LivePreview, type PreviewDocument } from '../render/preview';
import { VegaBlocks } from '../render/vega';
import { createChartWorkerBackend } from '../render/vegaBackend';
import { createWorkerBackend } from '../render/workerBackend';
import { setRenderState } from '../renderState';
import { MARKER_SIZE } from './marker';
import { type CaptureReady, parseHostMessage } from './protocol';
import { CaptureStage } from './stage';

/** What this page needs of `window.chrome.webview` (present only inside WebView2). */
interface WebViewChannel {
  addEventListener(type: 'message', listener: (e: { readonly data: unknown }) => void): void;
  postMessage(message: unknown): void;
}

/** The longest one render may take before the stage measures what is there (the host gives a whole copy 10 s). */
const RENDER_TIMEOUT_MS = 15_000;
const root = document.documentElement;
root.dataset['folioTheme'] = 'light';
const app = document.getElementById('app');
if (app === null) throw new Error('capture.html has no #app element.');
setRenderState(root, 'pending', 0);

const marker = document.createElement('div');
marker.id = 'folio-capture-marker';
marker.style.width = `${String(MARKER_SIZE)}px`;
marker.style.height = `${String(MARKER_SIZE)}px`;
const pane = document.createElement('div');
pane.id = 'folio-preview';
pane.className = 'folio-pane folio-pane-preview folio-capture-pane';
pane.dataset['folioPreviewRoot'] = '';
// Room below the last block, so any block can be scrolled to the top of the viewport.
pane.style.paddingBottom = '100vh';
app.append(marker, pane);

const webview = (window as unknown as { chrome?: { webview?: WebViewChannel } }).chrome?.webview;
let docSeq = 0;
let waiting: { readonly seq: number; readonly resolve: () => void } | undefined;

const vegaBlocks = new VegaBlocks({ root: pane, backend: createChartWorkerBackend() }); // inline data only: no data reader
const asyncBlocks = new AsyncBlockHost({
  renderers: [mathFontsRenderer(), new MermaidBlocks().renderer(), vegaBlocks.renderer(), new MapBlocks().renderer()],
});
const preview = new LivePreview({
  root: pane,
  backend: createWorkerBackend(),
  asyncBlocks,
  emit: (payload) => {
    const done = waiting;
    if (done === undefined || payload.seq !== done.seq) return;
    waiting = undefined;
    setRenderState(root, 'complete', docSeq);
    done.resolve();
  },
  setPending: () => undefined,
  // No openLink and no requestRemote: nothing is clicked here, and remote content stays blocked.
});
preview.setMode('rendered');
preview.setThresholdBytes(Number.MAX_SAFE_INTEGER);

function render(markdown: string): Promise<void> {
  docSeq++;
  const seq = docSeq;
  setRenderState(root, 'pending', seq);
  const done = new Promise<void>((resolve) => {
    // A render that never completes (a failure the preview shows as a notice) must not hold the queue: its blocks are then
    // simply not drawn, and the host keeps their source.
    const timer = setTimeout(resolve, RENDER_TIMEOUT_MS);
    waiting = {
      seq,
      resolve: () => {
        clearTimeout(timer);
        resolve();
      },
    };
  });
  // A document of its own per render: the blocks of the one before leave the page at once, so they can never stand for blocks
  // of this one when it is not drawn in time, and a render still running for the one before is stopped (ADR 0862).
  const doc: PreviewDocument = { docId: `capture-${String(seq)}`, seq, version: 1, languageId: 'markdown', readOnly: true, getText: () => markdown };
  preview.open(doc);
  return done;
}

const stage = new CaptureStage({
  window,
  pane,
  marker,
  render,
  post: (message) => {
    webview?.postMessage(message);
  },
});

webview?.addEventListener('message', (e) => {
  const message = parseHostMessage(e.data);
  if (message !== undefined) void stage.handle(message);
});

const ready: CaptureReady = { type: 'ready' };
webview?.postMessage(ready);
