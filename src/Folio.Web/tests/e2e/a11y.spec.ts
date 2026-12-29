/**
 * Accessibility audit of Folio's own pages with axe-core (folio-8gx.2, ADR 0815), in Edge against the fake host of
 * harness.ts: every rendered Markdown fixture and the CSV/TSV samples in light, dark and high contrast, Split view
 * (editor and preview), the outline, the diff view, the What changed bar, and the Explorer preview page; forced colours
 * (Windows high contrast) are emulated with `emulateMedia`, never switched on in Windows.
 *
 * A test fails on any violation of the WCAG 2.x A/AA rules and axe's best practices, except the rules in
 * DISABLED_RULES (each with its reason) and the user-authored content regions excluded per case. Folio must not
 * rewrite what the author wrote, so an author's missing alt text or skipped heading level is the document's
 * problem, not Folio's; Folio's own markup (wrappers, buttons, landmarks, colours) must pass.
 */
import { readdirSync, readFileSync } from 'node:fs';
import { extname, resolve, sep } from 'node:path';
import AxeBuilder from '@axe-core/playwright';
import { expect, test, type Page } from '@playwright/test';
import type { CommentMark, DocOpenPayload, ThemeMode, ViewMode } from '../../src/bridge/protocol';
import { code, md, nb, prints, shows } from '../unit/notebook/helpers';
import { openEditorPage, openExplorerPreviewPage, waitRendered, type ServedResource } from './harness';

const FIXTURES = resolve(import.meta.dirname, '../../../../fixtures');
const MARKDOWN = resolve(FIXTURES, 'markdown');
const FOLDER = 'https://doc-0123456789abcdef.folio.invalid/';
const DATA_FILES: Record<string, string> = Object.fromEntries(
  readdirSync(resolve(MARKDOWN, 'data'))
    .filter((f) => /\.(csv|tsv|json|geojson|topojson)$/i.test(f))
    .map((f) => [`data/${f}`, readFileSync(resolve(MARKDOWN, 'data', f), 'utf8')]),
);
const CONTENT_TYPES: Record<string, string> = { '.png': 'image/png', '.csv': 'text/csv', '.json': 'application/json' };

const TAGS = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa', 'best-practice'];

/**
 * Rules switched off for every page, with the reason (ADR 0815). None today: Monaco's DOM (editor, diff editor)
 * passes these rules as it is, so nothing is excluded for it either.
 */
const DISABLED_RULES: Record<string, string> = {};

/**
 * `color-contrast` findings on an element whose colour the author set inline (`<span style="color: red">` in raw
 * HTML). Folio keeps the author's colour (ADR 0231 filters `style` for safety, not for taste), so a low contrast
 * there is the document's, not Folio's. Only that rule, and only an element carrying its own `style` with a colour.
 */
const AUTHOR_COLOUR = /^<[a-z][a-z0-9]*\s[^>]*\bstyle="[^"]*\bcolor\s*:/i;

const MARKDOWN_FIXTURES = readdirSync(MARKDOWN).filter((f) => f.endsWith('.md') && f !== 'long-document.md').map((f) => f.slice(0, -3));
const THEMES: ThemeMode[] = ['light', 'dark', 'highContrast', 'highContrastLight'];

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

async function setTheme(page: Page, mode: ThemeMode): Promise<void> {
  await page.evaluate((m) => window.__folioHost.emit('theme.changed', { mode: m, accent: '#0078d4', reducedMotion: true }), mode);
  await expect.poll(() => page.evaluate(() => document.documentElement.dataset['folioTheme'])).toBe(mode);
}

async function openDocument(page: Page, content: string, languageId: string, displayName: string, mode: ViewMode): Promise<void> {
  const payload: DocOpenPayload = {
    docId: 'd1', displayName, languageId, newLineEol: 'lf', content, version: 1, readOnly: false,
    contentPolicy: { resourceBase: FOLDER, remoteAllowed: false },
  };
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload);
  await page.evaluate((m) => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: m }), mode);
  await waitRendered(page, 1);
}

/** The preview with issue marks (ADR 0880), the keyboard at the first: its card and outline are shown. */
async function openWithIssues(page: Page): Promise<void> {
  await openDocument(page, '# Title\n\nFirst folio-a1 and folio-b2.\n', 'markdown', 'notes.md', 'rendered');
  const issues = [{ id: 'folio-a1', title: 'First', state: 'open' }, { id: 'folio-b2', title: 'Second', state: 'closed' }];
  await page.evaluate((i) => window.__folioHost.emit('issues.marks', { docId: 'd1', issues: i, source: 'From .beads/issues.jsonl, as of today' }), issues);
  await page.getByRole('listbox', { name: 'Issues in this document' }).focus();
  await expect(page.getByRole('tooltip')).toBeVisible();
}

