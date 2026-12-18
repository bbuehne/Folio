/**
 * `RenderBackend` over the dedicated render worker (ADR 0213). The worker is created on the first
 * render, so a tab that never shows the preview never starts one. Bundled by Vite through `?worker`
 * (a same-origin script under the app host, allowed by the page CSP `worker-src 'self'`). A large answer arrives in
 * parts, one task each, and is put together here (`renderParts.ts`, folio-3h5).
 */
import type { RenderBackend } from './preview';
import { type RenderMessage, ResponseAssembler } from './renderParts';
import type { RenderRequest, RenderResponse } from './renderer';
import RenderWorker from './renderWorker?worker';

interface Waiter {
  resolve: (response: RenderResponse) => void;
  reject: (error: Error) => void;
}

export function createWorkerBackend(): RenderBackend {
  let worker: Worker | undefined;
  const waiting = new Map<number, Waiter>();
  const assembler = new ResponseAssembler();

  const failAll = (error: Error): void => {
    const all = [...waiting.values()];
    waiting.clear();
    assembler.clear();
    for (const w of all) w.reject(error);
  };

  const start = (): Worker => {
    const w = new RenderWorker();
    w.addEventListener('message', (e: MessageEvent<RenderMessage>) => {
      const response = assembler.add(e.data);
      if (response === undefined) return; // more parts follow
      const waiter = waiting.get(response.id);
      waiting.delete(response.id);
      waiter?.resolve(response);
    });
    w.addEventListener('error', (e: ErrorEvent) => {
      // An uncaught error inside the worker: fail what is waiting; the next render starts a new worker.
      e.preventDefault();
      worker?.terminate();
      worker = undefined;
      failAll(new Error(`Render worker failed: ${e.message}`));
    });
    return w;
  };

  return {
    render(request: RenderRequest): Promise<RenderResponse> {
      worker ??= start();
      const target = worker;
      return new Promise((resolve, reject) => {
        waiting.set(request.id, { resolve, reject });
        target.postMessage(request);
      });
    },
    dispose(): void {
      worker?.terminate();
      worker = undefined;
      failAll(new Error('The preview was disposed.'));
    },
  };
}
