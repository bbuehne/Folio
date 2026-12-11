/**
 * The Explorer preview pane page (folio-4x5.4, ADR 0736): the preview handler posts `show`, the page renders the Markdown
 * read-only through the editor page's pipeline (sanitized, themed) and answers `rendered`.
 */
import { expect, test } from '@playwright/test';
import { openExplorerPreviewPage, waitRendered } from './harness';

const DOCUMENT = [
  '# Release notes',
  '',
  'Some **bold** text and `code`, math $a^2+b^2=c^2$.',
  '',
  '```ts',
  'const answer = 42;',
  '```',
  '',
  '<img src="x" onerror="window.__pwned = true"><script>window.__pwned = true</script>',
  '',
  '[a link](https://example.com/) ![remote](https://example.com/cat.png)',
  '',
].join('\n');

test('renders a posted document, sanitized, and answers rendered', async ({ page }) => {
  const record = await openExplorerPreviewPage(page);
  await page.evaluate((text) => {
    window.__folioExplorer.send({ type: 'show', seq: 1, theme: 'light', text });
  }, DOCUMENT);
  await waitRendered(page, 1);

  await expect(page.locator('.folio-markdown h1')).toHaveText('Release notes');
  await expect(page.locator('.folio-markdown .katex').first()).toBeVisible();
  await expect(page.locator('.folio-markdown pre code').first()).toContainText('const answer = 42;');
  expect(await page.evaluate(() => (window as unknown as { __pwned?: boolean }).__pwned)).toBeUndefined();
  expect(await page.locator('.folio-markdown script').count()).toBe(0);
  // Remote content stays blocked and Explorer has no way to ask for it: the bar never shows.
  await expect(page.locator('.folio-remote-bar')).toBeHidden();
  expect(record.blocked).not.toContain('https://example.com/cat.png');
  expect(await page.evaluate(() => window.__folioExplorer.posted)).toEqual([{ type: 'rendered', seq: 1, blockErrors: 0 }]);
  expect(record.errors).toEqual([]);
});

test('a link click navigates nowhere', async ({ page }) => {
  await openExplorerPreviewPage(page);
  await page.evaluate(() => {
    window.__folioExplorer.send({ type: 'show', seq: 1, theme: 'light', text: '[go](https://example.com/)' });
  });
  await waitRendered(page, 1);
  await page.locator('.folio-markdown a').click();
  expect(page.url()).toBe('https://app.folio.invalid/explorer-preview.html');
});

test('follows the theme of each message', async ({ page }) => {
  await openExplorerPreviewPage(page);
  await page.evaluate(() => {
    window.__folioExplorer.send({ type: 'show', seq: 1, theme: 'dark', text: '# Dark' });
  });
  await waitRendered(page, 1);
  const background = await page.locator('#folio-preview').evaluate((el) => getComputedStyle(el).backgroundColor);
  expect(background).toBe('rgb(30, 30, 30)');
  expect(await page.evaluate(() => document.documentElement.dataset['folioTheme'])).toBe('dark');

  await page.evaluate(() => {
    window.__folioExplorer.send({ type: 'show', seq: 2, theme: 'light', text: '# Light' });
  });
  await waitRendered(page, 2);
  await expect(page.locator('.folio-markdown h1')).toHaveText('Light');
  expect(await page.locator('#folio-preview').evaluate((el) => getComputedStyle(el).backgroundColor)).toBe('rgb(255, 255, 255)');
});

test('shows a notice instead of a document, and ignores malformed messages', async ({ page }) => {
  await openExplorerPreviewPage(page);
  await page.evaluate(() => {
    window.__folioExplorer.send({ type: 'show', seq: 1, theme: 'light', text: 'a', notice: 'b' });
    window.__folioExplorer.send({ type: 'show', seq: 1, theme: 'light', notice: 'This file is too large to preview (12 MB).' });
  });
  await waitRendered(page, 1);
  await expect(page.locator('.folio-explorer-notice')).toHaveText('This file is too large to preview (12 MB).');
  await expect(page.locator('#folio-preview')).toBeHidden();
  expect(await page.evaluate(() => window.__folioExplorer.posted)).toEqual([{ type: 'rendered', seq: 1, blockErrors: 0 }]);
});

test('relative images load from the document folder host only', async ({ page }) => {
  const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==', 'base64');
  const record = await openExplorerPreviewPage(page, (url) =>
    url.host === 'doc-0123456789abcdef.folio.invalid' && url.pathname === '/pic.png' ? { body: png, contentType: 'image/png' } : undefined,
  );
  await page.evaluate(() => {
    window.__folioExplorer.send({ type: 'show', seq: 1, theme: 'light', text: '![pic](pic.png)', resourceBase: 'https://doc-0123456789abcdef.folio.invalid/' });
  });
  await waitRendered(page, 1);
  expect(record.served).toEqual(['https://doc-0123456789abcdef.folio.invalid/pic.png']);
  expect(await page.locator('.folio-markdown img').evaluate((img) => (img as HTMLImageElement).naturalWidth)).toBe(1);
});
