/**
 * Lasting change marks (folio-d64.2.1, ADR 0834): the built page under the app origin, the fake host sending
 * `doc.applyEdits { reason: 'reload', highlight: true }` with the `editor.changeMarks` setting, real Monaco and the real preview.
 * The 1.8 s flash itself (`fade`) is covered by reload.spec.ts and csvReload.spec.ts.
 */
import AxeBuilder from '@axe-core/playwright';
import { expect, test, type Page } from '@playwright/test';
import type { ChangeMarksMode, DocOpenPayload, HelloResult, TextEdit, ViewMode, ViewStatePayload } from '../../src/bridge/protocol';
import { DEFAULT_HELLO, openEditorPage, waitRendered } from './harness';
import { DOCUMENT_END, DOCUMENT_START } from './keys';

/** `# Title`, then 40 one-line paragraphs: paragraph N is on line 2N + 1. */
const PARAGRAPHS = 40;
const BASE = ['# Title', '', ...Array.from({ length: PARAGRAPHS }, (_, i) => `Paragraph ${String(i + 1)} text.\n`)].join('\n');
const lineOf = (n: number): number => 2 * n + 1;
const lengthOf = (n: number): number => `Paragraph ${String(n)} text.`.length;

const helloWith = (mode?: ChangeMarksMode, theme?: Partial<HelloResult['theme']>): HelloResult => ({
  ...DEFAULT_HELLO,
  theme: { ...DEFAULT_HELLO.theme, reducedMotion: false, ...theme },
  settings: { ...DEFAULT_HELLO.settings, ...(mode === undefined ? {} : { changeMarks: mode }) },
});

async function request(page: Page, type: string, payload: unknown): Promise<{ payload?: unknown; error?: { code: string; message: string } }> {
  return page.evaluate(([t, p]) => window.__folioHost.request(t, p), [type, payload] as const);
}

async function emit(page: Page, type: string, payload: unknown): Promise<void> {
  await page.evaluate(([t, p]) => window.__folioHost.emit(t, p), [type, payload] as const);
}

async function open(page: Page, mode: ViewMode = 'raw', content = BASE): Promise<void> {
  const payload: DocOpenPayload = { docId: 'd1', displayName: 'notes.md', languageId: 'markdown', newLineEol: 'lf', content, version: 1, readOnly: false };
  await request(page, 'doc.open', payload);
  await waitRendered(page, 1);
  if (mode !== 'raw') {
    await emit(page, 'view.setMode', { docId: 'd1', mode });
    await expect(page.locator('#folio-preview .folio-markdown')).not.toBeEmpty();
  }
}

async function write(page: Page, edits: TextEdit[], reason: 'reload' | 'revert' = 'reload', highlight = true): Promise<void> {
  const current = ((await request(page, 'doc.getText', { docId: 'd1' })).payload as { version: number }).version;
  const reply = await request(page, 'doc.applyEdits', { docId: 'd1', baseVersion: current, edits, reason, highlight, keepScroll: true });
  expect(reply.error).toBeUndefined();
}

const replaceLine = (line: number, oldLength: number, text: string): TextEdit => ({ range: { startLine: line, startColumn: 1, endLine: line, endColumn: oldLength + 1 }, text });
const replaceParagraph = (n: number, text: string): TextEdit => replaceLine(lineOf(n), lengthOf(n), text);

/** The texts of the lines Monaco marks (flash or steady), in the viewport. */
async function markedLines(page: Page, selector = '.folio-host-mark'): Promise<string[]> {
  return page.evaluate((sel) => {
    const lines = new Map<string, string>();
    for (const row of document.querySelectorAll<HTMLElement>('.monaco-editor .view-lines .view-line')) lines.set(row.style.top, row.textContent.replaceAll(String.fromCharCode(160), ' '));
    const out: { top: number; text: string }[] = [];
    for (const el of document.querySelectorAll(`.monaco-editor .view-overlays ${sel}`)) {
      const top = el.closest<HTMLElement>('[style*="top"]')?.style.top;
      out.push({ top: Number.parseFloat(top ?? '0'), text: top === undefined ? '?' : (lines.get(top) ?? '?') });
    }

    // The overlay elements are not kept in line order.
    return out.sort((a, b) => a.top - b.top).map((o) => o.text);
  }, selector);
}

