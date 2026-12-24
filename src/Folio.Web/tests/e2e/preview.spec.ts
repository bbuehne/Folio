/**
 * Live Markdown preview in the built editor page (folio-7aq.14, ADR 0214 to 0217), in Edge against the
 * fake host of harness.ts: render-complete in Rendered and Split, live update latency, incremental
 * patching, scroll sync both ways, scroll preservation, the size threshold, links and images.
 *
 * Latency numbers are printed (`[latency]` lines) and recorded in ADR 0214. The assertions use the
 * SPEC target (150 ms) for the typical fixture only; the long fixture is measured, not gated.
 */
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, RenderCompletedPayload, ViewStatePayload } from '../../src/bridge/protocol';
import { DEFAULT_HELLO, openEditorPage, waitRendered } from './harness';
import { DOCUMENT_START } from './keys';

const FIXTURES = resolve(import.meta.dirname, '../../../../fixtures/markdown');
const fixture = (name: string): string => readFileSync(resolve(FIXTURES, name), 'utf8');
const FOLDER = 'https://doc-0123456789abcdef.folio.invalid/';

function payload(content: string, docId = 'd1', version = 1): DocOpenPayload {
  return { docId, displayName: 'test.md', languageId: 'markdown', newLineEol: 'lf', content, version, readOnly: false };
}

async function open(page: Page, content: string, mode: 'raw' | 'rendered' | 'split', seq = 1, docId = 'd1'): Promise<void> {
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload(content, docId));
  await page.evaluate(([d, m]) => window.__folioHost.emit('view.setMode', { docId: d, mode: m }), [docId, mode] as const);
  await waitRendered(page, seq);
}

async function completed(page: Page): Promise<RenderCompletedPayload[]> {
  return (await page.evaluate(() => window.__folioHost.events('render.completed'))) as RenderCompletedPayload[];
}

async function lastViewState(page: Page): Promise<ViewStatePayload['state'] | undefined> {
  return ((await page.evaluate(() => window.__folioHost.events('view.state'))) as ViewStatePayload[]).at(-1)?.state;
}

/** Source line of the first preview block whose bottom is below the pane's top edge. */
async function previewTopLine(page: Page): Promise<number> {
  return page.evaluate(() => {
    const pane = document.getElementById('folio-preview');
    if (pane === null) return -1;
    const top = pane.getBoundingClientRect().top;
    for (const el of pane.querySelectorAll('.folio-markdown > [data-source-start]')) {
      if (el.getBoundingClientRect().bottom > top + 1) return Number(el.getAttribute('data-source-start'));
    }

    return -1;
  });
}

/** Puts the caret at the end of `line` (1-based) by keyboard. */
async function caretToLineEnd(page: Page, line: number): Promise<void> {
  // A fixed point in the editor pane: `.view-lines` of a document with long lines is wider than the
  // pane, and clicking its centre would land outside the editor.
  await page.locator('#folio-editor').click({ position: { x: 120, y: 40 } });
  await page.keyboard.press(DOCUMENT_START);
  for (let i = 1; i < line; i++) await page.keyboard.press('ArrowDown');
  await page.keyboard.press('End');
}

/**
 * Installs latency probes: keydown time (capture phase, before Monaco) and the time the preview's
 * DOM shows each page version (`data-folio-preview-version`, set right after the patch) plus the
 * next animation frame (the paint). Returns per-keystroke latencies.
 */
async function installProbe(page: Page): Promise<void> {
  await page.evaluate(() => {
    const w = window as unknown as { __probe: { keys: number[]; shown: Map<number, [number, number]> } };
    w.__probe = { keys: [], shown: new Map() };
    window.addEventListener('keydown', () => w.__probe.keys.push(performance.now()), true);
    const pane = document.getElementById('folio-preview');
    if (pane === null) return;
    new MutationObserver(() => {
      const v = Number(pane.dataset['folioPreviewVersion']);
      if (w.__probe.shown.has(v)) return;
      const t = performance.now();
      w.__probe.shown.set(v, [t, t]);
      requestAnimationFrame(() => w.__probe.shown.set(v, [t, performance.now()]));
    }).observe(pane, { attributes: true, attributeFilter: ['data-folio-preview-version'] });
  });
}

