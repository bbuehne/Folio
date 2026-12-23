/**
 * The diff view end to end (folio-e33.6, ADR 0350, 0351): the built bundle under the app origin, a fake host behind
 * `chrome.webview`, Monaco's real diff editor. Disk text left (read-only), the live model right.
 */
import { expect, test, type Page } from '@playwright/test';
import type { DiffStatePayload, DocChangedPayload, DocOpenPayload, ThemeInfo, ViewMode } from '../../src/bridge/protocol';
import { openEditorPage, waitRendered, type HostMessage } from './harness';

const BUFFER = ['one', 'TWO', 'three', 'four', 'FIVE', 'six', 'seven', 'eight', 'nine', 'ten', 'eleven', 'twelve', 'thirteen', 'fourteen', 'fifteen', 'EXTRA', 'sixteen', ''].join('\n');
const DISK = ['one', 'two', 'three', 'four', 'five', 'six', 'seven', 'eight', 'nine', 'ten', 'eleven', 'twelve', 'thirteen', 'fourteen', 'fifteen', 'sixteen', ''].join('\n');

function docOpen(overrides: Partial<DocOpenPayload> = {}): DocOpenPayload {
  return { docId: 'd1', displayName: 'notes.md', languageId: 'markdown', newLineEol: 'lf', content: BUFFER, version: 1, readOnly: false, ...overrides };
}

async function request(page: Page, type: string, payload: unknown): Promise<HostMessage> {
  return page.evaluate(([t, p]) => window.__folioHost.request(t, p), [type, payload] as const);
}

async function emit(page: Page, type: string, payload: unknown): Promise<void> {
  await page.evaluate(([t, p]) => window.__folioHost.emit(t, p), [type, payload] as const);
}

async function open(page: Page, payload: DocOpenPayload, seq: number): Promise<void> {
  await request(page, 'doc.open', payload);
  await waitRendered(page, seq);
}

async function openDiff(page: Page, diskText: string, hunks: number, diskLabel?: string): Promise<HostMessage> {
  const reply = await request(page, 'diff.open', { docId: 'd1', diskText, ...(diskLabel === undefined ? {} : { diskLabel }) });
  await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', String(hunks));
  return reply;
}

async function modelText(page: Page): Promise<string> {
  const reply = await request(page, 'doc.getText', { docId: 'd1' });
  return (reply.payload as { content: string }).content;
}

async function changes(page: Page): Promise<DocChangedPayload[]> {
  return (await page.evaluate(() => window.__folioHost.events('doc.changed'))) as DocChangedPayload[];
}

async function diffStates(page: Page): Promise<DiffStatePayload[]> {
  return (await page.evaluate(() => window.__folioHost.events('diff.state'))) as DiffStatePayload[];
}

const action = (page: Page, id: string): ReturnType<Page['locator']> => page.locator(`.folio-diff-button[data-folio-diff-action="${id}"]`);