const renderedMarks = (page: Page): Promise<string[]> =>
  page.locator('#folio-preview [data-folio-changed]').evaluateAll((els) => els.map((e) => e.textContent.trim()));

const counts = async (page: Page): Promise<number[]> =>
  ((await page.evaluate(() => window.__folioHost.events('changeMarks.count'))) as { docId: string; count: number }[]).map((e) => e.count);

async function cursorLine(page: Page): Promise<number> {
  await page.waitForTimeout(350); // view.state is throttled (200 ms)
  const states = (await page.evaluate(() => window.__folioHost.events('view.state'))) as ViewStatePayload[];
  return states.at(-1)?.state.cursor.line ?? 0;
}

const announcer = (page: Page): ReturnType<Page['locator']> => page.locator('#folio-live-announcer');

test.describe('lasting marks in the raw view', () => {
  test('untilNextWrite (the default): the marks outlive the 1.8 s fade as steady marks, a new write replaces them, Escape clears', async ({ page }) => {
    const env = await openEditorPage(page, { hello: helloWith() });
    await open(page);
    await write(page, [replaceParagraph(2, 'Paragraph 2 rewritten.'), replaceParagraph(5, 'Paragraph 5 rewritten.')]);
    await expect.poll(() => markedLines(page)).toEqual(['Paragraph 2 rewritten.', 'Paragraph 5 rewritten.']);
    await expect(page.locator('.folio-host-mark-new')).toHaveCount(2);
    // After the fade they stay, without the fade class.
    await expect(page.locator('.folio-host-mark-new')).toHaveCount(0, { timeout: 5000 });
    expect(await markedLines(page)).toEqual(['Paragraph 2 rewritten.', 'Paragraph 5 rewritten.']);
    await page.waitForTimeout(1500);
    expect(await markedLines(page)).toEqual(['Paragraph 2 rewritten.', 'Paragraph 5 rewritten.']);

    await write(page, [replaceParagraph(8, 'Paragraph 8 rewritten.')]);
    await expect.poll(() => markedLines(page)).toEqual(['Paragraph 8 rewritten.']);

    await page.locator('.monaco-editor textarea').first().focus();
    await page.keyboard.press('Escape');
    await expect(page.locator('.folio-host-mark')).toHaveCount(0);
    expect(await counts(page)).toEqual([2, 1, 0]);
    expect(env.errors).toEqual([]);
  });

  test('untilCleared: marks add up, follow later writes, and are dropped when a later write deletes their lines', async ({ page }) => {
    await openEditorPage(page, { hello: helloWith('untilCleared') });
    await open(page);
    await write(page, [replaceParagraph(2, 'Two.'), replaceParagraph(10, 'Ten.')]);
    // Another write: two lines are added above everything (the new lines are marked), and paragraph 10's lines are deleted.
    await write(page, [
      { range: { startLine: 1, startColumn: 1, endLine: 1, endColumn: 1 }, text: 'Intro\n\n' },
      { range: { startLine: lineOf(10), startColumn: 1, endLine: lineOf(10) + 2, endColumn: 1 }, text: '' },
    ]);
    // 'Two.' moved down two lines and is still marked; 'Ten.' is gone with its mark. The new write marks the two inserted lines
    // and, for the deletion, the line the deleted text started at (ADR 0355), which now holds paragraph 11.
    await expect.poll(() => markedLines(page)).toEqual(['Intro', '', 'Two.', 'Paragraph 11 text.']);
    expect(await counts(page)).toEqual([2, 3]);
    await page.waitForTimeout(100);
    await write(page, [replaceParagraph(8, 'Eight.')]); // the two lines added and two removed above cancel out
    await expect.poll(() => markedLines(page)).toEqual(['Intro', '', 'Two.', 'Eight.', 'Paragraph 11 text.']);
    expect(await counts(page)).toEqual([2, 3, 4]);
    await emit(page, 'editor.action', { docId: 'd1', action: 'clearChangeMarks' });
    await expect(page.locator('.folio-host-mark')).toHaveCount(0);
    expect((await counts(page)).at(-1)).toBe(0);
  });

  test('fade: nothing stays and nothing is counted', async ({ page }) => {
    await openEditorPage(page, { hello: helloWith('fade') });
    await open(page);
    await write(page, [replaceParagraph(2, 'Two.')]);
    await expect(page.locator('.folio-host-change')).toHaveCount(1);
    await expect(page.locator('.folio-host-change')).toHaveCount(0, { timeout: 5000 });
    await expect(page.locator('.folio-host-mark')).toHaveCount(0);
    expect(await counts(page)).toEqual([]);
    await expect(announcer(page)).toHaveText('1 place changed outside Folio');
  });

  test('the user typing drops the raw marks; Revert and a new doc.open drop them too', async ({ page }) => {
    await openEditorPage(page, { hello: helloWith() });
    await open(page);
    await write(page, [replaceParagraph(2, 'Two.'), replaceParagraph(5, 'Five.')]);
    await expect.poll(() => markedLines(page)).toEqual(['Two.', 'Five.']);
    await page.locator('.monaco-editor .view-lines').click();
    await page.keyboard.press(DOCUMENT_END);
    await page.keyboard.insertText('x');
    await expect(page.locator('.folio-host-mark')).toHaveCount(0);
    await page.keyboard.press(DOCUMENT_START);

    await write(page, [replaceParagraph(3, 'Three.')]);
    await expect.poll(() => markedLines(page)).toEqual(['Three.']);
    await write(page, [replaceParagraph(4, 'Four.')], 'revert');
    await expect(page.locator('.folio-host-mark')).toHaveCount(0);

    await write(page, [replaceParagraph(6, 'Six.')]);
    await expect.poll(() => markedLines(page)).toEqual(['Six.']);
    await request(page, 'doc.open', { docId: 'd1', displayName: 'notes.md', languageId: 'markdown', newLineEol: 'lf', content: BASE, version: 1, readOnly: false });
    await expect(page.locator('.folio-host-mark')).toHaveCount(0);
    expect((await counts(page)).at(-1)).toBe(0);
  });

  test('F8 and Shift+F8 go to the next and previous marked change and wrap', async ({ page }) => {
    await openEditorPage(page, { hello: helloWith() });
    await open(page);
    await write(page, [replaceParagraph(3, 'Three.'), replaceParagraph(10, 'Ten.'), replaceParagraph(30, 'Thirty.')]);
    await page.locator('.monaco-editor textarea').first().focus();
    await page.keyboard.press(DOCUMENT_START);
    // One press, then the line it must reach: waited for, because a slow machine reports the caret late.
    const visit = async (key: string, line: number): Promise<void> => {
      await page.keyboard.press(key);
      await expect.poll(() => cursorLine(page), `the line after ${key}`).toBe(line);
    };
    await visit('F8', lineOf(3));
    await visit('F8', lineOf(10));
    await visit('F8', lineOf(30));
    await visit('F8', lineOf(3)); // wraps
    await visit('Shift+F8', lineOf(30)); // wraps back
    await visit('Shift+F8', lineOf(10));
    // The line is brought into view.
    await expect.poll(() => markedLines(page)).toContain('Ten.');
  });

  test('the host actions nextChange and previousChange step like F8 and Shift+F8 (View menu), once each', async ({ page }) => {
    await openEditorPage(page, { hello: helloWith() });
    await open(page);
    await write(page, [replaceParagraph(3, 'Three.'), replaceParagraph(10, 'Ten.'), replaceParagraph(30, 'Thirty.')]);
    await page.locator('.monaco-editor textarea').first().focus();
    await page.keyboard.press(DOCUMENT_START);
    const act = async (action: string): Promise<number> => {
      await emit(page, 'editor.action', { docId: 'd1', action });
      return cursorLine(page);
    };
    const step = async (action: string, line: number): Promise<void> => {
      await emit(page, 'editor.action', { docId: 'd1', action });
      await expect.poll(() => cursorLine(page), `the line after ${action}`).toBe(line);
    };
    await expect.poll(() => act('nextChange')).toBe(lineOf(3));
    await step('nextChange', lineOf(10));
    await step('previousChange', lineOf(3));
    await step('previousChange', lineOf(30)); // wraps
  });

  for (const was of ['narrower', 'hidden']) {
    test(`firstChange reaches the mark in a page that was ${was} until follow mode shows it, with smooth scrolling on`, async ({ page }) => {
      await openEditorPage(page, { hello: helloWith() });
      await open(page);
      await write(page, [replaceParagraph(38, 'Paragraph 38 rewritten.')]);
      const line = page.locator('.monaco-editor .view-line', { hasText: 'Paragraph 38 rewritten.' });
      await expect(line).toHaveCount(0);
      const editorWidth = async (): Promise<number> => (await page.locator('.monaco-editor').first().boundingBox())?.width ?? 0;
      await page.locator('#app').evaluate((app, hidden) => { app.style.setProperty(hidden ? 'display' : 'width', hidden ? 'none' : '60vw'); }, was === 'hidden');
      await expect.poll(editorWidth).toBeLessThan(800);
      await page.locator('#app').evaluate((app) => {
        for (const p of ['display', 'width']) app.style.removeProperty(p);
        void window.__folioHost.emit('editor.action', { docId: 'd1', action: 'firstChange' });
      });
      await expect.poll(editorWidth).toBeGreaterThan(1000);
      // Longer than a glide takes (125 ms): nothing moves it away again.
      await page.waitForTimeout(500);
      await expect(line).toBeInViewport();
      // In the middle, not at an edge of the view the page had before.
      const pane = await page.locator('.monaco-editor').first().boundingBox();
      const at = await line.boundingBox();
      if (pane === null || at === null) throw new Error('no editor');
      expect(Math.abs(at.y + at.height / 2 - pane.height / 2)).toBeLessThan(pane.height / 4);
    });
  }

  test('the host action firstChange (follow mode, ADR 0835) goes to the first mark wherever the caret is, and waits for marks still on their way', async ({ page }) => {
    await openEditorPage(page, { hello: helloWith() });
    await open(page);
    await write(page, [replaceParagraph(3, 'Three.'), replaceParagraph(10, 'Ten.'), replaceParagraph(30, 'Thirty.')]);
    await page.locator('.monaco-editor textarea').first().focus();
    await page.keyboard.press(DOCUMENT_END); // below every mark: F8 would wrap to the first, nextChange from the 10th would not
    await emit(page, 'editor.action', { docId: 'd1', action: 'nextChange' });
    await emit(page, 'editor.action', { docId: 'd1', action: 'nextChange' });
    await emit(page, 'editor.action', { docId: 'd1', action: 'firstChange' });
    await expect.poll(() => cursorLine(page)).toBe(lineOf(3));

    // Marks that arrive after the action (the reload is still being applied when follow mode asks) are found by its retries.
    await emit(page, 'editor.action', { docId: 'd1', action: 'clearChangeMarks' });
    await page.keyboard.press(DOCUMENT_END);
    await emit(page, 'editor.action', { docId: 'd1', action: 'firstChange' });
    await write(page, [replaceParagraph(7, 'Seven.'), replaceParagraph(20, 'Twenty.')]);
    await expect.poll(() => cursorLine(page)).toBe(lineOf(7));
  });

  test('only the user\'s own input reports view.userActive (throttled); a host reload and a go-to-mark do not', async ({ page }) => {
    await openEditorPage(page, { hello: helloWith() });
    await open(page);
    const active = (): Promise<number> => page.evaluate(() => window.__folioHost.events('view.userActive').length);
    await write(page, [replaceParagraph(3, 'Three.'), replaceParagraph(30, 'Thirty.')]);
    await emit(page, 'editor.action', { docId: 'd1', action: 'firstChange' });
    await emit(page, 'editor.action', { docId: 'd1', action: 'nextChange' });
    await page.waitForTimeout(400);
    expect(await active()).toBe(0);

    await page.mouse.move(300, 200);
    await page.mouse.wheel(0, 300);
    await expect.poll(active).toBe(1);
    // A burst is one event per second, not one per wheel tick or key.
    await page.mouse.wheel(0, 300);
    await page.keyboard.press('PageDown');
    await page.waitForTimeout(300);
    expect(await active()).toBe(1);
    await page.waitForTimeout(1000);
    await page.keyboard.press('PageDown');
    await expect.poll(active).toBe(2);
    const events = (await page.evaluate(() => window.__folioHost.events('view.userActive'))) as { docId: string }[];
    expect(events.every((e) => e.docId === 'd1' && Object.keys(e).length === 1)).toBe(true);
  });

  test('a mark plays the fade first (animation) and with reduced motion is steady at once', async ({ page }) => {
    await openEditorPage(page, { hello: helloWith(undefined, { reducedMotion: false }) });
    await page.emulateMedia({ reducedMotion: 'no-preference' });
    await open(page);
    await write(page, [replaceParagraph(2, 'Two.')]);
    const animation = (): Promise<string> => page.locator('.folio-host-mark').first().evaluate((e) => getComputedStyle(e).animationName);
    await expect.poll(animation).toBe('folio-changed-settle');
    await expect.poll(animation, { timeout: 5000 }).toBe('none');
    const background = (): Promise<string> => page.locator('.folio-host-mark').first().evaluate((e) => getComputedStyle(e).backgroundColor);
    await expect.poll(background).toBe('rgba(255, 200, 0, 0.14)');

    await page.emulateMedia({ reducedMotion: 'reduce' });
    await write(page, [replaceParagraph(3, 'Three.')]);
    await expect(page.locator('.folio-host-mark').first()).toBeAttached();
    await expect.poll(animation).toBe('none');
    await expect.poll(background).toBe('rgba(255, 200, 0, 0.14)');
  });

  for (const [mode, tint] of [
    ['light', 'rgba(255, 200, 0, 0.14)'],
    ['dark', 'rgba(255, 200, 0, 0.1)'],
    ['highContrast', 'rgba(0, 0, 0, 0)'],
  ] as const) {
    test(`the steady mark uses the ${mode} theme variables`, async ({ page }) => {
      await openEditorPage(page, { hello: helloWith(undefined, { mode, reducedMotion: true }) });
      await open(page);
      await write(page, [replaceParagraph(2, 'Two.')]);
      await expect(page.locator('.folio-host-mark').first()).toBeAttached();
      await expect.poll(() => page.locator('.folio-host-mark').first().evaluate((e) => getComputedStyle(e).backgroundColor)).toBe(tint);
      if (mode === 'highContrast') await expect.poll(() => page.locator('.folio-host-mark').first().evaluate((e) => getComputedStyle(e).boxShadow)).not.toBe('none');
      // The margin bar is there in every theme.
      await expect(page.locator('.folio-host-change-margin').first()).toBeAttached();
    });
  }

  test('forced colors (Windows high contrast): an outline, no tint', async ({ page }) => {
    await openEditorPage(page, { hello: helloWith(undefined, { reducedMotion: true }) });
    await page.emulateMedia({ forcedColors: 'active' });
    await open(page);
    await write(page, [replaceParagraph(2, 'Two.')]);
    await expect(page.locator('.folio-host-mark').first()).toBeAttached();
    expect(await page.locator('.folio-host-mark').first().evaluate((e) => getComputedStyle(e).outlineStyle)).toBe('solid');
  });
});

