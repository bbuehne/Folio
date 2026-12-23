// @vitest-environment jsdom
// jsdom, not happy-dom: the preview builds blocks through DOMPurify (ADR 0230), see preview.test.ts.
// The rendered view's side of review comments (folio-d64.6.2, ADR 0869): the source lines of a selection, and the marks. Where the
// marks stand on the screen is tested in Playwright (comments.spec.ts): jsdom has no layout.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { CommentMark, TextRange } from '../../../src/bridge/protocol';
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

const TEXT = [
  '# Title', // 1
  '',
  'alpha beta', // 3
  'gamma', // 4
  '',
  '- one', // 6
  '- two', // 7
  '  - inner a', // 8
  '  - inner b', // 9
  '- three', // 10
  '',
  '| A | B |', // 12
  '|---|---|',
  '| c | d |', // 14
  '| e | f |', // 15
  '',
  '```js', // 17
  'let x = 1;',
  'let y = 2;',
  '```', // 20
  '',
  'last', // 22
  '',
].join('\n');

const doc = (text: string, version: number): PreviewDocument => ({ docId: 'd1', seq: 1, version, languageId: 'markdown', getText: () => text });
const at = (startLine: number, endLine = startLine, endColumn = 2): TextRange => ({ startLine, startColumn: 1, endLine, endColumn });
const mark = (id: string, range: TextRange, over: Partial<CommentMark> = {}): CommentMark => ({ id, range, kind: 'found', uncertain: false, ...over });

interface Setup {
  root: HTMLElement;
  backend: ManualBackend;
  preview: LivePreview;
  activated: string[][];
}

async function shown(text = TEXT): Promise<Setup> {
  document.body.replaceChildren();
  const root = document.createElement('div');
  root.tabIndex = 0;
  document.body.append(root);
  const backend = new ManualBackend();
  const activated: string[][] = [];
  const preview = new LivePreview({
    root,
    backend,
    emit: () => undefined,
    setPending: () => undefined,
    activateComments: (ids) => activated.push(ids),
    schedule: (fn) => {
      fn();
    },
  });
  preview.setMode('rendered');
  preview.open(doc(text, 1));
  await vi.runAllTimersAsync();
  await backend.answer();
  return { root, backend, preview, activated };
}

function textNode(root: Element, text: string): Text {
  const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
  for (let n = walker.nextNode(); n !== null; n = walker.nextNode()) if ((n as Text).data.includes(text)) return n as Text;
  throw new Error(`no text ${text}`);
}

function select(root: Element, from: string, to: string): Range {
  const range = document.createRange();
  const a = textNode(root, from);
  const b = textNode(root, to);
  range.setStart(a, a.data.indexOf(from));
  range.setEnd(b, b.data.indexOf(to) + to.length);
  return range;
}

const buttons = (root: Element): HTMLButtonElement[] => [...root.querySelectorAll<HTMLButtonElement>('.folio-comment-mark')];
const names = (root: Element): (string | null)[] => buttons(root).map((b) => b.getAttribute('aria-label'));

beforeEach(() => {
  vi.useFakeTimers();
  Object.defineProperty(HTMLImageElement.prototype, 'complete', { configurable: true, get: () => true });
});

afterEach(() => {
  vi.useRealTimers();
  Reflect.deleteProperty(HTMLImageElement.prototype, 'complete');
});

describe('the source lines of a selection in the rendered view', () => {
  it.each([
    ['alpha', 'beta', 3, 4], // the whole paragraph, whatever part of it
    ['Title', 'alpha', 1, 4],
    ['one', 'one', 6, 6],
    ['two', 'two', 7, 7], // an item without its nested list
    ['inner b', 'inner b', 9, 9],
    ['two', 'inner a', 7, 8],
    ['inner a', 'three', 8, 10],
    ['c', 'c', 14, 14], // a table row
    ['d', 'f', 14, 15],
    ['x', 'x', 17, 20], // a code block with its fences
  ])('%s to %s is lines %i to %i', async (from, to, first, last) => {
    const { root, preview } = await shown();
    const article = root.querySelector('article');
    if (article === null) throw new Error('no article');
    expect(preview.passageLines(select(article, from, to))).toEqual({ first, last });
  });

  it('does not count a block the selection only touches at its edge (a triple click ends at the start of the next one)', async () => {
    const { root, preview } = await shown();
    const range = document.createRange();
    range.setStart(textNode(root, 'Title'), 0);
    range.setEnd(textNode(root, 'alpha'), 0);
    expect(preview.passageLines(range)).toEqual({ first: 1, last: 1 });
  });

  it('is none without a selection, in the source view, and while a newer text is not rendered yet', async () => {
    const { root, backend, preview } = await shown();
    const range = select(root, 'alpha', 'alpha');
    expect(preview.passageLines(undefined)).toEqual({ none: 'noSelection' });
    const collapsed = range.cloneRange();
    collapsed.collapse(true);
    expect(preview.passageLines(collapsed)).toEqual({ none: 'noSelection' });
    preview.changed(doc(`x\n${TEXT}`, 2));
    expect(preview.passageLines(range)).toEqual({ none: 'pending' });
    await vi.advanceTimersByTimeAsync(DEBOUNCE_MS);
    await backend.answer();
    expect(preview.passageLines(select(root, 'alpha', 'alpha'))).toEqual({ first: 4, last: 5 });
    preview.setMode('raw');
    expect(preview.passageLines(range)).toEqual({ none: 'notSupported' });
  });
});

