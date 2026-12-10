// @vitest-environment jsdom
// jsdom, not happy-dom: the preview builds blocks through DOMPurify (ADR 0230), see preview.test.ts.
// The rendered view's side of the changed-region highlight (folio-e33.7, ADR 0353, 0355).
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { CHANGE_HIGHLIGHT_MS } from '../../../src/editor/changedRegions';
import { DEBOUNCE_MS, LivePreview, type PreviewDocument, type RenderBackend } from '../../../src/render/preview';
import { MarkdownRenderer, type RenderRequest, type RenderResponse } from '../../../src/render/renderer';

class ManualBackend implements RenderBackend {
  readonly renderer = new MarkdownRenderer();
  readonly #waiting: { request: RenderRequest; resolve: (r: RenderResponse) => void }[] = [];

  render(request: RenderRequest): Promise<RenderResponse> {
    return new Promise((resolve) => this.#waiting.push({ request, resolve }));
  }

  async answer(): Promise<void> {
    const next = this.#waiting.shift();
    if (next === undefined) throw new Error('nothing in flight');
    next.resolve(this.renderer.render(next.request));
    await Promise.resolve();
    await Promise.resolve();
  }

  dispose(): void {
    this.#waiting.length = 0;
  }
}

const TEXT = ['# Title', '', 'alpha', '', 'beta', '', 'gamma', '', 'delta', ''].join('\n');

function setup(): { root: HTMLElement; backend: ManualBackend; preview: LivePreview } {
  document.body.replaceChildren();
  const root = document.createElement('div');
  document.body.append(root);
  const backend = new ManualBackend();
  const preview = new LivePreview({
    root,
    backend,
    emit: () => undefined,
    setPending: () => undefined,
    schedule: (fn) => {
      fn();
    },
  });
  return { root, backend, preview };
}

function doc(text: string, version: number): PreviewDocument {
  return { docId: 'd1', seq: 1, version, languageId: 'markdown', getText: () => text };
}

const marked = (root: HTMLElement): string[] => [...root.querySelectorAll('.folio-markdown > [data-folio-changed]')].map((e) => e.textContent.trim());

async function shown(): Promise<{ root: HTMLElement; backend: ManualBackend; preview: LivePreview }> {
  const s = setup();
  s.preview.setMode('rendered');
  s.preview.open(doc(TEXT, 1));
  await vi.runAllTimersAsync();
  await s.backend.answer();
  return s;
}

beforeEach(() => {
  vi.useFakeTimers();
  Object.defineProperty(HTMLImageElement.prototype, 'complete', { configurable: true, get: () => true });
});

afterEach(() => {
  vi.useRealTimers();
  Reflect.deleteProperty(HTMLImageElement.prototype, 'complete');
});

describe('LivePreview changed-region highlight', () => {
  it('marks the blocks whose source lines share a line with the change once that version is rendered, then clears them', async () => {
    const { root, backend, preview } = await shown();
    expect(marked(root)).toEqual([]);
    const beta = root.querySelectorAll('.folio-markdown > p')[1];
    const newText = TEXT.replace('beta', 'BETA CHANGED');
    preview.changed(doc(newText, 2));
    preview.highlightChanged(doc(newText, 2), [{ start: 5, end: 5 }]);
    await vi.advanceTimersByTimeAsync(DEBOUNCE_MS);
    expect(marked(root)).toEqual([]); // not before the render of version 2 is patched in
    await backend.answer();
    expect(marked(root)).toEqual(['BETA CHANGED']);
    expect(root.querySelectorAll('.folio-markdown > .folio-changed')).toHaveLength(1);
    // Untouched blocks keep their DOM and carry no mark.
    expect(root.querySelectorAll('.folio-markdown > p')[0]?.textContent).toBe('alpha');
    expect(root.querySelectorAll('.folio-markdown > p')[0]?.hasAttribute('data-folio-changed')).toBe(false);
    expect(root.querySelectorAll('.folio-markdown > p')[1]).not.toBe(beta);

    await vi.advanceTimersByTimeAsync(CHANGE_HIGHLIGHT_MS - 1);
    expect(marked(root)).toEqual(['BETA CHANGED']);
    await vi.advanceTimersByTimeAsync(2);
    expect(marked(root)).toEqual([]);
    expect(root.querySelectorAll('.folio-markdown > .folio-changed')).toHaveLength(0);
  });

  it('marks every block a multi-line or multi-run change touches, and a block that spans into a run', async () => {
    const { root, backend, preview } = await shown();
    const newText = TEXT.replace('alpha', 'ALPHA').replace('delta', 'DELTA');
    preview.changed(doc(newText, 2));
    preview.highlightChanged(doc(newText, 2), [
      { start: 3, end: 3 },
      { start: 9, end: 9 },
    ]);
    await vi.advanceTimersByTimeAsync(DEBOUNCE_MS);
    await backend.answer();
    expect(marked(root)).toEqual(['ALPHA', 'DELTA']);
  });

  it('marks nothing when the change falls between blocks', async () => {
    const { root, backend, preview } = await shown();
    const newText = TEXT.replace('beta\n\ngamma', 'beta\n\n\ngamma');
    preview.changed(doc(newText, 2));
    preview.highlightChanged(doc(newText, 2), [{ start: 6, end: 6 }]);
    await vi.advanceTimersByTimeAsync(DEBOUNCE_MS);
    await backend.answer();
    expect(marked(root)).toEqual([]);
  });

  it('drops the request when a later version is rendered first, and when the pane is hidden', async () => {
    const { root, backend, preview } = await shown();
    const v2 = TEXT.replace('beta', 'BETA');
    const v3 = v2.replace('gamma', 'GAMMA');
    preview.changed(doc(v2, 2));
    preview.highlightChanged(doc(v2, 2), [{ start: 5, end: 5 }]);
    preview.changed(doc(v3, 3)); // typed before the render of version 2 started
    await vi.advanceTimersByTimeAsync(DEBOUNCE_MS);
    await backend.answer();
    expect(marked(root)).toEqual([]);

    preview.setMode('raw');
    preview.highlightChanged(doc(v3, 3), [{ start: 1, end: 10 }]);
    preview.setMode('rendered');
    await vi.runAllTimersAsync();
    expect(marked(root)).toEqual([]);
  });

  it('a newer highlight replaces the marks of an older one', async () => {
    const { root, backend, preview } = await shown();
    const v2 = TEXT.replace('beta', 'BETA');
    preview.changed(doc(v2, 2));
    preview.highlightChanged(doc(v2, 2), [{ start: 5, end: 5 }]);
    await vi.advanceTimersByTimeAsync(DEBOUNCE_MS);
    await backend.answer();
    expect(marked(root)).toEqual(['BETA']);
    const v3 = v2.replace('gamma', 'GAMMA');
    preview.changed(doc(v3, 3));
    preview.highlightChanged(doc(v3, 3), [{ start: 7, end: 7 }]);
    await vi.advanceTimersByTimeAsync(DEBOUNCE_MS);
    await backend.answer();
    expect(marked(root)).toEqual(['GAMMA']);
  });

  it('clears the marks when the document closes', async () => {
    const { root, backend, preview } = await shown();
    const v2 = TEXT.replace('beta', 'BETA');
    preview.changed(doc(v2, 2));
    preview.highlightChanged(doc(v2, 2), [{ start: 5, end: 5 }]);
    await vi.advanceTimersByTimeAsync(DEBOUNCE_MS);
    await backend.answer();
    expect(marked(root)).toEqual(['BETA']);
    preview.closed();
    expect(root.querySelectorAll('[data-folio-changed]')).toHaveLength(0);
  });
});
