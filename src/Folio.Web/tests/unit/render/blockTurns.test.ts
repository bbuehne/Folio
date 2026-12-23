// @vitest-environment jsdom
// Whose time a block's limit counts (folio-927.8, ADR 0864): the block's own work, not its wait behind other blocks. The block
// host, the Mermaid queue and the chart worker's queue, with fake timers, a fake Mermaid and a stub worker.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { RenderCompletedPayload } from '../../../src/bridge/protocol';
import { AsyncBlockHost, BLOCK_STATE_ATTRIBUTE, type BlockRunResult, type PageBlockRenderer } from '../../../src/render/asyncBlockHost';
import { type BlockClock, SharedTurn } from '../../../src/render/blockTurn';
import type { DataReader } from '../../../src/render/chartData';
import { type MermaidApi, MermaidBlocks } from '../../../src/render/mermaid';
import { LivePreview } from '../../../src/render/preview';
import { MarkdownRenderer } from '../../../src/render/renderer';
import { VegaBlocks } from '../../../src/render/vega';
import type { ChartDataReply, ChartLoadRequest, ChartRequest, ChartResponse } from '../../../src/render/vegaRender';

class StubWorker extends EventTarget {
  static all: StubWorker[] = [];
  readonly posted: (ChartRequest | ChartDataReply)[] = [];
  terminated = false;

  constructor() {
    super();
    StubWorker.all.push(this);
  }

  postMessage(message: ChartRequest | ChartDataReply): void {
    this.posted.push(message);
  }

  terminate(): void {
    this.terminated = true;
  }

  send(message: ChartResponse | ChartLoadRequest): void {
    this.dispatchEvent(new MessageEvent('message', { data: message }));
  }

  /** The specs it was asked to draw. */
  get sources(): string[] {
    return this.posted.flatMap((m) => ('source' in m ? [m.source] : []));
  }

  /** Answers the request it was sent last. */
  answer(): void {
    const request = this.posted.filter((m): m is ChartRequest => 'source' in m).at(-1);
    if (request === undefined) throw new Error('nothing was asked');
    this.send({ id: request.id, ok: true, ms: 1, svg: '<svg xmlns="http://www.w3.org/2000/svg" width="10" height="10"><rect width="1" height="1"/></svg>' });
  }
}

vi.mock('../../../src/render/vegaWorker?worker', () => ({ default: StubWorker }));
const { createChartWorkerBackend } = await import('../../../src/render/vegaBackend');

const worker = (i: number): StubWorker => {
  const w = StubWorker.all[i];
  if (w === undefined) throw new Error(`no worker ${String(i)}`);
  return w;
};

const advance = (ms: number): Promise<unknown> => vi.advanceTimersByTimeAsync(ms);
const state = (el: Element | null | undefined): string | null | undefined => el?.getAttribute(BLOCK_STATE_ATTRIBUTE);

function block(kind: 'mermaid' | 'vega' | 'queue', source: string): HTMLElement {
  const el = document.createElement('div');
  el.setAttribute('data-folio-block', kind);
  const pre = document.createElement('pre');
  pre.className = `folio-${kind}-source`;
  const code = document.createElement('code');
  code.textContent = source;
  pre.append(code);
  el.append(pre);
  return el;
}

function page(kind: 'mermaid' | 'vega' | 'queue', ...sources: string[]): HTMLElement {
  const root = document.createElement('div');
  root.append(...sources.map((s) => block(kind, s)));
  document.body.append(root);
  return root;
}

/** The outcome of a run, readable without awaiting it. */
function track(run: BlockRunResult | Promise<BlockRunResult>): { result?: BlockRunResult } {
  const seen: { result?: BlockRunResult } = {};
  void Promise.resolve(run).then((r) => (seen.result = r));
  return seen;
}

