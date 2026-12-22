/**
 * `ChartBackend` over the dedicated chart worker (folio-7aq.8; ADR 0300). Like the render worker
 * (`workerBackend.ts`) it is bundled by Vite through `?worker` (a same-origin script, allowed by the page
 * CSP `worker-src 'self'`), created on the first chart, so a document without charts never starts it, and
 * Vega itself loads as a chunk inside the worker on first use.
 *
 * Requests run one at a time. Each gets a time budget from the moment it is sent; when it runs out the
 * worker is terminated (the only way to stop a synchronous runaway: a huge `sequence`, a catastrophic
 * regular expression) and the request fails with a reader-facing message. The next request starts a
 * fresh worker. The block host's own 10 s timeout (`asyncBlockHost.ts`) is the outer net; it starts when the request is
 * sent (`turn.started`), not while it waits here. A request nobody wants any more leaves the queue, and is stopped when it
 * only waits for data (ADR 0864).
 *
 * Data (folio-7aq.20, ADR 0310): the worker asks for a `data.url` with a `load` message; the request's
 * `DataReader` (page rules, then the host over the bridge) answers it. The budget is paused while the worker
 * waits for data, so it measures the worker's own computation; reading the data is bounded by the bridge
 * request and the block host's timeout.
 */
import type { QueueTurn } from './blockTurn';
import type { DataReader } from './chartData';
import type { ChartBackend } from './vega';
import type { ChartDataReply, ChartLanguage, ChartLoadRequest, ChartRequest, ChartResponse, ChartTheme } from './vegaRender';
import { LOAD_REFUSED } from './vegaRender';
import ChartWorker from './vegaWorker?worker';

export const DEFAULT_RENDER_BUDGET_MS = 6000;
const NOT_NEEDED = 'The chart is no longer needed.';

interface Job {
  readonly request: ChartRequest;
  readonly data: DataReader | undefined;
  readonly turn: QueueTurn | undefined;
  readonly resolve: (svg: string) => void;
  readonly reject: (error: Error) => void;
}

interface Running {
  readonly job: Job;
  timer: ReturnType<typeof setTimeout> | undefined;
  /** Budget left when the timer is paused; counted from `since` while it runs. */
  remaining: number;
  since: number;
  /** Data loads the worker is waiting for. */
  loads: number;
}

export function createChartWorkerBackend(budgetMs: number = DEFAULT_RENDER_BUDGET_MS): ChartBackend {
  let worker: Worker | undefined;
  const queue: Job[] = [];
  let current: Running | undefined;
  let nextId = 0;
  let disposed = false;

  const stopWorker = (): void => {
    worker?.terminate();
    worker = undefined;
  };

  const finish = (): void => {
    if (current?.timer !== undefined) clearTimeout(current.timer);
    current = undefined;
    pump();
  };

  const onTimeout = (): void => {
    stopWorker();
    const failed = current?.job;
    current = undefined;
    failed?.reject(new Error(`The chart did not finish rendering within ${String(budgetMs / 1000)} s and was stopped.`));
    pump();
  };

  /** Ends the running request, which nobody wants any more and which would wait for its data. */
  const abandon = (): void => {
    stopWorker();
    const { job, timer } = current as Running;
    clearTimeout(timer);
    current = undefined;
    job.reject(new Error(NOT_NEEDED));
    pump();
  };

  const startTimer = (running: Running): void => {
    running.since = performance.now();
    running.timer = setTimeout(onTimeout, running.remaining);
  };

  const pump = (): void => {
    if (current !== undefined || disposed) return;
    const job = queue.shift();
    if (job === undefined) return;
    worker ??= start();
    const running: Running = { job, timer: undefined, remaining: budgetMs, since: 0, loads: 0 };
    current = running;
    job.turn?.started();
    startTimer(running);
    worker.postMessage(job.request);
  };

  /** The worker asks for data: pause the budget, ask the job's reader, answer, resume. */
  const load = (w: Worker, message: ChartLoadRequest): void => {
    const running = current;
    if (running?.job.request.id !== message.id) return;
    if (running.job.turn?.signal.aborted === true) {
      abandon();
      return;
    }

    if (running.loads++ === 0 && running.timer !== undefined) {
      clearTimeout(running.timer);
      running.timer = undefined;
      running.remaining = Math.max(0, running.remaining - (performance.now() - running.since));
    }

    const reader = running.job.data;
    const answer = reader === undefined ? Promise.reject(new Error(LOAD_REFUSED)) : reader.read(message.url);
    const reply = (r: ChartDataReply): void => {
      if (current !== running || worker !== w) return; // given up on meanwhile
      w.postMessage(r);
      if (--running.loads === 0) startTimer(running);
    };
    answer.then(
      (text) => {
        reply({ kind: 'data', id: message.id, loadId: message.loadId, ok: true, text });
      },
      (e: unknown) => {
        reply({ kind: 'data', id: message.id, loadId: message.loadId, ok: false, error: e instanceof Error ? e.message : String(e) });
      },
    );
  };

  const start = (): Worker => {
    const w = new ChartWorker();
    w.addEventListener('message', (e: MessageEvent<ChartResponse | ChartLoadRequest>) => {
      const message = e.data;
      if ('kind' in message) {
        load(w, message);
        return;
      }

      const active = current;
      if (active?.job.request.id !== message.id) return; // a late answer of a request already given up on
      if (message.ok) active.job.resolve(message.svg);
      else active.job.reject(new Error(message.error));
      finish();
    });
    w.addEventListener('error', (e: ErrorEvent) => {
      e.preventDefault();
      stopWorker();
      const failed = current?.job;
      if (current?.timer !== undefined) clearTimeout(current.timer);
      current = undefined;
      failed?.reject(new Error(`The chart worker failed: ${e.message}`));
      pump();
    });
    return w;
  };

  return {
    render(request: { language: ChartLanguage; source: string; theme: ChartTheme; data?: DataReader }, turn?: QueueTurn): Promise<string> {
      if (disposed) return Promise.reject(new Error('The preview was disposed.'));
      const { data, ...rest } = request;
      return new Promise((resolve, reject) => {
        const job: Job = { request: { id: ++nextId, ...rest, canLoad: data !== undefined }, data, turn, resolve, reject };
        queue.push(job);
        turn?.queued();
        turn?.signal.addEventListener(
          'abort',
          () => {
            const at = queue.indexOf(job);
            if (at >= 0) {
              queue.splice(at, 1);
              reject(new Error(NOT_NEEDED));
            } else if (current?.job === job && current.loads > 0) {
              abandon();
            } // else it computes: it ends within its budget, and the worker is kept
          },
          { once: true },
        );
        pump();
      });
    },
    dispose(): void {
      disposed = true;
      stopWorker();
      if (current?.timer !== undefined) clearTimeout(current.timer);
      const pending = [...(current === undefined ? [] : [current.job]), ...queue.splice(0)];
      current = undefined;
      for (const job of pending) job.reject(new Error('The preview was disposed.'));
    },
  };
}