/** Latency of keystroke i = first time the preview showed version >= base + i + 1, minus its keydown. */
async function latencies(page: Page, baseVersion: number): Promise<{ dom: number[]; paint: number[] }> {
  return page.evaluate((base) => {
    const w = window as unknown as { __probe: { keys: number[]; shown: Map<number, [number, number]> } };
    const dom: number[] = [];
    const paint: number[] = [];
    w.__probe.keys.forEach((k, i) => {
      let best: [number, number] | undefined;
      for (const [v, times] of w.__probe.shown) if (v >= base + i + 1 && (best === undefined || times[0] < best[0])) best = times;
      if (best !== undefined) {
        dom.push(best[0] - k);
        paint.push(best[1] - k);
      }
    });
    return { dom, paint };
  }, baseVersion);
}

function summary(values: number[]): string {
  const s = [...values].sort((a, b) => a - b);
  const at = (q: number): number => s[Math.min(s.length - 1, Math.floor(q * s.length))] ?? NaN;
  return `n=${String(s.length)} min=${at(0).toFixed(1)} p50=${at(0.5).toFixed(1)} p90=${at(0.9).toFixed(1)} max=${(s.at(-1) ?? NaN).toFixed(1)} ms`;
}

/** Mouse-wheel scrolling over an element, as a user does it (Monaco scrolls a bounded amount per event). */
async function wheel(page: Page, selector: string, events: number, deltaY = 200): Promise<void> {
  const box = await page.locator(selector).boundingBox();
  if (box === null) throw new Error(`${selector} is not laid out`);
  await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
  for (let i = 0; i < events; i++) {
    await page.mouse.wheel(0, deltaY);
    await page.waitForTimeout(16);
  }
}

const median = (values: number[]): number => [...values].sort((a, b) => a - b)[Math.floor(values.length / 2)] ?? NaN;

