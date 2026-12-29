/**
 * The edges of Monaco's own boxes in the built page (folio-kgc.41): the standalone editor leaves the sizes and shadows its styles
 * use undeclared, and src/editor/monacoSizes.css declares them. The menu's colors are in editorMenu.spec.ts.
 */
import { readdirSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, ThemeMode } from '../../src/bridge/protocol';
import { openEditorPage } from './harness';

const MODES: readonly ThemeMode[] = ['light', 'dark', 'highContrast', 'highContrastLight'];
const ASSETS = resolve(import.meta.dirname, '../../dist/assets');

const DOC: DocOpenPayload = { docId: 'd1', displayName: 'a.txt', languageId: 'plaintext', newLineEol: 'lf', content: 'hello world\nhello\n', version: 1, readOnly: false };

async function open(page: Page): Promise<void> {
  await openEditorPage(page);
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), DOC);
  await expect(page.locator('#folio-editor .view-lines')).toContainText('hello world');
}

async function setTheme(page: Page, mode: ThemeMode): Promise<void> {
  await page.evaluate((m) => window.__folioHost.emit('theme.changed', { mode: m, accent: '#0078d4', reducedMotion: true }), mode);
  await expect.poll(() => page.evaluate(() => document.documentElement.dataset['folioTheme'])).toBe(mode);
}

interface Edge {
  readonly border: string;
  readonly borderColor: string;
  readonly radius: string;
  readonly shadow: string;
}

/** `bordered` has the border and `shadowed`, the same element or one around it, the shadow. */
async function edge(page: Page, bordered: string, shadowed: string): Promise<Edge> {
  await expect(page.locator(bordered)).toBeVisible();
  return page.locator(bordered).evaluate((el, outer) => {
    const own = getComputedStyle(el);
    return {
      border: `${own.borderBottomWidth} ${own.borderBottomStyle}`,
      borderColor: own.borderBottomColor,
      radius: own.borderBottomLeftRadius,
      shadow: getComputedStyle(el.closest(outer) ?? el).boxShadow,
    };
  }, shadowed);
}

const SHADOW = 'rgba(0, 0, 0, 0.14) 0px 0px 12px 0px';
const NO_SHADOW = /^(none|rgba\(0, 0, 0, 0\) 0px 0px 0px 0px)$/;
/** VS Code's border color of the menu, and Monaco's contrast border in high contrast. */
const BORDER: Record<ThemeMode, string> = { light: 'rgb(206, 206, 206)', dark: 'rgb(69, 69, 69)', highContrast: 'rgb(111, 195, 223)', highContrastLight: 'rgb(15, 74, 133)' };

function expectEdge(found: Edge, mode: ThemeMode, borderColor = BORDER[mode]): void {
  expect.soft(found.border, mode).toBe('1px solid');
  expect.soft(found.borderColor, mode).toBe(borderColor);
  expect.soft(found.radius, mode).toBe('8px');
  if (mode.startsWith('highContrast')) expect.soft(found.shadow, mode).toMatch(NO_SHADOW);
  else expect.soft(found.shadow, mode).toBe(SHADOW);
}

async function menuEdge(page: Page, editor: string): Promise<Edge> {
  await page.locator(`${editor} .view-line`).first().click({ button: 'right', position: { x: 10, y: 5 } });
  const found = await edge(page, '.monaco-menu', '.context-view');
  await page.keyboard.press('Escape');
  await expect(page.locator('.monaco-menu')).toHaveCount(0);
  return found;
}

test('the right-click menu has an edge in every theme, in the document and in the diff view', async ({ page }) => {
  await open(page);
  for (const mode of MODES) {
    await setTheme(page, mode);
    expectEdge(await menuEdge(page, '#folio-editor'), mode);
  }
  await page.evaluate(() => window.__folioHost.request('diff.open', { docId: 'd1', diskText: 'hello\n' }));
  await expect(page.locator('#folio-diff .modified-in-monaco-diff-editor .view-lines')).toContainText('hello world');
  for (const mode of MODES) {
    await setTheme(page, mode);
    expectEdge(await menuEdge(page, '#folio-diff .modified-in-monaco-diff-editor'), mode);
  }
});

