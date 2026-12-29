/**
 * Review comments in the page (folio-d64.6.2, ADR 0869): the built page under the app origin with a fake host, real Monaco and the
 * real preview. The passage of a selection (`comments.passage`), the marks in both views (`comments.marks`) and activating one
 * (`comments.activated`). The rules without a layout are in tests/unit/editor/commentMarks.test.ts and
 * tests/unit/render/previewComments.test.ts.
 */
import { expect, test, type Page } from '@playwright/test';
import type { CommentMark, CommentsPassageResult, DocOpenPayload, ExportHtmlResult, TextEdit, TextRange, ViewMode } from '../../src/bridge/protocol';
import { openEditorPage, waitRendered } from './harness';

const TEXT = [
  '# Title', // 1
  '',
  'Emoji 😀 before the word here.', // 3
  '',
  'Two lines of one', // 5
  'paragraph.', // 6
  '',
  '- one', // 8
  '- two', // 9
  '  - inner', // 10
  '- three', // 11
  '',
  '| A | B |', // 13
  '|---|---|',
  '| c | d |', // 15
  '| e | f |', // 16
  '',
  '```js', // 18
  'const answer = 42;',
  'const other = 43;',
  '```', // 21
  '',
  ...Array.from({ length: 30 }, (_, i) => `Filler ${String(i + 1)}.\n`), // 23, 25, ...
  'The end.', // 83
  '',
].join('\n');

const at = (startLine: number, startColumn = 1, endLine = startLine, endColumn = startColumn + 3): TextRange => ({ startLine, startColumn, endLine, endColumn });
const mark = (id: string, range: TextRange, over: Partial<CommentMark> = {}): CommentMark => ({ id, range, kind: 'found', uncertain: false, ...over });
const MARKS: CommentMark[] = [
  mark('emoji', at(3, 7, 3, 9)),
  mark('para', at(5, 1, 6, 11)),
  mark('inner', at(10, 5, 10, 10)),
  mark('row', at(15, 3, 15, 4), { kind: 'changed' }),
  mark('code1', at(19, 1, 20, 1)),
  mark('code2', at(20, 7, 20, 12), { uncertain: true }),
];

async function request(page: Page, type: string, payload: unknown): Promise<{ payload?: unknown; error?: { code: string; message: string } }> {
  return page.evaluate(([t, p]) => window.__folioHost.request(t, p), [type, payload] as const);
}

async function emit(page: Page, type: string, payload: unknown): Promise<void> {
  await page.evaluate(([t, p]) => window.__folioHost.emit(t, p), [type, payload] as const);
}

async function setMode(page: Page, mode: ViewMode): Promise<void> {
  await emit(page, 'view.setMode', { docId: 'd1', mode });
  if (mode !== 'raw') {
    await expect(page.locator('#folio-preview .folio-markdown')).not.toBeEmpty();
    await waitRendered(page, 1); // the text comes in slices on a slow machine
  }
}

async function open(page: Page, mode: ViewMode = 'raw', over: Partial<DocOpenPayload> = {}): Promise<void> {
  await openEditorPage(page);
  const payload: DocOpenPayload = { docId: 'd1', displayName: 'notes.md', languageId: 'markdown', newLineEol: 'lf', content: TEXT, version: 1, readOnly: false, ...over };
  await request(page, 'doc.open', payload);
  await waitRendered(page, 1);
  if (mode !== 'raw') await setMode(page, mode);
}

const versionOf = async (page: Page): Promise<number> => ((await request(page, 'doc.getText', { docId: 'd1' })).payload as { version: number }).version;

async function send(page: Page, marks: CommentMark[] = MARKS): Promise<void> {
  await emit(page, 'comments.marks', { docId: 'd1', version: await versionOf(page), marks });
}

async function passage(page: Page): Promise<CommentsPassageResult> {
  const reply = await request(page, 'comments.passage', { docId: 'd1' });
  expect(reply.error).toBeUndefined();
  return reply.payload as CommentsPassageResult;
}

async function write(page: Page, edits: TextEdit[]): Promise<void> {
  const reply = await request(page, 'doc.applyEdits', { docId: 'd1', baseVersion: await versionOf(page), edits, reason: 'reload', highlight: true, keepScroll: true });
  expect(reply.error).toBeUndefined();
}