test.describe('lasting marks in the rendered view', () => {
  test('blocks stay marked (steady) until the next write; the description, the count and the announcement', async ({ page }) => {
    await openEditorPage(page, { hello: helloWith() });
    await open(page, 'rendered');
    await write(page, [replaceParagraph(2, 'Paragraph 2 rewritten.'), replaceParagraph(4, 'Paragraph 4 rewritten.')]);
    await expect.poll(() => renderedMarks(page)).toEqual(['Paragraph 2 rewritten.', 'Paragraph 4 rewritten.']);
    await expect(page.locator('#folio-preview .folio-changed-new')).toHaveCount(2);
    await expect(page.locator('#folio-preview .folio-changed-new')).toHaveCount(0, { timeout: 5000 });
    await page.waitForTimeout(1500);
    expect(await renderedMarks(page)).toEqual(['Paragraph 2 rewritten.', 'Paragraph 4 rewritten.']);
    // Described for assistive technology.
    const marked = page.locator('#folio-preview [data-folio-changed]').first();
    const id = await marked.getAttribute('aria-describedby');
    expect(id).toBeTruthy();
    await expect(page.locator(`#${id ?? ''}`)).toHaveText('Changed outside Folio', { useInnerText: false });
    // One announcement per write, and the count for the status bar.
    await expect(announcer(page)).toHaveText('2 places changed outside Folio');
    expect(await counts(page)).toEqual([2]);

    await write(page, [replaceParagraph(7, 'Paragraph 7 rewritten.')]);
    await expect.poll(() => renderedMarks(page)).toEqual(['Paragraph 7 rewritten.']);
    await expect(announcer(page)).toHaveText('1 place changed outside Folio');
    expect(await counts(page)).toEqual([2, 1]);
  });

  test('untilCleared in the rendered view: marks of earlier writes stay and follow the text', async ({ page }) => {
    await openEditorPage(page, { hello: helloWith('untilCleared') });
    await open(page, 'rendered');
    await write(page, [replaceParagraph(2, 'Paragraph 2 rewritten.')]);
    await expect.poll(() => renderedMarks(page)).toEqual(['Paragraph 2 rewritten.']);
    // Two lines are added above, then another paragraph changes.
    await write(page, [{ range: { startLine: 1, startColumn: 1, endLine: 1, endColumn: 1 }, text: 'Intro\n\n' }]);
    await expect.poll(() => renderedMarks(page)).toEqual(['Intro', 'Paragraph 2 rewritten.']);
    await write(page, [{ range: { startLine: lineOf(6) + 2, startColumn: 1, endLine: lineOf(6) + 2, endColumn: lengthOf(6) + 1 }, text: 'Paragraph 6 rewritten.' }]);
    await expect.poll(() => renderedMarks(page)).toEqual(['Intro', 'Paragraph 2 rewritten.', 'Paragraph 6 rewritten.']);
    expect((await counts(page)).at(-1)).toBe(3);
    await emit(page, 'editor.action', { docId: 'd1', action: 'clearChangeMarks' });
    await expect.poll(() => renderedMarks(page)).toEqual([]);
  });

  test('typing keeps the marks of blocks the user did not touch and drops the touched one', async ({ page }) => {
    await openEditorPage(page, { hello: helloWith() });
    await open(page, 'split');
    await write(page, [replaceParagraph(2, 'Paragraph 2 rewritten.'), replaceParagraph(5, 'Paragraph 5 rewritten.')]);
    await expect.poll(() => renderedMarks(page)).toEqual(['Paragraph 2 rewritten.', 'Paragraph 5 rewritten.']);
    // Type at the end of the paragraph 5 line.
    await page.locator('.monaco-editor .view-lines').click();
    await page.keyboard.press(DOCUMENT_START);
    for (let i = 0; i < lineOf(5) - 1; i++) await page.keyboard.press('ArrowDown');
    await page.keyboard.press('End');
    await page.keyboard.insertText('!');
    await expect.poll(() => renderedMarks(page)).toEqual(['Paragraph 2 rewritten.']);
    await expect(page.locator('.folio-host-mark')).toHaveCount(0);
    expect((await counts(page)).at(-1)).toBe(1);
  });

  test('a deletion between two blocks puts a separator there without moving a block; Escape removes it', async ({ page }) => {
    await openEditorPage(page, { hello: helloWith() });
    await open(page, 'rendered');
    const tops = (): Promise<number[]> => page.locator('#folio-preview .folio-markdown > p').evaluateAll((ps) => ps.slice(0, 6).map((p) => Math.round(p.getBoundingClientRect().top)));
    const before = await tops();
    // Delete paragraph 3 and the blank line before it: the reload's line run falls on the blank line left between 2 and 4.
    await write(page, [{ range: { startLine: lineOf(3) - 1, startColumn: 1, endLine: lineOf(3) + 1, endColumn: 1 }, text: '' }]);
    const sep = page.locator('#folio-preview .folio-markdown > [role="separator"]');
    await expect(sep).toHaveCount(1);
    await expect(sep).toHaveAttribute('aria-label', 'Content removed here');
    await expect(sep).toHaveAttribute('data-folio-removed', 'true');
    expect(await sep.evaluate((e) => e.nextElementSibling?.textContent.trim())).toBe('Paragraph 4 text.');
    expect(await sep.evaluate((e) => e.previousElementSibling?.textContent.trim())).toBe('Paragraph 2 text.');
    expect(await renderedMarks(page)).toEqual([]);
    expect(await counts(page)).toEqual([1]);
    // It is zero-height and collapses its margins: the blocks sit where they sit without it.
    const withSeparator = await tops();
    expect(await sep.evaluate((e) => e.getBoundingClientRect().height)).toBe(0);
    expect(await sep.evaluate((e) => getComputedStyle(e, '::before').borderTopStyle)).toBe('dashed');
    await page.locator('#folio-preview').focus();
    await page.keyboard.press('Escape');
    await expect(sep).toHaveCount(0);
    const withoutSeparator = await tops();
    expect(withSeparator).toEqual(withoutSeparator);
    // And the text is that of paragraphs 1, 2 and 4 (so only the blocks shifted up, not the separator's doing).
    expect(before[0]).toBe(withoutSeparator[0]);
  });

  test('F8 and Shift+F8 go to the next and previous mark in the rendered view, wrapping; Escape clears them', async ({ page }) => {
    await openEditorPage(page, { hello: helloWith() });
    await open(page, 'rendered');
    await write(page, [replaceParagraph(2, 'Paragraph 2 rewritten.'), replaceParagraph(12, 'Paragraph 12 rewritten.'), replaceParagraph(35, 'Paragraph 35 rewritten.')]);
    await expect.poll(() => renderedMarks(page)).toHaveLength(3);
    await page.locator('#folio-preview').focus();
    const focused = (): Promise<string> => page.evaluate(() => document.activeElement?.textContent.trim() ?? '');
    await page.keyboard.press('F8');
    expect(await focused()).toBe('Paragraph 2 rewritten.');
    await page.keyboard.press('F8');
    expect(await focused()).toBe('Paragraph 12 rewritten.');
    // The mark is scrolled into view (only as needed).
    expect(await page.locator('#folio-preview [data-folio-changed]').nth(1).evaluate((e) => {
      const r = e.getBoundingClientRect();
      return r.top >= 0 && r.bottom <= window.innerHeight;
    })).toBe(true);
    await page.keyboard.press('F8');
    expect(await focused()).toBe('Paragraph 35 rewritten.');
    await page.keyboard.press('F8');
    expect(await focused()).toBe('Paragraph 2 rewritten.'); // wrapped
    await page.keyboard.press('Shift+F8');
    expect(await focused()).toBe('Paragraph 35 rewritten.'); // wrapped back
    await page.keyboard.press('Shift+F8');
    expect(await focused()).toBe('Paragraph 12 rewritten.');

    await page.keyboard.press('Escape');
    await expect.poll(() => renderedMarks(page)).toEqual([]);
    expect((await counts(page)).at(-1)).toBe(0);
    // Without marks Escape and F8 do nothing.
    await page.keyboard.press('F8');
  });

  test('the host action firstChange goes to the first mark of the rendered view, whatever was visited before', async ({ page }) => {
    await openEditorPage(page, { hello: helloWith() });
    await open(page, 'rendered');
    await write(page, [replaceParagraph(2, 'Paragraph 2 rewritten.'), replaceParagraph(12, 'Paragraph 12 rewritten.'), replaceParagraph(35, 'Paragraph 35 rewritten.')]);
    await expect.poll(() => renderedMarks(page)).toHaveLength(3);
    const focused = (): Promise<string> => page.evaluate(() => document.activeElement?.textContent.trim() ?? '');
    await emit(page, 'editor.action', { docId: 'd1', action: 'nextChange' });
    await emit(page, 'editor.action', { docId: 'd1', action: 'nextChange' });
    await expect.poll(focused).toBe('Paragraph 12 rewritten.');
    await emit(page, 'editor.action', { docId: 'd1', action: 'firstChange' });
    await expect.poll(focused).toBe('Paragraph 2 rewritten.');
  });

  test('F8 stops at a deletion separator and says so', async ({ page }) => {
    await openEditorPage(page, { hello: helloWith() });
    await open(page, 'rendered');
    await write(page, [{ range: { startLine: lineOf(3) - 1, startColumn: 1, endLine: lineOf(3) + 1, endColumn: 1 }, text: '' }]);
    await expect(page.locator('#folio-preview [role="separator"]')).toHaveCount(1);
    await page.locator('#folio-preview').focus();
    await page.keyboard.press('F8');
    await expect(announcer(page)).toHaveText('Content removed here');
  });

  test('the diff view keeps its own F8', async ({ page }) => {
    await openEditorPage(page, { hello: helloWith() });
    await open(page, 'raw');
    await write(page, [replaceParagraph(3, 'Three.'), replaceParagraph(10, 'Ten.')]);
    await page.locator('.monaco-editor textarea').first().focus();
    await page.keyboard.press(DOCUMENT_START);
    const disk = BASE.replace('Paragraph 5 text.', 'Disk five.').replace('Paragraph 9 text.', 'Disk nine.');
    await request(page, 'diff.open', { docId: 'd1', diskText: disk, diskLabel: 'On disk' });
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', /\d+/);
    await page.locator('#folio-diff .modified-in-monaco-diff-editor textarea').focus();
    await page.keyboard.press('F8');
    await expect(page.locator('.folio-diff-status')).toHaveText(/Change \d+ of \d+/);
    // The raw editor's caret did not go to a mark.
    await page.keyboard.press('Escape');
    await expect(page.locator('#folio-diff')).toBeHidden();
    expect(await cursorLine(page)).toBe(1);
  });

  test('a document with marks passes axe in every theme', async ({ page }) => {
    for (const mode of ['light', 'dark', 'highContrast'] as const) {
      await page.goto('about:blank');
      await openEditorPage(page, { hello: helloWith(undefined, { mode, reducedMotion: true }) });
      await open(page, 'split');
      await write(page, [replaceParagraph(2, 'Paragraph 2 rewritten.'), { range: { startLine: lineOf(6) - 1, startColumn: 1, endLine: lineOf(6) + 1, endColumn: 1 }, text: '' }]);
      await expect.poll(() => renderedMarks(page)).toHaveLength(1);
      await expect(page.locator('#folio-preview [role="separator"]')).toHaveCount(1);
      await page.waitForTimeout(2000); // after the fade
      const results = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa', 'best-practice']).analyze();
      expect(results.violations.map((v) => `${mode}: ${v.id}: ${v.nodes.map((n) => n.target.join(' ')).join(' | ')}`)).toEqual([]);
    }
  });
});

