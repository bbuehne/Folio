/**
 * `ChartBackend` over the dedicated chart worker (folio-7aq.8; ADR 0300). Like the render worker
 * (`workerBackend.ts`) it is bundled by Vite through `?worker` (a same-origin script, allowed by the page
 * CSP `worker-src 'self'`), created on the first chart, so a document without charts never starts it, and
 * Vega itself loads as a chunk inside the worker on first use.
 *
 * Requests run one at a time. Each gets a time budget from the moment it is sent; when it runs out the
 * worker is terminated (the only way to stop a synchronous runaway: a huge `sequence`, a catastrophic
 * regular expression) and the request fails with a reader-facing message. The next request starts a
 * fresh worker. The block host's own 10 s timeout (`asyncBlockHost.ts`) is the outer net.
 */
import type { ChartBackend } from './vega';
import type { ChartLanguage, ChartRequest, ChartResponse, ChartTheme } from './vegaRender';
import ChartWorker from './vegaWorker?worker';

export const DEFAULT_RENDER_BUDGET_MS = 6000;

interface Job {
  readonly request: ChartRequest;
  readonly resolve: (svg: string) => void;
  readonly reject: (error: Error) => void;
}

export function createChartWorkerBackend(budgetMs: number = DEFAULT_RENDER_BUDGET_MS): ChartBackend {
  let worker: Worker | undefined;
  const queue: Job[] = [];
  let current: { job: Job; timer: ReturnType<typeof setTimeout> } | undefined;
  let nextId = 0;
  let disposed = false;

  const stopWorker = (): void => {
    worker?.terminate();
    worker = undefined;
  };

  const finish = (): void => {
    if (current !== undefined) clearTimeout(current.timer);
    current = undefined;
    pump();
  };

  const pump = (): void => {
    if (current !== undefined || disposed) return;
    const job = queue.shift();
    if (job === undefined) return;
    worker ??= start();
    const timer = setTimeout(() => {
      stopWorker();
      const failed = current?.job;
      current = undefined;
      failed?.reject(new Error(`The chart did not finish rendering within ${String(budgetMs / 1000)} s and was stopped.`));
      pump();
    }, budgetMs);
    current = { job, timer };
    worker.postMessage(job.request);
  };

  const start = (): Worker => {
    const w = new ChartWorker();
    w.addEventListener('message', (e: MessageEvent<ChartResponse>) => {
      const active = current;
      if (active?.job.request.id !== e.data.id) return; // a late answer of a request already given up on
      if (e.data.ok) active.job.resolve(e.data.svg);
      else active.job.reject(new Error(e.data.error));
      finish();
    });
    w.addEventListener('error', (e: ErrorEvent) => {
      e.preventDefault();
      stopWorker();
      const failed = current?.job;
      if (current !== undefined) clearTimeout(current.timer);
      current = undefined;
      failed?.reject(new Error(`The chart worker failed: ${e.message}`));
      pump();
    });
    return w;
  };

  return {
    render(request: { language: ChartLanguage; source: string; theme: ChartTheme }): Promise<string> {
      if (disposed) return Promise.reject(new Error('The preview was disposed.'));
      return new Promise((resolve, reject) => {
        queue.push({ request: { id: ++nextId, ...request }, resolve, reject });
        pump();
      });
    },
    dispose(): void {
      disposed = true;
      stopWorker();
      if (current !== undefined) clearTimeout(current.timer);
      const pending = [...(current === undefined ? [] : [current.job]), ...queue.splice(0)];
      current = undefined;
      for (const job of pending) job.reject(new Error('The preview was disposed.'));
    },
  };
}