describe('comment marks in the rendered view', () => {
  it('stand outside the article, one for each block, in document order, with a count and a name', async () => {
    const { root, preview } = await shown();
    const before = root.querySelector('article')?.innerHTML;
    preview.setCommentMarks(doc(TEXT, 1), [
      mark('p1', at(3)),
      mark('p2', at(4), { kind: 'changed' }),
      mark('li', at(9)),
      mark('row', at(15), { uncertain: true }),
      mark('code', at(18)),
    ]);
    expect(names(root)).toEqual([
      '2 comments, 1 on changed text: alpha beta gamma',
      'Comment: inner b',
      'Comment, place not certain: e f',
      'Comment: let x = 1; let y = 2;',
    ]);
    expect(buttons(root).map((b) => b.dataset['count'])).toEqual(['2', undefined, undefined, undefined]);
    expect(buttons(root).map((b) => b.dataset['look'])).toEqual(['changed', 'found', 'uncertain', 'found']);
    expect(root.querySelector('article')?.innerHTML).toBe(before);
    expect(root.querySelector('.folio-comment-marks')?.textContent).toBe('');
    preview.setCommentMarks(doc(TEXT, 1), []);
    expect(buttons(root)).toEqual([]);
    expect(root.querySelector<HTMLElement>('.folio-comment-marks')?.hidden).toBe(true);
  });

  it('puts text of the document into the name as text, never as elements', async () => {
    const text = 'a `<img src=x onerror=alert(1)>` "quoted"\n';
    const { root, preview } = await shown(text);
    preview.setCommentMarks(doc(text, 1), [mark('"><b>', at(1))]);
    expect(names(root)).toEqual(['Comment: a <img src=x onerror=alert(1)> "quoted"']);
    expect(root.querySelector('.folio-comment-marks')?.querySelectorAll('img, b')).toHaveLength(0);
  });

  it('a deleted passage stands at what follows it; a passage on lines that show nothing gets no mark', async () => {
    const text = ['[link]: https://example.com', '', 'alpha', '', '', 'beta', ''].join('\n');
    const { root, preview } = await shown(text);
    preview.setCommentMarks(doc(text, 1), [mark('hidden', at(1)), mark('deleted', at(5, 5, 1), { kind: 'changed' })]);
    expect(names(root)).toEqual(['Comment, text changed: beta']);
  });

  it('waits for the render of its text and stays through it, keeping the button (and the focus)', async () => {
    const { root, backend, preview } = await shown();
    preview.setCommentMarks(doc(TEXT, 1), [mark('a', at(3)), mark('b', at(22))]);
    const [, second] = buttons(root);
    second?.focus();
    const next = `new\n\n${TEXT}`;
    preview.changed(doc(next, 2));
    preview.setCommentMarks(doc(next, 2), [mark('a', at(5)), mark('b', at(24))]);
    expect(names(root)).toEqual(['Comment: alpha beta gamma', 'Comment: last']);
    await vi.advanceTimersByTimeAsync(DEBOUNCE_MS);
    await backend.answer();
    expect(names(root)).toEqual(['Comment: alpha beta gamma', 'Comment: last']);
    expect(buttons(root)[1]).toBe(second);
    expect(document.activeElement).toBe(second);
    // The focused one goes: the focus stays among the marks, then goes to the pane.
    preview.setCommentMarks(doc(next, 2), [mark('a', at(5))]);
    expect(document.activeElement).toBe(buttons(root)[0]);
    preview.setCommentMarks(doc(next, 2), []);
    expect(document.activeElement).toBe(root);
  });

  it('has one tab stop; the arrows, Home and End move, click and the keys that click activate', async () => {
    const { root, preview, activated } = await shown();
    preview.setCommentMarks(doc(TEXT, 1), [mark('a', at(1)), mark('b', at(3)), mark('c', at(4)), mark('d', at(22))]);
    const all = buttons(root);
    const press = (key: string): boolean => (document.activeElement ?? root).dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }));
    expect(all.map((b) => b.tabIndex)).toEqual([0, -1, -1]);
    all[0]?.focus();
    expect(press('ArrowDown')).toBe(false); // the pane must not scroll
    expect(document.activeElement).toBe(all[1]);
    expect(all.map((b) => b.tabIndex)).toEqual([-1, 0, -1]);
    press('End');
    expect(document.activeElement).toBe(all[2]);
    press('ArrowDown');
    expect(document.activeElement).toBe(all[2]);
    press('Home');
    expect(document.activeElement).toBe(all[0]);
    all[1]?.click();
    expect(activated).toEqual([['b', 'c']]);
  });

  it('goes with the document and with a view that has no blocks', async () => {
    const { root, preview } = await shown();
    preview.setCommentMarks(doc(TEXT, 1), [mark('a', at(1))]);
    preview.closed();
    expect(buttons(root)).toEqual([]);
  });
});
