/** Typing in the rendered view (folio-u9nm, ADR 0908): a note says why nothing happens and has a button to Raw. */
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, ViewMode } from '../../src/bridge/protocol';
import { openEditorPage, waitRendered } from './harness';

const note = (page: Page): ReturnType<Page['locator']> => page.locator('.folio-typingnote');
const pane = (page: Page): ReturnType<Page['locator']> => page.locator('#folio-preview');
const commands = (page: Page): Promise<unknown[]> => page.evaluate(() => window.__folioHost.events('command.invoke'));
const textOf = async (page: Page): Promise<string> =>
  ((await page.evaluate(() => window.__folioHost.request('doc.getText', { docId: 'd1' }))).payload as { content: string }).content;
const setMode = (page: Page, mode: ViewMode): Promise<void> => page.evaluate((m) => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: m }), mode);

const TEXT = '# Title\n\nSome text with a [link](https://example.com/).\n\n- [ ] a task\n';

async function open(page: Page, options: Partial<DocOpenPayload> = {}, mode: ViewMode = 'rendered'): Promise<void> {
  await openEditorPage(page);
  const doc: DocOpenPayload = { docId: 'd1', displayName: 'a.md', languageId: 'markdown', newLineEol: 'lf', content: TEXT, version: 1, readOnly: false, ...options };
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), doc);
  await setMode(page, mode);
  await waitRendered(page, 1);
}

test('a click below the text and a letter show the note; its button goes to Raw, ready to type', async ({ page }) => {
  await open(page);
  const box = await pane(page).boundingBox();
  if (box === null) throw new Error('no preview');
  await page.mouse.click(box.x + box.width / 2, box.y + box.height - 60);
  await expect(note(page)).toBeHidden();
  await page.keyboard.press('h');
  await expect(note(page)).toBeVisible();
  await expect(note(page).getByRole('status')).toHaveText('Rendered is for reading. To type, choose Raw or Split.');
  await expect(pane(page)).toBeFocused(); // the note does not take the keyboard
  expect(await textOf(page)).toBe(TEXT);

  await note(page).getByRole('button', { name: 'Go to Raw' }).click();
  await expect.poll(() => commands(page)).toEqual([{ commandId: 'view.raw' }]);
  await setMode(page, 'raw'); // what the host answers
  await expect(note(page)).toBeHidden();
  await expect(page.locator('#folio-editor')).toBeVisible();
  await page.keyboard.type('x');
  await expect.poll(() => textOf(page)).not.toBe(TEXT);
});

test('the keyboard reaches the button and Escape gives it back', async ({ page }) => {
  await open(page);
  await pane(page).focus();
  await page.keyboard.press('h');
  await note(page).getByRole('button', { name: 'Go to Raw' }).focus();
  await page.keyboard.press('x'); // on a button: nothing new
  await page.keyboard.press('Escape');
  await expect(note(page)).toBeHidden();
  await expect(pane(page)).toBeFocused();
  await page.keyboard.press('Shift+H');
  await expect(note(page)).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(note(page)).toBeHidden();
  expect(await commands(page)).toEqual([]);
});

test('Escape hides the note first and the change marks after it', async ({ page }) => {
  await open(page);
  await page.evaluate(() =>
    window.__folioHost.request('doc.applyEdits', {
      docId: 'd1', baseVersion: 1, reason: 'reload', highlight: true, keepScroll: true,
      edits: [{ range: { startLine: 1, startColumn: 3, endLine: 1, endColumn: 8 }, text: 'Other' }],
    }),
  );
  const marks = pane(page).locator('[data-folio-changed]');
  await expect(marks).not.toHaveCount(0);
  await pane(page).focus();
  await page.keyboard.press('h');
  await expect(note(page)).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(note(page)).toBeHidden();
  await expect(marks).not.toHaveCount(0);
  await page.keyboard.press('Escape');
  await expect(marks).toHaveCount(0);
});

test('keys that move, shortcuts and boxes in the page show nothing', async ({ page, browserName }) => {
  await open(page);
  await pane(page).focus();
  for (const key of ['Space', 'PageDown', 'ArrowDown', 'Home', 'End', 'Enter', 'F8', 'Escape', 'Control+c', 'Alt+x']) await page.keyboard.press(key);
  // In Playwright's WebKit Backspace goes back in the history and leaves the test page; the app on the Mac does not do that.
  if (browserName !== 'webkit') await page.keyboard.press('Backspace');
  await expect(note(page)).toBeHidden();
  await page.evaluate(() => window.__folioHost.emit('editor.action', { docId: 'd1', action: 'find:preview' }));
  const find = page.locator('.folio-find-input').first();
  await expect(find).toBeFocused();
  await page.keyboard.type('text');
  await expect(find).toHaveValue('text');
  await expect(note(page)).toBeHidden();
});

