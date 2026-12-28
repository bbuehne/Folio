/**
 * The PDF view page (folio-7kw.4, ADR 0203): the compiled PDF of a LaTeX document, drawn by pdf.js. Built on its own
 * (vite.pdfview.config.ts) into dist/pdfview, served by the host on https://pdf.folio.invalid/ inside the user-content WebView2
 * environment, or on folio-pdf://pdf.folio.invalid/ in an isolated WKWebView (ADR 0894). It never loads the bridge, Monaco or the
 * Markdown renderers (ESLint keeps src/pdfview apart): its only link to the host is ./host, carrying the few messages of ./protocol.
 */
import * as pdfjsLib from 'pdfjs-dist';
import workerUrl from 'pdfjs-dist/build/pdf.worker.min.mjs?url';
import 'pdfjs-dist/web/pdf_viewer.css';
import './pdfview.css';
import { hostChannel, needsOwnWorker } from './host';
import { parseHostMessage, toWire, type PageMessage } from './protocol';
import { PdfView } from './viewer';

async function start(): Promise<void> {
  pdfjsLib.GlobalWorkerOptions.workerSrc = workerUrl;
  // pdf_viewer.mjs reads the library from globalThis.pdfjsLib when it is evaluated, so it is imported after this.
  (globalThis as { pdfjsLib?: unknown }).pdfjsLib = pdfjsLib;
  const components = await import('pdfjs-dist/web/pdf_viewer.mjs');

  const root = document.getElementById('folio-pdf');
  const host = hostChannel(globalThis);
  if (root === null || host === null) {
    // Not inside Folio's PDF view host: there is nobody to talk to and nothing to show.
    document.documentElement.dataset['folioRenderState'] = 'complete';
    return;
  }

  const post = (message: PageMessage): void => {
    host.post(toWire(message));
  };
  const view = new PdfView({
    lib: pdfjsLib,
    components,
    post,
    root,
    wasmUrl: new URL('pdfjs/wasm/', document.baseURI).href,
    newWorker: needsOwnWorker(document.baseURI) ? () => new Worker(workerUrl, { type: 'module' }) : null,
  });
  host.listen((data) => {
    const message = parseHostMessage(data);
    if (message !== null) view.handle(message);
  });
  post({ type: 'ready' });
}

void start();