/** Mermaid as it is: one render after the other. A text says how long it takes: `<ms>`, or `hang`. */
function fakeMermaid(): MermaidApi & { drawn: string[]; free: () => void } {
  let queue: Promise<unknown> = Promise.resolve();
  const fake = {
    drawn: [] as string[],
    /** Ends a render that hangs. */
    free: (): void => undefined,
    initialize: () => undefined,
    render: (id: string, text: string): Promise<{ svg: string }> => {
      const run = queue.then(async () => {
        fake.drawn.push(text);
        await new Promise<void>((r) => {
          if (text.includes('hang')) fake.free = r;
          else setTimeout(r, Number(/\d+/.exec(text)?.[0]));
        });
        return { svg: `<svg id="${id}" xmlns="http://www.w3.org/2000/svg"><g><text>${text}</text></g></svg>` };
      });
      queue = run;
      return run;
    },
  };
  return fake;
}

beforeEach(() => {
  StubWorker.all = [];
  vi.useFakeTimers();
});

afterEach(() => {
  vi.useRealTimers();
  document.body.replaceChildren();
});

describe('AsyncBlockHost: the limits of a block', () => {
  /** A renderer whose blocks wait until the test starts them; nothing ever finishes. */
  function manual(): { renderer: PageBlockRenderer; clocks: BlockClock[]; signals: AbortSignal[] } {
    const clocks: BlockClock[] = [];
    const signals: AbortSignal[] = [];
    const renderer: PageBlockRenderer = {
      kind: 'queue',
      mount: (_el, signal, clock) => {
        clocks.push(clock);
        signals.push(signal);
        clock.queued();
        return new Promise<void>(() => undefined);
      },
    };
    return { renderer, clocks, signals };
  }

  it('waiting does not count as work; the work limit starts with the block\'s turn, once', async () => {
    const { renderer, clocks, signals } = manual();
    const host = new AsyncBlockHost({ renderers: [renderer], timeoutMs: 1000, waitMs: 60_000 });
    const root = page('queue', 'a');
    const run = track(host.run(root));
    await advance(30_000);
    expect(state(root.firstElementChild)).toBe('pending');
    clocks[0]?.started();
    await advance(600);
    clocks[0]?.started(); // no second helping
    clocks[0]?.queued();
    await advance(399);
    expect(signals[0]?.aborted).toBe(false);
    await advance(1);
    expect(run.result).toEqual({ blocks: 1, errors: 1 });
    expect(root.textContent).toContain('did not finish rendering within 1 s');
    expect(signals[0]?.aborted).toBe(true); // the renderer can free the block's place
    expect(vi.getTimerCount()).toBe(0);
  });

  it('a block whose turn never comes ends too, with its own message', async () => {
    const { renderer, signals } = manual();
    const host = new AsyncBlockHost({ renderers: [renderer], timeoutMs: 1000, waitMs: 60_000 });
    const root = page('queue', 'a');
    const run = track(host.run(root));
    await advance(59_999);
    expect(run.result).toBeUndefined();
    await advance(1);
    expect(run.result).toEqual({ blocks: 1, errors: 1 });
    expect(root.textContent).toContain('the blocks before it took too long');
    expect(signals[0]?.aborted).toBe(true);
    expect(host.pending).toBe(0);
  });

  it('a block that left the document is cancelled by the next run, and reset cancels the rest', async () => {
    const { renderer, signals } = manual();
    const host = new AsyncBlockHost({ renderers: [renderer] });
    const root = page('queue', 'a', 'b');
    const first = track(host.run(root));
    root.firstElementChild?.remove();
    const second = track(host.run(root));
    expect(signals.map((s) => s.aborted)).toEqual([true, false]);
    expect(host.pending).toBe(1);
    let settled = false;
    void host.whenSettled().then(() => (settled = true));
    host.reset();
    await advance(0);
    expect(signals.map((s) => s.aborted)).toEqual([true, true]);
    expect([first.result, second.result]).toEqual([{ blocks: 2, errors: 0 }, { blocks: 0, errors: 0 }]);
    expect(settled).toBe(true);
    expect(root.querySelector('.folio-block-error')).toBeNull();
    expect(vi.getTimerCount()).toBe(0);
  });

  it('a run waits for the blocks of earlier runs that are still pending, and counts their errors', async () => {
    const { renderer, clocks } = manual();
    const host = new AsyncBlockHost({ renderers: [renderer], timeoutMs: 1000 });
    const root = page('queue', 'a');
    void host.run(root);
    root.append(document.createElement('p')); // an edit elsewhere in the document
    const second = track(host.run(root));
    await advance(5000);
    expect(second.result).toBeUndefined();
    clocks[0]?.started();
    await advance(1000);
    expect(second.result).toEqual({ blocks: 0, errors: 1 });
  });
});

