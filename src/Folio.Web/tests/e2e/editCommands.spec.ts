/**
 * The Edit menu's commands through the bridge (folio-tdo, ADR 0851), against dist/ with the real Monaco: the host's `editor.edit`
 * pastes the clipboard text it read through Monaco's own paste (one undo stop, the document's line ending, one line per cursor),
 * undoes and redoes, answers the text Monaco copies, cuts only what the host put on the clipboard, and does nothing in a
 * read-only document; `view.state.edit` tells the host what can run.
 */
import { expect, test, type Page } from '@playwright/test';
import type { DocChangedPayload, DocOpenPayload, EditorEditResult, ViewStatePayload } from '../../src/bridge/protocol';
import { openEditorPage, waitRendered, type HostMessage } from './harness';
import { DOCUMENT_END, DOCUMENT_START } from './keys';

function docOpen(overrides: Partial<DocOpenPayload> = {}): DocOpenPayload {
  return { docId: 'd1', displayName: 'edit.md', languageId: 'markdown', newLineEol: 'lf', content: 'one\ntwo\n', version: 1, readOnly: false, ...overrides };
}

async function request(page: Page, type: string, payload: unknown): Promise<HostMessage> {
  return page.evaluate(([t, p]) => window.__folioHost.request(t, p), [type, payload] as const);
}

async function edit(page: Page, payload: Record<string, unknown>): Promise<EditorEditResult> {
  const reply = await request(page, 'editor.edit', { docId: 'd1', ...payload });
  expect(reply.error).toBeUndefined();
  return reply.payload as EditorEditResult;
}

async function text(page: Page): Promise<string> {
  return ((await request(page, 'doc.getText', { docId: 'd1' })).payload as { content: string }).content;
}

async function changes(page: Page): Promise<DocChangedPayload[]> {
  return (await page.evaluate(() => window.__folioHost.events('doc.changed'))) as DocChangedPayload[];
}

async function lastEditState(page: Page): Promise<ViewStatePayload['edit']> {
  const states = (await page.evaluate(() => window.__folioHost.events('view.state'))) as ViewStatePayload[];
  return states.at(-1)?.edit;
}

async function openAt(page: Page, payload: DocOpenPayload): Promise<void> {
  await openEditorPage(page);
  await request(page, 'doc.open', payload);
  await waitRendered(page, 1);
}

/** Selects the first range (one line: line, start column, line, end column) with the keyboard. */
async function select(page: Page, ranges: [number, number, number, number][]): Promise<void> {
  // Click into the text, then extend with the keyboard: the same selection a user makes, no Monaco globals needed.
  await page.locator('.monaco-editor .view-lines').click();
  await page.keyboard.press(DOCUMENT_START);
  const [first] = ranges;
  if (first === undefined) return;
  for (let i = 1; i < first[0]; i++) await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Home');
  for (let i = 1; i < first[1]; i++) await page.keyboard.press('ArrowRight');
  for (let i = first[1]; i < first[3]; i++) await page.keyboard.press('Shift+ArrowRight');
}

