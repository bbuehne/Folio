/**
 * Monaco's own find and replace keys (folio-6ov, ADR 0824), against the built page with a host that forwards no find chord.
 * This is what worked before Find became a shell command: Monaco's find feature is bundled (monacoSetup.ts), so Ctrl+F opens
 * its find widget and Ctrl+H its replace widget, and replacing is an ordinary undoable edit that reaches the host as
 * `doc.changed`. A host that forwards the chords (the real one, since folio-6ov) gets them as `command.invoke` instead; that
 * path is find.spec.ts.
 */
import { expect, test, type Page } from '@playwright/test';
import type { DocChangedPayload, DocOpenPayload } from '../../src/bridge/protocol';
import { openEditorPage, waitRendered } from './harness';
import { EDITOR_REPLACE } from './keys';

const DOC: DocOpenPayload = {
  docId: 'd1',
  displayName: 'notes.txt',
  languageId: 'plaintext',
  newLineEol: 'lf',
  content: 'alpha beta\nalpha gamma\n',
  version: 1,
  readOnly: false,
};

async function open(page: Page): Promise<void> {
  await openEditorPage(page);
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), DOC);
  await waitRendered(page, 1);
  await page.locator('#folio-editor .monaco-editor .view-lines').click();
}

test('Ctrl+F in Monaco opens its find widget and counts the matches', async ({ page }) => {
  await open(page);
  await page.keyboard.press('ControlOrMeta+f');
  const widget = page.locator('#folio-editor .find-widget');
  await expect(widget).toHaveClass(/visible/);
  await page.keyboard.type('alpha');
  await expect(widget.locator('.matchesCount')).toHaveText('1 of 2');
  expect(await page.evaluate(() => window.__folioHost.events('command.invoke'))).toEqual([]);
});

test('Ctrl+H in Monaco opens replace; Replace All is one undoable edit sent as doc.changed', async ({ page }) => {
  await open(page);
  await page.keyboard.press(EDITOR_REPLACE);
  const widget = page.locator('#folio-editor .find-widget');
  await expect(widget).toHaveClass(/replaceToggled/);
  await page.keyboard.type('alpha');
  await widget.getByRole('textbox', { name: 'Replace' }).fill('omega');
  await page.keyboard.press('ControlOrMeta+Alt+Enter'); // Replace All
  await expect.poll(async () => ((await page.evaluate(() => window.__folioHost.events('doc.changed'))) as DocChangedPayload[]).length).toBeGreaterThan(0);
  await expect.poll(() => viewText(page)).toContain('omega beta');

  await page.locator('#folio-editor .monaco-editor .view-lines').click();
  await page.keyboard.press('ControlOrMeta+z');
  await expect.poll(() => viewText(page)).toContain('alpha beta');
});

/** The editor's visible text with Monaco's non-breaking spaces as spaces. */
async function viewText(page: Page): Promise<string> {
  return (await page.locator('#folio-editor .view-lines').innerText()).replaceAll(' ', ' ');
}
