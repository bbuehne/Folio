/**
 * Rendering fixes of folio-cdg (readable text on an author background, ADR 0390) and folio-124 (Gantt axis labels,
 * the `<sub>` that only looked clipped, ADR 0391), measured in real Edge, in the light and dark themes.
 */
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, ThemeMode } from '../../src/bridge/protocol';
import { DEFAULT_HELLO, openEditorPage, waitRendered } from './harness';

const FIXTURES = resolve(import.meta.dirname, '../../../../fixtures/markdown');

async function open(page: Page, theme: ThemeMode, content: string): Promise<void> {
  await page.setViewportSize({ width: 900, height: 800 });
  await openEditorPage(page, { hello: { ...DEFAULT_HELLO, theme: { mode: theme, accent: '#0078d4', reducedMotion: true } } });
  const payload: DocOpenPayload = {
    docId: 'd1', displayName: 'a.md', languageId: 'markdown', newLineEol: 'lf', content, version: 1, readOnly: false,
    contentPolicy: { resourceBase: 'https://doc-0123456789abcdef.folio.invalid/', remoteAllowed: false },
  };
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload);
  await page.evaluate(() => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: 'rendered' }));
  await waitRendered(page, 1);
}

/** WCAG contrast of the computed text colour against the computed background colour of `selector`'s element. */
async function contrastOf(page: Page, selector: string): Promise<{ ratio: number; color: string; background: string }> {
  return page.locator(selector).first().evaluate((el) => {
    const parse = (c: string): number[] => (/rgba?\(([^)]+)\)/.exec(c)?.[1] ?? '').split(/[ ,/]+/).filter((x) => x !== '').map(Number);
    const lin = (v: number): number => ((v / 255) <= 0.03928 ? v / 255 / 12.92 : ((v / 255 + 0.055) / 1.055) ** 2.4);
    const lum = (c: number[]): number => 0.2126 * lin(c[0] ?? 0) + 0.7152 * lin(c[1] ?? 0) + 0.0722 * lin(c[2] ?? 0);
    const s = getComputedStyle(el);
    const fg = parse(s.color);
    const bg = parse(s.backgroundColor);
    const [a, b] = [lum(fg), lum(bg)];
    return { ratio: (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05), color: s.color, background: s.backgroundColor };
  });
}

const RAW = [
  '<div id="a" style="background:#eef;padding:8px">no colour</div>',
  '',
  '<div id="b" style="background:#112;padding:8px">dark background, no colour</div>',
  '',
  '<div id="c" style="background:#eef;color:#a00;padding:8px">author colour</div>',
  '',
].join('\n');

for (const theme of ['light', 'dark'] as const) {
  test.describe(`${theme} theme`, () => {
    test('author background without a colour: text stays readable (folio-cdg)', async ({ page }) => {
      await open(page, theme, readFileSync(resolve(FIXTURES, 'raw-html.md'), 'utf8'));
      const fixtureDiv = await contrastOf(page, '#folio-preview .folio-markdown div[align="center"]');
      expect(fixtureDiv.ratio, `${fixtureDiv.color} on ${fixtureDiv.background}`).toBeGreaterThanOrEqual(4.5);
    });

    test('light and dark author backgrounds are both readable; an author colour is kept', async ({ page }) => {
      await open(page, theme, RAW);
      for (const id of ['a', 'b']) {
        const c = await contrastOf(page, `#folio-preview [id$="${id}"]`);
        expect(c.ratio, `#${id}: ${c.color} on ${c.background}`).toBeGreaterThanOrEqual(4.5);
      }

      const author = await contrastOf(page, '#folio-preview [id$="c"]');
      expect(author.color).toBe('rgb(170, 0, 0)');
    });

    test('the <sub> of the raw HTML fixture is not clipped (folio-124)', async ({ page }) => {
      await open(page, theme, readFileSync(resolve(FIXTURES, 'raw-html.md'), 'utf8'));
      const sub = page.locator('#folio-preview .folio-markdown sub').first();
      const info = await sub.evaluate((el) => {
        const r = el.getBoundingClientRect();
        const p = el.parentElement?.getBoundingClientRect();
        const clippers: string[] = [];
        for (let e: Element | null = el.parentElement; e !== null; e = e.parentElement) {
          const o = getComputedStyle(e).overflow;
          if (o !== 'visible') clippers.push(`${e.tagName}:${o}`);
        }
        const range = document.createRange();
        range.selectNodeContents(el);
        const text = range.getBoundingClientRect();
        return { top: r.top, bottom: r.bottom, ptop: p?.top ?? 0, pbottom: p?.bottom ?? 0, textBottom: text.bottom, clippers };
      });
      // The glyphs sit inside the paragraph's box, and no ancestor up to the pane clips overflow other than the pane's own paint containment.
      expect(info.textBottom).toBeLessThanOrEqual(info.pbottom + 0.5);
      expect(info.top).toBeGreaterThanOrEqual(info.ptop - 0.5);
      expect(info.clippers.filter((c) => !c.startsWith('DIV:') && !c.startsWith('BODY:') && !c.startsWith('HTML:'))).toEqual([]);
    });

    test('the Gantt axis has no repeated neighbouring labels (folio-124)', async ({ page }) => {
      await open(page, theme, readFileSync(resolve(FIXTURES, 'mermaid.md'), 'utf8'));
      const gantt = page.locator('#folio-preview .folio-mermaid').filter({ has: page.locator('g.grid') }).first();
      const labels = await gantt.locator('g.grid g.tick text').allTextContents();
      expect(labels.length).toBeGreaterThan(2);
      for (let i = 1; i < labels.length; i++) expect(labels[i], `tick ${String(i)} of ${labels.join(' ')}`).not.toBe(labels[i - 1]);
      // 2026-12-01 .. 2026-12-07 or so: one label per day.
      expect(labels[0]).toBe('2026-12-01');
    });
  });
}