test('the find box has an edge in every theme', async ({ page }) => {
  await open(page);
  await page.locator('#folio-editor .view-line').first().click();
  await page.keyboard.press('ControlOrMeta+f');
  for (const mode of MODES) {
    await setTheme(page, mode);
    expectEdge(await edge(page, '#folio-editor .find-widget.visible', '.find-widget'), mode);
  }
});

/** The system's text color where the engine puts the system's colors in place of the page's (Edge), undefined where it does not (WebKit). */
async function forcedText(page: Page): Promise<string | undefined> {
  return page.evaluate(() => {
    const probe = document.body.appendChild(document.createElement('p'));
    probe.style.color = 'rgb(1, 2, 3)';
    const color = getComputedStyle(probe).color;
    probe.remove();
    return color === 'rgb(1, 2, 3)' ? undefined : color;
  });
}

for (const mode of ['highContrast', 'highContrastLight'] as const) {
  test(`the right-click menu keeps its edge with a contrast theme of the system, ${mode}`, async ({ page }) => {
    await page.emulateMedia({ forcedColors: 'active', colorScheme: mode === 'highContrast' ? 'dark' : 'light' });
    await open(page);
    await setTheme(page, mode);
    const text = await forcedText(page);
    expectEdge(await menuEdge(page, '#folio-editor'), mode, text);
  });
}

/**
 * Colors without a default in any theme, and those of parts Folio does not show (banner, chat, color picker, several diffs at once).
 * A name that is new here after a Monaco update: declare it in monacoSizes.css if it is a size or shadow, else look what it colors.
 */
const LEFT_OUT: readonly string[] = [
  '--vscode-banner-background',
  '--vscode-banner-foreground',
  '--vscode-banner-iconForeground',
  '--vscode-chat-requestBubbleBackground',
  '--vscode-colorPicker-colorDecoratorMargin',
  '--vscode-colorPicker-colorDecoratorWidth',
  '--vscode-diffEditor-unchangedRegionBackground',
  '--vscode-editorError-background',
  '--vscode-editorGutter-itemBackground',
  '--vscode-editorGutter-itemGlyphForeground',
  '--vscode-editorInfo-background',
  '--vscode-editorUnicodeHighlight-background',
  '--vscode-editorWarning-background',
  '--vscode-gitDecoration-addedResourceForeground',
  '--vscode-gitDecoration-deletedResourceForeground',
  '--vscode-gitDecoration-modifiedResourceForeground',
  '--vscode-list-hoverForeground',
  '--vscode-panel-border',
  '--vscode-scrollbar-background',
  '--vscode-sideBar-background',
  '--vscode-sideBarSectionHeader-background',
  '--vscode-sideBarSectionHeader-border',
];

test('every variable Monaco needs is declared in some theme, or left out on purpose', async ({ page }) => {
  // The menu's styles are in the script, not in a stylesheet. A use with a fallback can do without.
  const used = new Set<string>();
  for (const file of readdirSync(ASSETS).filter((f) => /\.(css|js)$/.test(f))) {
    for (const [, name = ''] of readFileSync(resolve(ASSETS, file), 'utf8').matchAll(/var\(\s*(--vscode-[\w-]+)\s*\)/g)) used.add(name);
  }
  expect(used.size).toBeGreaterThan(50);
  await open(page);
  let missing = [...used].sort();
  for (const mode of MODES) {
    await setTheme(page, mode);
    missing = await page.locator('#folio-editor .monaco-editor').first().evaluate((el, names) => names.filter((n) => getComputedStyle(el).getPropertyValue(n) === ''), missing);
  }
  expect(missing).toEqual([...LEFT_OUT].sort());
});
