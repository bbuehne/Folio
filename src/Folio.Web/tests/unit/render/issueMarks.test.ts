// @vitest-environment jsdom
// Finding issue ids in the rendered text (folio-7f1.1, ADR 0880). Pointing, the keyboard and the painted lines need a layout:
// tests/e2e/issues.spec.ts.
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { IssueInfo } from '../../../src/bridge/protocol';
import { IssueLayer, MAX_ISSUE_MARKS, RESCAN_MS, describeIssue, findIssueMarks } from '../../../src/render/issueMarks';

const issue = (id: string, over: Partial<IssueInfo> = {}): IssueInfo => ({ id, title: `Title of ${id}`, state: 'open', ...over });
const ids = (...all: string[]): Map<string, IssueInfo> => new Map(all.map((id) => [id, issue(id)]));
const slicing = { budgetMs: Number.POSITIVE_INFINITY, now: () => 0, yieldToHost: () => Promise.resolve() };

function article(html: string): HTMLElement {
  const root = document.createElement('div');
  root.tabIndex = -1;
  const content = document.createElement('article');
  content.innerHTML = html;
  root.append(content);
  document.body.append(root);
  return content;
}

const found = async (html: string, ...all: string[]): Promise<string[]> => (await findIssueMarks(article(html), ids(...all), slicing)).map((m) => m.range.toString());

afterEach(() => {
  document.body.replaceChildren();
  vi.useRealTimers();
});

describe('findIssueMarks', () => {
  it('finds ids as words of their own, in document order', async () => {
    expect(await found('<p>See folio-b2, then (folio-a1).</p><p>folio-b2</p>', 'folio-a1', 'folio-b2')).toEqual(['folio-b2', 'folio-a1', 'folio-b2']);
  });

  // The same cases as IssueListTests.cs: the page and the host must agree on what a word is.
  it.each([
    ['folio-d64.61', 'folio-d64.6'],
    ['folio-d64.md', 'folio-d64'],
    ['xfolio-d64', 'folio-d64'],
    ['folio-d64-x', 'folio-d64'],
    ['Folio-d64', 'folio-d64'],
  ])('does not find it in %s', async (text, id) => {
    expect(await found(`<p>${text}</p>`, id)).toEqual([]);
  });

  it('finds an id at the end of a sentence and one with parts', async () => {
    expect(await found('<p>It is folio-d64.6. And folio-d64.</p>', 'folio-d64.6', 'folio-d64')).toEqual(['folio-d64.6', 'folio-d64']);
  });

  it('puts an id together that runs over several elements, but not over two blocks or a line break', async () => {
    expect(await found('<pre><code><span>folio</span><span>-d64</span><span>.6</span> x</code></pre>', 'folio-d64.6', 'folio-d64')).toEqual(['folio-d64.6']);
    expect(await found('<p>folio-d64<strong>.6</strong></p>', 'folio-d64')).toEqual([]);
    expect(await found('<p>folio</p><p>-d64</p>', 'folio-d64')).toEqual([]);
    expect(await found('<p>folio<br>-d64</p>', 'folio-d64')).toEqual([]);
  });

  it('leaves out drawings, formulas and tools', async () => {
    expect(await found('<svg><text>folio-a1</text></svg><span class="katex">folio-a1</span><div class="folio-code-tools">folio-a1</div>', 'folio-a1')).toEqual([]);
  });

  it('stops at the limit', async () => {
    const marks = await findIssueMarks(article(`<p>${'folio-a1 '.repeat(MAX_ISSUE_MARKS + 5)}</p>`), ids('folio-a1'), slicing);
    expect(marks).toHaveLength(MAX_ISSUE_MARKS);
  });

  it('gives the turn back while it reads a long document', async () => {
    let time = 0;
    const yieldToHost = vi.fn(() => Promise.resolve());
    const content = article('<p>text folio-a1.</p>'.repeat(1000));
    const marks = await findIssueMarks(content, ids('folio-a1'), { budgetMs: 8, now: () => (time += 5), yieldToHost });
    expect(marks).toHaveLength(1000);
    expect(yieldToHost.mock.calls.length).toBeGreaterThan(3);
  });
});

describe('describeIssue', () => {
  it('names id, state and title, and leaves out what it does not know', () => {
    expect(describeIssue(issue('a-1', { state: 'inProgress', title: 'Do it' }))).toBe('a-1, In progress: Do it');
    expect(describeIssue(issue('a-1', { state: 'other', title: '' }))).toBe('a-1');
  });

  it("says the source's own word only for a state Folio does not know", () => {
    expect(describeIssue(issue('a-1', { state: 'other', stateText: 'In review', title: 'Do it' }))).toBe('a-1, In review: Do it');
    expect(describeIssue(issue('a-1', { state: 'open', stateText: 'In review', title: 'Do it' }))).toBe('a-1, Open: Do it');
  });
});

describe('IssueLayer', () => {
  const layerFor = (content: HTMLElement): IssueLayer => new IssueLayer({ root: content.parentElement as HTMLElement, content, slicing });
  const payload = (...all: string[]): { docId: string; issues: IssueInfo[]; source: string } => ({ docId: 'd', issues: all.map((id) => issue(id)), source: 'From a file' });

  it('leaves the article as it is and has nothing beside it without issues', async () => {
    const content = article('<p>folio-a1</p>');
    const before = content.innerHTML;
    const layer = layerFor(content);
    expect(content.parentElement?.children).toHaveLength(1);
    layer.set(payload('folio-a1'));
    await vi.waitFor(() => { expect(layer.marks).toHaveLength(1); });
    expect(content.innerHTML).toBe(before);
    expect(content.parentElement?.querySelector<HTMLElement>('.folio-issue-list')?.hidden).toBe(false);
    layer.set(payload());
    expect(layer.marks).toHaveLength(0);
    expect(content.parentElement?.querySelector<HTMLElement>('.folio-issue-list')?.hidden).toBe(true);
    layer.dispose();
    expect(content.parentElement?.children).toHaveLength(1);
  });

  it('looks again when the article changes', async () => {
    vi.useFakeTimers();
    const content = article('<p>folio-a1</p>');
    const layer = layerFor(content);
    layer.set(payload('folio-a1', 'folio-b2'));
    await vi.advanceTimersByTimeAsync(0);
    content.insertAdjacentHTML('beforeend', '<p>folio-b2</p>');
    await vi.advanceTimersByTimeAsync(RESCAN_MS);
    expect(layer.marks.map((m) => m.issue.id)).toEqual(['folio-a1', 'folio-b2']);
    content.replaceChildren();
    await vi.advanceTimersByTimeAsync(RESCAN_MS);
    expect(layer.marks).toHaveLength(0);
    layer.dispose();
  });

  it('drops a search that is running when the issues change', async () => {
    let go = (): void => undefined;
    let time = 0;
    const content = article('<p>folio-a1.</p>'.repeat(200));
    const layer = new IssueLayer({
      root: content.parentElement as HTMLElement,
      content,
      slicing: { budgetMs: 8, now: () => (time += 10), yieldToHost: () => new Promise((resolve) => { go = resolve; }) },
    });
    layer.set(payload('folio-a1'));
    layer.set(payload());
    go();
    await new Promise((resolve) => setTimeout(resolve, 0));
    expect(layer.marks).toHaveLength(0);
    layer.dispose();
  });
});
