// @vitest-environment jsdom
// jsdom, not happy-dom: the preview builds blocks through DOMPurify (ADR 0230), see preview.test.ts.
// The rendered view's side of the change marks (folio-e33.7, folio-d64.2.1, ADR 0353, 0355, 0834).
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { LineRange } from '../../../src/editor/changedRegions';
import type { MarksState } from '../../../src/editor/changeMarks';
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

/** The marks of one write: its runs are the fresh ones too. */
const marks = (runs: LineRange[], mode: MarksState['mode'] = 'untilNextWrite', fresh: LineRange[] = runs): MarksState => ({ runs, fresh, rawVisible: true, mode, generation: 1 });
const NONE = marks([]);

const separators = (root: HTMLElement): string[] =>
  [...root.querySelectorAll('.folio-markdown > [role="separator"]')].map((e) => `${e.getAttribute('aria-label') ?? ''} before ${e.nextElementSibling?.textContent.trim() ?? '(end)'}`);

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

/** Types `newText` as version `version` and renders it. */
async function edit(s: { backend: ManualBackend; preview: LivePreview }, newText: string, version: number): Promise<PreviewDocument> {
  const d = doc(newText, version);
  s.preview.changed(d);
  await vi.advanceTimersByTimeAsync(DEBOUNCE_MS);
  await s.backend.answer();
  return d;
}

