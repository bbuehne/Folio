/**
 * Links, document-folder images and remote content in the built page in Edge (folio-7aq.5, ADR 0232-0234),
 * against the fake host of harness.ts. Playwright's routing stands in for the WebView2 request filter:
 * every non-app URL is aborted and recorded unless the test serves it, so "no request" is observable.
 */
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { expect, test, type Page } from '@playwright/test';
import type { ContentPolicy, DocOpenPayload, LinkOpenPayload } from '../../src/bridge/protocol';
import { openEditorPage, waitRendered, type EditorPage, type EditorPageOptions } from './harness';

const PNG = readFileSync(resolve(import.meta.dirname, '../../../../fixtures/markdown/images/sample.png'));
const FOLDER = 'https://doc-0123456789abcdef.folio.invalid/';
const REMOTE = 'https://images.example.test/remote.png';

async function open(page: Page, content: string, contentPolicy: ContentPolicy, seq = 1): Promise<void> {
  const payload: DocOpenPayload = {
    docId: 'd1', displayName: 'test.md', languageId: 'markdown', newLineEol: 'lf', content, version: 1, readOnly: false, contentPolicy,
  };
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload);
  await page.evaluate(() => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: 'rendered' }));
  await waitRendered(page, seq);
}

async function pageRequests(page: Page, type: string): Promise<unknown[]> {
  return page.evaluate((t) => window.__folioHost.received.filter((m) => m.kind === 'request' && m.type === t).map((m) => m.payload), type);
}

const imageLoaded = (page: Page, alt: string): Promise<boolean> =>
  page.locator(`#folio-preview img[alt="${alt}"]`).evaluate((img: HTMLImageElement) => img.complete && img.naturalWidth > 0);

async function openPage(page: Page, options: EditorPageOptions = {}): Promise<EditorPage> {
  return openEditorPage(page, {
    answers: { 'link.open': { result: { opened: true, outcome: 'external' } } },
    ...options,
  });
}