/** Puts the caret of the editor at a place through the host's own message, then keys can select from there. */
async function caret(page: Page, line: number, column: number): Promise<void> {
  await emit(page, 'view.reveal', { docId: 'd1', line, column });
  await request(page, 'doc.getText', { docId: 'd1' }); // answered after the event was handled
  await expect.poll(() => page.evaluate(() => document.activeElement?.closest('.monaco-editor') !== null)).toBe(true);
}

/** Selects text of the rendered view like a drag from the start of `from` to the end of `to` (backwards: the other way). */
async function selectRendered(page: Page, from: string, to: string, backwards = false): Promise<void> {
  await page.locator('#folio-preview').focus();
  await page.evaluate(
    ([a, b, back]) => {
      const find = (text: string): Text => {
        const walker = document.createTreeWalker(document.querySelector('#folio-preview .folio-markdown') ?? document.body, NodeFilter.SHOW_TEXT);
        for (let n = walker.nextNode(); n !== null; n = walker.nextNode()) if ((n as Text).data.includes(text)) return n as Text;
        throw new Error(`no text ${text}`);
      };
      const [start, end] = [find(a), find(b)];
      const [s, e] = [start.data.indexOf(a), end.data.indexOf(b) + b.length];
      const selection = getSelection();
      if (back) selection?.setBaseAndExtent(end, e, start, s);
      else selection?.setBaseAndExtent(start, s, end, e);
    },
    [from, to, backwards] as const,
  );
}

const marksOf = (page: Page): ReturnType<Page['locator']> => page.locator('#folio-preview .folio-comment-mark');
const activated = (page: Page): Promise<unknown[]> => page.evaluate(() => window.__folioHost.events('comments.activated'));

/** The text of the lines Monaco shows a comment glyph beside. */
async function glyphLines(page: Page): Promise<string[]> {
  return page.evaluate(() => {
    const lines = new Map<string, string>();
    for (const row of document.querySelectorAll<HTMLElement>('.monaco-editor .view-lines .view-line')) lines.set(row.style.top, row.textContent.replaceAll(String.fromCharCode(160), ' '));
    return [...document.querySelectorAll<HTMLElement>('.monaco-editor .folio-comment-glyph')]
      .sort((a, b) => Number.parseFloat(a.style.top) - Number.parseFloat(b.style.top))
      .map((g) => lines.get(g.style.top) ?? '?');
  });
}

/** Each mark of the rendered view: its name and how far its middle is from the middle of the first line of `selector`. */
async function besides(page: Page, name: RegExp, target: ReturnType<Page['locator']>): Promise<void> {
  const button = await page.getByRole('button', { name }).boundingBox();
  const block = await target.boundingBox();
  if (button === null || block === null) throw new Error('not shown');
  const middle = button.y + button.height / 2;
  expect(middle, `${String(name)} beside its block`).toBeGreaterThan(block.y - 2);
  expect(middle, `${String(name)} beside its block`).toBeLessThan(block.y + Math.min(block.height, 60));
  expect(button.x + button.width, `${String(name)} left of the text`).toBeLessThanOrEqual(block.x);
}

