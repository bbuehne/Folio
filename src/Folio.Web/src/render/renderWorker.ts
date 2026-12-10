/**
 * Dedicated Web Worker for the live preview (ADR 0213): parse + toHast off the page's main thread so
 * Monaco keeps typing smoothly while a long document renders. Loaded through Vite's `?worker`
 * import (bundled same-origin, like Monaco's editor worker, ARCHITECTURE 7).
 *
 * Math and code are rendered here too (ADR 0260); KaTeX and grammars load on first use, so a render may
 * wait for a chunk. Requests are answered strictly in arrival order (the page has one in flight anyway).
 */
import { MarkdownRenderer, type RenderRequest } from './renderer';

const renderer = new MarkdownRenderer();
let queue: Promise<void> = Promise.resolve();

self.addEventListener('message', (e: MessageEvent<RenderRequest>) => {
  const request = e.data;
  queue = queue.then(async () => {
    self.postMessage(await renderer.renderAsync(request));
  });
});