test.describe('lasting marks in the CSV table', () => {
  test('rows stay marked steady and F8 goes to the next row', async ({ page }) => {
    await openEditorPage(page, { hello: helloWith() });
    const csv = ['id,name', ...Array.from({ length: 30 }, (_, i) => `r${String(i + 1)},name ${String(i + 1)}`)].join('\n') + '\n';
    await request(page, 'doc.open', { docId: 'd1', displayName: 'data.csv', languageId: 'csv', newLineEol: 'lf', content: csv, version: 1, readOnly: false });
    await waitRendered(page, 1);
    await emit(page, 'view.setMode', { docId: 'd1', mode: 'rendered' });
    await expect(page.locator('#folio-preview .folio-csv tbody tr').first()).toBeAttached();
    await write(page, [replaceLine(4, 'r3,name 3'.length, 'r3,CHANGED'), replaceLine(25, 'r24,name 24'.length, 'r24,CHANGED')]);
    const rows = page.locator('#folio-preview .folio-csv tbody tr[data-folio-changed]');
    await expect(rows).toHaveCount(2);
    await expect(rows.first()).toHaveClass(/folio-changed-new/);
    await expect(rows.first()).not.toHaveClass(/folio-changed-new/, { timeout: 5000 });
    await expect(rows).toHaveCount(2);
    expect(await counts(page)).toEqual([2]);
    await page.locator('#folio-preview').focus();
    await page.keyboard.press('F8');
    expect(await page.evaluate(() => document.activeElement?.querySelector('td')?.textContent)).toBe('r3');
    await page.keyboard.press('F8');
    expect(await page.evaluate(() => document.activeElement?.querySelector('td')?.textContent)).toBe('r24');
    await page.keyboard.press('Escape');
    await expect(rows).toHaveCount(0);
  });
});
