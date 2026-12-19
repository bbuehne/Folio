/**
 * The PDF view page (folio-7kw.4, ADR 0203) against real PDFs compiled by the pinned Tectonic (tests/e2e/assets/pdf, regenerated
 * by tools/latex/Build-PdfViewAssets.ps1).
 *
 * The page is served from dist/pdfview as https://pdf.folio.invalid/ with the headers the host sends (CSP included), the PDF as
 * document/<revision>.pdf, and every other request aborted and recorded, like the host's request filter. A fake
 * `window.chrome.webview` stands in for WebView2's web messages: the test is the host.
 */
import { readFile } from 'node:fs/promises';
import { extname, resolve, sep } from 'node:path';
import { expect, test, type Page } from '@playwright/test';

const ORIGIN = 'https://pdf.folio.invalid';
const DIST = resolve(import.meta.dirname, '../../dist/pdfview');
const ASSETS = resolve(import.meta.dirname, 'assets/pdf');

/** The page's policy as the host sends it (PdfViewPolicy in Folio.App.Wpf; kept equal by the App.Wpf tests). */
const PAGE_CSP =
  "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; font-src 'self' data:; worker-src 'self'; connect-src 'self'; frame-src 'none'; object-src 'none'; base-uri 'none'; form-action 'none'; media-src 'none'; manifest-src 'none'";
const WORKER_CSP = "default-src 'none'; script-src 'self' 'wasm-unsafe-eval'; connect-src 'self'";

const TYPES: Record<string, string> = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.mjs': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.svg': 'image/svg+xml',
  '.wasm': 'application/wasm',
};

interface Posted {
  v: number;
  type: string;
  [key: string]: unknown;
}

declare global {
  interface Window {
    __pdfPosted: Posted[];
    __pdfSend(message: unknown): void;
  }
}

/** Runs in the page before its scripts: the fake WebView2 channel. */
function installChannel(): void {
  const listeners: ((e: { data: unknown }) => void)[] = [];
  window.__pdfPosted = [];
  window.__pdfSend = (message: unknown): void => {
    const data: unknown = JSON.parse(JSON.stringify(message));
    for (const l of listeners) l({ data });
  };
  (window as unknown as { chrome: unknown }).chrome = {
    webview: {
      postMessage(message: unknown): void {
        window.__pdfPosted.push(JSON.parse(JSON.stringify(message)) as Posted);
      },
      addEventListener(type: string, listener: (e: { data: unknown }) => void): void {
        if (type === 'message') listeners.push(listener);
      },
    },
  };
}

interface Served {
  /** Revision number to asset file name. */
  documents: Map<number, string>;
  /** Requests that were not answered from dist/pdfview or the document map. */
  refused: string[];
  /** Every URL requested. */
  requested: string[];
}

async function openViewer(page: Page): Promise<Served> {
  const served: Served = { documents: new Map(), refused: [], requested: [] };
  await page.context().route('**/*', async (route) => {
    const url = new URL(route.request().url());
    served.requested.push(url.href);
    if (url.origin !== ORIGIN) {
      served.refused.push(url.href);
      await route.abort('blockedbyclient');
      return;
    }

    const doc = /^\/document\/(\d+)\.pdf$/.exec(url.pathname);
    if (doc !== null) {
      const name = served.documents.get(Number(doc[1]));
      if (name === undefined) {
        await route.fulfill({ status: 404, body: '' });
        return;
      }

      await route.fulfill({ status: 200, headers: { 'Content-Type': 'application/pdf', 'Cache-Control': 'no-store' }, body: await readFile(resolve(ASSETS, name)) });
      return;
    }

    const file = resolve(DIST, '.' + decodeURIComponent(url.pathname));
    if (!file.startsWith(DIST + sep)) {
      served.refused.push(url.href);
      await route.abort('blockedbyclient');
      return;
    }

    try {
      const body = await readFile(file);
      const type = TYPES[extname(file)] ?? 'application/octet-stream';
      const csp = file.endsWith('.html') ? PAGE_CSP : /pdf\.worker/.test(file) ? WORKER_CSP : PAGE_CSP;
      await route.fulfill({ status: 200, headers: { 'Content-Type': type, 'Content-Security-Policy': csp, 'X-Content-Type-Options': 'nosniff' }, body });
    } catch {
      served.refused.push(url.href);
      await route.fulfill({ status: 404, body: '' });
    }
  });
  await page.addInitScript(installChannel);
  await page.goto(`${ORIGIN}/pdf-viewer.html`);
  await expect.poll(() => posted(page, 'ready')).toHaveLength(1);
  return served;
}