describe('SharedTurn', () => {
  const clock = (): BlockClock & { log: string[] } => {
    const log: string[] = [];
    return { log, queued: () => void log.push('queued'), started: () => void log.push('started') };
  };

  it('is wanted until the last block left, and tells every block when it waits and starts', () => {
    const turn = new SharedTurn();
    const [a, b] = [new AbortController(), new AbortController()];
    const [first, second] = [clock(), clock()];
    turn.join(a.signal, first);
    turn.queued();
    turn.join(b.signal, second);
    a.abort();
    expect(turn.signal.aborted).toBe(false);
    turn.started();
    turn.queued();
    expect([first.log, second.log]).toEqual([['queued'], ['queued', 'started']]);
    b.abort();
    expect(turn.signal.aborted).toBe(true);
  });

  it('keep: wanted even without a block', () => {
    const turn = new SharedTurn();
    const a = new AbortController();
    turn.keep();
    turn.join(a.signal, clock());
    a.abort();
    expect(turn.signal.aborted).toBe(false);
  });
});

describe('MermaidBlocks: the queue', () => {
  function setup(): { fake: ReturnType<typeof fakeMermaid>; blocks: MermaidBlocks; host: AsyncBlockHost } {
    const fake = fakeMermaid();
    const blocks = new MermaidBlocks({ load: () => Promise.resolve(fake) });
    return { fake, blocks, host: new AsyncBlockHost({ renderers: [blocks.renderer()] }) };
  }

  it('many diagrams that together need far longer than one limit are all drawn', async () => {
    const { host } = setup();
    const root = page('mermaid', ...Array.from({ length: 12 }, (_, i) => `flowchart 4000 d${String(i)}`));
    const run = track(host.run(root));
    await advance(47_999);
    expect(run.result).toBeUndefined();
    await advance(1);
    expect(run.result).toEqual({ blocks: 12, errors: 0 });
    expect(root.querySelectorAll('.folio-mermaid-diagram')).toHaveLength(12);
  });

  it('a diagram that takes too long ends as an error; the one behind it is drawn when Mermaid is free again', async () => {
    const { host, fake } = setup();
    const root = page('mermaid', 'flowchart hang', 'flowchart 100');
    const run = track(host.run(root));
    await advance(10_000);
    expect([...root.children].map(state)).toEqual(['error', 'pending']);
    fake.free();
    await advance(100);
    expect(run.result).toEqual({ blocks: 2, errors: 1 });
    expect([...root.children].map(state)).toEqual(['error', 'done']);
    expect(root.querySelectorAll('.folio-mermaid-diagram')).toHaveLength(1); // the late first one is not shown
    expect(document.querySelectorAll('.folio-mermaid-work')).toHaveLength(1);
  });

  it('when Mermaid never gets free, the rest is refused at once and nobody waits for hours; later it draws again', async () => {
    const { host, fake } = setup();
    const root = page('mermaid', 'flowchart hang', ...Array.from({ length: 40 }, (_, i) => `flowchart 100 d${String(i)}`));
    const run = track(host.run(root));
    await advance(20_000);
    expect(run.result).toEqual({ blocks: 41, errors: 41 });
    expect(root.lastElementChild?.textContent).toContain('diagrams before it are still being drawn');
    fake.free();
    await advance(1000);
    expect(await finished(host.run(page('mermaid', 'flowchart 100 d5')))).toEqual({ blocks: 1, errors: 0 }); // not a cached error
  });

  /** Awaits a run while time passes. */
  async function finished(run: BlockRunResult | Promise<BlockRunResult>): Promise<BlockRunResult | undefined> {
    const seen = track(run);
    await advance(1000);
    return seen.result;
  }

  it('diagrams of a document that was closed leave the queue; the next document does not wait for them', async () => {
    const { host, fake, blocks } = setup();
    void host.run(page('mermaid', 'flowchart 100 a', 'flowchart 9000 b', 'flowchart 9000 c'));
    await advance(50);
    host.reset();
    document.body.replaceChildren();
    const next = track(host.run(page('mermaid', 'flowchart 10 d')));
    await advance(60);
    expect(next.result).toEqual({ blocks: 1, errors: 0 });
    expect(fake.drawn).toEqual(['flowchart 100 a', 'flowchart 10 d']);
    expect(blocks.cacheSize).toBe(2); // the one that was being drawn is kept for the next time
  });

  it('a block rebuilt with the same source keeps its place, and one of two equal blocks may leave', async () => {
    const { host, fake } = setup();
    const root = page('mermaid', 'flowchart 100 a', 'flowchart 100 b', 'flowchart 100 b', 'flowchart 100 c');
    void host.run(root);
    root.children[1]?.remove();
    root.children[1]?.replaceWith(block('mermaid', 'flowchart 100 b'));
    const run = track(host.run(root));
    await advance(300);
    expect(run.result).toEqual({ blocks: 1, errors: 0 });
    expect(fake.drawn).toEqual(['flowchart 100 a', 'flowchart 100 b', 'flowchart 100 c']);
    expect([...root.children].map(state)).toEqual(['done', 'done', 'done']);
  });

  it('a diagram taken back and mounted again in the same moment is drawn', async () => {
    const { host } = setup();
    void host.run(page('mermaid', 'flowchart 100 a', 'flowchart 100 b'));
    host.reset();
    const again = track(host.run(page('mermaid', 'flowchart 100 b')));
    await advance(200);
    expect(again.result).toEqual({ blocks: 1, errors: 0 });
  });
});