test.describe('the passage of the selection', () => {
  test('source view: the exact selection, reversed too, up to column 1 of the next line, after an emoji', async ({ page }) => {
    await open(page);
    await caret(page, 3, 10);
    for (let i = 0; i < 6; i++) await page.keyboard.press('Shift+ArrowRight');
    expect(await passage(page)).toEqual({ version: 1, view: 'editor', range: at(3, 10, 3, 16) });
    for (let i = 0; i < 7; i++) await page.keyboard.press('Shift+ArrowLeft'); // now backwards, over the space and nothing else
    expect(await passage(page)).toEqual({ version: 1, view: 'editor', range: at(3, 9, 3, 10) });
    await page.keyboard.press('Shift+ArrowLeft'); // the emoji is one step and two columns
    expect(await passage(page)).toEqual({ version: 1, view: 'editor', range: at(3, 7, 3, 10) });
    await caret(page, 5, 1);
    await page.keyboard.press('Shift+ArrowDown');
    expect(await passage(page)).toEqual({ version: 1, view: 'editor', range: at(5, 1, 6, 1) });
  });

  test('source view: the caret means its line, an empty line has none; CRLF lines are the same lines', async ({ page }) => {
    await open(page, 'raw', { content: TEXT.replaceAll('\n', '\r\n'), newLineEol: 'crlf' });
    await caret(page, 3, 4);
    expect(await passage(page)).toEqual({ version: 1, view: 'editor', range: at(3, 1, 3, 'Emoji 😀 before the word here.'.length + 1) });
    await caret(page, 4, 1);
    expect(await passage(page)).toEqual({ version: 1, view: 'editor', none: 'emptyLine' });
    await caret(page, 5, 5);
    await page.keyboard.press('Shift+ArrowDown');
    await page.keyboard.type('x'); // the version follows the text
    expect(await passage(page)).toEqual({ version: 2, view: 'editor', range: at(5, 1, 5, 'Two xgraph.'.length + 1) });
  });

  test('rendered view: the lines of the blocks, reversed too, by mouse and keyboard; nothing selected is none', async ({ page }) => {
    await open(page, 'rendered');
    expect(await passage(page)).toEqual({ version: 1, view: 'preview', none: 'noSelection' });
    await selectRendered(page, 'lines', 'lines');
    expect(await passage(page)).toEqual({ version: 1, view: 'preview', range: at(5, 1, 6, 11) });
    await selectRendered(page, 'two', 'inner', true);
    expect(await passage(page)).toEqual({ version: 1, view: 'preview', range: at(9, 1, 10, 10) });
    await selectRendered(page, 'c', 'd');
    // A triple click selects one paragraph up to the start of the next one.
    await page.getByText('Filler 1.', { exact: true }).click({ clickCount: 3 });
    expect(await passage(page)).toEqual({ version: 1, view: 'preview', range: at(23, 1, 23, 10) });
    await page.locator('#folio-preview pre').getByText('answer').dblclick();
    expect(await passage(page)).toEqual({ version: 1, view: 'preview', range: at(18, 1, 21, 4) });
  });

  test('Split: the view the person used last decides', async ({ page }) => {
    await open(page, 'split');
    await caret(page, 1, 3);
    await selectRendered(page, 'lines', 'lines');
    expect((await passage(page)).view).toBe('preview');
    await caret(page, 1, 3);
    expect(await passage(page)).toEqual({ version: 1, view: 'editor', range: at(1, 1, 1, 8) });
    await page.locator('#folio-preview').focus();
    await page.evaluate(() => getSelection()?.removeAllRanges());
    expect(await passage(page)).toEqual({ version: 1, view: 'preview', none: 'noSelection' });
  });

  test('Add Comment is in the context menu of both views, and the selection is still the passage', async ({ page }) => {
    const invoked = (): Promise<unknown[]> => page.evaluate(() => window.__folioHost.events('command.invoke'));
    await open(page, 'split');
    await caret(page, 3, 10);
    for (let i = 0; i < 6; i++) await page.keyboard.press('Shift+ArrowRight');
    await page.keyboard.press('Shift+F10');
    const item = page.locator('.monaco-menu').getByText('Add Comment', { exact: true });
    await item.waitFor();
    // Monaco's menu ignores a click in its first moments (it could be the end of the press that opened it).
    await expect(async () => {
      if (await item.isVisible()) await item.click();
      expect(await invoked()).toEqual([{ commandId: 'edit.addComment' }]);
    }).toPass({ intervals: [300] });
    expect(await passage(page)).toEqual({ version: 1, view: 'editor', range: at(3, 10, 3, 16) });

    await selectRendered(page, 'Two', 'one'); // a right click beside the selection would drop it, as everywhere in the browser
    await page.locator('#folio-preview').getByText('Two lines of one').click({ button: 'right', position: { x: 30, y: 8 } });
    await page.getByRole('menuitem', { name: 'Add Comment' }).click();
    await expect.poll(invoked).toHaveLength(2);
    expect(await passage(page)).toEqual({ version: 1, view: 'preview', range: at(5, 1, 6, 11) });
  });

  test('a CSV table, an open diff, an open version and another document have none', async ({ page }) => {
    await open(page);
    expect((await request(page, 'comments.passage', { docId: 'other' })).error?.code).toBe('not_found');
    await request(page, 'diff.open', { docId: 'd1', diskText: 'other' });
    expect((await passage(page)).none).toBe('diffOpen');
    await request(page, 'history.openVersion', { docId: 'd1', version: { text: 'old', label: 'yesterday', languageId: 'plaintext' } });
    expect((await passage(page)).none).toBe('versionOpen');
    await emit(page, 'history.close', { docId: 'd1' });
    await emit(page, 'diff.close', { docId: 'd1' });
    expect((await passage(page)).range).toBeDefined();
    await request(page, 'doc.open', { docId: 'd2', displayName: 'a.csv', languageId: 'csv', newLineEol: 'lf', content: 'a,b\n1,2\n', version: 1, readOnly: false });
    await emit(page, 'view.setMode', { docId: 'd2', mode: 'rendered' });
    await expect(page.locator('#folio-preview table')).toBeVisible();
    expect((await request(page, 'comments.passage', { docId: 'd2' })).payload).toEqual({ version: 1, view: 'preview', none: 'notSupported' });
  });
});

