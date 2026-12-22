/**
 * `RenderBackend` over the dedicated render worker (ADR 0213). The worker is created on the first
 * render, so a tab that never shows the preview never starts one. Bundled by Vite through `?worker`
 * (a same-origin script under the app host, allowed by the page CSP `worker-src 'self'`). A large answer arrives in
 * parts, one task each, and is put together here (`renderParts.ts`, folio-3h5).
 *
 * Requests go to the worker one at a time, each with a time limit (`renderLimit.ts`, folio-927.6, ADR 0862). At the limit the
 * worker is terminated (nothing else stops a synchronous computation) and the request fails with a `RenderTimeoutError`; the
 * next request starts a new worker. Whatever a stopped worker still had under way to the page is ignored.
 */
import type { RenderBackend } from './preview';
import { ABANDONED_LIMIT_MS, renderLimitMs, RenderTimeoutError } from './renderLimit';
import { type RenderMessage, ResponseAssembler } from './renderParts';
import type { RenderRequest, RenderResponse } from './renderer';
import RenderWorker from './renderWorker?worker';

interface Job {
  readonly request: RenderRequest;
  readonly limitMs: number;
  readonly resolve: (response: RenderResponse) => void;
  readonly reject: (error: Error) => void;
  abandoned: boolean;
}

/**
 * The limit is counted in this many timers, not one: when the computer slept, the timer that was running fires at once on
 * waking, and only its part of the limit is lost.
 */
const LIMIT_STEPS = 5;

export interface WorkerBackendOptions {
  /** The limit never exceeds this (the HTML export must answer before the host gives up). */
  readonly maxLimitMs?: number;
}

export function createWorkerBackend(options: WorkerBackendOptions = {}): RenderBackend {
  let worker: Worker | undefined;
  let disposed = false;
  const queue: Job[] = [];
  let current: Job | undefined;
  let timer: ReturnType<typeof setTimeout> | undefined;

  const stopWorker = (): void => {
    worker?.terminate();
    worker = undefined;
  };

  /** Ends the current job's turn; the next one is sent. */
  const finish = (): Job | undefined => {
    const job = current;
    current = undefined;
    clearTimeout(timer);
    timer = undefined;
    pump();
    return job;
  };

  const countDown = (job: Job, stepMs: number, steps: number): void => {
    timer = setTimeout(() => {
      if (steps > 1) {
        countDown(job, stepMs, steps - 1);
        return;
      }

      stopWorker();
      finish()?.reject(new RenderTimeoutError(job.limitMs));
    }, stepMs);
  };

  const pump = (): void => {
    if (current !== undefined || disposed) return;
    const job = queue.shift();
    if (job === undefined) return;
    current = job;
    worker ??= start();
    countDown(job, job.limitMs / LIMIT_STEPS, LIMIT_STEPS);
    worker.postMessage(job.request);
  };

  const start = (): Worker => {
    const w = new RenderWorker();
    const assembler = new ResponseAssembler();
    w.addEventListener('message', (e: MessageEvent<RenderMessage>) => {
      if (worker !== w) return; // sent before this worker was stopped
      const response = assembler.add(e.data);
      if (response === undefined || response.id !== current?.request.id) return; // more parts follow
      finish()?.resolve(response);
    });
    w.addEventListener('error', (e: ErrorEvent) => {
      // An uncaught error inside the worker: fail the render it was working on; the next one starts a new worker.
      e.preventDefault();
      if (worker !== w) return;
      stopWorker();
      finish()?.reject(new Error(`Render worker failed: ${e.message}`));
    });
    return w;
  };

  return {
    render(request: RenderRequest): Promise<RenderResponse> {
      if (disposed) return Promise.reject(new Error('The preview was disposed.'));
      const limitMs = Math.min(renderLimitMs(request.text.length), options.maxLimitMs ?? Number.POSITIVE_INFINITY);
      return new Promise((resolve, reject) => {
        queue.push({ request, limitMs, resolve, reject, abandoned: false });
        pump();
      });
    },
    abandon(): void {
      for (const job of queue.splice(0)) job.reject(new Error('The render is no longer needed.'));
      if (current === undefined || current.abandoned) return;
      current.abandoned = true;
      clearTimeout(timer);
      countDown(current, ABANDONED_LIMIT_MS, 1);
    },
    dispose(): void {
      disposed = true;
      stopWorker();
      clearTimeout(timer);
      const all = [...(current === undefined ? [] : [current]), ...queue.splice(0)];
      current = undefined;
      for (const job of all) job.reject(new Error('The preview was disposed.'));
    },
  };
}
