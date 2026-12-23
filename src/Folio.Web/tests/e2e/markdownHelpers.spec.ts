/**
 * The Markdown editing helpers in real Monaco (folio-7aq.15): Ctrl+B / Ctrl+I / Ctrl+K, paste a URL over a
 * selection, paste an image, and the table formatter, each as a single undo step and an ordinary `user` edit.
 */
import { expect, test, type Page } from '@playwright/test';
import type { DocChangedPayload, DocOpenPayload } from '../../src/bridge/protocol';
import { openEditorPage, waitRendered, type HostMessage } from './harness';
import { DOCUMENT_START } from './keys';

function docOpen(content: string, overrides: Partial<DocOpenPayload> = {}): DocOpenPayload {
  return { docId: 'd1', displayName: 'note.md', languageId: 'markdown', newLineEol: 'lf', content, version: 1, readOnly: false, ...overrides };
}

async function request(page: Page, type: string, payload: unknown): Promise<HostMessage> {
  return page.evaluate(([t, p]) => window.__folioHost.request(t, p), [type, payload] as const);
}

let seq = 0;

async function open(page: Page, content: string, overrides: Partial<DocOpenPayload> = {}): Promise<void> {
  await openEditorPage(page);
  seq = 1;
  await request(page, 'doc.open', docOpen(content, overrides));
  await waitRendered(page, seq);
  await page.locator('.monaco-editor .view-lines').click();
}

async function text(page: Page): Promise<string> {
  const reply = await request(page, 'doc.getText', { docId: 'd1' });
  return (reply.payload as { content: string }).content;
}

async function changes(page: Page): Promise<DocChangedPayload[]> {
  return (await page.evaluate(() => window.__folioHost.events('doc.changed'))) as DocChangedPayload[];
}

/** Puts the caret at line/column (1-based) and extends the selection `count` characters to the right. */
async function select(page: Page, line: number, column: number, count = 0): Promise<void> {
  await page.keyboard.press(DOCUMENT_START);
  for (let i = 1; i < line; i++) await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Home');
  for (let i = 1; i < column; i++) await page.keyboard.press('ArrowRight');
  for (let i = 0; i < count; i++) await page.keyboard.press('Shift+ArrowRight');
}

interface Clip {
  text?: string;
  image?: boolean;
}

/** Dispatches a paste event with the given clipboard content on the focused input element of Monaco (the key combination would read the real clipboard). */
async function paste(page: Page, clip: Clip): Promise<void> {
  await page.evaluate((c) => {
    // Monaco 0.58 takes input through an EditContext element (or a textarea): whichever has the focus.
    const area = document.activeElement;
    if (area === null || !area.closest('.monaco-editor')) throw new Error('the editor has no focus');
    const data = new DataTransfer();
    if (c.text !== undefined) data.setData('text/plain', c.text);
    if (c.image === true) data.items.add(new File([new Uint8Array([137, 80, 78, 71])], 'image.png', { type: 'image/png' }));
    area.dispatchEvent(new ClipboardEvent('paste', { clipboardData: data, bubbles: true, cancelable: true }));
  }, clip);
}