describe('charts: the worker queue', () => {
  function setup(read?: (url: string) => Promise<string>): { root: HTMLElement; host: AsyncBlockHost } {
    const root = page('vega');
    const dataReader = read === undefined ? undefined : (): DataReader => ({ used: true, remoteBlocked: false, read, files: new Set(), policy: { remoteAllowed: false } });
    const blocks = new VegaBlocks({
      root,
      backend: createChartWorkerBackend(),
      readTheme: () => ({ scheme: 'light', fg: '', muted: '', border: '', font: '' }),
      ...(dataReader === undefined ? {} : { dataReader }),
    });
    return { root, host: new AsyncBlockHost({ renderers: [blocks.renderer()] }) };
  }

  it('many charts that together need far longer than one limit are all drawn', async () => {
    const { root, host } = setup();
    root.append(...Array.from({ length: 6 }, (_, i) => block('vega', `{"n":${String(i)}}`)));
    const run = track(host.run(root));
    for (let i = 0; i < 6; i++) {
      await advance(5000);
      worker(0).answer();
      await advance(0);
    }

    expect(run.result).toEqual({ blocks: 6, errors: 0 });
    expect(StubWorker.all).toHaveLength(1);
  });

  it('a chart that never ends is stopped at its budget, and the ones behind it get their turn', async () => {
    const { root, host } = setup();
    root.append(block('vega', '{"n":0}'), block('vega', '{"n":1}'), block('vega', '{"n":2}'));
    const run = track(host.run(root));
    await advance(12_000); // the first two take their whole budget of 6 s
    expect(StubWorker.all.map((w) => w.terminated)).toEqual([true, true, false]);
    worker(2).answer();
    await advance(0);
    expect(run.result).toEqual({ blocks: 3, errors: 2 });
    expect([...root.children].map(state)).toEqual(['error', 'error', 'done']);
  });

  it('charts of a closed document leave the queue; the one being computed keeps the worker', async () => {
    const { root, host } = setup();
    root.append(block('vega', '{"n":0}'), block('vega', '{"n":1}'));
    void host.run(root);
    host.reset();
    root.replaceChildren(block('vega', '{"n":2}'));
    const run = track(host.run(root));
    worker(0).answer();
    await advance(0);
    expect(worker(0).sources).toEqual(['{"n":0}', '{"n":2}']);
    worker(0).answer();
    await advance(0);
    expect(run.result).toEqual({ blocks: 1, errors: 0 });
  });

  it('a chart whose data never comes ends at the block limit and frees the worker for the next one', async () => {
    const { root, host } = setup(() => new Promise<string>(() => undefined));
    root.append(block('vega', '{"n":0}'), block('vega', '{"n":1}'));
    const run = track(host.run(root));
    const first = worker(0).posted[0] as ChartRequest;
    worker(0).send({ kind: 'load', id: first.id, loadId: 1, url: 'data.csv' });
    await advance(10_000);
    expect(state(root.firstElementChild)).toBe('error');
    expect(worker(0).terminated).toBe(true);
    worker(1).answer();
    await advance(0);
    expect(run.result).toEqual({ blocks: 2, errors: 1 });
  });

  it('a chart no longer wanted that asks for data is stopped then', () => {
    const { root, host } = setup(() => new Promise<string>(() => undefined));
    root.append(block('vega', '{"n":0}'));
    void host.run(root);
    host.reset();
    root.replaceChildren(block('vega', '{"n":1}'));
    void host.run(root);
    const first = worker(0).posted[0] as ChartRequest;
    worker(0).send({ kind: 'load', id: first.id, loadId: 1, url: 'data.csv' });
    expect(worker(0).terminated).toBe(true);
    expect(worker(1).sources).toEqual(['{"n":1}']);
  });
});

