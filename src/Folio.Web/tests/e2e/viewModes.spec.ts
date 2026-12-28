/**
 * View modes Raw / Rendered / Split in the built editor page (folio-7aq.13, ADR 0170), against the
 * fake host of harness.ts. The live preview that fills the pane is covered by preview.spec.ts (folio-7aq.14).
 */
import { expect, test, type Page } from '@playwright/test';
import type { DocChangedPayload, DocOpenPayload, ViewStatePayload } from '../../src/bridge/protocol';
import { openEditorPage, waitRendered } from './harness';

const docOpen: DocOpenPayload = {
  docId: 'd1',
  displayName: 'test.md',
  languageId: 'markdown',
  newLineEol: 'lf',
  content: 'one\ntwo\n',
  version: 1,
  readOnly: false,
};

async function open(page: Page): Promise<void> {
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), docOpen);
  await waitRendered(page, 1);
}

async function setMode(page: Page, mode: string): Promise<void> {
  await page.evaluate((m) => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: m }), mode);
}

async function box(page: Page, selector: string): Promise<{ x: number; width: number; height: number } | null> {
  return page.locator(selector).boundingBox();
}

test.describe('view modes', () => {
  test('raw, rendered and split lay out the editor and the preview pane; the model survives', async ({ page }) => {
    const env = await openEditorPage(page);
    await open(page);
    const app = page.locator('#app');
    await expect(app).toHaveAttribute('data-folio-view-mode', 'raw');
    await expect(page.locator('#folio-preview')).toBeHidden();
    await expect(page.locator('.monaco-editor')).toBeVisible();

    await setMode(page, 'split');
    await expect(app).toHaveAttribute('data-folio-view-mode', 'split');
    await expect(page.locator('#folio-preview')).toBeVisible();
    await expect(page.locator('#folio-splitter')).toBeVisible();
    await expect(page.locator('.monaco-editor')).toBeVisible();
    const editor = await box(page, '#folio-editor');
    const preview = await box(page, '#folio-preview');
    if (editor === null || preview === null) throw new Error('no split layout');
    expect(editor.width).toBeGreaterThan(100);
    expect(preview.width).toBeGreaterThan(100);
    expect(Math.abs(editor.width - preview.width)).toBeLessThan(10);
    expect(preview.x).toBeGreaterThan(editor.x);
    // Monaco follows its pane (automaticLayout).
    await expect.poll(async () => (await box(page, '.monaco-editor'))?.width ?? 0).toBeLessThanOrEqual(editor.width + 1);

    await setMode(page, 'rendered');
    await expect(page.locator('#folio-editor')).toBeHidden();
    await expect(page.locator('#folio-preview')).toBeVisible();
    expect((await box(page, '#folio-preview'))?.width ?? 0).toBeGreaterThan(editor.width * 1.5);
    // The pane now holds the live preview (folio-7aq.14) of the Markdown document: one paragraph.
    await expect(page.locator('#folio-preview .folio-markdown > p')).toHaveText('one\ntwo');

    await setMode(page, 'raw');
    await expect(page.locator('#folio-editor')).toBeVisible();
    await expect(page.locator('#folio-preview')).toBeHidden();
    await expect(page.locator('.view-lines')).toContainText('one');
    await expect.poll(async () => (await box(page, '.monaco-editor'))?.width ?? 0).toBeGreaterThan(editor.width * 1.5);
    const changes = (await page.evaluate(() => window.__folioHost.events('doc.changed'))) as DocChangedPayload[];
    expect(changes).toEqual([]);
    expect(env.errors).toEqual([]);
  });

  test('the splitter drags and view.state reports the mode', async ({ page }) => {
    await openEditorPage(page);
    await open(page);
    await setMode(page, 'split');
    const before = await box(page, '#folio-editor');
    const bar = await page.locator('#folio-splitter').boundingBox();
    if (before === null || bar === null) throw new Error('no split layout');
    await page.mouse.move(bar.x + bar.width / 2, bar.y + 50);
    await page.mouse.down();
    await page.mouse.move(bar.x + bar.width / 2 - 200, bar.y + 50, { steps: 5 });
    await page.mouse.up();
    const after = await box(page, '#folio-editor');
    expect(after?.width ?? 0).toBeLessThan(before.width - 150);
    await expect
      .poll(async () => ((await page.evaluate(() => window.__folioHost.events('view.state'))) as ViewStatePayload[]).at(-1)?.state.viewMode)
      .toBe('split');
  });

  for (const end of [undefined, { endLine: 65, endColumn: 14 }]) {
    test(`view.reveal ${end === undefined ? 'of a line' : 'of a range'} reaches it in a document just opened in Split, with smooth scrolling on`, async ({ page }) => {
      await openEditorPage(page);
      // The harness asks for reduced motion, which switches smooth scrolling off.
      await page.evaluate(() => window.__folioHost.emit('theme.changed', { mode: 'light', accent: '#0078d4', reducedMotion: false }));
      const content = Array.from({ length: 67 }, (_, i) => (i % 2 === 1 ? '' : i < 60 ? `line ${String(i + 1)}` : `line ${String(i + 1)} ${'is wider than half the window '.repeat(3)}`)).join('\n');
      // As the host does for a match, a broken link or --line: all three before the pane has its width.
      await page.evaluate(
        async ([p, to]) => {
          const opened = window.__folioHost.request('doc.open', p);
          void window.__folioHost.emit('view.setMode', { docId: 'd1', mode: 'split' });
          void window.__folioHost.emit('view.reveal', { docId: 'd1', line: 65, column: 3, ...to });
          await opened;
        },
        [{ ...docOpen, content }, end] as const,
      );
      await waitRendered(page, 1);
      await expect(page.locator('.view-line', { hasText: 'line 65' })).toBeInViewport();
      // Longer than a glide takes (125 ms): nothing moves it away again.
      await page.waitForTimeout(500);
      await expect(page.locator('.view-line', { hasText: 'line 65' })).toBeInViewport();
    });

    test(`view.reveal ${end === undefined ? 'of a line' : 'of a range'} centers it when the document changes from Rendered to Split`, async ({ page }) => {
      await openEditorPage(page);
      const content = Array.from({ length: 100 }, (_, i) => (i % 2 === 0 ? `line ${String(i + 1)}` : '')).join('\n');
      await page.evaluate((p) => window.__folioHost.request('doc.open', p), { ...docOpen, content });
      await setMode(page, 'rendered');
      await waitRendered(page, 1);
      await expect(page.locator('#folio-editor')).toBeHidden();
      await page.waitForTimeout(300); // the hidden editor has noticed that it has no size
      await page.evaluate((to) => {
        void window.__folioHost.emit('view.setMode', { docId: 'd1', mode: 'split' });
        void window.__folioHost.emit('view.reveal', { docId: 'd1', line: 65, column: 3, ...to });
      }, end);
      const line = page.locator('.view-line', { hasText: 'line 65' });
      await expect(line).toBeInViewport();
      const pane = await box(page, '#folio-editor');
      const at = await line.boundingBox();
      if (pane === null || at === null) throw new Error('no split layout');
      expect(Math.abs(at.y + at.height / 2 - pane.height / 2)).toBeLessThan(pane.height / 4);
    });
  }
});