test.describe('Ctrl+B, Ctrl+I, Ctrl+K', () => {
  test('bold wraps the selection, reports a user edit and undoes in one step', async ({ page }) => {
    await open(page, 'say hello there\n');
    await select(page, 1, 5, 5);
    await page.keyboard.press('ControlOrMeta+b');
    expect(await text(page)).toBe('say **hello** there\n');
    const events = await changes(page);
    expect(events).toHaveLength(1);
    expect(events[0]?.origin).toBe('user');
    // The selection stays on the word, so the toggle reverses.
    await page.keyboard.press('ControlOrMeta+b');
    expect(await text(page)).toBe('say hello there\n');
    await page.keyboard.press('ControlOrMeta+b');
    await page.keyboard.press('ControlOrMeta+z');
    expect(await text(page)).toBe('say hello there\n');
    await page.keyboard.press('ControlOrMeta+z');
    expect(await text(page)).toBe('say **hello** there\n');
  });

  test('italic works on the word at the caret and stays out of the way of typing', async ({ page }) => {
    await open(page, 'say hello there\n');
    await select(page, 1, 8);
    await page.keyboard.press('ControlOrMeta+i');
    expect(await text(page)).toBe('say *hello* there\n');
    await page.keyboard.type('X');
    expect(await text(page)).toBe('say *helXlo* there\n');
  });

  test('works on several cursors with one undo', async ({ page }) => {
    await open(page, 'one\ntwo\nthree\n');
    await select(page, 1, 1, 3);
    await page.keyboard.press('ControlOrMeta+Alt+ArrowDown');
    await page.keyboard.press('ControlOrMeta+Alt+ArrowDown');
    await page.keyboard.press('ControlOrMeta+b');
    expect(await text(page)).toBe('**one**\n**two**\n**thr**ee\n');
    await page.keyboard.press('ControlOrMeta+z');
    expect(await text(page)).toBe('one\ntwo\nthree\n');
  });

  test('Ctrl+K makes a link and the url placeholder is selected for typing', async ({ page }) => {
    await open(page, 'see the docs now\n');
    await select(page, 1, 5, 8);
    await page.keyboard.press('ControlOrMeta+k');
    expect(await text(page)).toBe('see [the docs](url) now\n');
    await page.keyboard.type('https://example.com/d');
    expect(await text(page)).toBe('see [the docs](https://example.com/d) now\n');
  });

  test('Ctrl+K keeps its Monaco chords in a language that is not Markdown', async ({ page }) => {
    await open(page, 'plain text\n', { languageId: 'plaintext', displayName: 'a.txt' });
    await select(page, 1, 1, 5);
    await page.keyboard.press('ControlOrMeta+k');
    await page.keyboard.press('ControlOrMeta+b');
    expect(await text(page)).toBe('plain text\n');
  });

  test('does nothing in a read-only document', async ({ page }) => {
    await open(page, 'say hello\n', { readOnly: true });
    await select(page, 1, 5, 5);
    await page.keyboard.press('ControlOrMeta+b');
    await page.keyboard.press('ControlOrMeta+k');
    expect(await text(page)).toBe('say hello\n');
    expect(await changes(page)).toEqual([]);
  });
});

