/**
 * The right-click menu of every editor in the page has the theme's colours (folio-kgc.41). Monaco puts the menu beside the
 * editor, into the element the editor was made in, where its colours reach only if that element carries `monaco-component`.
 */
import { expect, test, type Page } from '@playwright/test';
import type { ThemeMode } from '../../src/bridge/protocol';
import { openEditorPage, waitRendered } from './harness';

const MODES: ThemeMode[] = ['light', 'dark', 'highContrast', 'highContrastLight'];
const version = (text: string, label: string): object => ({ text, label, languageId: 'plaintext' });

const VIEWS: { name: string; line: string; show?: (page: Page) => Promise<void> }[] = [
  { name: 'the document', line: '#folio-editor .view-line' },
  {
    name: 'the diff view',
    line: '#folio-diff .modified-in-monaco-diff-editor .view-line',
    show: (page) => request(page, 'diff.open', { docId: 'd1', diskText: 'hello\nmoon\n' }),
  },
  {
    name: 'two versions',
    line: '#folio-history .modified-in-monaco-diff-editor .view-line',
    show: (page) => request(page, 'history.openDiff', { docId: 'd1', left: version('hello\nmoon\n', 'v1'), right: version('hello\nworld\n', 'v2') }),
  },
  {
    name: 'one version',
    line: '#folio-history .view-line',
    show: (page) => request(page, 'history.openVersion', { docId: 'd1', version: version('hello\nworld\n', 'v1') }),
  },
];

async function request(page: Page, type: string, payload: unknown): Promise<void> {
  await page.evaluate(([t, p]) => window.__folioHost.request(t, p), [type, payload] as const);
}

/** Contrast of the menu's first entry with the first opaque colour behind it inside the menu; 0 when the menu is see-through. */
async function menuContrast(page: Page): Promise<number> {
  return page.locator('.monaco-menu .action-label').first().evaluate((label) => {
    const channels = (color: string): number[] => (color.match(/[\d.]+/g) ?? []).map(Number);
    const luminance = (rgb: number[]): number => {
      const [r = 0, g = 0, b = 0] = rgb.slice(0, 3).map((c) => (c / 255 <= 0.04045 ? c / 255 / 12.92 : ((c / 255 + 0.055) / 1.055) ** 2.4));
      return 0.2126 * r + 0.7152 * g + 0.0722 * b;
    };
    for (let element: Element | null = label; element !== null; element = element.parentElement) {
      const behind = channels(getComputedStyle(element).backgroundColor);
      if ((behind[3] ?? 1) !== 1) continue;
      const [low = 0, high = 0] = [luminance(channels(getComputedStyle(label).color)), luminance(behind)].sort((a, b) => a - b);
      return (high + 0.05) / (low + 0.05);
    }
    return 0;
  });
}

for (const view of VIEWS) {
  test(`the right-click menu of ${view.name} is readable in every theme`, async ({ page }) => {
    await openEditorPage(page);
    await request(page, 'doc.open', { docId: 'd1', displayName: 'a.txt', languageId: 'plaintext', newLineEol: 'lf', content: 'hello\nworld\n', version: 1, readOnly: false });
    await waitRendered(page, 1);
    await view.show?.(page);
    for (const mode of MODES) {
      await page.evaluate((m) => window.__folioHost.emit('theme.changed', { mode: m, accent: '#0078d4', reducedMotion: true }), mode);
      await expect.poll(() => page.evaluate(() => document.documentElement.dataset['folioTheme'])).toBe(mode);
      await page.locator(view.line).first().click({ button: 'right', position: { x: 10, y: 5 } });
      await expect(page.locator('.monaco-menu .action-label').first()).toBeVisible();
      expect.soft(await menuContrast(page), mode).toBeGreaterThanOrEqual(4.5);
      await page.keyboard.press('Escape');
      await expect(page.locator('.monaco-menu')).toHaveCount(0);
    }
  });
}
