/**
 * Visual snapshots of every Markdown fixture and the CSV/TSV samples, rendered, in light and dark
 * (folio-7aq.18, SPEC 8.1/8.2, ADR 0320 to 0324), in Edge against the fake host of harness.ts.
 *
 * Every shot waits on `data-folio-render-state="complete"` (async blocks and images included), never on a
 * sleep. The viewport is fixed in width; its height is grown to the document's height (capped) so the shot
 * shows the whole preview pane, not a scrolled slice. Baselines: `tests/e2e/__screenshots__/snapshots.spec.ts/`,
 * regenerated with `pnpm run test:e2e:update` (docs/PROGRESS.md and ADR 0321 say when to do that).
 *
 * Charts that load a data file next to the document are neutralized (ADR 0323): until relative data is
 * supported (folio-7aq.20) they render as an error box, afterwards as a chart, and either would move the
 * layout below them. Their block is replaced by an empty box of a fixed height.
 */
import { readdirSync, readFileSync } from 'node:fs';
import { extname, resolve, sep } from 'node:path';
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, ThemeMode } from '../../src/bridge/protocol';
import { DEFAULT_HELLO, openEditorPage, waitRendered, type EditorPage, type ServedResource } from './harness';

const FIXTURES = resolve(import.meta.dirname, '../../../../fixtures');
const MARKDOWN = resolve(FIXTURES, 'markdown');
const FOLDER = 'https://doc-0123456789abcdef.folio.invalid/';
const WIDTH = 900;
const MIN_HEIGHT = 500;
const MAX_HEIGHT = 12000;

/** Fixtures excluded from snapshots, with the reason. */
const SKIPPED: Record<string, string> = {
  // 150 KB of generated text: the top of the document is covered by the other fixtures, and the shot would be a slab taller than the cap.
  'long-document.md': 'size; covered by preview.spec.ts',
};

const MARKDOWN_FIXTURES = ['alerts', 'code-blocks', 'emoji-deflist-subsup-mark-abbr', 'footnotes', 'front-matter', 'geojson', 'gfm-tables', 'headings-outline', 'kitchen-sink', 'math', 'mermaid', 'raw-html', 'relative-links-images', 'task-lists', 'topojson', 'vega-lite', 'vega'];
const CSV_FIXTURES = [
  { name: 'sample-csv', path: ['data', 'sample.csv'], languageId: 'csv' },
  { name: 'sample-tsv', path: ['data', 'sample.tsv'], languageId: 'tsv' },
];

const CONTENT_TYPES: Record<string, string> = { '.png': 'image/png', '.csv': 'text/csv', '.json': 'application/json' };

/** The document folder host (ADR 0233) served from fixtures/markdown: images load for real. */
function serveFolder(url: URL): ServedResource | undefined {
  if (url.origin + '/' !== FOLDER) return undefined;
  const file = resolve(MARKDOWN, `.${decodeURIComponent(url.pathname)}`);
  if (!file.startsWith(MARKDOWN + sep)) return undefined;
  try {
    return { body: readFileSync(file), contentType: CONTENT_TYPES[extname(file)] ?? 'application/octet-stream' };
  } catch {
    return undefined;
  }
}

/**
 * Indices (in document order among the chart blocks) of the Vega and Vega-Lite fences whose spec loads a
 * data file by relative path (not an absolute http/https URL).
 */
function relativeDataCharts(markdown: string): number[] {
  const result: number[] = [];
  let index = 0;
  for (const m of markdown.matchAll(/^```(vega-lite|vega)[^\n]*\r?\n([\s\S]*?)^```/gm)) {
    const spec = m[2] ?? '';
    if ([...spec.matchAll(/"url"\s*:\s*"([^"]*)"/g)].some((u) => !/^https?:/i.test(u[1] ?? ''))) result.push(index);
    index++;
  }

  return result;
}

async function openDocument(page: Page, content: string, languageId: string, displayName: string): Promise<void> {
  const payload: DocOpenPayload = {
    docId: 'd1', displayName, languageId, newLineEol: 'lf', content, version: 1, readOnly: false,
    contentPolicy: { resourceBase: FOLDER, remoteAllowed: false },
  };
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload);
  await page.evaluate(() => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: 'rendered' }));
  await waitRendered(page, 1);
}

/** Replaces the given chart blocks by empty boxes of a fixed height (ADR 0323). */
async function neutralizeCharts(page: Page, indices: number[]): Promise<void> {
  if (indices.length === 0) return;
  await page.evaluate((which) => {
    const blocks = [...document.querySelectorAll<HTMLElement>('#folio-preview [data-folio-block="vega"]')];
    for (const i of which) {
      const block = blocks[i];
      if (block === undefined) throw new Error(`no chart block ${String(i)}`);
      block.replaceChildren();
      block.removeAttribute('data-folio-error');
      block.className = '';
      block.style.cssText = 'height: 240px; border: 1px dashed currentColor; box-sizing: border-box;';
    }
  }, indices);
}