test.describe('diff view', () => {
  test('opens the disk text against the live model, reports the hunk count and keeps both panes honest', async ({ page }) => {
    const env = await openEditorPage(page);
    await open(page, docOpen(), 1);
    const reply = await openDiff(page, DISK, 3, 'On disk, changed 14:03');
    expect(reply.payload).toEqual({ version: 1 });
    await expect(page.locator('#app')).toHaveAttribute('data-folio-diff', 'open');
    await expect(page.locator('#folio-diff')).toBeVisible();
    await expect(page.locator('#folio-editor')).toBeHidden();
    await expect(page.locator('.folio-diff-status')).toHaveText('Change 1 of 3');
    await expect(page.locator('.folio-diff-sides')).toContainText('On disk, changed 14:03');
    await expect(page.locator('.folio-diff-sides')).toContainText('Your buffer');
    // Both sides are shown; the original (disk) side is read-only.
    await expect(page.locator('#folio-diff .monaco-diff-editor')).toBeVisible();
    await expect(page.locator('#folio-diff .original-in-monaco-diff-editor .view-lines')).toContainText('five');
    await expect(page.locator('#folio-diff .modified-in-monaco-diff-editor .view-lines')).toContainText('FIVE');
    // The disk side cannot be edited: typing into it changes neither side.
    await page.locator('#folio-diff .original-in-monaco-diff-editor .view-lines').click();
    await page.keyboard.type('XYZ');
    expect(await modelText(page)).toBe(BUFFER);
    await expect(page.locator('#folio-diff .original-in-monaco-diff-editor .view-lines')).not.toContainText('XYZ');
    await expect.poll(async () => await diffStates(page)).toEqual([{ docId: 'd1', open: true, hunkCount: 3 }]);
    // Opening is not an edit.
    expect(await changes(page)).toEqual([]);
    expect(await modelText(page)).toBe(BUFFER);
    expect(env.blocked).toEqual([]);
    expect(env.errors).toEqual([]);
  });

  test('accepts one change as one undoable edit that flows to the host as doc.changed', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen({ version: 4 }), 1);
    await openDiff(page, DISK, 3);
    await action(page, 'accept').click();
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', '2');
    expect(await modelText(page)).toBe(BUFFER.replace('TWO', 'two'));
    const sent = await changes(page);
    expect(sent).toHaveLength(1);
    expect(sent[0]).toMatchObject({ docId: 'd1', baseVersion: 4, version: 5, origin: 'user' });
    expect(sent[0]?.changes).toEqual([{ range: { startLine: 2, startColumn: 1, endLine: 2, endColumn: 4 }, text: 'two' }]);
    await expect(page.locator('.folio-diff-status')).toHaveText('Change 1 of 2');
    // Undo is the ordinary model undo: one step takes the whole hunk back.
    await page.locator('#folio-diff .modified-in-monaco-diff-editor .view-lines').click();
    await page.keyboard.press('ControlOrMeta+z');
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', '3');
    expect(await modelText(page)).toBe(BUFFER);
    const all = await changes(page);
    expect(all).toHaveLength(2);
    expect(all[1]).toMatchObject({ baseVersion: 5, version: 6, origin: 'undo' });
    await expect.poll(async () => (await diffStates(page)).map((s) => s.hunkCount)).toEqual([3, 2, 3]);
  });

  test('accepts a disk-only line and a buffer-only line (insertion and deletion hunks)', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen({ content: 'a\nb\nc\nd\ne\nf\ng\nh\n' }), 1);
    await openDiff(page, 'a\nb\nNEW\nc\nd\ne\nf\ng\nh\n', 1);
    await action(page, 'accept').click();
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', '0');
    expect(await modelText(page)).toBe('a\nb\nNEW\nc\nd\ne\nf\ng\nh\n');

    await open(page, docOpen({ content: 'a\nb\nGONE\nc\nd\ne\nf\ng\nh\n' }), 2);
    await openDiff(page, 'a\nb\nc\nd\ne\nf\ng\nh\n', 1);
    await action(page, 'accept').click();
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', '0');
    expect(await modelText(page)).toBe('a\nb\nc\nd\ne\nf\ng\nh\n');
  });

  test('accept all takes the disk text in one batch; the status says there are no differences', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    await openDiff(page, DISK, 3);
    await action(page, 'acceptAll').click();
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', '0');
    expect(await modelText(page)).toBe(DISK);
    await expect(page.locator('.folio-diff-status')).toHaveText('No differences');
    await expect(action(page, 'accept')).toBeDisabled();
    await expect(action(page, 'acceptAll')).toBeDisabled();
    const sent = await changes(page);
    expect(sent).toHaveLength(1); // one batch, one undo step
    expect(sent[0]).toMatchObject({ baseVersion: 1, version: 2, origin: 'user' });
    expect(sent[0]?.changes).toHaveLength(3);
    // The buffer equals the disk text and the view stays open until the user closes it.
    await expect(page.locator('#folio-diff')).toBeVisible();
    await expect.poll(async () => (await diffStates(page)).map((s) => s.hunkCount)).toEqual([3, 0]);
  });

  test('Close, diff.close and a new doc.open each close the view and say why', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    await openDiff(page, DISK, 3);
    await action(page, 'close').click();
    await expect(page.locator('#app')).not.toHaveAttribute('data-folio-diff', 'open');
    await expect(page.locator('#folio-editor')).toBeVisible();
    await expect(page.locator('#folio-diff')).toBeHidden();
    expect(await modelText(page)).toBe(BUFFER);

    await openDiff(page, DISK, 3);
    await emit(page, 'diff.close', { docId: 'd1' });
    await expect(page.locator('#folio-diff')).toBeHidden();

    await openDiff(page, DISK, 3);
    await open(page, docOpen({ content: 'fresh\n' }), 2);
    await expect(page.locator('#folio-diff')).toBeHidden();
    await expect(page.locator('#folio-editor .view-lines')).toContainText('fresh');

    const states = await diffStates(page);
    expect(states.filter((s) => !s.open).map((s) => s.closeReason)).toEqual(['user', 'host', 'documentReplaced']);
  });

  test('opening again re-targets the view; an unknown document is refused', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    await openDiff(page, DISK, 3);
    await openDiff(page, BUFFER.replace('TWO', 'two'), 1);
    await expect(page.locator('.folio-diff-sides')).toContainText('On disk');
    const refused = await request(page, 'diff.open', { docId: 'nope', diskText: 'x' });
    expect(refused.error?.code).toBe('not_found');
  });

  for (const mode of ['raw', 'rendered', 'split'] as ViewMode[]) {
    test(`replaces the panes in ${mode} mode and restores them on close`, async ({ page }) => {
      await openEditorPage(page);
      await open(page, docOpen(), 1);
      await emit(page, 'view.setMode', { docId: 'd1', mode });
      await expect(page.locator('#app')).toHaveAttribute('data-folio-view-mode', mode);
      await openDiff(page, DISK, 3);
      await expect(page.locator('#folio-editor')).toBeHidden();
      await expect(page.locator('#folio-preview')).toBeHidden();
      await expect(page.locator('#folio-splitter')).toBeHidden();
      await expect(page.locator('#folio-diff')).toBeVisible();
      await action(page, 'close').click();
      if (mode === 'raw') await expect(page.locator('#folio-editor')).toBeVisible();
      if (mode === 'rendered') await expect(page.locator('#folio-preview')).toBeVisible();
      if (mode === 'split') {
        await expect(page.locator('#folio-editor')).toBeVisible();
        await expect(page.locator('#folio-preview')).toBeVisible();
        await expect(page.locator('#folio-splitter')).toBeVisible();
      }
    });
  }

  test('keyboard: F8 and Shift+F8 move between changes, Alt+Enter accepts the current one, Alt+Shift+Enter all, Escape closes', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    await openDiff(page, DISK, 3);
    const status = page.locator('.folio-diff-status');
    await page.keyboard.press('F8');
    await expect(status).toHaveText('Change 2 of 3');
    await page.keyboard.press('F8');
    await expect(status).toHaveText('Change 3 of 3');
    await page.keyboard.press('F8');
    await expect(status).toHaveText('Change 1 of 3');
    await page.keyboard.press('Shift+F8');
    await expect(status).toHaveText('Change 3 of 3');
    await page.keyboard.press('Alt+Enter'); // the EXTRA line (a buffer-only change)
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', '2');
    expect(await modelText(page)).toBe(BUFFER.replace('EXTRA\n', ''));
    await page.keyboard.press('Alt+Shift+Enter');
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', '0');
    expect(await modelText(page)).toBe(DISK);
    await page.keyboard.press('Escape');
    await expect(page.locator('#folio-diff')).toBeHidden();
    expect((await diffStates(page)).at(-1)).toEqual({ docId: 'd1', open: false, hunkCount: 0, closeReason: 'user' });
  });

  test('keeps CRLF: accepting a change in a CRLF document leaves every other terminator alone', async ({ page }) => {
    await openEditorPage(page);
    const crlf = (text: string): string => text.replaceAll('\n', '\r\n');
    await open(page, docOpen({ newLineEol: 'crlf', content: crlf('a\nb\nc\nd\ne\nf\ng\nh\n') }), 1);
    await openDiff(page, crlf('a\nb\nC\nd\ne\nf\ng\nh\n'), 1);
    await action(page, 'accept').click();
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', '0');
    expect(await modelText(page)).toBe(crlf('a\nb\nC\nd\ne\nf\ng\nh\n'));
    // A multi-line replacement is inserted with the model's EOL, not a bare LF.
    await open(page, docOpen({ newLineEol: 'crlf', content: crlf('a\nb\nc\nd\ne\nf\ng\nh\n') }), 2);
    await openDiff(page, crlf('a\nX\nY\nZ\nd\ne\nf\ng\nh\n'), 1);
    await action(page, 'accept').click();
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', '0');
    expect(await modelText(page)).toBe(crlf('a\nX\nY\nZ\nd\ne\nf\ng\nh\n'));
  });

  test('a read-only document can be compared but not changed', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen({ readOnly: true }), 1);
    await openDiff(page, DISK, 3);
    await expect(action(page, 'accept')).toBeDisabled();
    await expect(action(page, 'acceptAll')).toBeDisabled();
    await expect(action(page, 'next')).toBeEnabled();
    await page.keyboard.press('Alt+Shift+Enter');
    expect(await modelText(page)).toBe(BUFFER);
    expect(await changes(page)).toEqual([]);
  });

  test('whitespace-only differences are changes too', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen({ content: 'a\nb  \nc\nd\ne\nf\ng\nh\n' }), 1);
    await openDiff(page, 'a\nb\nc\nd\ne\nf\ng\nh\n', 1);
    await action(page, 'acceptAll').click();
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', '0');
    expect(await modelText(page)).toBe('a\nb\nc\nd\ne\nf\ng\nh\n');
  });

  test('themes: light, dark and high contrast style the toolbar and Monaco together', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    await openDiff(page, DISK, 3);
    const bar = page.locator('.folio-diff-bar');
    const theme = async (mode: ThemeInfo['mode']): Promise<void> => {
      await emit(page, 'theme.changed', { mode, accent: '#0078d4', reducedMotion: true });
      await expect(page.locator('html')).toHaveAttribute('data-folio-theme', mode);
    };

    await expect(bar).toHaveCSS('background-color', 'rgb(243, 243, 243)');
    await expect(page.locator('#folio-diff .modified-in-monaco-diff-editor').first()).toHaveClass(/(^|\s)vs(\s|$)/);
    await theme('dark');
    await expect(bar).toHaveCSS('background-color', 'rgb(37, 37, 38)');
    await expect(page.locator('#folio-diff .modified-in-monaco-diff-editor').first()).toHaveClass(/vs-dark/);
    await theme('highContrast');
    await expect(bar).toHaveCSS('background-color', 'rgb(0, 0, 0)');
    await expect(page.locator('#folio-diff .modified-in-monaco-diff-editor').first()).toHaveClass(/hc-black/);
  });

  test('large disk text arrives through chunked transfer and accepts correctly', async ({ page }) => {
    await openEditorPage(page);
    const lineCount = 120_000;
    const base = Array.from({ length: lineCount }, (_, i) => `line ${String(i + 1)} of the generated document`);
    const buffer = [...base];
    buffer[10] = 'edited near the top';
    buffer[60_000] = 'edited in the middle';
    buffer[lineCount - 5] = 'edited near the end';
    const diskText = `${base.join('\n')}\n`;
    const bufferText = `${buffer.join('\n')}\n`;
    // The envelope must exceed the 1 MiB cap so the harness (like the real host) chunks it.
    expect(Buffer.byteLength(JSON.stringify({ diskText }), 'utf8')).toBeGreaterThan(1_048_576);
    await open(page, docOpen({ content: bufferText, languageId: 'plaintext' }), 1);
    await openDiff(page, diskText, 3);
    await action(page, 'acceptAll').click();
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', '0', { timeout: 30_000 });
    const text = await modelText(page);
    expect(text.length).toBe(diskText.length);
    expect(text === diskText).toBe(true);
  });
});
