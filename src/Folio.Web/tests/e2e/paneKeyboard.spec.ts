/**
 * Escape and Shift+Tab in the rendered view (folio-kgc.53): the pane keeps the keyboard, and everything else that uses Escape still gets
 * it. src/views/macPaneKeyboard.ts is on the page only on a Mac; what these tests ask for holds everywhere. The two faults it is for
 * show in the Mac app and not in Playwright's WebKit.
 */
import { expect, test, type Page } from '@playwright/test';
import { openEditorPage, waitRendered } from './harness';
import { previousControl } from './keys';

const pane = (page: Page): ReturnType<Page['locator']> => page.locator('#folio-preview');
const note = (page: Page): ReturnType<Page['locator']> => page.locator('.folio-typingnote');

async function open(page: Page): Promise<void> {
  await openEditorPage(page);
  const content = `# Title\n${Array.from({ length: 80 }, (_, i) => `\nParagraph ${String(i + 1)}.\n`).join('')}`;
  await page.evaluate((c) => window.__folioHost.request('doc.open', { docId: 'd1', displayName: 'a.md', languageId: 'markdown', newLineEol: 'lf', content: c, version: 1, readOnly: false }), content);
  await page.evaluate(() => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: 'rendered' }));
  await waitRendered(page, 1);
}

async function clickText(page: Page): Promise<void> {
  await page.locator('#folio-preview p').nth(3).click();
  await expect(pane(page)).toBeFocused();
}

test('Escape goes to the note, then to the change marks, and the pane keeps the keyboard', async ({ page }) => {
  await open(page);
  await page.evaluate(() =>
    window.__folioHost.request('doc.applyEdits', {
      docId: 'd1', baseVersion: 1, reason: 'reload', highlight: true, keepScroll: true,
      edits: [{ range: { startLine: 1, startColumn: 3, endLine: 1, endColumn: 8 }, text: 'Other' }],
    }),
  );
  const marks = pane(page).locator('[data-folio-changed]');
  await expect(marks).not.toHaveCount(0);
  await clickText(page);
  await page.keyboard.press('h');
  await expect(note(page)).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(note(page)).toBeHidden();
  await expect(marks).not.toHaveCount(0);
  await page.keyboard.press('Escape');
  await expect(marks).toHaveCount(0);
  await page.keyboard.press('Escape'); // nobody uses this one
  await expect(pane(page)).toBeFocused();
  await page.keyboard.press('ArrowDown', { delay: 100 });
  await expect.poll(() => pane(page).evaluate((el) => el.scrollTop)).toBeGreaterThan(0);
});

test('Escape closes the find bar', async ({ page }) => {
  await open(page);
  await clickText(page);
  await page.evaluate(() => window.__folioHost.emit('editor.action', { docId: 'd1', action: 'find:preview' }));
  await expect(page.locator('.folio-find-input').first()).toBeFocused();
  await page.keyboard.press('Escape');
  await expect(page.locator('.folio-find-input').first()).toBeHidden();
});

test('after a click in the text, Shift+Tab goes back through the note, one button at a time', async ({ page, browserName }) => {
  await open(page);
  await clickText(page);
  await page.keyboard.press('h');
  await expect(note(page)).toBeVisible();
  const back = previousControl(browserName);
  await page.keyboard.press(back);
  await expect(note(page).getByRole('button', { name: 'Dismiss' })).toBeFocused();
  await page.keyboard.press(back);
  await expect(note(page).getByRole('button', { name: 'Go to Raw' })).toBeFocused();
});
