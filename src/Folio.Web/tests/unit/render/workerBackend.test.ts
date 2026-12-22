// The page side of the render worker (folio-927.6, ADR 0862) with a stub worker that answers when the test says so: the time
// limit, the new worker after it, late answers, abandoned renders. Fake timers: no test really waits.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { RenderMessage } from '../../../src/render/renderParts';
import type { RenderRequest, RenderResponse } from '../../../src/render/renderer';

class StubWorker extends EventTarget {
  static all: StubWorker[] = [];
  readonly requests: RenderRequest[] = [];
  terminated = false;

  constructor() {
    super();
    StubWorker.all.push(this);
  }

  postMessage(request: RenderRequest): void {
    this.requests.push(request);
  }

  terminate(): void {
    this.terminated = true;
  }

  send(message: RenderMessage): void {
    this.dispatchEvent(new MessageEvent('message', { data: message }));
  }

  answer(id: number, lineCount = 1): void {
    this.send({ part: 'end', response: response(id, lineCount) });
  }

  crash(): void {
    this.dispatchEvent(Object.assign(new Event('error', { cancelable: true }), { message: 'out of memory' }));
  }
}

vi.mock('../../../src/render/renderWorker?worker', () => ({ default: StubWorker }));

const { createWorkerBackend } = await import('../../../src/render/workerBackend');
const { ABANDONED_LIMIT_MS, RENDER_LIMIT_BASE_MS, renderLimitMs, RenderTimeoutError, RETRY_PAUSE_MAX_MS, retryPauseMs } = await import('../../../src/render/renderLimit');

function response(id: number, lineCount = 1): RenderResponse {
  return { id, blocks: [], lineCount, parseMs: 0, hastMs: 0, blocksMs: 0, remoteBlocked: 0 };
}

const request = (id: number, text = ''): RenderRequest => ({ id, text, baseId: null });
const worker = (i: number): StubWorker => {
  const w = StubWorker.all[i];
  if (w === undefined) throw new Error(`no worker ${String(i)}`);
  return w;
};

/** What became of `promise`, readable without awaiting it. */
function track(promise: Promise<RenderResponse>): { value?: RenderResponse; error?: Error } {
  const state: { value?: RenderResponse; error?: Error } = {};
  promise.then(
    (v) => (state.value = v),
    (e: unknown) => (state.error = e as Error),
  );
  return state;
}

beforeEach(() => {
  StubWorker.all = [];
  vi.useFakeTimers();
});

afterEach(() => {
  vi.useRealTimers();
});

