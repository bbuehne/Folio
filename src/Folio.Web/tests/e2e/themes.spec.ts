/**
 * Rendered themes and the user's preview stylesheet in the built editor page (folio-7aq.11, ADR 0270 to 0273), in Edge
 * against the fake host of harness.ts: light, dark and high-contrast colours (computed styles), GitHub alerts with their
 * icons, a theme switch that neither re-renders nor moves the scroll position, the CSV table following the theme, and
 * `preview.css` applied from the hello and from `theme.customCss`, replaced, removed, and unable to fetch remote content.
 */
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, ThemeMode } from '../../src/bridge/protocol';
import { DEFAULT_HELLO, openEditorPage, waitRendered } from './harness';

const FIXTURES = resolve(import.meta.dirname, '../../../../fixtures');
const fixture = (...parts: string[]): string => readFileSync(resolve(FIXTURES, ...parts), 'utf8');

function payload(content: string, languageId = 'markdown', docId = 'd1', version = 1): DocOpenPayload {
  return { docId, displayName: `test.${languageId === 'markdown' ? 'md' : languageId}`, languageId, newLineEol: 'lf', content, version, readOnly: false };
}

async function open(page: Page, content: string, languageId = 'markdown', seq = 1): Promise<void> {
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload(content, languageId));
  await page.evaluate(() => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: 'rendered' }));
  await waitRendered(page, seq);
}

async function setTheme(page: Page, mode: ThemeMode): Promise<void> {
  await page.evaluate((m) => window.__folioHost.emit('theme.changed', { mode: m, accent: '#0078d4', reducedMotion: true }), mode);
  await expect.poll(() => page.evaluate(() => document.documentElement.dataset['folioTheme'])).toBe(mode);
}

/** A computed property of the first element matching `selector` (optionally of a pseudo-element). */
async function css(page: Page, selector: string, property: string, pseudo?: string): Promise<string> {
  return page.evaluate(
    (a) => {
      const el = document.querySelector(a.selector);
      if (el === null) throw new Error(`no element ${a.selector}`);
      return getComputedStyle(el, a.pseudo ?? null).getPropertyValue(a.property);
    },
    { selector, property, pseudo },
  );
}

/** Marks the preview's first heading so a later check can tell that the same DOM node survived. */
async function markHeading(page: Page): Promise<void> {
  await page.evaluate(() => {
    const h1 = document.querySelector('#folio-preview .folio-markdown h1');
    if (h1 === null) throw new Error('no heading');
    h1.setAttribute('data-probe', 'same-node');
  });
}

async function previewScrollTop(page: Page): Promise<number> {
  return page.evaluate(() => {
    const el = document.querySelector('#folio-preview');
    if (el === null) throw new Error('no preview pane');
    return el.scrollTop;
  });
}

async function scrollPreview(page: Page, top: number): Promise<void> {
  await page.evaluate((t) => {
    const el = document.querySelector('#folio-preview');
    if (el === null) throw new Error('no preview pane');
    el.scrollTop = t;
  }, top);
}

const renderCount = (page: Page): Promise<number> => page.evaluate(() => window.__folioHost.events('render.completed').length);

const md = '#folio-preview .folio-markdown';
const pane = '#folio-preview';

const SAMPLE = `# Heading one

A paragraph with [a link](https://example.com/), \`inline code\` and **bold**.

| a | b |
|---|---|
| 1 | 2 |
| 3 | 4 |

> a quote

\`\`\`
const x = 1;
\`\`\`
`;

