import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { RenderCompletedPayload } from '../../../src/bridge/protocol';
import { DEBOUNCE_MS, DEFAULT_PREVIEW_THRESHOLD_BYTES, exceedsUtf8Bytes, LivePreview, type PreviewDocument, type RenderBackend } from '../../../src/render/preview';
import { MarkdownRenderer, type RenderRequest, type RenderResponse } from '../../../src/render/renderer';
import { PageRenderTracker } from '../../../src/renderState';

/** The real renderer behind promises the test resolves (or rejects) when it wants. */
class ManualBackend implements RenderBackend {
  readonly renderer = new MarkdownRenderer();
  readonly requests: RenderRequest[] = [];
  readonly #waiting: { request: RenderRequest; resolve: (r: RenderResponse) => void; reject: (e: Error) => void }[] = [];
  disposed = false;

  render(request: RenderRequest): Promise<RenderResponse> {
    this.requests.push(request);
    return new Promise((resolve, reject) => this.#waiting.push({ request, resolve, reject }));
  }

  get inFlight(): number {
    return this.#waiting.length;
  }

  /** Answers the oldest request. */
  async answer(): Promise<void> {
    const next = this.#waiting.shift();
    if (next === undefined) throw new Error('nothing in flight');
    next.resolve(this.renderer.render(next.request));
    await Promise.resolve();
    await Promise.resolve();
  }

  async fail(message: string): Promise<void> {
    const next = this.#waiting.shift();
    if (next === undefined) throw new Error('nothing in flight');
    next.reject(new Error(message));
    await Promise.resolve();
    await Promise.resolve();
  }

  dispose(): void {
    this.disposed = true;
  }
}

interface Setup {
  root: HTMLElement;
  backend: ManualBackend;
  preview: LivePreview;
  completed: RenderCompletedPayload[];
  pending: boolean[];
  storage: Map<string, string>;
}

function setup(): Setup {
  document.body.replaceChildren();
  const root = document.createElement('div');
  document.body.append(root);
  const backend = new ManualBackend();
  const completed: RenderCompletedPayload[] = [];
  const pending: boolean[] = [];
  const storage = new Map<string, string>();
  const preview = new LivePreview({
    root,
    backend,
    emit: (p) => completed.push(p),
    setPending: (p) => pending.push(p),
    storage: { getItem: (k) => storage.get(k) ?? null, setItem: (k, v) => storage.set(k, v) },
    schedule: (fn) => {
      fn();
    },
  });
  return { root, backend, preview, completed, pending, storage };
}

function doc(text: string, version = 1, seq = 1, docId = 'd1', languageId = 'markdown'): PreviewDocument {
  return { docId, seq, version, languageId, getText: () => text };
}

const content = (root: HTMLElement): HTMLElement => root.querySelector('.folio-markdown') as HTMLElement;
const notice = (root: HTMLElement): HTMLElement => root.querySelector('.folio-preview-notice') as HTMLElement;

beforeEach(() => {
  vi.useFakeTimers();
});

afterEach(() => {
  vi.useRealTimers();
});

describe('LivePreview', () => {
  it('renders nothing in raw mode and is never pending there', async () => {
    const { backend, preview, pending } = setup();
    preview.open(doc('# hi\n'));
    await vi.runAllTimersAsync();
    expect(backend.requests).toHaveLength(0);
    expect(pending).toEqual([]);
  });

  it('renders when shown, reports render.completed for the seq and version, and stops being pending', async () => {
    const { root, backend, preview, completed, pending } = setup();
    preview.open(doc('# Title\n\ntext\n', 4, 2));
    preview.setMode('rendered');
    expect(pending).toEqual([true]);
    await vi.runAllTimersAsync();
    expect(backend.requests).toEqual([{ id: 1, text: '# Title\n\ntext\n', baseId: null }]);
    await backend.answer();
    expect(content(root).querySelector('h1')?.textContent).toBe('Title');
    expect(completed).toEqual([expect.objectContaining({ docId: 'd1', seq: 2, version: 4, blockErrors: 0 })]);
    expect(pending).toEqual([true, false]);
    expect(root.dataset['folioPreviewVersion']).toBe('4');
  });

  it('coalesces edits: one render in flight, completed only for the newest version', async () => {
    const { root, backend, preview, completed } = setup();
    preview.setMode('split');
    preview.open(doc('a\n', 1));
    await vi.runAllTimersAsync();
    await backend.answer();
    expect(completed.map((c) => c.version)).toEqual([1]);

    preview.changed(doc('ab\n', 2));
    expect(backend.requests).toHaveLength(1); // not synchronously: after the current task
    await vi.advanceTimersByTimeAsync(DEBOUNCE_MS);
    expect(backend.requests).toHaveLength(2);
    expect(backend.requests[1]?.baseId).toBe(1);

    // Two more edits while version 2 renders: no second request until it returns.
    preview.changed(doc('abc\n', 3));
    preview.changed(doc('abcd\n', 4));
    await vi.runAllTimersAsync();
    expect(backend.inFlight).toBe(1);
    await backend.answer(); // version 2: applied, but not complete
    expect(content(root).textContent).toBe('ab');
    expect(completed.map((c) => c.version)).toEqual([1]);
    await vi.runAllTimersAsync();
    expect(backend.requests.at(-1)?.text).toBe('abcd\n');
    await backend.answer();
    expect(content(root).textContent).toBe('abcd');
    expect(completed.map((c) => c.version)).toEqual([1, 4]);
  });

  it('batches the edits of one task into one render of the newest text', async () => {
    const { backend, preview } = setup();
    preview.setMode('split');
    preview.open(doc('a\n', 1));
    await vi.runAllTimersAsync();
    await backend.answer();
    preview.changed(doc('ab\n', 2));
    preview.changed(doc('abc\n', 3));
    await vi.runAllTimersAsync();
    expect(backend.requests.map((r) => r.text)).toEqual(['a\n', 'abc\n']);
  });

  it('drops a result for a document that is no longer open', async () => {
    const { root, backend, preview, completed } = setup();
    preview.setMode('rendered');
    preview.open(doc('old document\n', 1, 1, 'a'));
    await vi.runAllTimersAsync();
    preview.closed();
    preview.open(doc('new document\n', 1, 2, 'b'));
    await backend.answer(); // the answer for 'a'
    expect(content(root).textContent).toBe('');
    expect(completed).toEqual([]);
    await vi.runAllTimersAsync();
    await backend.answer();
    expect(content(root).textContent).toBe('new document');
    expect(completed).toEqual([expect.objectContaining({ docId: 'b', seq: 2 })]);
  });

  it('keeps and patches the DOM across a reopen of the same document', async () => {
    const { root, backend, preview, completed } = setup();
    preview.setMode('rendered');
    preview.open(doc('one\n\ntwo\n', 1, 1));
    await vi.runAllTimersAsync();
    await backend.answer();
    const first = content(root).firstElementChild;
    preview.closed();
    preview.open(doc('one\n\ntwo\n', 1, 2));
    await vi.runAllTimersAsync();
    expect(backend.requests.at(-1)?.baseId).toBe(1);
    await backend.answer();
    expect(content(root).firstElementChild).toBe(first);
    expect(completed.map((c) => c.seq)).toEqual([1, 2]);
  });

  it('shows a notice instead of rendering above the size threshold', async () => {
    const { root, backend, preview, completed } = setup();
    preview.setThresholdBytes(64 * 1024);
    preview.setMode('rendered');
    preview.open(doc('x'.repeat(64 * 1024 + 1)));
    await vi.runAllTimersAsync();
    expect(backend.requests).toHaveLength(0);
    expect(notice(root).hidden).toBe(false);
    expect(notice(root).textContent).toContain('Live preview is off');
    expect(notice(root).textContent).toContain('64 KB');
    expect(completed).toHaveLength(1);

    // Raising the threshold renders it.
    preview.setThresholdBytes(1024 * 1024);
    await vi.runAllTimersAsync();
    expect(backend.requests).toHaveLength(1);
    await backend.answer();
    expect(notice(root).hidden).toBe(true);
    expect(completed).toHaveLength(2);
  });

  it('uses the default threshold for a missing or invalid value', () => {
    const { preview } = setup();
    expect(() => {
      preview.setThresholdBytes(undefined);
      preview.setThresholdBytes(-5);
    }).not.toThrow();
    expect(DEFAULT_PREVIEW_THRESHOLD_BYTES).toBe(5 * 1024 * 1024);
  });

  it('shows a notice for formats without a preview and completes', async () => {
    const { root, backend, preview, completed } = setup();
    preview.setMode('rendered');
    preview.open(doc('<p>x</p>', 1, 1, 'd1', 'html'));
    await vi.runAllTimersAsync();
    expect(backend.requests).toHaveLength(0);
    expect(notice(root).textContent).toContain('no preview for this file type');
    expect(completed).toHaveLength(1);
  });

  it('reports a failed render as a block error with an inline message', async () => {
    const { root, backend, preview, completed } = setup();
    preview.setMode('rendered');
    preview.open(doc('x\n'));
    await vi.runAllTimersAsync();
    await backend.fail('boom');
    expect(notice(root).textContent).toContain('boom');
    expect(completed).toEqual([expect.objectContaining({ blockErrors: 1 })]);
  });

  it('reports completed again when it is shown and already current', async () => {
    const { backend, preview, completed, pending } = setup();
    preview.setMode('rendered');
    preview.open(doc('x\n'));
    await vi.runAllTimersAsync();
    await backend.answer();
    preview.setMode('raw');
    preview.setMode('split');
    expect(backend.requests).toHaveLength(1);
    expect(completed).toHaveLength(2);
    expect(pending.at(-1)).toBe(false);
  });

  it('renders the edits made in raw mode when it is shown again', async () => {
    const { backend, preview, completed } = setup();
    preview.setMode('rendered');
    preview.open(doc('x\n', 1));
    await vi.runAllTimersAsync();
    await backend.answer();
    preview.setMode('raw');
    preview.changed(doc('y\n', 2));
    await vi.runAllTimersAsync();
    expect(backend.requests).toHaveLength(1);
    preview.setMode('rendered');
    await vi.runAllTimersAsync();
    await backend.answer();
    expect(completed.at(-1)?.version).toBe(2);
  });

  it('never navigates for a link click and scrolls to in-document anchors', async () => {
    const { root, backend, preview } = setup();
    preview.setMode('rendered');
    preview.open(doc('[out](https://example.com) [in](#target)\n\n# Target\n'));
    await vi.runAllTimersAsync();
    await backend.answer();
    const links = [...root.querySelectorAll('a')];
    for (const a of links) {
      const event = new MouseEvent('click', { bubbles: true, cancelable: true });
      a.dispatchEvent(event);
      expect(event.defaultPrevented).toBe(true);
    }

    const aux = new MouseEvent('auxclick', { bubbles: true, cancelable: true, button: 1 });
    links[0]?.dispatchEvent(aux);
    expect(aux.defaultPrevented).toBe(true);
  });

  it('remembers the top line per document for a later page', async () => {
    const { root, backend, preview, storage } = setup();
    preview.setMode('rendered');
    preview.open(doc('a\n\nb\n'));
    await vi.runAllTimersAsync();
    await backend.answer();
    root.dispatchEvent(new Event('scroll'));
    expect([...storage.keys()]).toEqual(['folio.preview.topLine.d1']);
  });

  it('disposes the backend', () => {
    const { backend, preview } = setup();
    preview.dispose();
    expect(backend.disposed).toBe(true);
  });
});

describe('exceedsUtf8Bytes', () => {
  it('counts UTF-8 bytes exactly', () => {
    expect(exceedsUtf8Bytes('abc', 3)).toBe(false);
    expect(exceedsUtf8Bytes('abcd', 3)).toBe(true);
    expect(exceedsUtf8Bytes('é', 1)).toBe(true); // 2 bytes
    expect(exceedsUtf8Bytes('é', 2)).toBe(false);
    expect(exceedsUtf8Bytes('€', 2)).toBe(true); // 3 bytes
    expect(exceedsUtf8Bytes('😀', 3)).toBe(true); // 4 bytes, 2 units
    expect(exceedsUtf8Bytes('😀', 4)).toBe(false);
    expect(exceedsUtf8Bytes('x'.repeat(10), 30)).toBe(false);
  });
});

describe('PageRenderTracker', () => {
  it('is complete only when the editor finished the seq and the preview is not pending', () => {
    const states: string[] = [];
    const tracker = new PageRenderTracker((state, seq) => states.push(`${state}:${String(seq)}`));
    tracker.editor('pending', 1);
    tracker.preview(true);
    tracker.editor('complete', 1);
    tracker.preview(false);
    tracker.preview(true); // an edit in split mode: same seq, pending again
    tracker.preview(false);
    expect(states).toEqual(['pending:1', 'pending:1', 'pending:1', 'complete:1', 'pending:1', 'complete:1']);
    expect(tracker.state).toBe('complete');
    expect(tracker.seq).toBe(1);
  });
});