/** Grows the viewport until the whole preview fits, then waits for the layout to settle (two frames, not a sleep). */
async function fitViewportToPreview(page: Page): Promise<void> {
  const overflow = await page.evaluate(() => {
    const pane = document.getElementById('folio-preview');
    if (pane === null) throw new Error('no preview pane');
    return pane.scrollHeight - pane.clientHeight;
  });
  // Rounded up to 100 px: Mermaid sizes boxes from measured text, so the document height varies by a pixel or two between runs.
  const wanted = (page.viewportSize()?.height ?? MIN_HEIGHT) + Math.max(0, overflow);
  const height = Math.min(MAX_HEIGHT, Math.max(MIN_HEIGHT, Math.ceil(wanted / 100) * 100));
  await page.setViewportSize({ width: WIDTH, height });
  await page.evaluate(
    () =>
      new Promise<void>((done) => {
        requestAnimationFrame(() => {
          requestAnimationFrame(() => {
            done();
          });
        });
      }),
  );
}

async function setTheme(page: Page, mode: ThemeMode): Promise<void> {
  await page.evaluate((m) => window.__folioHost.emit('theme.changed', { mode: m, accent: '#0078d4', reducedMotion: true }), mode);
  await expect(page.locator('html')).toHaveAttribute('data-folio-theme', mode);
  // The theme change turns the page pending while themed blocks (Mermaid, Vega) draw again; wait for complete.
  await waitRendered(page, 1);
}

async function renderFixture(page: Page, theme: ThemeMode, content: string, languageId: string, displayName: string): Promise<EditorPage> {
  await page.setViewportSize({ width: WIDTH, height: 800 });
  const env = await openEditorPage(page, {
    hello: { ...DEFAULT_HELLO, theme: { mode: theme, accent: '#0078d4', reducedMotion: true } },
    serve: serveFolder,
  });
  await openDocument(page, content, languageId, displayName);
  await page.evaluate(() => document.fonts.ready);
  return env;
}

/** Makes the page ready for its shot: placeholders for the neutralized charts, the whole preview in view. */
async function prepareShot(page: Page, env: EditorPage, charts: number[]): Promise<void> {
  await neutralizeCharts(page, charts);
  await fitViewportToPreview(page);
  // Blocked loads (remote images in the raw HTML fixtures) are the lockdown working, not page errors.
  expect(env.errors.filter((e) => !e.startsWith('Failed to load resource')), 'page errors').toEqual([]);
}

const preview = (page: Page) => page.locator('#folio-preview');

test.describe('Markdown fixtures, rendered', () => {
  for (const name of MARKDOWN_FIXTURES) {
    for (const theme of ['light', 'dark'] as const) {
      test(`${name} (${theme})`, async ({ page }) => {
        const content = readFileSync(resolve(MARKDOWN, `${name}.md`), 'utf8');
        const env = await renderFixture(page, theme, content, 'markdown', `${name}.md`);
        await prepareShot(page, env, relativeDataCharts(content));
        await expect(preview(page)).toHaveScreenshot(`${name}-${theme}.png`);
      });
    }
  }

  test('every Markdown fixture is either snapshotted or listed as skipped', () => {
    const files = new Set(readdirSyncMd());
    for (const name of MARKDOWN_FIXTURES) files.delete(`${name}.md`);
    for (const name of Object.keys(SKIPPED)) files.delete(name);
    expect([...files]).toEqual([]);
  });
});

test.describe('CSV and TSV samples, rendered', () => {
  for (const sample of CSV_FIXTURES) {
    for (const theme of ['light', 'dark'] as const) {
      test(`${sample.name} (${theme})`, async ({ page }) => {
        const content = readFileSync(resolve(FIXTURES, ...sample.path), 'utf8');
        const env = await renderFixture(page, theme, content, sample.languageId, `${sample.name}.${sample.languageId}`);
        await prepareShot(page, env, []);
        await expect(preview(page)).toHaveScreenshot(`${sample.name}-${theme}.png`);
      });
    }
  }
});

test.describe('theme switch', () => {
  // A switch redraws the themed blocks (Mermaid bakes colours into its SVG, ADR 0293) and render-complete must not
  // come before they are drawn: the shot after light -> dark must match the fresh dark baseline. These tests only
  // compare. They never write a baseline (the fresh render owns it), so they are skipped when baselines are updated.
  for (const name of ['mermaid', 'kitchen-sink', 'vega-lite']) {
    test(`${name}: light then dark equals a fresh dark render`, async ({ page }, testInfo) => {
      test.skip(testInfo.config.updateSnapshots === 'all', 'comparison only; the fresh dark render owns the baselines');
      const content = readFileSync(resolve(MARKDOWN, `${name}.md`), 'utf8');
      const charts = relativeDataCharts(content);
      const env = await renderFixture(page, 'light', content, 'markdown', `${name}.md`);
      await setTheme(page, 'dark');
      await prepareShot(page, env, charts);
      // The same baseline as the fresh dark render, with a tighter tolerance than the 1 % of the other shots (about 50000
      // pixels): two renders of one page differ by a few hundred to about 1600 antialiasing and 1 px layout-shift pixels
      // (measured, Mermaid sizes its boxes from measured text), a stale diagram theme by tens of thousands.
      await expect(preview(page)).toHaveScreenshot(`${name}-dark.png`, { maxDiffPixelRatio: 0.004, maxDiffPixels: 6000 });
    });
  }
});

function readdirSyncMd(): string[] {
  return readdirSync(MARKDOWN).filter((f) => f.endsWith('.md'));
}
