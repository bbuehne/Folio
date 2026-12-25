/**
 * Mermaid diagrams in the built page, in Edge (folio-7aq.7; ADR 0290 to 0295): every diagram type of the fixture in
 * light and dark, the theme switch (no stale colour left), the inline error box with blockErrors, render.completed
 * only after the diagrams, lazy loading (no Mermaid chunk for a document without a diagram), and the first-render
 * cost (`[mermaid]` lines, recorded in ADR 0290). The XSS corpus, Mermaid cases included, runs in sanitize.spec.ts.
 */
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, RenderCompletedPayload } from '../../src/bridge/protocol';
import { violations, type CheckedElement } from '../unit/render/xssChecks';
import { openEditorPage, waitRendered } from './harness';

const FIXTURES = resolve(import.meta.dirname, '../../../../fixtures');
const fixture = (name: string): string => readFileSync(resolve(FIXTURES, name), 'utf8');
const POLICY = { resourceBase: 'https://doc-0123456789abcdef.folio.invalid/', remoteAllowed: false };

async function open(page: Page, content: string, seq: number, docId = `d${String(seq)}`): Promise<number> {
  const payload: DocOpenPayload = { docId, displayName: 'test.md', languageId: 'markdown', newLineEol: 'lf', content, version: 1, readOnly: false, contentPolicy: POLICY };
  const started = await page.evaluate(() => performance.now());
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload);
  await page.evaluate((d) => window.__folioHost.emit('view.setMode', { docId: d, mode: 'rendered' }), docId);
  await waitRendered(page, seq);
  return (await page.evaluate(() => performance.now())) - started;
}

async function completed(page: Page): Promise<RenderCompletedPayload[]> {
  return (await page.evaluate(() => window.__folioHost.events('render.completed'))) as RenderCompletedPayload[];
}

async function setTheme(page: Page, mode: 'light' | 'dark' | 'highContrast' | 'highContrastLight'): Promise<void> {
  await page.evaluate((m) => window.__folioHost.emit('theme.changed', { mode: m, accent: '#0078d4', reducedMotion: true }), mode);
  await expect(page.locator('html')).toHaveAttribute('data-folio-theme', mode);
}

/** Waits until no block is pending and the preview is complete again (after a theme change). */
async function settled(page: Page): Promise<void> {
  await expect(page.locator('[data-folio-block-state="pending"]')).toHaveCount(0);
  await expect(page.locator('html')).toHaveAttribute('data-folio-render-state', 'complete');
}