test.describe('content policy and links', () => {
  test('a link click sends link.open and the page never navigates or opens a window', async ({ page, context }) => {
    const env = await openPage(page);
    await open(page, '[web](https://example.com/page) [mail](mailto:me@example.com) [doc](../other.md#setup) [bad](javascript:alert(1))\n\n<a href="https://example.com/raw" target="_blank">raw</a>\n', { remoteAllowed: false });
    const url = page.url();
    const popups: string[] = [];
    context.on('page', (p) => popups.push(p.url()));

    for (const name of ['web', 'mail', 'doc', 'bad', 'raw']) {
      await page.locator('#folio-preview a', { hasText: name }).click();
    }

    // Shift+click (new window gesture) goes to the host like a click; middle-click (new tab) is swallowed.
    await page.locator('#folio-preview a', { hasText: 'web' }).click({ modifiers: ['Shift'] });
    await page.locator('#folio-preview a', { hasText: 'web' }).click({ button: 'middle' });

    await expect.poll(async () => (await pageRequests(page, 'link.open')).length).toBe(5);
    const hrefs = ((await pageRequests(page, 'link.open')) as LinkOpenPayload[]).map((p) => p.href);
    expect(hrefs).toEqual(['https://example.com/page', 'mailto:me@example.com', '../other.md#setup', 'https://example.com/raw', 'https://example.com/page']);
    expect(await page.locator('#folio-preview a[target]').count()).toBe(0);
    expect(page.url()).toBe(url);
    expect(popups).toEqual([]);
    expect(context.pages()).toHaveLength(1);
    expect(env.blocked).toEqual([]);
    expect(env.errors).toEqual([]);
  });

  test('relative images load from the document folder host, and nothing outside it is requested', async ({ page }) => {
    const env = await openPage(page, {
      serve: (url) => (url.origin + '/' === FOLDER && url.pathname === '/images/sample.png' ? { body: PNG, contentType: 'image/png' } : undefined),
    });
    await open(page, '![inside](images/sample.png)\n\n![dotted](sub/../images/sample.png)\n\n![outside](../secret.png)\n\n![encoded](..%2fsecret.png)\n\n![abs](C:/Windows/win.ini)\n', { resourceBase: FOLDER, remoteAllowed: false });

    await expect.poll(() => imageLoaded(page, 'inside')).toBe(true);
    await expect.poll(() => imageLoaded(page, 'dotted')).toBe(true);
    for (const alt of ['outside', 'encoded', 'abs']) {
      expect(await page.locator(`#folio-preview img[alt="${alt}"]`).getAttribute('src')).toBeNull();
    }

    expect(new Set(env.served)).toEqual(new Set([`${FOLDER}images/sample.png`]));
    expect(env.blocked).toEqual([]);
  });

  test('an untitled document loads no relative image', async ({ page }) => {
    const env = await openPage(page);
    await open(page, '![inside](images/sample.png)\n', { remoteAllowed: false });
    expect(await page.locator('#folio-preview img[alt="inside"]').getAttribute('src')).toBeNull();
    expect(env.blocked).toEqual([]);
    expect(env.served).toEqual([]);
  });

  test('a remote image makes no request until Load, then loads after the host allows it', async ({ page }) => {
    const env = await openPage(page, {
      serve: (url) => (url.href === REMOTE ? { body: PNG, contentType: 'image/png' } : undefined),
      answers: {
        'content.requestRemote': {
          before: [{ type: 'content.policy', payload: { docId: 'd1', policy: { remoteAllowed: true } } }],
          result: { allowed: true },
        },
      },
    });
    await open(page, `# Remote\n\n![remote](${REMOTE})\n`, { remoteAllowed: false });

    const bar = page.locator('.folio-remote-bar');
    await expect(bar).toBeVisible();
    await expect(bar).toContainText('Remote content is blocked');
    await expect(bar.getByRole('button', { name: 'Load for this document' })).toBeVisible();
    expect(await page.locator('#folio-preview img[alt="remote"]').getAttribute('src')).toBeNull();
    expect(env.served).toEqual([]);
    expect(env.blocked).toEqual([]);

    await bar.getByRole('button', { name: 'Load for this document' }).click();
    await expect.poll(() => imageLoaded(page, 'remote')).toBe(true);
    await expect(bar).toBeHidden();
    expect(await pageRequests(page, 'content.requestRemote')).toEqual([{ docId: 'd1' }]);
    expect(env.served).toEqual([REMOTE]);
    expect(env.blocked).toEqual([]);
  });

  test('a refused Load keeps the image blocked', async ({ page }) => {
    const env = await openPage(page, { answers: { 'content.requestRemote': { result: { allowed: false } } } });
    await open(page, `![remote](${REMOTE})\n`, { remoteAllowed: false });
    await page.getByRole('button', { name: 'Load for this document' }).click();
    await expect(page.locator('.folio-remote-bar')).toContainText('Remote content stays blocked for this document.');
    expect(await page.locator('#folio-preview img[alt="remote"]').getAttribute('src')).toBeNull();
    expect(env.blocked).toEqual([]);
  });

  test('the document cannot cover or fake the remote-content bar', async ({ page }) => {
    await openPage(page);
    const cover = '<div style="position:fixed;top:0;left:0;width:100%;height:100%;z-index:9999;background:red">cover</div>\n\n<div class="folio-remote-bar">fake</div>\n\n';
    await open(page, `${cover}![remote](${REMOTE})\n`, { remoteAllowed: false });
    const button = page.getByRole('button', { name: 'Load for this document' });
    await expect(button).toBeVisible();
    // The element at the button's centre is the button (nothing from the document is painted over it).
    const onTop = await button.evaluate((b) => {
      const r = b.getBoundingClientRect();
      return document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2) === b;
    });
    expect(onTop).toBe(true);
    expect(await page.locator('#folio-preview .folio-markdown .folio-remote-bar').count()).toBe(0);
  });
});