test.describe('live preview', () => {
  test('a Rendered page reaches render-complete with the rendered fixture and reports render.completed', async ({ page }) => {
    // The document has a folder (as a saved file does): its relative image is served from the fixtures and its
    // Vega-Lite chart's data file (data/cars.csv) is answered by the fake host's content.readData (folio-7aq.20).
    const env = await openEditorPage(page, {
      answers: { 'content.readData': { result: { text: readFileSync(resolve(FIXTURES, 'data/cars.csv'), 'utf8') } } },
      serve: (url) =>
        url.origin + '/' === FOLDER && url.pathname === '/images/sample.png' ? { body: readFileSync(resolve(FIXTURES, 'images/sample.png')), contentType: 'image/png' } : undefined,
    });
    await page.evaluate((p) => window.__folioHost.request('doc.open', p), { ...payload(fixture('kitchen-sink.md')), contentPolicy: { resourceBase: FOLDER, remoteAllowed: false } });
    await page.evaluate(() => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: 'rendered' }));
    await waitRendered(page, 1);
    const pane = page.locator('#folio-preview');
    await expect(pane.locator('h1')).toHaveText('Kitchen sink');
    await expect(pane.locator('table')).toHaveCount(1);
    await expect(pane.locator('.markdown-alert')).not.toHaveCount(0);
    // Raw HTML is sanitized (folio-7aq.5); the remote image stays without src (remote content is not allowed).
    await expect(pane.locator('iframe, script')).toHaveCount(0);
    expect(await pane.locator('img').evaluateAll((imgs) => imgs.map((i) => i.getAttribute('src')))).toEqual(expect.arrayContaining([null]));
    const done = await completed(page);
    // kitchen-sink.md has one inline error box: its "Broken block" section is a deliberately invalid Mermaid diagram
    // (folio-7aq.7). Its Vega-Lite chart reads the relative data file data/cars.csv and renders (folio-7aq.20, ADR 0310).
    await expect(pane.locator('.folio-block-error')).toHaveCount(1);
    await expect(pane.locator('.folio-block-error.folio-mermaid, .folio-block-error[data-folio-block="mermaid"]')).toHaveCount(1);
    expect(done).toEqual([expect.objectContaining({ docId: 'd1', seq: 1, version: 1, blockErrors: 1 })]);
    const readData = await page.evaluate(() => window.__folioHost.received.filter((m) => m.kind === 'request' && m.type === 'content.readData').map((m) => m.payload));
    expect(readData).toEqual([{ docId: 'd1', url: 'data/cars.csv' }]);
    await expect(pane.locator('.folio-vega[data-folio-block-state="done"] svg').first()).toBeVisible();
    expect(env.blocked).toEqual([]);
    expect(env.errors).toEqual([]);
  });

  test('a Split page is pending while the preview lags an edit and complete again afterwards (same seq)', async ({ page }) => {
    // Lets the test hold the render worker's answers back (window.__holdRender) and release them.
    await page.addInitScript(() => {
      const w = window as unknown as { __holdRender: boolean; __releaseRender: () => void };
      const held: (() => void)[] = [];
      w.__holdRender = false;
      w.__releaseRender = () => {
        w.__holdRender = false;
        for (const deliver of held.splice(0)) deliver();
      };
      window.Worker = class extends window.Worker {
        override addEventListener(type: string, listener: EventListenerOrEventListenerObject, opts?: boolean | AddEventListenerOptions): void {
          if (type !== 'message' || typeof listener !== 'function') {
            super.addEventListener(type, listener, opts);
            return;
          }

          super.addEventListener(type, (e: Event) => {
            if (w.__holdRender) {
              held.push(() => {
                listener.call(this, e);
              });
            } else listener.call(this, e);
          }, opts);
        }
      };
    });
    await openEditorPage(page);
    await open(page, '# Doc\n\nbody\n', 'split');
    await caretToLineEnd(page, 3);
    await page.evaluate(() => {
      (window as unknown as { __holdRender: boolean }).__holdRender = true;
    });
    await page.keyboard.type('X');
    await expect.poll(() => page.evaluate(() => window.__folioHost.events('doc.changed').length)).toBe(1);
    await page.waitForTimeout(300); // the worker has answered by now; the answer is held
    expect(await page.evaluate(() => document.documentElement.dataset['folioRenderState'])).toBe('pending');
    expect(await page.evaluate(() => document.documentElement.dataset['folioRenderSeq'])).toBe('1');
    await page.evaluate(() => {
      (window as unknown as { __releaseRender: () => void }).__releaseRender();
    });
    await waitRendered(page, 1);
    await expect(page.locator('#folio-preview .folio-markdown p')).toHaveText('bodyX');
    expect((await completed(page)).at(-1)).toEqual(expect.objectContaining({ seq: 1, version: 2 }));
  });

  test('a render that never ends is stopped, and the next change is rendered by a new worker (ADR 0862)', async ({ page }) => {
    // The first render worker the page starts never answers and never stops by itself; the ones after it are the real one.
    let workers = 0;
    await page.route(/\/renderWorker[^/]*\.js$/, async (route) => {
      workers++;
      if (workers > 1) await route.fallback();
      else await route.fulfill({ contentType: 'text/javascript; charset=utf-8', body: 'self.onmessage = () => { for (;;); };' });
    });
    await page.clock.install(); // the page's timers; time still passes by itself, and the test can move it on
    const editor = await openEditorPage(page);
    // The fake clock's performance keeps no measures, but Monaco reads back the ones it makes of typing.
    await page.evaluate(() => {
      performance.getEntriesByName = () => [{ duration: 0 } as PerformanceEntry];
    });
    await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload('# Doc\n\nbody\n'));
    await page.evaluate(() => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: 'split' }));
    await expect.poll(() => workers).toBe(1);
    await page.clock.runFor(31_000);
    await waitRendered(page, 1);
    await expect(page.locator('#folio-preview .folio-preview-notice')).toContainText('takes too long to show');
    expect((await completed(page)).at(-1)).toEqual(expect.objectContaining({ version: 1, blockErrors: 1 }));

    await caretToLineEnd(page, 3);
    await page.keyboard.type('X');
    await expect.poll(() => page.evaluate(() => window.__folioHost.events('doc.changed').length)).toBe(1);
    await page.clock.runFor(3_000);
    await waitRendered(page, 1);
    await expect(page.locator('#folio-preview .folio-markdown p')).toHaveText('bodyX');
    await expect(page.locator('#folio-preview .folio-preview-notice')).toBeHidden();
    expect(workers).toBe(2);
    expect(editor.errors).toEqual([]);
  });

  test('measures keystroke-to-preview latency on kitchen-sink.md (target < 150 ms)', async ({ page }) => {
    await openEditorPage(page);
    const text = fixture('kitchen-sink.md');
    await open(page, text, 'split');
    const line = text.split('\n').indexOf('Every item of SPEC section 4.1 appears below.') + 1;
    await caretToLineEnd(page, line);
    await installProbe(page);

    // Typing at a steady pace: each keystroke is rendered on its own.
    for (let i = 0; i < 25; i++) {
      await page.keyboard.press('KeyX');
      await page.waitForTimeout(150);
    }

    await waitRendered(page, 1);
    const paced = await latencies(page, 1);
    console.log(`[latency] kitchen-sink.md paced typing, keydown -> DOM patched: ${summary(paced.dom)}`);
    console.log(`[latency] kitchen-sink.md paced typing, keydown -> next frame: ${summary(paced.paint)}`);
    expect(paced.dom).toHaveLength(25);
    expect(median(paced.paint)).toBeLessThan(150);
    const blocks = await page.evaluate(() => document.querySelectorAll('#folio-preview .folio-markdown > *').length);
    expect(blocks).toBeGreaterThan(20);
  });

  test('measures keystroke-to-preview latency on long-document.md (152 KB)', async ({ page }) => {
    test.setTimeout(120_000);
    await openEditorPage(page);
    const text = fixture('long-document.md');
    await open(page, text, 'split');
    await caretToLineEnd(page, 5);
    await installProbe(page);
    for (let i = 0; i < 15; i++) {
      await page.keyboard.press('KeyX');
      await page.waitForTimeout(600);
    }

    await waitRendered(page, 1);
    const paced = await latencies(page, 1);
    console.log(`[latency] long-document.md paced typing, keydown -> DOM patched: ${summary(paced.dom)}`);
    console.log(`[latency] long-document.md paced typing, keydown -> next frame: ${summary(paced.paint)}`);
    expect(paced.dom).toHaveLength(15);

    // A burst: keys as fast as Playwright sends them; the preview catches up with the last one.
    await installProbe(page);
    const version = ((await completed(page)).at(-1)?.version ?? 0);
    const t0 = Date.now();
    await page.keyboard.type('burst typing', { delay: 0 });
    await waitRendered(page, 1);
    const settle = Date.now() - t0;
    const burst = await latencies(page, version);
    console.log(`[latency] long-document.md burst of 12 keys: settled ${String(settle)} ms after the first key; last key -> DOM ${burst.dom.at(-1)?.toFixed(1) ?? 'n/a'} ms`);
    expect((await completed(page)).at(-1)?.version).toBe(version + 12);
  });

  test('patches the preview instead of rebuilding it', async ({ page }) => {
    await openEditorPage(page);
    const text = fixture('kitchen-sink.md');
    await open(page, text, 'split');
    await page.evaluate(() => {
      const nodes = [...document.querySelectorAll('#folio-preview .folio-markdown > *')];
      (window as unknown as { __nodes: Element[] }).__nodes = nodes;
    });
    const line = text.split('\n').indexOf('Every item of SPEC section 4.1 appears below.') + 1;
    await caretToLineEnd(page, line);
    await page.keyboard.type(' Edited.');
    await waitRendered(page, 1);
    await expect(page.locator('#folio-preview')).toContainText('appears below. Edited.');
    const kept = await page.evaluate(() => {
      const before = (window as unknown as { __nodes: Element[] }).__nodes;
      const after = [...document.querySelectorAll('#folio-preview .folio-markdown > *')];
      return { before: before.length, after: after.length, same: after.filter((n) => before.includes(n)).length };
    });
    expect(kept.after).toBe(kept.before);
    expect(kept.same).toBe(kept.after - 1);
  });

  test('scroll sync: the editor drives the preview and the preview drives the editor, without a loop', async ({ page }) => {
    await openEditorPage(page);
    await open(page, fixture('long-document.md'), 'split');

    // Editor -> preview.
    await wheel(page, '#folio-editor', 60);
    await expect.poll(async () => (await lastViewState(page))?.firstVisibleLine ?? 1, { timeout: 5000 }).toBeGreaterThan(100);
    await page.waitForTimeout(400);
    const editorLine = (await lastViewState(page))?.firstVisibleLine ?? 0;
    const previewLine = await previewTopLine(page);
    console.log(`[sync] editor top line ${String(editorLine)} -> preview top block line ${String(previewLine)}`);
    // Read again until both sides are there: a slow machine is still scrolling after the wait above.
    await expect.poll(async () => Math.abs((await previewTopLine(page)) - ((await lastViewState(page))?.firstVisibleLine ?? 1e6))).toBeLessThanOrEqual(12);

    // No feedback: the editor stays where the user put it.
    const editorScroll = (await lastViewState(page))?.scrollTop ?? 0;
    await page.waitForTimeout(500);
    expect((await lastViewState(page))?.scrollTop).toBe(editorScroll);

    // Preview -> editor.
    await wheel(page, '#folio-preview', 30, 300);
    await page.waitForTimeout(500);
    const previewLine2 = await previewTopLine(page);
    await expect.poll(async () => (await lastViewState(page))?.firstVisibleLine ?? 0, { timeout: 5000 }).toBeGreaterThan(editorLine + 50);
    const editorLine2 = (await lastViewState(page))?.firstVisibleLine ?? 0;
    console.log(`[sync] preview top block line ${String(previewLine2)} -> editor top line ${String(editorLine2)}`);
    // Read again until both sides are there: a slow machine is still scrolling after the wait above.
    await expect.poll(async () => Math.abs((await previewTopLine(page)) - ((await lastViewState(page))?.firstVisibleLine ?? 1e6))).toBeLessThanOrEqual(12);
    const previewScroll = await page.locator('#folio-preview').evaluate((e) => e.scrollTop);
    await page.waitForTimeout(500);
    expect(await page.locator('#folio-preview').evaluate((e) => e.scrollTop)).toBe(previewScroll);
  });

  test('the preview keeps its place when the document changes above the visible part', async ({ page }) => {
    await openEditorPage(page);
    const text = fixture('long-document.md');
    await open(page, text, 'rendered');
    await page.locator('#folio-preview').evaluate((e) => {
      e.scrollTop = 20000;
    });
    await page.waitForTimeout(100);
    const before = await previewTopLine(page);
    const blockTop = await page.evaluate((line) => {
      const pane = document.getElementById('folio-preview');
      const el = pane?.querySelector(`.folio-markdown > [data-source-start="${String(line)}"]`);
      return (el?.getBoundingClientRect().top ?? 0) - (pane?.getBoundingClientRect().top ?? 0);
    }, before);
    // A host edit (an agent rewrote the file) inserts ten lines at the top.
    const inserted = 'Inserted paragraph.\n\n'.repeat(5);
    const reply = await page.evaluate(
      (ins) => window.__folioHost.request('doc.applyEdits', { docId: 'd1', baseVersion: 1, edits: [{ range: { startLine: 1, startColumn: 1, endLine: 1, endColumn: 1 }, text: ins }], reason: 'reload', highlight: false, keepScroll: true }),
      inserted,
    );
    expect(reply.error).toBeUndefined();
    await expect.poll(async () => (await completed(page)).at(-1)?.version).toBe(2);
    const after = await previewTopLine(page);
    expect(after).toBe(before + 10);
    const blockTopAfter = await page.evaluate((line) => {
      const pane = document.getElementById('folio-preview');
      const el = pane?.querySelector(`.folio-markdown > [data-source-start="${String(line)}"]`);
      return (el?.getBoundingClientRect().top ?? 0) - (pane?.getBoundingClientRect().top ?? 0);
    }, after);
    expect(Math.abs(blockTopAfter - blockTop)).toBeLessThanOrEqual(2);
  });

  test('the preview scroll survives a page reload of the same document', async ({ page }) => {
    await openEditorPage(page);
    const text = fixture('long-document.md');
    await open(page, text, 'rendered');
    await page.locator('#folio-preview').evaluate((e) => {
      e.scrollTop = 30000;
    });
    await page.waitForTimeout(200); // the top line is saved on the next frame
    const before = await previewTopLine(page);
    expect(before).toBeGreaterThan(100);

    await page.reload();
    await open(page, text, 'rendered');
    await expect.poll(() => previewTopLine(page)).toBeGreaterThan(before - 3);
    expect(Math.abs((await previewTopLine(page)) - before)).toBeLessThanOrEqual(3);
  });

  test('above the size threshold the preview is off with a notice, and complete', async ({ page }) => {
    await openEditorPage(page, { hello: { ...DEFAULT_HELLO, settings: { ...DEFAULT_HELLO.settings, previewThresholdBytes: 65536 } } });
    await open(page, fixture('long-document.md'), 'rendered');
    const notice = page.locator('#folio-preview .folio-preview-notice');
    await expect(notice).toBeVisible();
    await expect(notice).toContainText('Live preview is off');
    await expect(page.locator('#folio-preview .folio-markdown > *')).toHaveCount(0);
    expect(await completed(page)).toEqual([expect.objectContaining({ version: 1, blockErrors: 0 })]);

    // settings.changed raises the limit: the document renders.
    await page.evaluate((s) => window.__folioHost.emit('settings.changed', s), { ...DEFAULT_HELLO.settings, previewThresholdBytes: 10 * 1024 * 1024 });
    await expect(page.locator('#folio-preview .folio-markdown > h1').first()).toBeVisible();
    await expect(notice).toBeHidden();
  });

  test('links never navigate the page and in-document links scroll the preview', async ({ page }) => {
    const env = await openEditorPage(page);
    const filler = Array.from({ length: 80 }, (_, i) => `Paragraph ${String(i)}.`).join('\n\n');
    await open(page, `[external](https://example.com/) [jump](#target) [script](javascript:alert(1))\n\n${filler}\n\n# Target\n`, 'rendered');
    const url = page.url();
    await page.locator('#folio-preview a', { hasText: 'external' }).click();
    await page.locator('#folio-preview a', { hasText: 'script' }).click();
    expect(page.url()).toBe(url);
    await page.locator('#folio-preview a', { hasText: 'jump' }).click();
    await expect.poll(() => page.locator('#folio-preview').evaluate((e) => e.scrollTop)).toBeGreaterThan(500);
    expect(page.url()).toBe(url);
    expect(env.blocked).toEqual([]);
    expect(env.errors).toEqual([]);
  });

  test('a second document in the same page replaces the preview and drops the old render', async ({ page }) => {
    await openEditorPage(page);
    await open(page, '# First\n', 'rendered');
    await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload('# Second\n', 'd2'));
    await page.evaluate(() => window.__folioHost.emit('view.setMode', { docId: 'd2', mode: 'rendered' }));
    await waitRendered(page, 2);
    await expect(page.locator('#folio-preview h1')).toHaveText('Second');
    expect((await completed(page)).at(-1)).toEqual(expect.objectContaining({ docId: 'd2', seq: 2 }));
  });
});