test.describe('marks in the source view', () => {
  test('a glyph on the first line and a tint of the passage; they move with typing above and go with an empty set', async ({ page }) => {
    await open(page);
    await send(page);
    await expect.poll(() => glyphLines(page)).toEqual(['Emoji 😀 before the word here.', 'Two lines of one', '  - inner', '| c | d |', 'const answer = 42;', 'const other = 43;']);
    await expect(page.locator('.monaco-editor .folio-comment-passage').first()).toBeVisible();
    await caret(page, 1, 1);
    await page.keyboard.type('new line');
    await page.keyboard.press('Enter');
    await expect.poll(() => glyphLines(page)).toEqual(['Emoji 😀 before the word here.', 'Two lines of one', '  - inner', '| c | d |', 'const answer = 42;', 'const other = 43;']);
    await emit(page, 'comments.marks', { docId: 'd1', version: 1, marks: [mark('old', at(1))] }); // for the text before the typing
    await expect.poll(() => glyphLines(page)).toHaveLength(6);
    await emit(page, 'comments.marks', { docId: 'd1', version: 1, marks: [] });
    await expect(page.locator('.monaco-editor .folio-comment-glyph')).toHaveCount(0);
    await expect(page.locator('.monaco-editor .folio-comment-passage')).toHaveCount(0);
  });

  test('the margin for the glyphs is there only while there are comments', async ({ page }) => {
    await open(page);
    // By its role too: where Monaco types into a textarea (WebKit), its cover gets the class while the margin is there.
    const margin = async (): Promise<number> => (await page.locator('.monaco-editor .margin[role="presentation"]').boundingBox())?.width ?? 0;
    const before = await margin();
    await send(page);
    await expect.poll(margin).toBeGreaterThan(before + 10);
    await send(page, []);
    await expect.poll(margin).toBe(before);
  });

  test('typing at the edges of a passage does not make it longer, and a deleted one keeps its glyph', async ({ page }) => {
    await open(page);
    await send(page, [mark('a', at(1, 3, 1, 8)), mark('gone', at(5, 1, 5, 1), { kind: 'changed' })]);
    await expect.poll(() => glyphLines(page)).toEqual(['# Title', 'Two lines of one']);
    const width = async (): Promise<number> => Math.round((await page.locator('.monaco-editor .folio-comment-passage').boundingBox())?.width ?? 0);
    await expect(page.locator('.monaco-editor .folio-comment-passage')).toHaveCount(1); // an empty range has nothing to tint
    const before = await width();
    await caret(page, 1, 8);
    await page.keyboard.type('more');
    await caret(page, 1, 3);
    await page.keyboard.type('more');
    await expect.poll(() => glyphLines(page)).toEqual(['# moreTitlemore', 'Two lines of one']);
    expect(await width()).toBe(before);
  });

  test('a click on the glyph names the comments of that line; a click elsewhere in the margin does not', async ({ page }) => {
    await open(page);
    await send(page, [...MARKS, mark('emoji2', at(3, 1, 3, 6))]);
    await expect.poll(() => glyphLines(page)).toHaveLength(6);
    const first = await page.locator('.monaco-editor .folio-comment-glyph').evaluateAll((els) => {
      const top = [...els].sort((a, b) => a.getBoundingClientRect().top - b.getBoundingClientRect().top)[0]?.getBoundingClientRect();
      return top === undefined ? { x: 0, y: 0, h: 0 } : { x: top.x + top.width / 2, y: top.y + top.height / 2, h: top.height };
    });
    await page.mouse.click(first.x, first.y);
    expect(await activated(page)).toEqual([{ docId: 'd1', ids: ['emoji2', 'emoji'] }]);
    await page.mouse.click(first.x, first.y + first.h);
    expect(await activated(page)).toHaveLength(1);
  });
});