describe('createWorkerBackend', () => {
  it('starts one worker for the first render and keeps it; no timer is left after an answer', async () => {
    const backend = createWorkerBackend();
    expect(StubWorker.all).toHaveLength(0);
    const first = backend.render(request(1));
    worker(0).answer(1, 7);
    expect((await first).lineCount).toBe(7);
    expect(vi.getTimerCount()).toBe(0);
    const second = backend.render(request(2));
    worker(0).answer(2);
    await second;
    expect(StubWorker.all).toHaveLength(1);
  });

  it('stops a render that never ends at its limit, and renders the next request in a new worker', async () => {
    const backend = createWorkerBackend();
    const hung = track(backend.render(request(1)));
    await vi.advanceTimersByTimeAsync(RENDER_LIMIT_BASE_MS - 1);
    expect(hung).toEqual({});
    expect(worker(0).terminated).toBe(false);
    await vi.advanceTimersByTimeAsync(1);
    expect(hung.error).toBeInstanceOf(RenderTimeoutError);
    expect(worker(0).terminated).toBe(true);
    expect(StubWorker.all).toHaveLength(1); // no new worker before there is something to render

    const next = track(backend.render(request(2)));
    expect(worker(1).requests.map((r) => r.id)).toEqual([2]);
    worker(1).answer(2);
    await vi.advanceTimersByTimeAsync(0);
    expect(next.value?.id).toBe(2);
    expect(vi.getTimerCount()).toBe(0);
  });

  it('ignores what a stopped worker still had under way, its parts and its errors', async () => {
    const backend = createWorkerBackend();
    track(backend.render(request(1)));
    worker(0).send({ part: 'blocks', id: 1, blocks: [{ key: 'old' }] as never });
    await vi.advanceTimersByTimeAsync(RENDER_LIMIT_BASE_MS);
    const next = track(backend.render(request(2)));
    worker(0).answer(1);
    worker(0).answer(2, 99); // not from the worker that renders 2
    worker(0).crash();
    await vi.advanceTimersByTimeAsync(0);
    expect(next).toEqual({});
    expect(worker(1).terminated).toBe(false);
    worker(1).answer(2, 3);
    await vi.advanceTimersByTimeAsync(0);
    expect(next.value).toEqual(response(2, 3));
  });

  it('gives a longer text more time, up to the maximum the caller set', async () => {
    const mib = 1024 * 1024;
    expect(renderLimitMs(0)).toBe(RENDER_LIMIT_BASE_MS);
    expect(renderLimitMs(5 * mib)).toBeGreaterThan(5 * renderLimitMs(0));
    const long = track(createWorkerBackend().render(request(1, 'x'.repeat(mib))));
    const capped = track(createWorkerBackend({ maxLimitMs: 40_000 }).render(request(1, 'x'.repeat(mib))));
    await vi.advanceTimersByTimeAsync(40_000);
    expect(long).toEqual({});
    expect(capped.error).toMatchObject({ name: 'RenderTimeoutError', limitMs: 40_000 });
    await vi.advanceTimersByTimeAsync(renderLimitMs(mib) - 40_000);
    expect(long.error).toMatchObject({ limitMs: renderLimitMs(mib) });
  });

  it('one late timer (the computer slept) does not use up the limit', async () => {
    const backend = createWorkerBackend();
    const job = track(backend.render(request(1)));
    // Waking up runs the timer that was due, once, however long the sleep was.
    vi.advanceTimersToNextTimer();
    await vi.advanceTimersByTimeAsync(0);
    expect(job).toEqual({});
    expect(vi.getTimerCount()).toBe(1);
    worker(0).answer(1);
    await vi.advanceTimersByTimeAsync(0);
    expect(job.value?.id).toBe(1);
  });

  it('a second request waits for the first and its limit starts when it is sent', async () => {
    const backend = createWorkerBackend();
    const first = track(backend.render(request(1)));
    const second = track(backend.render(request(2)));
    expect(worker(0).requests.map((r) => r.id)).toEqual([1]);
    await vi.advanceTimersByTimeAsync(RENDER_LIMIT_BASE_MS);
    expect(first.error).toBeInstanceOf(RenderTimeoutError);
    expect(worker(1).requests.map((r) => r.id)).toEqual([2]);
    await vi.advanceTimersByTimeAsync(RENDER_LIMIT_BASE_MS - 1);
    expect(second).toEqual({});
  });

  it('an abandoned render ends soon, so the request after it does not wait for the full limit', async () => {
    const backend = createWorkerBackend();
    const old = track(backend.render(request(1)));
    backend.abandon?.();
    const next = track(backend.render(request(2)));
    await vi.advanceTimersByTimeAsync(ABANDONED_LIMIT_MS - 1);
    expect(worker(0).terminated).toBe(false); // a normal render ends within this, and the worker is kept
    backend.abandon?.(); // yet another document: request 2 never ran, and the first gets no extra time
    const last = track(backend.render(request(3)));
    await vi.advanceTimersByTimeAsync(1);
    expect(worker(0).terminated).toBe(true);
    expect(old.error).toBeInstanceOf(Error);
    expect(next.error?.message).toContain('no longer needed');
    expect(worker(1).requests.map((r) => r.id)).toEqual([3]);
    worker(1).answer(3);
    await vi.advanceTimersByTimeAsync(0);
    expect(last.value?.id).toBe(3);
  });

  it('a crash fails the render it interrupted; the next one gets a new worker', async () => {
    const backend = createWorkerBackend();
    const first = track(backend.render(request(1)));
    worker(0).crash();
    await vi.advanceTimersByTimeAsync(0);
    expect(first.error?.message).toBe('Render worker failed: out of memory');
    expect(first.error).not.toBeInstanceOf(RenderTimeoutError);
    void backend.render(request(2)).catch(() => undefined);
    expect(worker(1).requests).toHaveLength(1);
  });

  it('dispose ends the worker, the timers and everything that waits', async () => {
    const backend = createWorkerBackend();
    const states = [track(backend.render(request(1))), track(backend.render(request(2)))];
    backend.dispose();
    states.push(track(backend.render(request(3))));
    await vi.advanceTimersByTimeAsync(0);
    for (const s of states) expect(s.error?.message).toBe('The preview was disposed.');
    expect(worker(0).terminated).toBe(true);
    expect(StubWorker.all).toHaveLength(1);
    expect(vi.getTimerCount()).toBe(0);
  });
});

describe('retryPauseMs', () => {
  it('no pause after the first stopped render, then a growing one with a maximum', () => {
    expect([1, 2, 3, 4].map((n) => retryPauseMs(n, 30_000))).toEqual([0, 30_000, 60_000, 120_000]);
    expect(retryPauseMs(60, 30_000)).toBe(RETRY_PAUSE_MAX_MS);
  });
});
