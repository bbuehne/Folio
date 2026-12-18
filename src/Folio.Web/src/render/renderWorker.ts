/**
 * Dedicated Web Worker for the live preview (ADR 0213): parse + toHast off the page's main thread so
 * Monaco keeps typing smoothly while a long document renders. Loaded through Vite's `?worker`
 * import (bundled same-origin, like Monaco's editor worker, ARCHITECTURE 7).
 *
 * Math and code are rendered here too (ADR 0260); KaTeX and grammars load on first use, so a render may
 * wait for a chunk. Requests are answered strictly in arrival order (the page has one in flight anyway).
 * A large answer is sent in parts (`renderParts.ts`, folio-3h5), so the page never deserializes it in one task.
 */
import { toMessages } from './renderParts';
import { MarkdownRenderer, type RenderRequest } from './renderer';

const renderer = new MarkdownRenderer();
let queue: Promise<void> = Promise.resolve();

self.addEventListener('message', (e: MessageEvent<RenderRequest>) => {
  const request = e.data;
  queue = queue.then(async () => {
    for (const message of toMessages(await renderer.renderAsync(request))) self.postMessage(message);
  });
});
