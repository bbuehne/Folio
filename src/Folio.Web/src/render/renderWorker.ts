/**
 * Dedicated Web Worker for the live preview (ADR 0213): parse + toHast off the page's main thread so
 * Monaco keeps typing smoothly while a long document renders. Loaded through Vite's `?worker`
 * import (bundled same-origin, like Monaco's editor worker, ARCHITECTURE 7).
 */
import { MarkdownRenderer, type RenderRequest } from './renderer';

const renderer = new MarkdownRenderer();

self.addEventListener('message', (e: MessageEvent<RenderRequest>) => {
  self.postMessage(renderer.render(e.data));
});
