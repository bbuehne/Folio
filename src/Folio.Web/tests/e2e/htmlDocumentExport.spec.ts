/**
 * Offline proof for the export of an HTML document (folio-u6y.5, ADR 0630).
 *
 * The files loaded here are what `Folio.Core.Export.HtmlDocumentExport` makes of `fixtures/html/export-site` (relative
 * stylesheet with an `@import`, a woff2 font, PNG and SVG images, a `srcset`, style attributes, an external and an inline
 * script, a frame, a remote image, a traversal and a dot-folder reference). The Core test
 * `HtmlDocumentExportTests.The_fixture_export_is_the_file_the_offline_browser_test_loads` fails unless these files are the
 * assembler's current output, so this test checks the real export, not a copy written by hand.
 *
 * Each file is loaded into a browser context that is offline and aborts every request: the stylesheet and its import apply,
 * every image decodes, the font loads (only possible from its data: URL), nothing is requested, and nothing complains (a CSP
 * violation would be a console error). With scripts off no script exists and the noscript text shows; with scripts on the
 * page's scripts run inside the sandboxed frame, which has an opaque origin and cannot reach its parent.
 */
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { expect, test, type Browser, type Frame, type Page } from '@playwright/test';

const EXPORTS = resolve(import.meta.dirname, 'html-export');

async function openOffline(browser: Browser, file: string): Promise<{ view: Page; requests: string[]; problems: string[]; close: () => Promise<void> }> {
  const context = await browser.newContext();
  await context.setOffline(true);
  // A file: navigation counts as network in Chromium's offline mode, and setContent closes the browser when the content has
  // a sandboxed srcdoc frame (seen with Edge and Playwright 1.65), so the exported bytes are answered by the route handler
  // for one fixed URL. That one answer is the only thing not aborted; every other request is aborted and recorded.
  const address = `https://export.invalid/${file}`;
  const body = readFileSync(resolve(EXPORTS, file));
  const requests: string[] = [];
  await context.route('**/*', async (route) => {
    if (route.request().url() === address) {
      await route.fulfill({ status: 200, contentType: 'text/html; charset=utf-8', body });
      return;
    }

    requests.push(route.request().url());
    await route.abort('internetdisconnected');
  });
  const view = await context.newPage();
  const problems: string[] = [];
  view.on('console', (m) => {
    if (m.type() === 'error' || m.type() === 'warning') problems.push(m.text());
  });
  view.on('pageerror', (e) => problems.push(e.message));
  view.on('requestfailed', (r) => {
    if (r.url() !== address) problems.push(`failed: ${r.url()}`);
  });
  await view.goto(address, { waitUntil: 'load' });
  return { view, requests, problems, close: () => context.close() };
}

