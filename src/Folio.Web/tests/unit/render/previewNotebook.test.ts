// @vitest-environment jsdom
// The preview with a notebook (folio-d64.9, ADR 0875), drawn by the worker's own renderer. Scrolling is in tests/e2e/notebook.spec.ts.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { RenderCompletedPayload } from '../../../src/bridge/protocol';
import { LivePreview, type PreviewDocument } from '../../../src/render/preview';
import { MarkdownRenderer, type RenderRequest } from '../../../src/render/renderer';
import { code, md, nb, prints } from '../notebook/helpers';

function setup(): { root: HTMLElement; preview: LivePreview; completed: RenderCompletedPayload[]; requests: RenderRequest[]; show: (text: string, version: number, languageId?: string) => Promise<void> } {
  document.body.replaceChildren();
  const root = document.createElement('div');
  document.body.append(root);
  const renderer = new MarkdownRenderer();
  const completed: RenderCompletedPayload[] = [];
  const requests: RenderRequest[] = [];
  const preview = new LivePreview({
    root,
    backend: {
      render: (request) => {
        requests.push(request);
        return Promise.resolve(renderer.render(request));
      },
      dispose: () => undefined,
    },
    emit: (p) => completed.push(p),
    setPending: () => undefined,
    slicing: false,
    schedule: (fn) => {
      fn();
    },
  });
  preview.setMode('rendered');
  return {
    root,
    preview,
    completed,
    requests,
    show: async (text, version, languageId = 'ipynb') => {
      const doc: PreviewDocument = { docId: 'd1', seq: 1, version, languageId, getText: () => text };
      if (version === 1) preview.open(doc);
      else if (requests.at(-1)?.format !== (languageId === 'ipynb' ? 'notebook' : undefined)) preview.languageChanged(doc);
      else preview.changed(doc);
      await vi.advanceTimersByTimeAsync(200);
    },
  };
}

const notice = (root: HTMLElement): HTMLElement => root.querySelector('.folio-preview-notice') as HTMLElement;
const cells = (root: HTMLElement): Element[] => [...root.querySelectorAll('.folio-markdown > [data-folio-nb]')];

beforeEach(() => {
  vi.useFakeTimers();
});

afterEach(() => {
  vi.useRealTimers();
});

describe('LivePreview with a notebook', () => {
  it('draws only the cell that changed', async () => {
    const s = setup();
    await s.show(nb([md('one'), code('x = 1'), md('three')]), 1);
    const before = cells(s.root);
    expect(before.map((c) => c.textContent)).toEqual(['one', '[1]x = 1', 'three']);
    await s.show(nb([md('one'), code('x = 1', [prints('hello')]), md('three')]), 2);
    const after = cells(s.root);
    expect(after[1]?.textContent).toBe('[1]x = 1hello');
    expect([after[0] === before[0], after[1] === before[1], after[2] === before[2]]).toEqual([true, false, true]);
    expect(s.completed.map((c) => [c.version, c.blockErrors])).toEqual([[1, 0], [2, 0]]);
  });

  it('keeps the last good view while the file is half written, says so, and goes on when it is whole', async () => {
    const s = setup();
    const text = nb([md('one'), code('x = 1')]);
    await s.show(text, 1);
    const before = cells(s.root);
    await s.show(text.slice(0, 60), 2);
    expect(cells(s.root)).toEqual(before);
    expect(notice(s.root).hidden).toBe(false);
    expect(notice(s.root).textContent).toMatch(/not a complete notebook.*last version that could be read/);
    expect(s.completed.at(-1)).toMatchObject({ version: 2, blockErrors: 1 });
    expect(s.preview.report('d1')).toMatchObject({ state: 'notice', version: 2, problems: [{ kind: 'render' }] });
    await s.show(nb([md('one'), code('x = 2')]), 3);
    expect(notice(s.root).hidden).toBe(true);
    expect(cells(s.root)[0]).toBe(before[0]); // the worker still knew the blocks of the last good view
    expect(cells(s.root)[1]?.textContent).toBe('[1]x = 2');
    expect(s.preview.report('d1')).toMatchObject({ state: 'complete', problems: [] });
  });

  it('a file that is no notebook when it is opened shows only the reason', async () => {
    const s = setup();
    await s.show('{"a": 1}', 1);
    expect(cells(s.root)).toEqual([]);
    expect(notice(s.root).textContent).toMatch(/not a notebook.*Switch to Raw/);
    await s.show(nb([md('now')]), 2);
    expect(cells(s.root).map((c) => c.textContent)).toEqual(['now']);
    expect(notice(s.root).hidden).toBe(true);
  });

  it('keeps what the reader opened with "Show more" when the cell gets more output', async () => {
    const s = setup();
    const lines = (n: number): string => Array.from({ length: n }, (_, i) => `l${String(i)}`).join('\n');
    await s.show(nb([code('a', [prints(lines(300))], { id: 'long' }), code('b', [prints(lines(300))])]), 1);
    s.root.querySelector('details')?.setAttribute('open', '');
    await s.show(nb([md('new'), code('a', [prints(lines(301))], { id: 'long' }), code('b', [prints(lines(301))])]), 2);
    expect([...s.root.querySelectorAll('details')].map((d) => d.hasAttribute('open'))).toEqual([true, false]);
  });

  it('starts from nothing when the document changes between Markdown and notebook', async () => {
    const s = setup();
    await s.show(nb([md('one')]), 1);
    await s.show('# Title', 2, 'markdown');
    expect(s.root.querySelector('h1')?.textContent).toBe('Title');
    expect(cells(s.root)).toEqual([]);
    await s.show('{', 3);
    expect(s.root.querySelector('h1')).toBeNull(); // a Markdown view is not the last good view of a notebook
    expect(notice(s.root).textContent).toMatch(/not a complete notebook/);
  });

  it('has no passage for a comment: the lines of a cell are JSON', async () => {
    const s = setup();
    await s.show(nb([md('one')]), 1);
    const range = document.createRange();
    range.selectNodeContents(cells(s.root)[0] as Element);
    expect(s.preview.passageLines(range)).toEqual({ none: 'notSupported' });
  });
});
