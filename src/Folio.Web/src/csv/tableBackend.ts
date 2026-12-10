/**
 * `TableBackend` over the table worker (ADR 0252). Created on the first render, so a tab that never shows a
 * CSV/TSV preview never starts one. Bundled by Vite through `?worker` (same origin, allowed by the page CSP
 * `worker-src 'self'`).
 */
import type { TableBackend, TableRequest, TableResponse } from './table';
import TableWorker from './tableWorker?worker';

interface Waiter {
  resolve: (response: TableResponse) => void;
  reject: (error: Error) => void;
}

export function createTableWorkerBackend(): TableBackend {
  let worker: Worker | undefined;
  const waiting = new Map<number, Waiter>();

  const failAll = (error: Error): void => {
    const all = [...waiting.values()];
    waiting.clear();
    for (const w of all) w.reject(error);
  };

  const start = (): Worker => {
    const w = new TableWorker();
    w.addEventListener('message', (e: MessageEvent<TableResponse>) => {
      const waiter = waiting.get(e.data.id);
      waiting.delete(e.data.id);
      waiter?.resolve(e.data);
    });
    w.addEventListener('error', (e: ErrorEvent) => {
      // An uncaught error inside the worker: fail what is waiting; the next render starts a new worker.
      e.preventDefault();
      worker?.terminate();
      worker = undefined;
      failAll(new Error(`Table worker failed: ${e.message}`));
    });
    return w;
  };

  return {
    render(request: TableRequest): Promise<TableResponse> {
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