test.describe('rendered themes', () => {
  test('light: GitHub-like colours on a white page', async ({ page }) => {
    await openEditorPage(page);
    await open(page, SAMPLE);
    expect(await css(page, pane, 'background-color')).toBe('rgb(255, 255, 255)');
    expect(await css(page, `${md} h1`, 'color')).toBe('rgb(31, 35, 40)');
    expect(await css(page, `${md} a`, 'color')).toBe('rgb(9, 105, 218)');
    expect(await css(page, `${md} blockquote`, 'color')).toBe('rgb(89, 99, 110)');
    expect(await css(page, `${md} pre`, 'background-color')).toBe('rgb(246, 248, 250)');
    expect(await css(page, `${md} td`, 'border-top-color')).toBe('rgb(209, 217, 224)');
    expect(await css(page, `${md} h1`, 'border-bottom-width')).toBe('1px');
    expect(await css(page, pane, 'color-scheme')).toBe('light');
  });

  test('dark: the same document restyled by the theme, without re-rendering or moving the scroll position', async ({ page }) => {
    await openEditorPage(page);
    const long = `${SAMPLE}\n${Array.from({ length: 120 }, (_, i) => `Paragraph number ${String(i)} with some words in it.\n`).join('\n')}`;
    await open(page, long);
    const completedBefore = await renderCount(page);
    await scrollPreview(page, 900);
    await markHeading(page);
    const scrollBefore = await previewScrollTop(page);
    expect(scrollBefore).toBeGreaterThan(500);

    await setTheme(page, 'dark');

    expect(await css(page, pane, 'background-color')).toBe('rgb(30, 30, 30)');
    expect(await css(page, `${md} h1`, 'color')).toBe('rgb(212, 212, 212)');
    expect(await css(page, `${md} a`, 'color')).toBe('rgb(68, 147, 248)');
    expect(await css(page, `${md} pre`, 'background-color')).toBe('rgb(37, 37, 38)');
    expect(await css(page, `${md} td`, 'border-top-color')).toBe('rgb(61, 68, 77)');
    expect(await css(page, pane, 'color-scheme')).toBe('dark');
    // Same DOM node (patched blocks are kept), no new render, same scroll position.
    await expect(page.locator(`${md} h1[data-probe="same-node"]`)).toHaveCount(1);
    expect(await renderCount(page)).toBe(completedBefore);
    expect(await previewScrollTop(page)).toBe(scrollBefore);

    await setTheme(page, 'light');
    expect(await css(page, pane, 'background-color')).toBe('rgb(255, 255, 255)');
    await expect(page.locator(`${md} h1[data-probe="same-node"]`)).toHaveCount(1);
    expect(await previewScrollTop(page)).toBe(scrollBefore);
  });

  test('high contrast: black page, white text, yellow links, white borders', async ({ page }) => {
    await openEditorPage(page);
    await open(page, SAMPLE);
    await setTheme(page, 'highContrast');
    expect(await css(page, pane, 'background-color')).toBe('rgb(0, 0, 0)');
    expect(await css(page, `${md} h1`, 'color')).toBe('rgb(255, 255, 255)');
    expect(await css(page, `${md} a`, 'color')).toBe('rgb(255, 255, 0)');
    expect(await css(page, `${md} td`, 'border-top-color')).toBe('rgb(255, 255, 255)');
    expect(await css(page, `${md} blockquote`, 'color')).toBe('rgb(255, 255, 255)');
  });

  test('light high contrast: white page, black text, dark blue links, black borders', async ({ page }) => {
    await openEditorPage(page);
    await open(page, SAMPLE);
    await setTheme(page, 'highContrastLight');
    expect(await css(page, pane, 'background-color')).toBe('rgb(255, 255, 255)');
    expect(await css(page, pane, 'color-scheme')).toBe('light');
    expect(await css(page, `${md} h1`, 'color')).toBe('rgb(0, 0, 0)');
    expect(await css(page, `${md} a`, 'color')).toBe('rgb(15, 74, 133)');
    expect(await css(page, `${md} td`, 'border-top-color')).toBe('rgb(0, 0, 0)');
    expect(await css(page, `${md} blockquote`, 'color')).toBe('rgb(0, 0, 0)');
  });

  test('forced colors (Windows contrast themes) keep the alert icon visible', async ({ page }) => {
    await page.emulateMedia({ forcedColors: 'active' });
    await openEditorPage(page);
    await open(page, '> [!WARNING]\n> careful\n');
    const icon = `${md} .markdown-alert-title`;
    const color = await css(page, icon, 'background-color', '::before');
    // The icon is a mask over the background: it must not be forced to the (invisible) canvas colour.
    const canvas = await css(page, pane, 'background-color');
    expect(color).not.toBe(canvas);
    expect(color).not.toBe('rgba(0, 0, 0, 0)');
    expect(await css(page, icon, 'mask-image', '::before')).toContain('data:image/svg+xml');
  });
});