/** Split view with comment marks (ADR 0869): two on a paragraph, one on a list item, one on a code block. */
async function openWithComments(page: Page): Promise<void> {
  await openDocument(page, '# Title\n\nFirst paragraph.\n\n- item\n\n```\ncode\n```\n', 'markdown', 'notes.md', 'split');
  const mark = (id: string, line: number, over: Partial<CommentMark> = {}): CommentMark => ({ id, range: { startLine: line, startColumn: 1, endLine: line, endColumn: 4 }, kind: 'found', uncertain: false, ...over });
  const marks = [mark('a', 3), mark('b', 3, { kind: 'changed' }), mark('c', 5, { uncertain: true }), mark('d', 8)];
  await page.evaluate((m) => window.__folioHost.emit('comments.marks', { docId: 'd1', version: 1, marks: m }), marks);
  await expect(page.locator('.folio-comment-mark')).toHaveCount(3);
  await expect(page.locator('.monaco-editor .folio-comment-glyph').first()).toBeVisible();
}

/** The preview with the note for typing where nothing takes text (ADR 0908). */
async function openWithTypingNote(page: Page): Promise<void> {
  await openDocument(page, '# Title\n\nSome text.\n', 'markdown', 'notes.md', 'rendered');
  await page.locator('#folio-preview').focus();
  await page.keyboard.press('h');
  await expect(page.getByRole('button', { name: 'Go to Raw' })).toBeVisible();
}

interface Finding {
  rule: string;
  impact: string | null | undefined;
  help: string;
  targets: string[];
}

/** Runs axe on the whole page; `disable` adds rules switched off for this case only (each caller says why). */
async function audit(page: Page, disable: string[] = []): Promise<Finding[]> {
  let builder = new AxeBuilder({ page }).withTags(TAGS);
  const disabled = [...Object.keys(DISABLED_RULES), ...disable];
  if (disabled.length > 0) builder = builder.disableRules(disabled);
  const results = await builder.analyze();
  const findings: Finding[] = [];
  for (const v of results.violations) {
    const nodes = v.id === 'color-contrast' ? v.nodes.filter((n) => !AUTHOR_COLOUR.test(n.html)) : v.nodes;
    if (nodes.length === 0) continue;
    findings.push({
      rule: v.id,
      impact: v.impact,
      help: v.help,
      targets: nodes.slice(0, 5).map((n) => `${n.target.join(' ')} :: ${n.html.slice(0, 200)} :: ${n.failureSummary?.split('\n').slice(0, 2).join(' ') ?? ''}`),
    });
  }

  return findings;
}

/**
 * Under forced colours the engine paints with the Windows palette, so the check is that Folio did not opt anything
 * out of it with a fixed colour: every link, button, alert title and code token is painted with a system colour
 * that has at least 4.5:1 against the preview's canvas.
 */
async function forcedColourContrasts(page: Page): Promise<string[]> {
  return page.evaluate(() => {
    const rgb = (s: string): number[] => (s.match(/[\d.]+/g) ?? []).slice(0, 3).map(Number);
    const lum = (c: number[]): number => {
      const [r = 0, g = 0, b = 0] = c.map((v) => v / 255).map((v) => (v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4));
      return 0.2126 * r + 0.7152 * g + 0.0722 * b;
    };
    const ratio = (a: number[], b: number[]): number => {
      const [x, y] = [lum(a), lum(b)];
      return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05);
    };
    const pane = document.getElementById('folio-preview');
    if (pane === null) return ['no preview pane'];
    const canvas = rgb(getComputedStyle(pane).backgroundColor);
    const bad: string[] = [];
    for (const el of pane.querySelectorAll<HTMLElement>('a, button, .markdown-alert-title, pre code span')) {
      if (el.offsetParent === null) continue;
      const style = getComputedStyle(el);
      const r = ratio(rgb(style.color), canvas);
      if (r < 4.5) bad.push(`${el.tagName.toLowerCase()}.${el.className} ${style.color} on ${String(canvas)}: ${r.toFixed(2)}`);
    }

    return bad;
  });
}