/** The checks both exports must pass, in the document that holds the page (the top page, or the sandboxed frame). */
async function expectSelfContainedPage(doc: Page | Frame): Promise<void> {
  // The stylesheet and the file it imports apply.
  expect(await doc.locator('h1').evaluate((h) => getComputedStyle(h).color)).toBe('rgb(10, 120, 60)');
  expect(await doc.locator('#banner').evaluate((p) => getComputedStyle(p).backgroundImage)).toMatch(/^url\("data:image\/png;base64,/);
  expect(await doc.locator('#styled-block').evaluate((d) => getComputedStyle(d).backgroundImage)).toMatch(/^url\("data:image\/svg\+xml;base64,/);

  // Every image decodes from its data: URL, including the srcset choice and the CSS backgrounds.
  for (const [id, width] of [['#photo', 64], ['#vector', 32], ['#srcset', 64]] as const) {
    const image = doc.locator(id);
    await expect.poll(() => image.evaluate((img: HTMLImageElement) => img.complete && img.naturalWidth > 0)).toBe(true);
    expect(await image.evaluate((img: HTMLImageElement) => img.currentSrc.startsWith('data:image/'))).toBe(true);
    expect(await image.evaluate((img: HTMLImageElement) => img.width)).toBe(width);
  }

  const backgrounds = await doc.evaluate(async () => {
    const urls = ['#banner', '#styled-attr', '#styled-block'].map((s) => {
      const element = document.querySelector(s);
      const match = element === null ? null : /^url\("(.*)"\)$/.exec(getComputedStyle(element).backgroundImage);
      return match?.[1] ?? '';
    });
    return Promise.all(urls.map(async (url) => {
      const img = new Image();
      img.src = url;
      try {
        await img.decode();
        return img.naturalWidth > 0;
      } catch {
        return false;
      }
    }));
  });
  expect(backgrounds).toEqual([true, true, true]);

  // The font loaded (offline, so only from its data: URL) and the body is set in it.
  const font = await doc.evaluate(async () => {
    await document.fonts.ready;
    const faces = [...document.fonts].map((f) => ({ family: f.family.replace(/["']/g, ''), status: f.status }));
    return {
      loaded: faces.some((f) => f.family === 'FixtureFont' && f.status === 'loaded'),
      failed: faces.filter((f) => f.status === 'error').map((f) => f.family),
      check: document.fonts.check('16px FixtureFont'),
      body: getComputedStyle(document.body).fontFamily,
    };
  });
  expect(font.failed).toEqual([]);
  expect(font.loaded).toBe(true);
  expect(font.check).toBe(true);
  expect(font.body).toContain('FixtureFont');

  // Left out: the frame, the remote image (remote content was off), and the references outside the view's scope.
  expect(await doc.locator('iframe').count()).toBe(0);
  for (const id of ['#remote', '#outside', '#dotfile']) {
    expect(await doc.locator(id).getAttribute('src')).toBeNull();
  }

  // Text survived the UTF-8 round trip, and links stay links.
  expect(await doc.locator('h1').textContent()).toBe('Café 日本語 export check');
  expect(await doc.locator('#external').getAttribute('href')).toBe('https://example.com/');
  expect(await doc.locator('meta[http-equiv="Content-Security-Policy"]').getAttribute('content')).toContain("default-src 'none'");
}

test.describe('export of an HTML document to self-contained HTML', () => {
  test('with scripts off the file renders completely offline, has no script and shows the noscript text', async ({ browser }) => {
    const { view, requests, problems, close } = await openOffline(browser, 'export-site.scripts-off.html');
    try {
      await expectSelfContainedPage(view);
      expect(await view.locator('script').count()).toBe(0);
      expect(await view.locator('#script-output').textContent()).toBe('Script did not run.');
      await expect(view.locator('#noscript-note')).toBeVisible();
      expect(await view.locator('meta[http-equiv="Content-Security-Policy"]').getAttribute('content')).toContain("script-src 'none'");
      expect(requests).toEqual([]);
      expect(problems).toEqual([]);
    } finally {
      await close();
    }
  });

  test('with scripts on the page runs its scripts offline inside a sandboxed frame with an opaque origin', async ({ browser }) => {
    const { view, requests, problems, close } = await openOffline(browser, 'export-site.scripts-on.html');
    try {
      // The outer file is only the frame: no script of its own.
      expect(await view.locator('script').count()).toBe(0);
      const holder = view.locator('iframe');
      expect(await holder.getAttribute('sandbox')).toBe('allow-scripts allow-top-navigation-by-user-activation');
      expect((await holder.boundingBox())?.height ?? 0).toBeGreaterThan(300);
      const frame = view.frames().find((f) => f !== view.mainFrame());
      if (frame === undefined) throw new Error('the export has no frame');
      const page = frame;
      await page.waitForLoadState('load');

      await expectSelfContainedPage(page);
      // The external script (now a data: URL) and the inline one ran.
      await expect(page.locator('#script-output')).toHaveText('Script ran.');
      expect(await page.locator('h1').getAttribute('data-inline')).toBe('ran');
      expect(await page.locator('#noscript-note').count()).toBe(0);

      // The sandbox: an opaque origin, no storage, no way into the parent page.
      const sandbox = await page.evaluate(() => {
        let storage = 'available';
        try {
          localStorage.getItem('x');
        } catch {
          storage = 'blocked';
        }

        let parentDocument: string;
        try {
          parentDocument = `reachable: ${window.parent.document.title}`;
        } catch {
          parentDocument = 'blocked';
        }

        return { origin: window.origin, storage, parentDocument };
      });
      expect(sandbox).toEqual({ origin: 'null', storage: 'blocked', parentDocument: 'blocked' });

      expect(requests).toEqual([]);
      expect(problems).toEqual([]);
    } finally {
      await close();
    }
  });
});