test.describe('Edit menu commands through the bridge', () => {
  test('paste inserts host text with the document line ending as one undo stop; undo and redo follow; the host hears canUndo', async ({ page }) => {
    await openAt(page, docOpen({ content: 'one\ntwo\n' }));
    await expect.poll(() => lastEditState(page)).toMatchObject({ pane: 'editor', canUndo: false, canRedo: false, readOnly: false });

    await page.locator('.monaco-editor .view-lines').click();
    await page.keyboard.press(DOCUMENT_END);
    expect(await edit(page, { command: 'paste', text: 'three\r\nfour' })).toEqual({ target: 'editor' });
    expect(await text(page)).toBe('one\ntwo\nthree\nfour'); // CRLF from the clipboard became the document's LF
    const pasted = (await changes(page)).filter((c) => c.origin === 'user');
    expect(pasted).toHaveLength(1); // one change: one undo stop
    await expect.poll(() => lastEditState(page)).toMatchObject({ canUndo: true, canRedo: false });

    expect(await edit(page, { command: 'undo' })).toEqual({ target: 'editor' });
    expect(await text(page)).toBe('one\ntwo\n');
    expect((await changes(page)).at(-1)?.origin).toBe('undo');
    await expect.poll(() => lastEditState(page)).toMatchObject({ canUndo: false, canRedo: true });

    expect(await edit(page, { command: 'redo' })).toEqual({ target: 'editor' });
    expect(await text(page)).toBe('one\ntwo\nthree\nfour');
    expect((await changes(page)).at(-1)?.origin).toBe('redo');
  });

  test('type enters text as typing does: brackets close and are typed over, a line break indents, a tab indents, undo takes it back', async ({ page }) => {
    await openAt(page, docOpen({ content: '', displayName: 'a.js', languageId: 'javascript', newLineEol: 'crlf' }));
    expect(await edit(page, { command: 'type', text: 'f(a)\r\n\tb é😀' })).toEqual({ target: 'editor' });
    expect(await text(page)).toMatch(/^f\(a\)\r?\n(\t| +)b é😀$/);
    expect(await page.evaluate(() => document.activeElement === document.body)).toBe(true); // focus is the shell's to give
    for (let i = 0; i < 20 && (await text(page)) !== ''; i++) await edit(page, { command: 'undo' });
    expect(await text(page)).toBe('');
  });

  test('copy answers the selection with CRLF breaks and a whole line for no selection; cut needs the same text', async ({ page }) => {
    await openAt(page, docOpen({ content: 'alpha\nbeta\n' }));
    await select(page, [[1, 1, 1, 6]]);
    expect(await edit(page, { command: 'copy' })).toEqual({ target: 'editor', text: 'alpha' });

    await page.keyboard.press(DOCUMENT_START);
    await page.keyboard.press('ArrowDown');
    expect(await edit(page, { command: 'copy' })).toEqual({ target: 'editor', text: 'beta\r\n' });

    expect(await edit(page, { command: 'cut', expectText: 'something else' })).toEqual({ target: 'none' });
    expect(await text(page)).toBe('alpha\nbeta\n');
    expect(await edit(page, { command: 'cut', expectText: 'beta\r\n' })).toEqual({ target: 'editor' });
    expect(await text(page)).toBe('alpha\n');
  });

  test('a read-only document copies but neither pastes, cuts nor undoes; select all selects the text', async ({ page }) => {
    await openAt(page, docOpen({ content: 'help text\n', readOnly: true }));
    await expect.poll(() => lastEditState(page)).toMatchObject({ readOnly: true, canUndo: false });
    expect(await edit(page, { command: 'paste', text: 'x' })).toEqual({ target: 'none' });
    expect(await edit(page, { command: 'undo' })).toEqual({ target: 'none' });
    expect(await edit(page, { command: 'selectAll' })).toEqual({ target: 'editor' });
    expect(await edit(page, { command: 'copy' })).toEqual({ target: 'editor', text: 'help text\r\n' });
    expect(await edit(page, { command: 'cut', expectText: 'help text\r\n' })).toEqual({ target: 'none' });
    expect(await text(page)).toBe('help text\n');
    await expect.poll(() => lastEditState(page)).toMatchObject({ hasSelection: true });
  });

  test('paste spreads one line per cursor, as Monaco does for text from another program', async ({ page }) => {
    await openAt(page, docOpen({ content: 'x\ny\n' }));
    await page.locator('.monaco-editor .view-lines').click();
    await page.keyboard.press(DOCUMENT_START);
    await page.keyboard.press('ControlOrMeta+Alt+ArrowDown'); // a second cursor below (Monaco's Add Cursor Below)
    expect(await edit(page, { command: 'paste', text: 'A\r\nB' })).toEqual({ target: 'editor' });
    expect(await text(page)).toBe('Ax\nBy\n');
    expect((await changes(page)).filter((c) => c.origin === 'user')).toHaveLength(1);
  });

  test('another document is ignored', async ({ page }) => {
    await openAt(page, docOpen());
    const reply = await request(page, 'editor.edit', { docId: 'other', command: 'paste', text: 'x' });
    expect(reply.payload).toEqual({ target: 'none' });
    expect(await text(page)).toBe('one\ntwo\n');
  });
});
