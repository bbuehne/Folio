/**
 * Region cycling in the built editor page (folio-1nw, ADR 0821), in Edge against the fake host of harness.ts: F6 pressed in
 * Monaco is forwarded as `command.invoke` with `args.from`, `view.regions` names the shown regions and the focused one, and
 * `view.focusRegion` moves `document.activeElement` into the asked region. The host's own part (WPF focus, the WebView2's
 * system focus) is not in this page and is not tested here.
 */
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, HelloResult } from '../../src/bridge/protocol';
import { DEFAULT_HELLO, openEditorPage, waitRendered, type HostMessage } from './harness';

const HELLO: HelloResult = {
  ...DEFAULT_HELLO,
  forwardedShortcuts: [
    ...DEFAULT_HELLO.forwardedShortcuts,
    { chord: 'F6', commandId: 'window.focusNextRegion' },
    { chord: 'Shift+F6', commandId: 'window.focusPreviousRegion' },
  ],
};

const DOC: DocOpenPayload = {
  docId: 'd1',
  displayName: 'notes.md',
  languageId: 'markdown',
  newLineEol: 'lf',
  content: '# Region one\n\nSome text.\n\n## Region two\n\nMore text.\n',
  version: 1,
  readOnly: false,
};

async function openSplit(page: Page): Promise<void> {
  await openEditorPage(page, { hello: HELLO });
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), DOC);
  await page.evaluate(() => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: 'split' }));
  await waitRendered(page, 1);
  await expect(page.locator('#folio-preview')).toBeVisible();
}

/** Where `document.activeElement` is: the id of the page region holding it. */
const activeRegion = (page: Page): Promise<string> =>
  page.evaluate(() => {
    const a = document.activeElement;
    for (const id of ['folio-editor', 'folio-preview', 'folio-outline']) {
      if (a !== null && document.getElementById(id)?.contains(a) === true) return id;
    }
    return a === null ? 'none' : `${a.tagName}#${a.id}`;
  });

const regions = (page: Page): Promise<HostMessage> => page.evaluate(() => window.__folioHost.request('view.regions', { docId: 'd1' }));

test.beforeEach(async ({ page }) => {
  await page.setViewportSize({ width: 1400, height: 800 });
});

test('F6 in Monaco is forwarded with the region it was pressed in, and the page keeps the key', async ({ page }) => {
  await openSplit(page);
  await page.locator('#folio-editor .monaco-editor textarea').focus();
  await expect.poll(() => activeRegion(page)).toBe('folio-editor');
  const before = await page.evaluate(() => window.__folioHost.events('doc.changed').length);

  await page.keyboard.press('F6');
  await page.keyboard.press('Shift+F6');

  await expect.poll(() => page.evaluate(() => window.__folioHost.events('command.invoke'))).toEqual([
    { commandId: 'window.focusNextRegion', args: { from: 'editor' } },
    { commandId: 'window.focusPreviousRegion', args: { from: 'editor' } },
  ]);
  expect(await page.evaluate(() => window.__folioHost.events('doc.changed').length)).toBe(before);
});

test('view.regions names the shown regions and the focused one; view.focusRegion moves the keyboard there', async ({ page }) => {
  await openSplit(page);
  await page.locator('#folio-outline-toggle').click();
  await expect(page.locator('#folio-outline')).toBeVisible();
  await page.locator('#folio-editor .monaco-editor textarea').focus();

  expect((await regions(page)).payload).toEqual({ regions: ['editor', 'preview', 'outline'], focused: 'editor' });

  await page.evaluate(() => window.__folioHost.emit('view.focusRegion', { docId: 'd1', region: 'preview' }));
  await expect.poll(() => activeRegion(page)).toBe('folio-preview');
  expect((await regions(page)).payload).toEqual({ regions: ['editor', 'preview', 'outline'], focused: 'preview' });

  await page.evaluate(() => window.__folioHost.emit('view.focusRegion', { docId: 'd1', region: 'outline' }));
  await expect.poll(() => activeRegion(page)).toBe('folio-outline');

  await page.evaluate(() => window.__folioHost.emit('view.focusRegion', { docId: 'd1', region: 'editor' }));
  await expect.poll(() => activeRegion(page)).toBe('folio-editor');

  // F6 from the preview and the outline names them.
  await page.evaluate(() => window.__folioHost.emit('view.focusRegion', { docId: 'd1', region: 'preview' }));
  await expect.poll(() => activeRegion(page)).toBe('folio-preview');
  await page.evaluate(() => {
    window.__folioHost.clear();
  });
  await page.keyboard.press('F6');
  await expect.poll(() => page.evaluate(() => window.__folioHost.events('command.invoke'))).toEqual([
    { commandId: 'window.focusNextRegion', args: { from: 'preview' } },
  ]);
});

test('a region that is not shown, or another document, does not move the keyboard', async ({ page }) => {
  await openSplit(page);
  await page.locator('#folio-editor .monaco-editor textarea').focus();
  await page.evaluate(() => window.__folioHost.emit('view.focusRegion', { docId: 'd1', region: 'outline' })); // closed
  await page.evaluate(() => window.__folioHost.emit('view.focusRegion', { docId: 'other', region: 'preview' }));
  await regions(page); // a request answered after the two events: they have been handled
  expect(await activeRegion(page)).toBe('folio-editor');
});