/** Every colour written in the diagrams (attributes, inline styles and <style> text), sorted and unique. */
async function diagramColours(page: Page): Promise<string[]> {
  return page.evaluate(() => {
    const out = new Set<string>();
    const add = (text: string): void => {
      for (const m of text.matchAll(/#[0-9a-fA-F]{3,8}\b|(?:rgba?|hsla?)\([^)]*\)/g)) out.add(m[0].toLowerCase());
    };
    for (const svg of document.querySelectorAll('#folio-preview .folio-mermaid-diagram svg')) {
      for (const el of [svg, ...svg.querySelectorAll('*')]) {
        for (const name of el.getAttributeNames()) if (name !== 'id' && name !== 'class') add(el.getAttribute(name) ?? '');
        if (el.localName === 'style') add(el.textContent);
      }
    }

    return [...out].sort();
  });
}

/** Chunks only Mermaid has (13.0.0): the flowchart and sequence parsers. The first test proves the names still match. */
const MERMAID_CHUNK = /\/(?:flow-parser|flow-tables|sequence)-[\w-]+\.js/;

test.describe('mermaid diagrams', () => {
  test('mermaid.md renders every diagram in light and dark, after which render.completed is sent', async ({ page }) => {
    const env = await openEditorPage(page);
    const requests: string[] = [];
    page.on('request', (r) => requests.push(r.url()));

    // A document without a diagram never loads Mermaid.
    await open(page, '# No diagrams\n\n```ts\nconst x = 1;\n```\n', 1);
    expect(requests.filter((u) => MERMAID_CHUNK.test(u))).toEqual([]);

    const cold = await open(page, fixture('markdown/mermaid.md'), 2);
    const pane = page.locator('#folio-preview');
    await expect(pane.locator('.folio-mermaid')).toHaveCount(12);
    await expect(pane.locator('.folio-mermaid > .folio-mermaid-diagram > svg')).toHaveCount(12);
    await expect(pane.locator('.folio-block-error')).toHaveCount(0);
    // Sources are hidden once drawn; render.completed came after every diagram settled.
    await expect(pane.locator('.folio-mermaid-source').first()).toBeHidden();
    expect(await page.locator('[data-folio-block-state="pending"]').count()).toBe(0);
    expect((await completed(page)).at(-1)).toEqual(expect.objectContaining({ version: 1, blockErrors: 0 }));
    expect(requests.filter((u) => MERMAID_CHUNK.test(u)).length).toBeGreaterThan(0);
    // Labels are real text (selectable, readable by UI Automation), not pictures.
    await expect(pane.locator('svg text', { hasText: 'Open file' }).first()).toBeVisible();
    await expect(pane.locator('svg', { hasText: 'Read bytes' })).toHaveCount(1);
    // Each diagram has its own id; every id in a diagram is prefixed into it.
    const ids = await page.evaluate(() => [...document.querySelectorAll('#folio-preview .folio-mermaid-diagram [id]')].map((e) => e.id));
    expect(ids.length).toBeGreaterThanOrEqual(12); // Mermaid 13 gives only the root an id
    for (const id of ids) expect(id).toMatch(/^user-content-mermaid-[a-z0-9]+(?:[-_].*)?$/);
    const roots = await page.evaluate(() => [...document.querySelectorAll('#folio-preview .folio-mermaid-diagram > svg')].map((e) => e.id));
    expect(new Set(roots).size).toBe(12);
    // No diagram paints outside its block.
    const overflow = await page.evaluate(() =>
      [...document.querySelectorAll('#folio-preview .folio-mermaid-diagram')].filter((d) => {
        const box = d.getBoundingClientRect();
        const svg = d.querySelector('svg')?.getBoundingClientRect();
        return svg === undefined || svg.width < 10 || svg.height < 10 || svg.left < box.left - 1 || svg.right > box.right + 1;
      }).length,
    );
    expect(overflow).toBe(0);

    // The same document again (warm: Mermaid loaded, results cached).
    const warm = await open(page, fixture('markdown/mermaid.md'), 3);
    // A new source of the same types (warm Mermaid, cold cache).
    const edited = await open(page, fixture('markdown/mermaid.md').replaceAll('Open file', 'Open a file'), 4);
    console.log(`[mermaid] mermaid.md (12 diagrams): cold ${cold.toFixed(0)} ms, warm Mermaid + cold cache ${edited.toFixed(0)} ms, cached ${warm.toFixed(0)} ms`);

    const light = await diagramColours(page);
    await setTheme(page, 'dark');
    await settled(page);
    const dark = await diagramColours(page);
    expect(dark).not.toEqual(light);
    await expect(pane.locator('.folio-mermaid-diagram > svg')).toHaveCount(12);
    await expect(pane.locator('.folio-block-error')).toHaveCount(0);

    // No stale colour: the switched page shows exactly the colours a fresh dark render shows.
    await open(page, `${fixture('markdown/mermaid.md')}\n`, 5);
    expect(await diagramColours(page)).toEqual(dark);
    await setTheme(page, 'highContrast');
    await settled(page);
    const contrast = await diagramColours(page);
    expect(contrast).not.toEqual(dark);
    await setTheme(page, 'light');
    await settled(page);
    expect(await diagramColours(page)).toEqual(light);

    expect(env.blocked).toEqual([]);
    expect(env.errors).toEqual([]);
  });

  test('a diagram is drawn with the text colour of the theme', async ({ page }) => {
    await openEditorPage(page);
    await open(page, '```mermaid\nflowchart LR\n  A[Alpha] --> B[Beta]\n```\n', 1);
    const fill = async (): Promise<{ text: string; page: string }> =>
      page.evaluate(() => ({
        text: getComputedStyle(document.querySelector('#folio-preview .folio-mermaid-diagram svg text, #folio-preview .folio-mermaid-diagram svg .nodeLabel') ?? document.body).fill,
        page: getComputedStyle(document.querySelector('#folio-preview .folio-markdown') ?? document.body).color,
      }));
    for (const mode of ['light', 'dark', 'highContrast', 'highContrastLight'] as const) {
      await setTheme(page, mode);
      await settled(page);
      const { text, page: colour } = await fill();
      expect(text, mode).toBe(colour);
    }
  });

  test('look: handDrawn sketches the diagram (Mermaid 13 needs its plugin for that)', async ({ page }) => {
    await openEditorPage(page);
    const flow = 'flowchart LR\n  A[One] --> B[Two]';
    await open(page, `\`\`\`mermaid\n${flow}\n\`\`\`\n\n\`\`\`mermaid\n---\nconfig:\n  look: handDrawn\n---\n${flow}\n\`\`\`\n`, 1);
    const diagrams = page.locator('#folio-preview .folio-mermaid-diagram > svg');
    await expect(diagrams).toHaveCount(2);
    // A plain box is a rectangle; a sketched one is a path of many strokes.
    await expect(diagrams.nth(0).locator('.node rect')).toHaveCount(2);
    await expect(diagrams.nth(1).locator('.node rect')).toHaveCount(0);
    expect(await diagrams.nth(1).locator('.node path').count()).toBeGreaterThanOrEqual(2);
    await expect(diagrams.nth(1).locator('text', { hasText: 'One' }).first()).toBeVisible();
  });

  test('a Gantt chart is drawn at its natural size, not shrunk to fit', async ({ page }) => {
    await openEditorPage(page);
    await open(page, '```mermaid\ngantt\n  dateFormat YYYY-MM-DD\n  section S\n  Task :a, 2026-12-01, 30d\n```\n', 1);
    const svg = page.locator('#folio-preview .folio-mermaid-diagram > svg');
    await expect(svg).toHaveCount(1);
    const scale = await svg.evaluate((e) => e.getBoundingClientRect().width / Number((e.getAttribute('viewBox') ?? '').split(/\s+/)[2]));
    expect(scale).toBeGreaterThan(0.9);
    expect(scale).toBeLessThanOrEqual(1.01);
  });

  test("a timeline's arrow and connectors show in every theme", async ({ page }) => {
    await openEditorPage(page);
    await open(page, '```mermaid\ntimeline\n  2004 : Released\n  2014 : CommonMark\n```\n', 1);
    for (const mode of ['light', 'dark', 'highContrast', 'highContrastLight'] as const) {
      await setTheme(page, mode);
      await settled(page);
      const { lines, text, background } = await page.evaluate(() => ({
        lines: [...document.querySelectorAll('#folio-preview svg line[stroke-width="2"], #folio-preview svg line[stroke-width="4"]')].map((e) => getComputedStyle(e).stroke),
        text: getComputedStyle(document.querySelector('#folio-preview .folio-markdown') ?? document.body).color,
        background: getComputedStyle(document.querySelector('#folio-preview') ?? document.body).backgroundColor,
      }));
      expect(lines.length, mode).toBeGreaterThanOrEqual(2);
      for (const line of lines) {
        expect(line, mode).toBe(text);
        expect(line, mode).not.toBe(background);
      }
    }
  });

  test('the "zero or more" circle of an entity diagram is a ring on the page colour in every theme', async ({ page }) => {
    await openEditorPage(page);
    await open(page, '```mermaid\nerDiagram\n  A ||--o{ B : has\n```\n', 1);
    for (const mode of ['light', 'dark', 'highContrast', 'highContrastLight'] as const) {
      await setTheme(page, mode);
      await settled(page);
      const { circles, background } = await page.evaluate(() => ({
        circles: [...document.querySelectorAll('#folio-preview svg circle')].map((e) => ({ fill: getComputedStyle(e).fill, stroke: getComputedStyle(e).stroke })),
        background: getComputedStyle(document.querySelector('#folio-preview') ?? document.body).backgroundColor,
      }));
      expect(circles.length, mode).toBeGreaterThanOrEqual(1);
      for (const circle of circles) {
        expect(circle.fill, mode).toBe(background);
        expect(circle.stroke, mode).not.toBe(background);
      }
    }
  });

  test('a syntax error shows the inline error box, is counted, and the rest of the page renders', async ({ page }) => {
    const env = await openEditorPage(page);
    await open(page, fixture('broken/mermaid-malformed.md'), 1);
    const pane = page.locator('#folio-preview');
    const errors = pane.locator('.folio-mermaid.folio-block-error');
    await expect(errors).toHaveCount(2);
    await expect(errors.first()).toContainText('Mermaid error');
    await expect(errors.first()).toHaveAttribute('data-folio-block-state', 'error');
    await expect(pane.locator('h1')).toContainText('Broken: malformed Mermaid');
    expect((await completed(page)).at(-1)).toEqual(expect.objectContaining({ blockErrors: 2 }));

    // Mixed: valid diagrams around a broken one still render.
    await open(page, '```mermaid\nflowchart LR\n  A --> B\n```\n\n```mermaid\nflowchart LR\n  A --> --> B [\n```\n\n```mermaid\npie\n  "a" : 1\n  "b" : 2\n```\n', 2);
    await expect(pane.locator('.folio-mermaid-diagram > svg')).toHaveCount(2);
    await expect(pane.locator('.folio-block-error')).toHaveCount(1);
    expect((await completed(page)).at(-1)).toEqual(expect.objectContaining({ blockErrors: 1 }));
    expect(env.errors).toEqual([]);
  });

  test('kitchen-sink.md: diagrams among everything else, the broken one counted', async ({ page }) => {
    const env = await openEditorPage(page);
    await open(page, fixture('markdown/kitchen-sink.md'), 1);
    const pane = page.locator('#folio-preview');
    const blocks = await pane.locator('.folio-mermaid').count();
    const drawn = await pane.locator('.folio-mermaid-diagram > svg').count();
    const broken = await pane.locator('.folio-mermaid.folio-block-error').count();
    expect(blocks).toBeGreaterThan(1);
    expect(drawn + broken).toBe(blocks);
    expect(broken).toBeGreaterThanOrEqual(1);
    const last = (await completed(page)).at(-1);
    expect(last?.blockErrors).toBeGreaterThanOrEqual(broken);
    // The fixture's own image is a file of the document's folder (served by the real host); nothing else is requested.
    expect(env.blocked.filter((u) => !u.startsWith(POLICY.resourceBase))).toEqual([]);
  });

  test('hostile diagrams in Edge: nothing runs, loads or survives, and safe links go through the link policy', async ({ page }) => {
    const env = await openEditorPage(page, { answers: { 'link.open': { result: { opened: false, outcome: 'refused' } } } });
    const url = page.url();
    const hostile = [
      '```mermaid\nflowchart TD\n  A["<img src=x onerror=window.__pwned=1>"] --> B\n  click A "javascript:window.__pwned=1"\n  click B href "https://example.com/" _blank\n```',
      '```mermaid\nsequenceDiagram\n  participant A\n  link A: Web @ https://example.com/\n  link A: Evil @ javascript:window.__pwned=1\n  A->>A: hi\n```',
      '```mermaid\n%%{init: {"securityLevel": "loose", "themeCSS": "* { background: url(https://evil.test/a.png) }"}}%%\nflowchart TD\n  A --> B\n  click A call eval("window.__pwned=1")\n```',
    ].join('\n\n');
    await open(page, hostile, 1);
    const pane = page.locator('#folio-preview');
    await expect(pane.locator('.folio-mermaid-diagram > svg')).toHaveCount(3);
    const shown = await page.evaluate(() => {
      const content = document.querySelector('#folio-preview .folio-markdown');
      if (content === null) return [];
      for (const block of content.querySelectorAll('[data-folio-block-state]')) block.removeAttribute('data-folio-block-state');
      for (const block of content.querySelectorAll('[data-folio-page-error]')) block.removeAttribute('data-folio-page-error'); // the host's own marker on an error box it built
      const convert = (el: Element): CheckedElement => ({
        tag: el.tagName.toLowerCase(),
        attrs: el.getAttributeNames().map((n) => [n, el.getAttribute(n) ?? ''] as const),
        children: [...el.children].map(convert),
      });
      return [...content.children].map(convert);
    });
    expect(violations(shown, POLICY)).toEqual([]);
    const links = await pane.locator('.folio-mermaid-diagram a[href]').evaluateAll((as) => as.map((a) => a.getAttribute('href')));
    expect(links.length).toBeGreaterThan(0);
    for (const href of links) expect(href).toBe('https://example.com/');
    // Clicking a diagram link asks the host (link.open), like any preview link; the page never navigates.
    await page.evaluate(() => { window.__folioHost.clear(); });
    await pane.locator('.folio-mermaid-diagram a[href]').first().dispatchEvent('click');
    const linkRequests = (): Promise<unknown[]> => page.evaluate(() => window.__folioHost.received.filter((m) => m.kind === 'request' && m.type === 'link.open').map((m) => m.payload));
    await expect.poll(async () => (await linkRequests()).length).toBe(1);
    expect(await linkRequests()).toEqual([expect.objectContaining({ href: 'https://example.com/' })]);
    for (const el of await pane.locator('.folio-mermaid-diagram *').all()) await el.dispatchEvent('click').catch(() => undefined);
    await page.evaluate(() => new Promise((r) => setTimeout(() => requestAnimationFrame(r), 50)));
    expect(await page.evaluate(() => (Reflect.get(window, '__pwned') as unknown) ?? null)).toBeNull();
    expect(page.url()).toBe(url);
    expect(env.blocked).toEqual([]);
    expect(env.served).toEqual([]);
  });
});