test.describe('accessibility audit (axe-core)', () => {
  for (const theme of THEMES) {
    for (const name of MARKDOWN_FIXTURES) {
      test(`rendered ${name}.md in ${theme}`, async ({ page }) => {
        await openEditorPage(page, { serve: serveFolder, dataFiles: DATA_FILES });
        await setTheme(page, theme);
        await openDocument(page, readFileSync(resolve(MARKDOWN, `${name}.md`), 'utf8'), 'markdown', `${name}.md`, 'rendered');
        expect(await audit(page)).toEqual([]);
      });
    }

    for (const [file, languageId] of [['sample.csv', 'csv'], ['sample.tsv', 'tsv']] as const) {
      test(`${file} table in ${theme}`, async ({ page }) => {
        await openEditorPage(page);
        await setTheme(page, theme);
        await openDocument(page, readFileSync(resolve(FIXTURES, 'data', file), 'utf8'), languageId, file, 'rendered');
        await expect(page.locator('#folio-preview table')).toBeVisible();
        expect(await audit(page)).toEqual([]);
      });
    }

    // The log view (ADR 0874): every level, a continued line, an opened row and a line that is not JSON.
    for (const [name, languageId, text] of [
      ['run.log', 'log', '04:00:00 ERROR failed\n   at Program.Main()\n04:00:01 WARN slow\n04:00:02 INFO ok\nDEBUG x\nTRACE y\n'],
      ['run.jsonl', 'jsonl', '{"time":"04:00","level":"error","msg":"failed"}\n{"level":"warn","a":1}\n{"half'],
    ] as const) {
      test(`${name} rows in ${theme}`, async ({ page }) => {
        await openEditorPage(page);
        await setTheme(page, theme);
        await openDocument(page, text, languageId, name, 'rendered');
        await expect(page.locator('#folio-preview .folio-log-row').first()).toBeVisible();
        if (languageId === 'jsonl') await page.locator('#folio-preview .folio-log-toggle').first().click();
        expect(await audit(page)).toEqual([]);
      });
    }

    // The notebook view (ADR 0875): every part of a cell, a closed and an opened "Show more".
    test(`notebook in ${theme}`, async ({ page }) => {
      await openEditorPage(page);
      await setTheme(page, theme);
      const long = Array.from({ length: 260 }, (_, i) => `line ${String(i)}`).join('\n');
      await openDocument(page, nb([
        md('# Report\n\nText with `code` and [a link](https://example.com).\n\n- [x] done'),
        code('def f():\n    return "x"  # why', [
          prints(long), prints('careful', 'stderr'), { output_type: 'error', ename: 'E', evalue: 'v', traceback: ['E: v'] },
          shows({ 'text/html': '<table><thead><tr><th>a</th></tr></thead><tbody><tr><td>1</td></tr></tbody></table>' }),
          shows({ 'image/svg+xml': '<svg width="9" height="9"/>' }), shows({ 'application/javascript': 'x' }),
        ]),
        code('print(1)', [prints(long)], { execution_count: null }),
        { cell_type: 'raw', source: 'raw' },
      ]), 'ipynb', 'a.ipynb', 'rendered');
      await page.locator('#folio-preview summary').first().click();
      expect(await audit(page)).toEqual([]);
    });

    test(`notebook that cannot be read in ${theme}`, async ({ page }) => {
      await openEditorPage(page);
      await setTheme(page, theme);
      await openDocument(page, '{"cells": [', 'ipynb', 'half.ipynb', 'rendered');
      await expect(page.locator('#folio-preview .folio-preview-notice')).toBeVisible();
      expect(await audit(page)).toEqual([]);
    });

    // The picture view (ADR 0875), with a drawing and with a note.
    for (const [name, text] of [['drawing', '<svg xmlns="http://www.w3.org/2000/svg" width="300" height="200"><rect width="90" height="90"/></svg>'], ['note', '<svg']] as const) {
      test(`SVG ${name} in ${theme}`, async ({ page }) => {
        await openEditorPage(page);
        await setTheme(page, theme);
        await openDocument(page, text, 'svg', 'a.svg', 'rendered');
        await expect(page.locator(name === 'note' ? '#folio-preview .folio-image-note' : '#folio-preview .folio-image-picture')).toBeVisible();
        expect(await audit(page)).toEqual([]);
      });
    }

    test(`split view with the outline open in ${theme}`, async ({ page }) => {
      await openEditorPage(page, { serve: serveFolder, dataFiles: DATA_FILES });
      await setTheme(page, theme);
      await openDocument(page, readFileSync(resolve(MARKDOWN, 'headings-outline.md'), 'utf8'), 'markdown', 'headings-outline.md', 'split');
      await page.locator('#folio-outline-toggle').click();
      await expect(page.locator('#folio-outline')).toBeVisible();
      await expect(page.locator('.folio-outline-item').first()).toBeVisible();
      expect(await audit(page)).toEqual([]);
    });

    test(`review comments beside both views in ${theme}`, async ({ page }) => {
      await openEditorPage(page);
      await setTheme(page, theme);
      await openWithComments(page);
      expect(await audit(page)).toEqual([]);
      await expect(page.getByRole('toolbar', { name: 'Comments' }).getByRole('button')).toHaveCount(3);
      await expect(page.getByRole('button', { name: '2 comments, 1 on changed text: First paragraph.', exact: true })).toBeVisible();
      await expect(page.getByRole('button', { name: 'Comment, place not certain: item', exact: true })).toBeVisible();
    });

    test(`issue marks in ${theme}`, async ({ page }) => {
      await openEditorPage(page);
      await setTheme(page, theme);
      await openWithIssues(page);
      expect(await audit(page)).toEqual([]);
    });

    test(`the note for typing in the rendered view in ${theme}`, async ({ page }) => {
      await openEditorPage(page);
      await setTheme(page, theme);
      await openWithTypingNote(page);
      expect(await audit(page)).toEqual([]);
    });

    test(`diff view and the What changed bar in ${theme}`, async ({ page }) => {
      await openEditorPage(page);
      await setTheme(page, theme);
      const text = ['# Notes', '', 'one', 'two', 'three', ''].join('\n');
      await openDocument(page, text, 'markdown', 'notes.md', 'raw');
      const version = ((await page.evaluate(() => window.__folioHost.request('doc.getText', { docId: 'd1' }))).payload as { version: number }).version;
      await page.evaluate(
        (v) => window.__folioHost.request('doc.applyEdits', {
          docId: 'd1', baseVersion: v, reason: 'reload', highlight: true, keepScroll: true,
          edits: [{ range: { startLine: 4, startColumn: 1, endLine: 4, endColumn: 4 }, text: 'TWO' }],
        }),
        version,
      );
      await expect(page.locator('.folio-whatchanged')).toBeVisible();
      expect(await audit(page)).toEqual([]);

      await page.evaluate(() => window.__folioHost.request('diff.open', { docId: 'd1', diskText: '# Notes\n\nzero\ntwo\nthree\n', diskLabel: 'On disk' }));
      await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', /\d+/);
      expect(await audit(page)).toEqual([]);
      // Each side's text box is named for what it holds (Monaco left both empty).
      await expect(page.locator('#folio-diff .original-in-monaco-diff-editor [role="textbox"]')).toHaveAttribute('aria-label', 'On disk (left, read-only)');
      await expect(page.locator('#folio-diff .modified-in-monaco-diff-editor [role="textbox"]')).toHaveAttribute('aria-label', 'Your buffer (right)');

      // The same view with an older version on the left (ADR 0868).
      await page.evaluate(() => window.__folioHost.request('diff.open', { docId: 'd1', diskText: '# Notes\n\nzero\ntwo\n', diskLabel: '14:02 \u00b7 agent', kind: 'history' }));
      await expect(page.locator('#folio-diff')).toHaveAttribute('aria-label', 'An older version compared with your buffer');
      expect(await audit(page)).toEqual([]);
      await expect(page.locator('#folio-diff .original-in-monaco-diff-editor [role="textbox"]')).toHaveAttribute('aria-label', '14:02 \u00b7 agent (left, read-only)');
    });

    test(`history views (diff, rendered version, text version) in ${theme}`, async ({ page }) => {
      await openEditorPage(page);
      await setTheme(page, theme);
      await openDocument(page, '# Notes\n\none\n', 'markdown', 'notes.md', 'raw');
      const ask = (type: string, payload: unknown): Promise<unknown> => page.evaluate(([t, p]) => window.__folioHost.request(t, p), [type, payload] as const);
      const old = { text: '# Notes\n\nzero\ntwo\nthree\n', label: '14:02 \u00b7 agent', languageId: 'markdown' };
      const newer = { text: '# Notes\n\nzero\nTWO\nthree\n', label: '14:09 \u00b7 you', languageId: 'markdown' };
      await ask('history.openDiff', { docId: 'd1', left: old, right: newer });
      await expect(page.locator('#folio-history')).toHaveAttribute('data-folio-history-changes', /\d+/);
      expect(await audit(page)).toEqual([]);
      await expect(page.locator('#folio-history .original-in-monaco-diff-editor [role="textbox"]')).toHaveAttribute('aria-label', '14:02 \u00b7 agent (left, read-only)');
      await expect(page.locator('#folio-history .modified-in-monaco-diff-editor [role="textbox"]')).toHaveAttribute('aria-label', '14:09 \u00b7 you (right, read-only)');
      await ask('history.openVersion', { docId: 'd1', version: old });
      await expect(page.locator('.folio-history-rendered')).toHaveAttribute('data-folio-history-render', 'complete');
      expect(await audit(page)).toEqual([]);
      await ask('history.openVersion', { docId: 'd1', version: { ...old, languageId: 'plaintext' } });
      await expect(page.locator('#folio-history .view-lines')).toContainText('zero');
      expect(await audit(page)).toEqual([]);
    });

    test(`Explorer preview page in ${theme}`, async ({ page }) => {
      await openExplorerPreviewPage(page);
      const text = readFileSync(resolve(MARKDOWN, 'kitchen-sink.md'), 'utf8');
      await page.evaluate(([t, th]) => {
        window.__folioExplorer.send({ type: 'show', seq: 1, theme: th, text: t });
      }, [text, theme] as const);
      await waitRendered(page, 1);
      expect(await audit(page)).toEqual([]);
    });
  }

  test('rendered kitchen-sink.md under forced colours (Windows high contrast, emulated)', async ({ page }) => {
    await page.emulateMedia({ forcedColors: 'active' });
    await openEditorPage(page, { serve: serveFolder, dataFiles: DATA_FILES });
    await setTheme(page, 'highContrast');
    await openDocument(page, readFileSync(resolve(MARKDOWN, 'kitchen-sink.md'), 'utf8'), 'markdown', 'kitchen-sink.md', 'rendered');
    // color-contrast is checked by forcedColourContrasts instead: axe-core 4.14 reports the author colour here (a
    // #ffff00 link on the forced #ffffff canvas) while getComputedStyle, which is what is painted, gives the system
    // LinkText colour. The palette is Windows', so only "nothing opted out of it" is Folio's to check.
    expect(await audit(page, ['color-contrast'])).toEqual([]);
    expect(await forcedColourContrasts(page)).toEqual([]);
  });

  test('review comments under forced colours (emulated)', async ({ page }) => {
    await page.emulateMedia({ forcedColors: 'active' });
    await openEditorPage(page);
    await setTheme(page, 'highContrast');
    await openWithComments(page);
    expect(await audit(page, ['color-contrast'])).toEqual([]); // see the test above
    expect(await forcedColourContrasts(page)).toEqual([]);
  });

  test('the outline button keeps its icon in forced colours', async ({ page }) => {
    await page.emulateMedia({ forcedColors: 'active' }); // the emulated palette is black on white
    await openEditorPage(page);
    await setTheme(page, 'highContrast');
    await openDocument(page, '# Title\n\nText.\n', 'markdown', 'notes.md', 'rendered');
    const button = page.locator('#folio-outline-toggle');
    await expect(button).toBeVisible();
    // The icon is a drawing of gradients, so look at what is painted: some dark dots inside the button's edge.
    const png = (await button.screenshot()).toString('base64');
    const dark = await page.evaluate(async (data) => {
      const image = new Image();
      image.src = `data:image/png;base64,${data}`;
      await image.decode();
      const canvas = document.createElement('canvas');
      canvas.width = image.width;
      canvas.height = image.height;
      const context = canvas.getContext('2d') as CanvasRenderingContext2D;
      context.drawImage(image, 0, 0);
      const { data: dots } = context.getImageData(4, 4, image.width - 8, image.height - 8);
      let count = 0;
      for (let i = 0; i < dots.length; i += 4) if ((dots[i] ?? 255) < 128) count++;
      return count;
    }, png);
    expect(dark).toBeGreaterThan(20);
  });

  test('issue marks in forced colours', async ({ page }) => {
    await openEditorPage(page);
    await setTheme(page, 'highContrast');
    await openWithIssues(page);
    expect(await audit(page, ['color-contrast'])).toEqual([]); // see the test above
    expect(await forcedColourContrasts(page)).toEqual([]);
  });

  test('the empty editor page (no document yet)', async ({ page }) => {
    await openEditorPage(page);
    await waitRendered(page, 0);
    expect(await audit(page)).toEqual([]);
  });
});