test('a log filter takes typing, the rows show the note', async ({ page }) => {
  await open(page, { displayName: 'run.log', languageId: 'log', content: 'one\ntwo\n' });
  await page.getByRole('searchbox', { name: 'Filter lines' }).click();
  await page.keyboard.type('one');
  await expect(note(page)).toBeHidden();
  await page.locator('.folio-log-row').first().focus();
  await page.keyboard.press('h');
  await expect(note(page)).toBeVisible();
});

test('no note in a read-only document, in Split, and after the view changed', async ({ page }) => {
  await open(page, { readOnly: true });
  await pane(page).focus();
  await page.keyboard.press('h');
  await expect(note(page)).toBeHidden();
  await page.evaluate(() => window.__folioHost.emit('doc.setOptions', { docId: 'd1', readOnly: false }));
  await expect.poll(async () => {
    await page.keyboard.press('h');
    return note(page).isVisible();
  }).toBe(true);
  await setMode(page, 'split');
  await expect(note(page)).toBeHidden();
  await pane(page).focus();
  await page.keyboard.press('h');
  await expect(note(page)).toBeHidden();
});

test('Dismiss with the mouse leaves the keyboard in the page', async ({ page }) => {
  await open(page);
  await pane(page).focus();
  await page.keyboard.press('h');
  await note(page).getByRole('button', { name: 'Dismiss' }).hover();
  await page.mouse.down();
  await expect(pane(page)).toBeFocused(); // WebKit gives a pressed button no focus and takes it from the page
  await page.mouse.up();
  await expect(note(page)).toBeHidden();
  await expect(pane(page)).toBeFocused();
});

test('Dismiss gives the page the keyboard when nobody has it', async ({ page }) => {
  // The web view of the Mac app has already taken it away when the button hears of the click.
  await open(page);
  await pane(page).focus();
  await page.keyboard.press('h');
  await pane(page).evaluate((e) => { e.blur(); });
  await note(page).getByRole('button', { name: 'Dismiss' }).click();
  await expect(note(page)).toBeHidden();
  await expect(pane(page)).toBeFocused();

  await page.evaluate(() =>
    window.__folioHost.request('doc.applyEdits', {
      docId: 'd1', baseVersion: 1, reason: 'reload', highlight: true, keepScroll: true,
      edits: [{ range: { startLine: 1, startColumn: 3, endLine: 1, endColumn: 8 }, text: 'Other' }],
    }),
  );
  await pane(page).evaluate((e) => { e.blur(); });
  await page.locator('.folio-whatchanged').getByRole('button', { name: 'Dismiss' }).click();
  await expect(page.locator('.folio-whatchanged')).toBeHidden();
  await expect(pane(page)).toBeFocused();
});

test('the What changed bar gives the keyboard back to the rendered view, with the mouse and with the keyboard', async ({ page }) => {
  await open(page);
  const bar = page.locator('.folio-whatchanged');
  const reload = async (baseVersion: number, text: string): Promise<void> => {
    await page.evaluate(
      ([v, t]) => window.__folioHost.request('doc.applyEdits', {
        docId: 'd1', baseVersion: v, reason: 'reload', highlight: true, keepScroll: true,
        edits: [{ range: { startLine: 1, startColumn: 3, endLine: 1, endColumn: 8 }, text: t }],
      }),
      [baseVersion, text] as const,
    );
    await expect(bar).toBeVisible();
  };
  const version = async (): Promise<number> => ((await page.evaluate(() => window.__folioHost.request('doc.getText', { docId: 'd1' }))).payload as { version: number }).version;

  await pane(page).focus();
  await reload(1, 'Other');
  await bar.getByRole('button', { name: 'Dismiss' }).hover();
  await page.mouse.down();
  await expect(pane(page)).toBeFocused();
  await page.mouse.up();
  await expect(bar).toBeHidden();
  await expect(pane(page)).toBeFocused();

  await reload(await version(), 'Third');
  await bar.getByRole('button', { name: 'Dismiss' }).focus();
  await page.keyboard.press('Enter');
  await expect(bar).toBeHidden();
  await expect(pane(page)).toBeFocused();
});