describe('LivePreview change marks', () => {
  it('marks the blocks whose source lines share a line with a run once that version is rendered, and clears them at once', async () => {
    const { root, backend, preview } = await shown();
    expect(marked(root)).toEqual([]);
    const beta = root.querySelectorAll('.folio-markdown > p')[1];
    const newText = TEXT.replace('beta', 'BETA CHANGED');
    const d = doc(newText, 2);
    preview.changed(d);
    preview.setMarks(d, marks([{ start: 5, end: 5 }]));
    await vi.advanceTimersByTimeAsync(DEBOUNCE_MS);
    expect(marked(root)).toEqual([]); // not before the render of version 2 is patched in
    await backend.answer();
    expect(marked(root)).toEqual(['BETA CHANGED']);
    expect(root.querySelectorAll('.folio-markdown > .folio-changed')).toHaveLength(1);
    // Untouched blocks keep their DOM and carry no mark.
    expect(root.querySelectorAll('.folio-markdown > p')[0]?.textContent).toBe('alpha');
    expect(root.querySelectorAll('.folio-markdown > p')[0]?.hasAttribute('data-folio-changed')).toBe(false);
    expect(root.querySelectorAll('.folio-markdown > p')[1]).not.toBe(beta);

    preview.setMarks(d, NONE);
    expect(marked(root)).toEqual([]);
    expect(root.querySelectorAll('.folio-markdown > .folio-changed')).toHaveLength(0);
  });

  it('draws a fresh mark with the fade first, a settled one steady, and a fade-mode one as the flash alone', async () => {
    const { root, backend, preview } = await shown();
    const newText = TEXT.replace('beta', 'BETA');
    const d = doc(newText, 2);
    preview.changed(d);
    await vi.advanceTimersByTimeAsync(DEBOUNCE_MS);
    await backend.answer();
    const block = (): Element | null => root.querySelector('.folio-markdown > [data-folio-changed]');
    preview.setMarks(d, marks([{ start: 5, end: 5 }]));
    expect([...(block()?.classList ?? [])].sort()).toEqual(['folio-changed', 'folio-changed-new', 'folio-changed-steady']);
    preview.setMarks(d, marks([{ start: 5, end: 5 }], 'untilNextWrite', [])); // the fade has played
    expect([...(block()?.classList ?? [])].sort()).toEqual(['folio-changed', 'folio-changed-steady']);
    preview.setMarks(d, marks([{ start: 5, end: 5 }], 'fade'));
    expect([...(block()?.classList ?? [])].sort()).toEqual(['folio-changed']);
  });

  it('describes a marked block as "Changed outside Folio" and takes the description away with the mark', async () => {
    const { root, preview } = await shown();
    const d = doc(TEXT, 1);
    expect(d.version).toBe(1);
    preview.setMarks(d, marks([{ start: 5, end: 5 }]));
    const beta = root.querySelectorAll('.folio-markdown > p')[1];
    const id = beta?.getAttribute('aria-describedby');
    expect(id).toBeTruthy();
    expect(root.ownerDocument.getElementById(id ?? '')?.textContent).toBe('Changed outside Folio');
    preview.setMarks(d, NONE);
    expect(beta?.hasAttribute('aria-describedby')).toBe(false);
  });

  it('marks every block a multi-line or multi-run change touches', async () => {
    const s = await shown();
    const d = await edit(s, TEXT.replace('alpha', 'ALPHA').replace('delta', 'DELTA'), 2);
    s.preview.setMarks(d, marks([{ start: 3, end: 3 }, { start: 9, end: 9 }]));
    expect(marked(s.root)).toEqual(['ALPHA', 'DELTA']);
  });

  it('marks no block for a change between blocks and puts a separator there instead, without moving a block', async () => {
    const s = await shown();
    const d = await edit(s, TEXT.replace('beta\n\ngamma', 'beta\n\n\ngamma'), 2);
    const before = [...s.root.querySelectorAll('.folio-markdown > p')];
    s.preview.setMarks(d, marks([{ start: 6, end: 6 }]));
    expect(marked(s.root)).toEqual([]);
    expect(separators(s.root)).toEqual(['Content removed here before gamma']);
    expect([...s.root.querySelectorAll('.folio-markdown > p')]).toEqual(before); // the blocks themselves are the same nodes
    s.preview.setMarks(d, NONE);
    expect(separators(s.root)).toEqual([]);
  });

  it('keeps a separator out of the way of the next patch and draws it again on the new render', async () => {
    const s = await shown();
    const v2 = TEXT.replace('beta\n\ngamma', 'beta\n\n\ngamma');
    const d2 = await edit(s, v2, 2);
    s.preview.setMarks(d2, marks([{ start: 6, end: 6 }]));
    expect(separators(s.root)).toHaveLength(1);
    // The user types in a later block; the runs still describe the same lines.
    const v3 = v2.replace('delta', 'DELTA');
    const d3 = doc(v3, 3);
    s.preview.changed(d3);
    s.preview.setMarks(d3, marks([{ start: 6, end: 6 }], 'untilNextWrite', []));
    await vi.advanceTimersByTimeAsync(DEBOUNCE_MS);
    await s.backend.answer();
    expect(s.root.querySelectorAll('.folio-markdown > p')[3]?.textContent).toBe('DELTA');
    expect(separators(s.root)).toEqual(['Content removed here before gamma']);
  });

  it('draws marks only for the render of the document\'s current version, also when the pane was hidden', async () => {
    const s = await shown();
    s.preview.setMode('raw');
    const d = doc(TEXT.replace('beta', 'BETA'), 2);
    s.preview.changed(d);
    s.preview.setMarks(d, marks([{ start: 5, end: 5 }]));
    expect(marked(s.root)).toEqual([]);
    s.preview.setMode('rendered');
    await vi.runAllTimersAsync();
    await s.backend.answer();
    expect(marked(s.root)).toEqual(['BETA']);
  });

  it('a newer set of marks replaces the marks of an older one', async () => {
    const s = await shown();
    const v2 = TEXT.replace('beta', 'BETA');
    const d2 = await edit(s, v2, 2);
    s.preview.setMarks(d2, marks([{ start: 5, end: 5 }]));
    expect(marked(s.root)).toEqual(['BETA']);
    const v3 = v2.replace('gamma', 'GAMMA');
    const d3 = await edit(s, v3, 3);
    s.preview.setMarks(d3, marks([{ start: 7, end: 7 }]));
    expect(marked(s.root)).toEqual(['GAMMA']);
  });

  it('F8 goes to the next mark in document order and Shift+F8 to the previous, wrapping, and nothing without marks', async () => {
    const s = await shown();
    expect(s.preview.goToMark(1)).toBe(false);
    const d = await edit(s, TEXT.replace('alpha', 'ALPHA').replace('gamma', 'GAMMA').replace('delta', 'DELTA'), 2);
    s.preview.setMarks(d, marks([{ start: 3, end: 3 }, { start: 7, end: 7 }, { start: 9, end: 9 }]));
    const focused = (): string => document.activeElement?.textContent.trim() ?? '';
    // jsdom has no layout: scrollIntoView does not exist there.
    Element.prototype.scrollIntoView = (): void => undefined;
    s.preview.goToMark(1);
    s.preview.goToMark(1);
    expect(focused()).toBe('GAMMA');
    s.preview.goToMark(1);
    expect(focused()).toBe('DELTA');
    s.preview.goToMark(1);
    expect(focused()).toBe('ALPHA'); // wrapped
    s.preview.goToMark(-1);
    expect(focused()).toBe('DELTA'); // wrapped back
    s.preview.goToMark(-1);
    expect(focused()).toBe('GAMMA');
  });

  it('clears the marks and the separators when the document closes', async () => {
    const s = await shown();
    const d = await edit(s, TEXT.replace('beta\n\ngamma', 'BETA\n\n\ngamma'), 2);
    s.preview.setMarks(d, marks([{ start: 5, end: 5 }, { start: 6, end: 6 }]));
    expect(marked(s.root)).toEqual(['BETA']);
    s.preview.closed();
    expect(s.root.querySelectorAll('[data-folio-changed]')).toHaveLength(0);
    expect(separators(s.root)).toEqual([]);
  });
});
