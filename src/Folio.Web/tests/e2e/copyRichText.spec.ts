/**
 * Copy as Rich Text in the built page, in Edge (folio-u6y.3, ADR 0620 to 0622): a selection of the rendered preview made
 * with real input (the preview's own context menu, Select All; a mouse drag) is answered over `clipboard.richSelection` as
 * cleaned HTML with image tokens, RTF and plain text; Ctrl+C in the preview puts the plain text on the event's clipboard
 * at once and asks the host for the command; the context menu's Copy does the same. The machine's clipboard is never
 * read or written: the copy event's own DataTransfer is inspected.
 */
import { expect, test, type Page } from '@playwright/test';
import type { ClipboardRichSelectionResult, DocOpenPayload } from '../../src/bridge/protocol';
import { openEditorPage, waitRendered, type HostMessage } from './harness';

const FOLDER = 'https://doc-0123456789abcdef.folio.invalid/';
// A 1x1 transparent PNG served for the document's image, so the preview shows it.
const PNG = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==', 'base64');

const DOCUMENT = [
  '# Copy check ü',
  '',
  'Some **bold** text with a [link](https://example.com/page) and `code`.',
  '',
  '- one',
  '- two',
  '',
  '| a | b |',
  '|---|---|',
  '| 1 | 2 |',
  '',
  'Euler: $e^{i\\pi} + 1 = 0$.',
  '',
  '```ts',
  'const answer = 42;',
  '```',
  '',
  '![chart](images/chart.png)',
  '',
].join('\n');

async function open(page: Page): Promise<void> {
  const payload: DocOpenPayload = {
    docId: 'd1', displayName: 'copy-check.md', languageId: 'markdown', newLineEol: 'lf', content: DOCUMENT, version: 1, readOnly: false,
    contentPolicy: { resourceBase: FOLDER, remoteAllowed: false },
  };
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload);
  await page.evaluate(() => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: 'rendered' }));
  await waitRendered(page, 1);
}

async function richSelection(page: Page): Promise<ClipboardRichSelectionResult> {
  const reply: HostMessage = await page.evaluate(() => window.__folioHost.request('clipboard.richSelection', { docId: 'd1' }));
  expect(reply.error).toBeUndefined();
  return reply.payload as ClipboardRichSelectionResult;
}

const commands = (page: Page): Promise<unknown[]> => page.evaluate(() => window.__folioHost.events('command.invoke'));

test.describe('copy the rendered selection as rich text', () => {
  test('Select All from the preview context menu is answered as cleaned HTML, RTF and text', async ({ page }) => {
    const env = await openEditorPage(page, { serve: (url) => (url.href === `${FOLDER}images/chart.png` ? { body: PNG, contentType: 'image/png' } : undefined) });
    await open(page);
    expect((await richSelection(page)).empty).toBe(true);

    await page.locator('#folio-preview .folio-markdown h1').click({ button: 'right' });
    const menu = page.locator('.folio-context-menu[role="menu"]');
    await expect(menu).toBeVisible();
    await menu.getByRole('menuitem', { name: /Select All/ }).click();
    await expect(menu).toHaveCount(0);

    const result = await richSelection(page);
    expect(result.empty).toBe(false);
    const html = result.html;
    expect(html).toContain('<h1>Copy check ü</h1>');
    expect(html).toContain('<strong>bold</strong>');
    expect(html).toContain('<a href="https://example.com/page">link</a>');
    expect(html).toMatch(/<ul>\s*<li>one<\/li>\s*<li>two<\/li>\s*<\/ul>/);
    expect(html).toMatch(/<td[^>]*>1<\/td>/);
    expect(html).toMatch(/<code[^>]*>\$e\^\{i\\pi\} \+ 1 = 0\$<\/code>/); // math as TeX (ADR 0621)
    expect(html).not.toContain('katex');
    expect(html).toMatch(/<pre[^>]*><code>[\s\S]*answer[\s\S]*<\/code><\/pre>/);
    expect(html).not.toMatch(/<script|<svg|class=|data-folio|on[a-z]+=|folio-code-tools/i);
    expect(result.images).toHaveLength(1);
    const [image] = result.images;
    expect(image?.url).toBe(`${FOLDER}images/chart.png`);
    expect(image?.alt).toBe('chart');
    expect(image?.width).toBe(1);
    expect(html).toContain(`src="${image?.token ?? ''}"`);
    expect(result.rtf.startsWith('{\\rtf1')).toBe(true);
    expect(result.rtf).toContain(`{\\*\\folioimage ${image?.token ?? ''}}`);
    expect(result.rtf).toContain('HYPERLINK "https://example.com/page"');
    expect(result.text).toContain('Copy check ü\n\nSome bold text with a link and code.\n\n- one\n- two\n\na\tb\n1\t2\n');
    expect(env.errors).toEqual([]);
  });

  test('a mouse drag over part of the preview copies only that part', async ({ page }) => {
    await openEditorPage(page);
    await open(page);
    const first = page.locator('#folio-preview .folio-markdown li').first();
    const second = page.locator('#folio-preview .folio-markdown li').nth(1);
    const a = await first.boundingBox();
    const b = await second.boundingBox();
    if (a === null || b === null) throw new Error('list items are not laid out');
    await page.mouse.move(a.x + 1, a.y + a.height / 2);
    await page.mouse.down();
    await page.mouse.move(b.x + b.width - 1, b.y + b.height / 2, { steps: 5 });
    await page.mouse.up();

    const result = await richSelection(page);
    expect(result.empty).toBe(false);
    expect(result.html).toMatch(/^<div><ul>[\s\S]*one[\s\S]*two[\s\S]*<\/ul><\/div>$/);
    expect(result.html).not.toContain('h1');
    expect(result.text).toBe('- one\n- two\n');
  });

  test('Ctrl+C in the preview sets the plain text now and asks the host; the context menu Copy does the same', async ({ page }) => {
    await openEditorPage(page);
    await open(page);
    // Record what the copy event's DataTransfer holds after the page's handler (it listens on the document; this is later).
    await page.evaluate(() => {
      const seen: { text: string; prevented: boolean }[] = [];
      Reflect.set(window, '__copies', seen);
      window.addEventListener('copy', (e) => seen.push({ text: e.clipboardData?.getData('text/plain') ?? '', prevented: e.defaultPrevented }));
    });
    await page.locator('#folio-preview .folio-markdown h1').click({ clickCount: 3 });
    await page.keyboard.press('Control+C');

    await expect.poll(() => page.evaluate(() => (Reflect.get(window, '__copies') as unknown[]).length)).toBe(1);
    const [copy] = await page.evaluate(() => Reflect.get(window, '__copies') as { text: string; prevented: boolean }[]);
    expect(copy?.prevented).toBe(true);
    expect(copy?.text).toBe('Copy check ü\n');
    await expect.poll(() => commands(page)).toEqual([{ commandId: 'markdown.copyRichText' }]);

    await page.locator('#folio-preview .folio-markdown h1').click({ button: 'right' });
    await page.locator('.folio-context-menu').getByRole('menuitem', { name: /^Copy/ }).click();
    await expect.poll(() => commands(page)).toEqual([{ commandId: 'markdown.copyRichText' }, { commandId: 'markdown.copyRichText' }]);
    // The selection survived the menu, so the host's request that follows gets it.
    expect((await richSelection(page)).html).toContain('Copy check ü');
  });
});