async function posted(page: Page, type: string): Promise<Posted[]> {
  return page.evaluate((t) => window.__pdfPosted.filter((m) => m.type === t), type);
}

async function send(page: Page, message: Record<string, unknown>): Promise<void> {
  await page.evaluate((m) => {
    window.__pdfSend(m);
  }, { v: 1, ...message });
}

async function openRevision(page: Page, served: Served, revision: number, file: string, restore: unknown = null, zoom = 1): Promise<Posted> {
  served.documents.set(revision, file);
  await send(page, { type: 'open', revision, restore, zoom, theme: 'light' });
  await expect.poll(async () => (await posted(page, 'opened')).filter((m) => m.revision === revision)).toHaveLength(1);
  await expect(page.locator('html')).toHaveAttribute('data-folio-render-state', 'complete');
  const opened = (await posted(page, 'opened')).find((m) => m.revision === revision);
  if (opened === undefined) throw new Error('not opened');
  return opened;
}

/** The position the page reported last. */
async function lastPosition(page: Page): Promise<Posted | undefined> {
  return (await posted(page, 'position')).at(-1);
}

test.describe('PDF view', () => {
  test('shows a real compiled PDF and reports it opened, with no bridge, no other origin and no eval', async ({ page }) => {
    const served = await openViewer(page);
    const opened = await openRevision(page, served, 1, 'simple.pdf');
    expect(opened.pageCount).toBe(1);
    // The page was drawn: a canvas with pixels, and the text layer (for find and selection).
    await expect(page.locator('.folio-pdf-slot:not(.folio-pdf-slot-pending) .page canvas')).toHaveCount(1);
    await expect(page.locator('.folio-pdf-slot .textLayer')).toContainText('Hello, Folio');

    // No Folio bridge: every message the page sent is a v1 PDF-channel message (no envelope, no bridge.hello), and no app
    // code (bridge, Monaco, editor) was loaded: only files of dist/pdfview and the document were requested.
    const all = await page.evaluate(() => window.__pdfPosted);
    for (const m of all) {
      expect(m.v).toBe(1);
      expect(['ready', 'opened', 'failed', 'position', 'zoomRequest', 'pointer', 'findResult']).toContain(m.type);
      expect(m).not.toHaveProperty('kind');
    }
    expect(served.refused).toEqual([]);
    expect(served.requested.every((u) => u.startsWith(`${ORIGIN}/`))).toBe(true);
    expect(served.requested.some((u) => /editor|monaco|bridge/i.test(u))).toBe(false);
    expect(await page.evaluate(() => 'monaco' in window || 'folioBridge' in window || '__folioHost' in window)).toBe(false);

    // The CSP has no 'unsafe-eval'. Code that DevTools evaluates is exempt, so the probe is a string timer, which the page
    // itself compiles: it is refused with a CSP violation and never runs.
    const probe = await page.evaluate(async () => {
      const violations: string[] = [];
      document.addEventListener('securitypolicyviolation', (e) => violations.push(e.violatedDirective));
      // eslint-disable-next-line @typescript-eslint/no-implied-eval -- the point of the probe
      setTimeout('window.__evalRan = true', 0);
      await new Promise((r) => setTimeout(r, 100));
      return { ran: (window as unknown as { __evalRan?: boolean }).__evalRan === true, violations };
    });
    expect(probe.ran).toBe(false);
    expect(probe.violations).toContain('script-src');
  });

  test('keeps the reading position when a rebuilt PDF replaces the old one, and clamps when it got shorter', async ({ page }) => {
    const served = await openViewer(page);
    await openRevision(page, served, 1, 'pages.pdf');

    // Scroll to the middle of page 4.
    await page.evaluate(() => {
      const slot = document.querySelector<HTMLElement>('.folio-pdf-slot:not(.folio-pdf-slot-pending)');
      const p4 = slot?.querySelector<HTMLElement>('.page[data-page-number="4"]');
      if (slot === null || p4 == null) throw new Error('no page 4');
      slot.scrollTop = p4.offsetTop + p4.offsetHeight / 2;
    });
    await expect.poll(async () => (await lastPosition(page))?.page).toBe(4);
    const before = await lastPosition(page);
    expect(Number(before?.top)).toBeGreaterThan(0.4);
    expect(Number(before?.top)).toBeLessThan(0.6);

    // The host sends the rebuilt PDF with the last position: the view stays on page 4, same place.
    await openRevision(page, served, 2, 'pages.pdf', { page: before?.page, top: before?.top, left: before?.left });
    await expect.poll(async () => (await lastPosition(page))?.revision).toBe(2);
    const after = await lastPosition(page);
    expect(after?.page).toBe(4);
    expect(Math.abs(Number(after?.top) - Number(before?.top))).toBeLessThan(0.02);
    // Exactly one viewer is left: the old one was released after the swap.
    await expect(page.locator('.folio-pdf-slot')).toHaveCount(1);

    // A rebuild that removed pages: the view goes to the last page, not page 1.
    await openRevision(page, served, 3, 'short.pdf', { page: 4, top: 0.5, left: 0 });
    await expect.poll(async () => (await lastPosition(page))?.revision).toBe(3);
    expect((await lastPosition(page))?.page).toBe(2);
  });

  test('a reader who scrolls right after a PDF appears is not pulled back when pdf.js finishes measuring the pages', async ({ page }) => {
    const served = await openViewer(page);
    await openRevision(page, served, 1, 'pages.pdf');
    await page.evaluate(() => {
      const slot = document.querySelector<HTMLElement>('.folio-pdf-slot');
      const p4 = slot?.querySelector<HTMLElement>('.page[data-page-number="4"]');
      if (slot === null || p4 == null) throw new Error('no page 4');
      slot.scrollTop = p4.offsetTop + 10;
    });
    // Long enough for every late pdf.js layout event (pagesloaded) of a six-page document.
    await page.waitForTimeout(500);
    await expect.poll(async () => (await lastPosition(page))?.page).toBe(4);
    expect(await page.locator('.folio-pdf-slot').evaluate((s) => s.scrollTop > 0)).toBe(true);
  });

  test('never shows page 1 of the new document while it replaces a scrolled one', async ({ page }) => {
    const served = await openViewer(page);
    await openRevision(page, served, 1, 'pages.pdf');
    await page.evaluate(() => {
      const slot = document.querySelector<HTMLElement>('.folio-pdf-slot');
      const p5 = slot?.querySelector<HTMLElement>('.page[data-page-number="5"]');
      if (slot === null || p5 == null) throw new Error('no page 5');
      slot.scrollTop = p5.offsetTop;
      // Record, on every frame, which page is at the top of the shown viewer.
      (window as unknown as { __tops: number[] }).__tops = [];
      const watch = (): void => {
        const shown = document.querySelector<HTMLElement>('.folio-pdf-slot:not(.folio-pdf-slot-pending)');
        if (shown !== null) {
          const top = shown.scrollTop;
          const pages = [...shown.querySelectorAll<HTMLElement>('.page[data-page-number]')];
          const at = pages.find((p) => top < p.offsetTop + p.offsetHeight);
          (window as unknown as { __tops: number[] }).__tops.push(Number(at?.dataset['pageNumber'] ?? 0));
        }
        requestAnimationFrame(watch);
      };
      requestAnimationFrame(watch);
    });
    await expect.poll(async () => (await lastPosition(page))?.page).toBe(5);
    const before = await lastPosition(page);
    await openRevision(page, served, 2, 'pages.pdf', { page: before?.page, top: before?.top, left: before?.left });
    const tops = await page.evaluate(() => (window as unknown as { __tops: number[] }).__tops);
    expect(tops.length).toBeGreaterThan(0);
    expect(tops.every((p) => p === 5)).toBe(true);
  });

  test('finds text through the channel and reports the counts', async ({ page }) => {
    const served = await openViewer(page);
    await openRevision(page, served, 1, 'pages.pdf');
    await send(page, { type: 'find', op: 'start', query: 'Needle', matchCase: false, wholeWord: false });
    await expect.poll(async () => (await posted(page, 'findResult')).at(-1)).toMatchObject({ current: 1, total: 3 });
    await send(page, { type: 'find', op: 'next', query: 'Needle', matchCase: false, wholeWord: false });
    await expect.poll(async () => (await posted(page, 'findResult')).at(-1)).toMatchObject({ current: 2, total: 3 });
    await send(page, { type: 'find', op: 'previous', query: 'Needle', matchCase: false, wholeWord: false });
    await expect.poll(async () => (await posted(page, 'findResult')).at(-1)).toMatchObject({ current: 1, total: 3 });
    await expect(page.locator('.textLayer .highlight').first()).toBeVisible();
    await send(page, { type: 'find', op: 'start', query: 'needle', matchCase: true, wholeWord: false });
    await expect.poll(async () => (await posted(page, 'findResult')).at(-1)).toMatchObject({ total: 0 });
    await send(page, { type: 'find', op: 'stop', query: '', matchCase: false, wholeWord: false });
    await expect.poll(async () => (await posted(page, 'findResult')).at(-1)).toMatchObject({ current: 0, total: 0 });
  });

  test('draws links as plain anchors to the target (the host decides whether to follow them)', async ({ page }) => {
    const served = await openViewer(page);
    await openRevision(page, served, 1, 'pages.pdf');
    const link = page.locator('.annotationLayer a[href="https://example.com/folio"]');
    await expect(link).toHaveCount(1);
    // Top-frame navigation (the host cancels it and applies Folio's link policy), no new window, no referrer.
    expect(['', null]).toContain(await link.getAttribute('target'));
    expect(await link.getAttribute('rel')).toContain('noreferrer');
  });

  test('zoom from the host rescales the pages and keeps the place; Ctrl+wheel asks the host instead of zooming', async ({ page }) => {
    const served = await openViewer(page);
    await openRevision(page, served, 1, 'pages.pdf');
    const width = (): Promise<number> => page.locator('.page[data-page-number="1"]').evaluate((e) => (e as HTMLElement).offsetWidth);
    const at100 = await width();
    await send(page, { type: 'zoom', zoom: 1.5 });
    await expect.poll(width).toBeGreaterThan(at100 * 1.4);
    await page.mouse.move(200, 200);
    await page.keyboard.down('Control');
    await page.mouse.wheel(0, -100);
    await page.keyboard.up('Control');
    await expect.poll(async () => (await posted(page, 'zoomRequest')).at(-1)?.zoom).toBeCloseTo(1.65, 2);
  });

  test('reports a double-click as a PDF point on its page, for SyncTeX', async ({ page }) => {
    const served = await openViewer(page);
    await openRevision(page, served, 1, 'simple.pdf');
    const box = await page.locator('.page[data-page-number="1"]').boundingBox();
    if (box === null) throw new Error('no page box');
    await page.mouse.dblclick(box.x + 100, box.y + 100);
    const pointer = (await posted(page, 'pointer')).at(-1);
    expect(pointer).toMatchObject({ revision: 1, page: 1 });
    // SyncTeX's convention (folio-7kw.5, ADR 0848): points from the page's top-left corner, y down. At zoom 1 a point is 4/3 CSS px.
    expect(Number(pointer?.x)).toBeCloseTo(75, 0);
    expect(Number(pointer?.y)).toBeCloseTo(75, 0);
  });

  test('Jump to PDF scrolls to the box on its page and highlights it for a moment (SyncTeX)', async ({ page }) => {
    const served = await openViewer(page);
    await openRevision(page, served, 1, 'pages.pdf');

    await send(page, { type: 'reveal', revision: 1, page: 3, boxes: [{ x: 72, y: 300, w: 200, h: 15 }] });

    const mark = page.locator('.page[data-page-number="3"] .folio-sync-highlight');
    await expect(mark).toHaveCount(1);
    const geometry = await page.locator('.folio-pdf-slot').evaluate((slot) => {
      const p3 = slot.querySelector<HTMLElement>('.page[data-page-number="3"]');
      const m = slot.querySelector<HTMLElement>('.folio-sync-highlight');
      if (p3 === null || m === null) throw new Error('missing');
      const pageBox = p3.getBoundingClientRect();
      const markBox = m.getBoundingClientRect();
      const view = slot.getBoundingClientRect();
      return { left: markBox.left - pageBox.left, top: markBox.top - pageBox.top, width: markBox.width, markTopInView: markBox.top - view.top, viewHeight: view.height };
    });
    expect(geometry.left).toBeCloseTo(96, -1); // 72 pt × 4/3
    expect(geometry.top).toBeCloseTo(400, -1); // 300 pt × 4/3
    expect(geometry.width).toBeCloseTo(266.7, -1);
    expect(geometry.markTopInView).toBeGreaterThan(0); // in view, a third of the way down
    expect(geometry.markTopInView).toBeLessThan(geometry.viewHeight / 2);
    await expect(mark).toHaveCount(0, { timeout: 5_000 }); // gone after the moment
  });

  test('a PDF that cannot be read keeps the old one and says why with a fixed reason', async ({ page }) => {
    const served = await openViewer(page);
    await openRevision(page, served, 1, 'simple.pdf');
    await send(page, { type: 'open', revision: 2, restore: null, zoom: 1, theme: 'light' }); // not in the map: 404
    await expect.poll(async () => (await posted(page, 'failed')).at(-1)).toMatchObject({ revision: 2, reason: 'missing' });
    await expect(page.locator('.folio-pdf-slot')).toHaveCount(1);
    await expect(page.locator('.folio-pdf-slot')).toHaveAttribute('data-revision', '1');
  });

  test('ignores messages that are not protocol v1', async ({ page }) => {
    const served = await openViewer(page);
    served.documents.set(9, 'simple.pdf');
    await send(page, { type: 'open', revision: 9, restore: null, zoom: 1, theme: 'light', url: 'https://example.com/x.pdf' });
    await send(page, { v: 2, type: 'open', revision: 9, restore: null, zoom: 1, theme: 'light' });
    await page.waitForTimeout(300);
    expect(await posted(page, 'opened')).toHaveLength(0);
    expect(served.requested.some((u) => u.includes('example.com'))).toBe(false);
  });

  test('with no PDF, shows the note from the host in the theme, as text, and hides it once a PDF opens', async ({ page }) => {
    const served = await openViewer(page);
    const note = page.locator('#folio-pdf-note');
    await send(page, { type: 'clear', theme: 'dark', note: 'No PDF: the compile failed. <b>x</b>' });
    await expect(note).toBeVisible();
    await expect(note).toHaveText('No PDF: the compile failed. <b>x</b>'); // text, never markup
    await expect(note).toHaveAttribute('role', 'status');
    await expect(page.locator('#folio-pdf-note b')).toHaveCount(0);
    await expect(page.locator('html')).toHaveAttribute('data-folio-theme', 'dark');
    expect(await page.locator('body').evaluate((e) => getComputedStyle(e).backgroundColor)).toBe('rgb(31, 31, 31)');

    await send(page, { type: 'clear', theme: 'light', note: 'Compiling…' });
    await expect(note).toHaveText('Compiling…');
    await expect(page.locator('html')).toHaveAttribute('data-folio-theme', 'light');

    await openRevision(page, served, 1, 'simple.pdf');
    await expect(note).toBeHidden();

    await send(page, { type: 'clear', theme: 'light', note: 'Compiling…' });
    await expect(note).toBeVisible();
    await expect(page.locator('.folio-pdf-slot')).toHaveCount(0);
  });

  test('follows the theme for the chrome around the pages', async ({ page }) => {
    const served = await openViewer(page);
    await openRevision(page, served, 1, 'simple.pdf');
    await send(page, { type: 'theme', theme: 'dark' });
    await expect(page.locator('html')).toHaveAttribute('data-folio-theme', 'dark');
    const backdrop = await page.locator('.folio-pdf-slot').evaluate((e) => getComputedStyle(e).backgroundColor);
    expect(backdrop).toBe('rgb(31, 31, 31)');
  });
});