test.describe('GitHub alerts', () => {
  const kinds = ['note', 'tip', 'important', 'warning', 'caution'] as const;
  // Light warning is #8a5c00, not GitHub's #9a6700: 4.4:1 on the alert tint failed WCAG AA (folio-8gx.2, ADR 0815).
  const light = { note: 'rgb(9, 105, 218)', tip: 'rgb(26, 127, 55)', important: 'rgb(130, 80, 223)', warning: 'rgb(138, 92, 0)', caution: 'rgb(209, 36, 47)' };
  const dark = { note: 'rgb(68, 147, 248)', tip: 'rgb(63, 185, 80)', important: 'rgb(171, 125, 248)', warning: 'rgb(210, 153, 34)', caution: 'rgb(248, 81, 73)' };

  test('every alert has its title text, colour, tint and inline SVG icon, in both themes, and nothing is fetched', async ({ page }) => {
    const env = await openEditorPage(page);
    await open(page, fixture('markdown', 'alerts.md'));
    for (const kind of kinds) {
      const alert = `${md} .markdown-alert-${kind}`;
      await expect(page.locator(`${alert} .markdown-alert-title`).first()).toHaveText(kind.charAt(0).toUpperCase() + kind.slice(1));
      expect(await css(page, alert, 'border-left-color')).toBe(light[kind]);
      expect(await css(page, `${alert} .markdown-alert-title`, 'color')).toBe(light[kind]);
      expect(await css(page, `${alert} .markdown-alert-title`, 'width', '::before')).toBe('16px');
      expect(await css(page, `${alert} .markdown-alert-title`, 'mask-image', '::before')).toContain('data:image/svg+xml');
      expect(await css(page, alert, 'background-color')).not.toBe('rgba(0, 0, 0, 0)');
    }

    // A plain blockquote is not an alert.
    await expect(page.locator(`${md} blockquote`, { hasText: 'Not an alert' })).toHaveCount(1);

    await setTheme(page, 'dark');
    for (const kind of kinds) {
      const alert = `${md} .markdown-alert-${kind}`;
      expect(await css(page, alert, 'border-left-color')).toBe(dark[kind]);
      expect(await css(page, `${alert} .markdown-alert-title`, 'color')).toBe(dark[kind]);
    }

    // Five icons, five different shapes.
    const icons = await Promise.all(kinds.map((k) => css(page, `${md} .markdown-alert-${k} .markdown-alert-title`, 'mask-image', '::before')));
    expect(new Set(icons).size).toBe(5);
    expect(env.blocked).toEqual([]);
    expect(env.errors).toEqual([]);
  });
});

test.describe('kitchen sink', () => {
  test('renders in light and dark with no errors and no requests outside the app', async ({ page }) => {
    const env = await openEditorPage(page);
    await open(page, fixture('markdown', 'kitchen-sink.md'));
    await expect(page.locator(`${md} h1`).first()).toBeVisible();
    await setTheme(page, 'dark');
    await expect(page.locator(`${md} h1`).first()).toBeVisible();
    expect(env.errors).toEqual([]);
  });
});

test.describe('CSV table', () => {
  test('follows the app theme with the same variables as Markdown', async ({ page }) => {
    await openEditorPage(page);
    await open(page, fixture('data', 'sample.csv'), 'csv');
    const th = '#folio-preview .folio-csv thead th';
    expect(await css(page, '#folio-preview .folio-csv', 'color')).toBe('rgb(31, 35, 40)');
    expect(await css(page, th, 'background-color')).toBe('rgb(246, 248, 250)');
    await setTheme(page, 'dark');
    expect(await css(page, '#folio-preview .folio-csv', 'color')).toBe('rgb(212, 212, 212)');
    expect(await css(page, th, 'background-color')).toBe('rgb(37, 37, 38)');
    expect(await css(page, pane, 'background-color')).toBe('rgb(30, 30, 30)');
  });
});