test.describe('marks in the rendered view', () => {
  test('stand beside the paragraph, list item, table row and code block; two on one block are one mark with a count', async ({ page }) => {
    await open(page, 'rendered');
    await send(page);
    await expect(marksOf(page)).toHaveCount(5);
    const pane = page.locator('#folio-preview');
    await besides(page, /^Comment: Emoji 😀 before/, pane.locator('p').first());
    await besides(page, /^Comment: Two lines of one paragraph\./, pane.locator('p').nth(1));
    await besides(page, /^Comment: inner/, pane.locator('li li'));
    await besides(page, /^Comment, text changed: c d/, pane.locator('tr').nth(1));
    await besides(page, /^2 comments, 1 place not certain: const answer/, pane.locator('pre').first());
    await expect(marksOf(page).nth(4)).toHaveAttribute('data-count', '2');
    await marksOf(page).nth(4).click();
    expect(await activated(page)).toEqual([{ docId: 'd1', ids: ['code1', 'code2'] }]);
  });

  test('change neither the layout, nor the scroll height, the outline or the render state', async ({ page }) => {
    await open(page, 'rendered');
    const measure = (): Promise<unknown> =>
      page.evaluate(() => {
        const pane = document.getElementById('folio-preview');
        const article = pane?.querySelector('article');
        return {
          height: pane?.scrollHeight,
          width: pane?.scrollWidth,
          html: article?.innerHTML,
          tops: [...(article?.children ?? [])].map((e) => e.getBoundingClientRect().top),
          outline: document.querySelector('.folio-outline')?.textContent,
          state: document.documentElement.dataset['folioRenderState'],
        };
      });
    const before = await measure();
    await send(page, [...MARKS, mark('end', at(83, 1, 83, 9))]);
    await expect(marksOf(page)).toHaveCount(6);
    expect(await measure()).toEqual(before);
  });

  test('a passage over several blocks has a line down to the last one', async ({ page }) => {
    await open(page, 'rendered');
    await send(page, [mark('long', at(3, 1, 11, 8))]);
    await expect(marksOf(page)).toHaveCount(1);
    const rail = await page.locator('.folio-comment-rail').boundingBox();
    const last = await page.locator('#folio-preview li', { hasText: 'three' }).boundingBox();
    expect(Math.abs((rail?.y ?? 0) + (rail?.height ?? 0) - ((last?.y ?? 0) + (last?.height ?? 0)))).toBeLessThan(2);
  });

  test('follow typing, an outside reload, the zoom and a switch of the view', async ({ page }) => {
    await open(page, 'split');
    await send(page);
    await expect(marksOf(page)).toHaveCount(5);
    const inner = page.locator('#folio-preview li li');
    await caret(page, 1, 8);
    await page.keyboard.press('Enter');
    await page.keyboard.press('Enter');
    await page.keyboard.type('More text');
    await expect(page.getByText('More text').last()).toBeVisible();
    await expect(page.locator('#folio-preview')).toHaveAttribute('data-folio-preview-version', String(await versionOf(page)));
    await besides(page, /^Comment: inner/, inner);
    // Another program writes above them. The host sends new places after it; until then the old ones moved along.
    await write(page, [{ range: at(1, 1, 1, 1), text: 'Outside\n\nwrite\n\n' }]);
    await expect(page.locator('#folio-preview')).toHaveAttribute('data-folio-preview-version', String(await versionOf(page)));
    await expect(marksOf(page)).toHaveCount(5);
    await besides(page, /^Comment: inner/, inner);
    await emit(page, 'view.setZoom', { docId: 'd1', zoom: 1.5 });
    await expect.poll(async () => Math.round((await marksOf(page).first().boundingBox())?.height ?? 0)).toBe(36);
    await besides(page, /^Comment: inner/, inner);
    await setMode(page, 'raw');
    await expect(page.locator('.monaco-editor .folio-comment-glyph').first()).toBeVisible();
    await setMode(page, 'rendered');
    await expect(marksOf(page)).toHaveCount(5);
    // The marks are in the page before the view is laid out again and get their places a frame later: wait for the places.
    await expect(() => besides(page, /^Comment: inner/, inner)).toPass({ timeout: 5000 });
  });

  test('are reached with one Tab, moved between with the arrows and opened with Enter', async ({ page }) => {
    await open(page, 'rendered', { content: `${TEXT}\n[a link](https://example.com)\n` });
    await send(page);
    await expect(marksOf(page)).toHaveCount(5);
    await page.locator('#folio-preview').focus();
    await page.keyboard.press('Tab');
    await expect(marksOf(page).first()).toBeFocused();
    await expect(page.getByRole('toolbar', { name: 'Comments' })).toHaveCount(1);
    await page.keyboard.press('ArrowDown');
    await page.keyboard.press('ArrowDown');
    await expect(marksOf(page).nth(2)).toBeFocused();
    await page.keyboard.press('Enter');
    expect(await activated(page)).toEqual([{ docId: 'd1', ids: ['inner'] }]);
    await page.keyboard.press('Tab');
    expect(await page.evaluate(() => document.activeElement?.closest('.folio-comment-marks') === null)).toBe(true);
    await page.keyboard.press('Shift+Tab');
    await expect(marksOf(page).nth(2)).toBeFocused();
  });

  test('are not in a copy, an export, a print or what Find looks through', async ({ page }) => {
    await open(page, 'rendered');
    const exportHtml = async (): Promise<string> => ((await request(page, 'export.html', { docId: 'd1' })).payload as ExportHtmlResult).html;
    const plain = await exportHtml();
    await send(page);
    await expect(marksOf(page)).toHaveCount(5);
    const html = await exportHtml();
    expect(html).toBe(plain);
    // The style sheets name the marks nowhere either.
    expect(html).not.toContain('folio-comment');
    await page.locator('#folio-preview').focus();
    await request(page, 'editor.edit', { docId: 'd1', command: 'selectAll' });
    const copy = (await request(page, 'clipboard.richSelection', { docId: 'd1' })).payload as { html: string; text: string };
    expect(copy.html).toContain('answer');
    expect(copy.html).not.toMatch(/folio-comment|<button/);
    expect(await page.evaluate(() => getSelection()?.toString().includes('omment'))).toBe(false);
    await page.emulateMedia({ media: 'print' });
    await expect(marksOf(page).first()).toBeHidden();
  });

  test('keep their shapes and system colours in forced colours', async ({ page }) => {
    await page.emulateMedia({ forcedColors: 'active' });
    await open(page, 'split');
    await send(page);
    await expect(marksOf(page)).toHaveCount(5);
    await expect(page.locator('.monaco-editor .folio-comment-glyph').first()).toBeVisible();
    const looks = await page.evaluate(() => {
      const probe = document.createElement('div');
      document.body.append(probe);
      const system = (name: string): string => {
        probe.style.color = name;
        return getComputedStyle(probe).color;
      };
      const icon = (selector: string): { colour: string; mask: string } => {
        const el = document.querySelector(selector);
        const style = el === null ? undefined : getComputedStyle(el, '::before');
        return { colour: style?.backgroundColor ?? '', mask: style?.maskImage ?? '' };
      };
      return {
        text: system('ButtonText'),
        canvasText: system('CanvasText'),
        found: icon('.folio-comment-mark[data-look="found"]'),
        changed: icon('.folio-comment-mark[data-look="changed"]'),
        uncertain: icon('.folio-comment-mark[data-look="uncertain"]'),
        glyph: icon('.monaco-editor .folio-comment-glyph'),
      };
    });
    expect(looks.found.colour).toBe(looks.text);
    expect(looks.glyph.colour).toBe(looks.canvasText);
    expect(new Set([looks.found.mask, looks.changed.mask, looks.uncertain.mask]).size).toBe(3);
    expect(looks.found.mask).toContain('svg');
  });
});