test.describe('paste', () => {
  test('a URL over the selection makes a link in one undo step', async ({ page }) => {
    await open(page, 'see the docs now\n');
    await select(page, 1, 5, 8);
    await paste(page, { text: 'https://example.com/d' });
    expect(await text(page)).toBe('see [the docs](https://example.com/d) now\n');
    expect(await changes(page)).toHaveLength(1);
    await page.keyboard.press('ControlOrMeta+z');
    expect(await text(page)).toBe('see the docs now\n');
  });

  test('a URL without a selection, or other text over a selection, pastes normally', async ({ page }) => {
    await open(page, 'see the docs now\n');
    await select(page, 1, 5);
    await paste(page, { text: 'https://example.com' });
    expect(await text(page)).toBe('see https://example.comthe docs now\n');
    await select(page, 1, 1, 3);
    await paste(page, { text: 'look at' });
    expect(await text(page)).toBe('look at https://example.comthe docs now\n');
  });

  test('does not touch a paste in a plain-text document', async ({ page }) => {
    await open(page, 'see docs\n', { languageId: 'plaintext', displayName: 'a.txt' });
    await select(page, 1, 5, 4);
    await paste(page, { text: 'https://example.com' });
    expect(await text(page)).toBe('see https://example.com\n');
  });

  test('an image with no text asks the host and inserts the link it returns, in one undo step', async ({ page }) => {
    await open(page, 'before\nafter\n');
    await page.evaluate(() => {
      window.__folioHost.respond('clipboard.pasteImage', { payload: { relativePath: 'assets/image-20261210-101500.png' } });
    });
    await select(page, 2, 1);
    await paste(page, { image: true });
    await expect.poll(() => text(page)).toBe('before\n![](assets/image-20261210-101500.png)after\n');
    const asked = await page.evaluate(() => window.__folioHost.received.filter((m) => m.type === 'clipboard.pasteImage'));
    expect(asked).toHaveLength(1);
    // Only the document id travels: no pixels cross the bridge.
    expect(asked[0]?.payload).toEqual({ docId: 'd1' });
    await page.keyboard.press('ControlOrMeta+z');
    expect(await text(page)).toBe('before\nafter\n');
  });

  test('a refused image paste inserts nothing', async ({ page }) => {
    await open(page, 'before\n');
    await page.evaluate(() => {
      window.__folioHost.respond('clipboard.pasteImage', { error: { code: 'forbidden', message: 'untitled' } });
    });
    await paste(page, { image: true });
    await expect
      .poll(() => page.evaluate(() => window.__folioHost.received.filter((m) => m.type === 'clipboard.pasteImage').length))
      .toBe(1);
    expect(await text(page)).toBe('before\n');
    expect(await changes(page)).toEqual([]);
  });

  test('an image together with text is a normal text paste and never asks the host', async ({ page }) => {
    await open(page, 'x\n');
    await select(page, 1, 2);
    await paste(page, { text: 'Y', image: true });
    expect(await text(page)).toBe('xY\n');
    const asked = await page.evaluate(() => window.__folioHost.received.filter((m) => m.type === 'clipboard.pasteImage'));
    expect(asked).toEqual([]);
  });
});

const TABLE = '| Name | Qty |\n|-|-|\n| apple | 3 |\n| fig | 12 |\n';
const FORMATTED = '| Name  | Qty |\n| ----- | --- |\n| apple | 3   |\n| fig   | 12  |\n';

test.describe('table formatter (editor.action)', () => {
  test('formats the table at the caret as one undo step', async ({ page }) => {
    await open(page, `intro\n\n${TABLE}\nafter\n`);
    await select(page, 5, 3);
    await page.evaluate(() => window.__folioHost.emit('editor.action', { docId: 'd1', action: 'formatTable' }));
    await expect.poll(() => text(page)).toBe(`intro\n\n${FORMATTED}\nafter\n`);
    const events = await changes(page);
    expect(events).toHaveLength(1);
    expect(events[0]?.origin).toBe('user');
    await page.keyboard.press('ControlOrMeta+z');
    expect(await text(page)).toBe(`intro\n\n${TABLE}\nafter\n`);
  });

  test('leaves text alone when the caret is not in a table', async ({ page }) => {
    await open(page, `intro\n\n${TABLE}`);
    await select(page, 1, 3);
    await page.evaluate(() => window.__folioHost.emit('editor.action', { docId: 'd1', action: 'formatTable' }));
    await page.waitForTimeout(150);
    expect(await text(page)).toBe(`intro\n\n${TABLE}`);
    expect(await changes(page)).toEqual([]);
  });

  test('ignores an action for another document or an unknown action', async ({ page }) => {
    await open(page, TABLE);
    await select(page, 3, 3);
    await page.evaluate(() => window.__folioHost.emit('editor.action', { docId: 'other', action: 'formatTable' }));
    await page.evaluate(() => window.__folioHost.emit('editor.action', { docId: 'd1', action: 'unknown' }));
    await page.waitForTimeout(150);
    expect(await text(page)).toBe(TABLE);
  });

  test('keeps CRLF line endings', async ({ page }) => {
    await open(page, TABLE.replaceAll('\n', '\r\n'), { newLineEol: 'crlf' });
    await select(page, 3, 3);
    await page.evaluate(() => window.__folioHost.emit('editor.action', { docId: 'd1', action: 'formatTable' }));
    await expect.poll(() => text(page)).toBe(FORMATTED.replaceAll('\n', '\r\n'));
  });
});