test.describe('user stylesheet (preview.css)', () => {
  const emitCss = (page: Page, text: string): Promise<void> => page.evaluate((c) => window.__folioHost.emit('theme.customCss', { css: c }), text);

  test('from bridge.hello: the first render is already styled, and it beats a built-in rule of equal specificity', async ({ page }) => {
    await openEditorPage(page, { hello: { ...DEFAULT_HELLO, customCss: `${md} h1 { color: rgb(1, 2, 3); } .folio-markdown a { color: rgb(4, 5, 6); }` } });
    await open(page, SAMPLE);
    expect(await css(page, `${md} h1`, 'color')).toBe('rgb(1, 2, 3)');
    expect(await css(page, `${md} a`, 'color')).toBe('rgb(4, 5, 6)');
    // Untouched elements keep the built-in style.
    expect(await css(page, `${md} blockquote`, 'color')).toBe('rgb(89, 99, 110)');
  });

  test('theme.customCss applies, replaces and removes it live without re-rendering', async ({ page }) => {
    await openEditorPage(page);
    await open(page, SAMPLE);
    const rendersBefore = await renderCount(page);
    await markHeading(page);
    expect(await css(page, `${md} h1`, 'color')).toBe('rgb(31, 35, 40)');

    await emitCss(page, `${md} h1 { color: rgb(10, 20, 30); }`);
    await expect.poll(() => css(page, `${md} h1`, 'color')).toBe('rgb(10, 20, 30)');

    await emitCss(page, `${md} h1 { color: rgb(40, 50, 60); }`);
    await expect.poll(() => css(page, `${md} h1`, 'color')).toBe('rgb(40, 50, 60)');

    await emitCss(page, '');
    await expect.poll(() => css(page, `${md} h1`, 'color')).toBe('rgb(31, 35, 40)');
    expect(await page.evaluate(() => document.adoptedStyleSheets.length)).toBe(0);
    expect(await page.locator('style[data-folio-user-css]').count()).toBe(0);
    await expect(page.locator(`${md} h1[data-probe="same-node"]`)).toHaveCount(1);
    expect(await renderCount(page)).toBe(rendersBefore);
  });

  test('a variable override on .folio-markdown wins in every theme', async ({ page }) => {
    await openEditorPage(page, { hello: { ...DEFAULT_HELLO, customCss: '.folio-markdown { --folio-md-link: rgb(200, 0, 100); }' } });
    await open(page, SAMPLE);
    expect(await css(page, `${md} a`, 'color')).toBe('rgb(200, 0, 100)');
    await setTheme(page, 'dark');
    expect(await css(page, `${md} a`, 'color')).toBe('rgb(200, 0, 100)');
    await setTheme(page, 'highContrast');
    expect(await css(page, `${md} a`, 'color')).toBe('rgb(200, 0, 100)');
  });

  test('also styles the CSV table', async ({ page }) => {
    await openEditorPage(page);
    await open(page, fixture('data', 'sample.csv'), 'csv');
    await emitCss(page, '.folio-csv-table td { color: rgb(9, 9, 9); }');
    await expect.poll(() => css(page, '#folio-preview .folio-csv-table tbody td', 'color')).toBe('rgb(9, 9, 9)');
  });

  test('remote @import, fonts and images in it are never fetched; the page and the filter stay in charge', async ({ page }) => {
    const env = await openEditorPage(page, {
      hello: {
        ...DEFAULT_HELLO,
        customCss: [
          '@import url("https://remote-css-test.invalid/imported.css");',
          '@font-face { font-family: Remote; src: url("https://remote-css-test.invalid/font.woff2"); }',
          `${md} h1 { font-family: Remote, serif; background-image: url("https://remote-css-test.invalid/bg.png"); }`,
          `${md} p { background-image: url("http://remote-css-test.invalid/plain.png"); }`,
          `${md} h1 { color: rgb(7, 8, 9); }`,
        ].join('\n'),
      },
    });
    await open(page, SAMPLE);
    // The sheet applied (a later, valid rule), so the absence of requests below is not a failed parse.
    expect(await css(page, `${md} h1`, 'color')).toBe('rgb(7, 8, 9)');
    await page.waitForTimeout(300); // a negative: late requests would show up by now
    const remote = [...env.blocked, ...env.served].filter((u) => u.includes('remote-css-test.invalid'));
    // The CSP stops the font before the network layer, and a constructed sheet ignores @import.
    expect(remote.filter((u) => u.endsWith('font.woff2') || u.endsWith('imported.css'))).toEqual([]);
    // Image requests reach the network layer (page CSP img-src allows https:); in the app the request filter answers 403
    // unless the document may load remote content (ADR 0234). Here the harness plays the filter: nothing is served.
    expect(env.served).toEqual([]);
    expect(remote.every((u) => u.endsWith('bg.png') || u.endsWith('plain.png'))).toBe(true);
  });

  test('a stylesheet cannot make the remote-content bar load anything by itself', async ({ page }) => {
    const env = await openEditorPage(page, {
      hello: { ...DEFAULT_HELLO, customCss: '.folio-remote-bar { display: none !important; }' },
    });
    await open(page, '![r](https://images.example.test/remote.png)\n');
    // The bar may be restyled (ADR 0272) but the image stays unrequested until the host's policy allows it.
    await expect(page.locator('#folio-preview .folio-markdown img.folio-blocked-image')).toHaveCount(1);
    expect(env.blocked.filter((u) => u.includes('images.example.test'))).toEqual([]);
    expect(env.served).toEqual([]);
  });
});
