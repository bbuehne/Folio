/**
 * Math (KaTeX) and code (Shiki) blocks in the built page, in Edge (folio-7aq.6, folio-7aq.10; ADR 0260
 * to 0266): rendering in light and dark, local fonts, the inline error box, render-complete waiting for
 * async blocks, the copy button and line numbers. First render and typing next to a long code block are
 * measured (`[blocks]` lines, recorded in ADR 0264).
 */
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, RenderCompletedPayload } from '../../src/bridge/protocol';
import { openEditorPage, waitRendered } from './harness';
import { DOCUMENT_START } from './keys';

const FIXTURES = resolve(import.meta.dirname, '../../../../fixtures/markdown');
const fixture = (name: string): string => readFileSync(resolve(FIXTURES, name), 'utf8');

async function open(page: Page, content: string, mode: 'rendered' | 'split', seq = 1, docId = 'd1'): Promise<void> {
  const payload: DocOpenPayload = { docId, displayName: 'test.md', languageId: 'markdown', newLineEol: 'lf', content, version: 1, readOnly: false };
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload);
  await page.evaluate(([d, m]) => window.__folioHost.emit('view.setMode', { docId: d, mode: m }), [docId, mode] as const);
  await waitRendered(page, seq);
}

async function completed(page: Page): Promise<RenderCompletedPayload[]> {
  return (await page.evaluate(() => window.__folioHost.events('render.completed'))) as RenderCompletedPayload[];
}

async function setTheme(page: Page, mode: 'light' | 'dark' | 'highContrast' | 'highContrastLight'): Promise<void> {
  await page.evaluate((m) => window.__folioHost.emit('theme.changed', { mode: m, accent: '#0078d4', reducedMotion: true }), mode);
  await expect(page.locator('html')).toHaveAttribute('data-folio-theme', mode);
}

/** Installs a fake async clipboard before the page loads (never the machine's clipboard). */
async function fakeClipboard(page: Page): Promise<void> {
  await page.addInitScript(() => {
    const written: string[] = [];
    Reflect.set(window, '__copied', written);
    Object.defineProperty(navigator, 'clipboard', {
      configurable: true,
      value: {
        writeText: (t: string) => {
          written.push(t);
          return Promise.resolve();
        },
      },
    });
  });
}

const copied = (page: Page): Promise<string[]> => page.evaluate(() => Reflect.get(window, '__copied') as string[]);