describe('LivePreview: the render-complete signal', () => {
  it('an edit while diagrams are still being drawn does not complete the page before they are', async () => {
    const renderer = new MarkdownRenderer();
    const root = document.createElement('div');
    document.body.append(root);
    const completed: RenderCompletedPayload[] = [];
    let pending = false;
    const preview = new LivePreview({
      root,
      backend: { render: (r) => Promise.resolve(renderer.render(r)), dispose: () => undefined },
      emit: (p) => completed.push(p),
      setPending: (p) => (pending = p),
      schedule: (fn) => {
        fn();
      },
      slicing: false,
      asyncBlocks: new AsyncBlockHost({ renderers: [new MermaidBlocks({ load: () => Promise.resolve(fakeMermaid()) }).renderer()] }),
    });
    const doc = (version: number, end: string): Parameters<LivePreview['open']>[0] => ({
      docId: 'd', seq: 1, version, languageId: 'markdown', getText: () => `\`\`\`mermaid\nflowchart 3000\n\`\`\`\n\n${end}\n`,
    });
    preview.setMode('rendered');
    preview.open(doc(1, 'one'));
    await advance(1000);
    preview.changed(doc(2, 'two'));
    await advance(1000);
    expect(root.textContent).toContain('two');
    expect([completed.length, pending]).toEqual([0, true]);
    await advance(1000);
    expect(completed).toEqual([expect.objectContaining({ version: 2, blockErrors: 0 })]);
    expect(pending).toBe(false);
    preview.dispose();
  });
});