test.describe('math and code blocks', () => {
  test('math.md renders every formula with local KaTeX fonts, in light and dark', async ({ page }) => {
    const env = await openEditorPage(page);
    await open(page, fixture('math.md'), 'rendered');
    const pane = page.locator('#folio-preview');
    await expect(pane.locator('.folio-math')).toHaveCount(6);
    await expect(pane.locator('.folio-math-inline .katex')).toHaveCount(2);
    await expect(pane.locator('.folio-math-display .katex-display')).toHaveCount(4);
    await expect(pane.locator('.folio-block-error')).toHaveCount(0);
    // The prices stay text.
    await expect(pane.locator('p', { hasText: 'A price like' })).toContainText('$5 and $10');
    const state = await page.evaluate(() => ({
      main: document.fonts.check('16px KaTeX_Main'),
      math: document.fonts.check('italic 16px KaTeX_Math'),
      status: document.fonts.status,
      pending: document.querySelectorAll('[data-folio-block-state="pending"]').length,
    }));
    expect(state).toEqual({ main: true, math: true, status: 'loaded', pending: 0 });
    expect((await completed(page)).at(-1)).toEqual(expect.objectContaining({ version: 1, blockErrors: 0 }));
    const fracColor = async (): Promise<string> => pane.locator('.folio-math-display .katex').first().evaluate((el) => getComputedStyle(el).color);
    const light = await fracColor();
    await setTheme(page, 'dark');
    expect(await fracColor()).not.toBe(light);
    expect(env.blocked).toEqual([]);
    expect(env.errors).toEqual([]);
  });

  test('code-blocks.md highlights known languages and follows the app theme', async ({ page }) => {
    const env = await openEditorPage(page);
    await open(page, fixture('code-blocks.md'), 'rendered');
    const pane = page.locator('#folio-preview');
    await expect(pane.locator('pre.folio-code')).toHaveCount(17);
    const ts = pane.locator('pre.folio-code[data-folio-lang="typescript"]');
    await expect(ts.locator('span[style]').first()).toBeVisible();
    await expect(pane.locator('pre.folio-code[data-folio-lang="unknownlang"] span[style]')).toHaveCount(0);
    const keywordColor = async (): Promise<string> =>
      ts.locator('span[style]').filter({ hasText: /^(?:const|let|function|interface|export)$/ }).first().evaluate((el) => getComputedStyle(el).color);
    const light = await keywordColor();
    await setTheme(page, 'dark');
    const dark = await keywordColor();
    await setTheme(page, 'highContrast');
    const contrast = await keywordColor();
    await setTheme(page, 'highContrastLight');
    const contrastLight = await keywordColor();
    expect(new Set([light, dark, contrast, contrastLight]).size).toBe(4);
    await setTheme(page, 'light');
    expect(await keywordColor()).toBe(light);
    expect(env.blocked).toEqual([]);
    expect(env.errors).toEqual([]);
  });

  test('a bad formula is an inline error box; the rest renders and blockErrors counts it', async ({ page }) => {
    await openEditorPage(page);
    await open(page, '# Title\n\nGood $x^2$, bad $\\frac{a$.\n\n$$\n\\undefinedmacro\n$$\n\nAfter.\n', 'rendered');
    const pane = page.locator('#folio-preview');
    await expect(pane.locator('h1')).toHaveText('Title');
    await expect(pane.locator('.folio-math .katex')).toHaveCount(1);
    const errors = pane.locator('.folio-block-error');
    await expect(errors).toHaveCount(2);
    await expect(errors.nth(1)).toContainText('Math error');
    await expect(errors.nth(1)).toContainText('\\undefinedmacro');
    await expect(pane.locator('p').last()).toHaveText('After.');
    expect((await completed(page)).at(-1)).toEqual(expect.objectContaining({ version: 1, blockErrors: 2 }));
  });

  test('copy writes exactly the code; the toolbar and line numbers are never part of the text', async ({ page }) => {
    await fakeClipboard(page);
    await openEditorPage(page);
    const code = 'function add(a: number, b: number): number {\n  return a + b; // <sum>\n}';
    await open(page, `Intro.\n\n\`\`\`ts\n${code}\n\`\`\`\n`, 'rendered');
    const pre = page.locator('#folio-preview pre.folio-code');
    await pre.hover();
    const copy = pre.locator('[data-folio-code-action="copy"]');
    await expect(copy).toBeVisible();
    await copy.click();
    await expect(copy).toHaveAttribute('data-folio-copied', 'true');
    expect(await copied(page)).toEqual([code]);

    const lines = pre.locator('[data-folio-code-action="lines"]');
    await lines.click();
    await expect(page.locator('#folio-preview')).toHaveClass(/folio-code-line-numbers/);
    await expect(lines).toHaveAttribute('aria-pressed', 'true');
    const gutter = await pre.locator('.line').nth(2).evaluate((el) => getComputedStyle(el, '::before').content);
    expect(gutter).toMatch(/counter|"3"|3/);
    // Selecting the whole block, as a user would before Ctrl+C: the code only.
    const selected = await pre.evaluate((el) => {
      const range = document.createRange();
      range.selectNodeContents(el);
      const selection = window.getSelection();
      selection?.removeAllRanges();
      selection?.addRange(range);
      return selection?.toString() ?? '';
    });
    expect(selected.replace(/\n$/, '')).toBe(code);
    // The toggle is page-wide and survives a reload of the page (localStorage).
    await page.reload();
    await open(page, '```ts\nx\n```\n', 'rendered');
    await expect(page.locator('#folio-preview')).toHaveClass(/folio-code-line-numbers/);
  });

  test('render-complete waits for the async blocks; a formula edit re-renders only that block', async ({ page }) => {
    await openEditorPage(page);
    await open(page, '# A\n\n$$\n\\int_0^1 x\\,dx\n$$\n\nText $a+b$.\n', 'split');
    const first = (await completed(page)).at(-1);
    expect(first?.blockErrors).toBe(0);
    console.log(`[blocks] math first render (KaTeX load + fonts): ${String(first?.durationMs)} ms`);
    const display = page.locator('#folio-preview .folio-math-display');
    await display.evaluate((el) => { el.setAttribute('data-test-marker', '1'); });
    await page.locator('#folio-editor').click({ position: { x: 120, y: 12 } });
    await page.keyboard.press(DOCUMENT_START);
    await page.keyboard.press('End');
    await page.keyboard.type('Z');
    await waitRendered(page, 1);
    await expect(page.locator('#folio-preview h1')).toContainText('AZ');
    // The display formula's element was reused (not rebuilt): the marker is still there.
    await expect(display).toHaveAttribute('data-test-marker', '1');
  });

  // 1,100 lines (about 85,000 characters) is highlighted; 5,000 lines is over HIGHLIGHT_MAX_CHARS and plain.
  for (const lineCount of [1100, 5000]) test(`measures first render and typing next to a ${String(lineCount)}-line code block`, async ({ page }) => {
    test.setTimeout(120_000);
    await openEditorPage(page);
    const big = Array.from({ length: lineCount }, (_, i) => `export function f${String(i)}(x: number): number { return x * ${String(i)}; } // line ${String(i)}`).join('\n');
    const text = `# Long code\n\nEdit here.\n\n\`\`\`ts\n${big}\n\`\`\`\n`;
    await open(page, text, 'split');
    const first = (await completed(page)).at(-1);
    const highlighted = await page.locator('#folio-preview pre.folio-code span[style]').count();
    expect(highlighted > 0).toBe(lineCount === 1100);
    console.log(`[blocks] ${String(lineCount)}-line ts block (${String(text.length)} chars): first render ${String(first?.durationMs)} ms, highlighted token spans: ${String(highlighted)}`);
    await page.locator('#folio-editor').click({ position: { x: 120, y: 40 } });
    await page.keyboard.press(DOCUMENT_START);
    await page.keyboard.press('ArrowDown');
    await page.keyboard.press('ArrowDown');
    await page.keyboard.press('End');
    // Main-thread responsiveness while typing: the longest gap between animation frames.
    await page.evaluate(() => {
      const w = window as unknown as { __gaps: number[]; __stop: boolean };
      w.__gaps = [];
      w.__stop = false;
      let last = performance.now();
      const tick = (t: number): void => {
        w.__gaps.push(t - last);
        last = t;
        if (!w.__stop) requestAnimationFrame(tick);
      };
      requestAnimationFrame(tick);
    });
    const before = (await completed(page)).length;
    for (let i = 0; i < 10; i++) {
      await page.keyboard.press('KeyX');
      await page.waitForTimeout(200);
    }

    await waitRendered(page, 1);
    const gaps = await page.evaluate(() => {
      const w = window as unknown as { __gaps: number[]; __stop: boolean };
      w.__stop = true;
      return w.__gaps;
    });
    const after = await completed(page);
    const durations = after.slice(before).map((c) => c.durationMs);
    const sorted = [...gaps].sort((a, b) => a - b);
    console.log(`[blocks] typing beside it: render.completed durations ${durations.join(', ')} ms; frame gaps p50 ${sorted[Math.floor(sorted.length / 2)]?.toFixed(1) ?? 'n/a'} max ${sorted.at(-1)?.toFixed(1) ?? 'n/a'} ms`);
    await expect(page.locator('#folio-preview p').first()).toContainText('Edit here.xxxxxxxxxx');
    // The highlighted block was reused, not highlighted again per keystroke (content cache + keyed patch).
    expect(await page.locator('#folio-preview pre.folio-code span[style]').count()).toBe(highlighted);
  });
});
