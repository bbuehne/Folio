/**
 * The outline panel in the built editor page (folio-y2u.2, ADR 0530, 0531), in Edge against the fake host of harness.ts:
 * which documents get one, what it lists, live updates (typing and host edits), and click-to-navigate in Raw, Rendered and
 * Split (editor caret and scroll, preview scroll). HTML documents navigate the editor only: their rendered view is the
 * host's own WebView2, outside this page (ADR 0400), so a click there is not testable in this harness.
 */
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, ViewMode, ViewStatePayload } from '../../src/bridge/protocol';
import { openEditorPage, waitRendered } from './harness';
import { DOCUMENT_END, OUTLINE } from './keys';

const FILLER = Array.from({ length: 30 }, (_, i) => `Filler line ${String(i + 1)} of this section, long enough to make a paragraph of text.`).join('\n\n');

/** A document tall enough that every heading needs a scroll. Returns the text and the 1-based line of each heading. */
function longMarkdown(): { text: string; lines: Record<string, number> } {
  const parts: string[] = [];
  const lines: Record<string, number> = {};
  let line = 1;
  const add = (key: string | undefined, block: string): void => {
    if (key !== undefined) lines[key] = line;
    parts.push(block);
    line += block.split('\n').length + 1; // the blank line between blocks
  };

  add(undefined, '---\ntitle: Front matter\n# not a heading\n---');
  add('intro', '# Intro to *Folio*');
  add(undefined, FILLER);
  add('same1', '## Same');
  add(undefined, FILLER);
  add(undefined, '```md\n# In a fence\n```');
  add('setext', 'Setext title\n------------');
  add(undefined, FILLER);
  add('same2', '## Same');
  add(undefined, FILLER);
  add('deep', '### Deep `code` heading ###');
  add(undefined, FILLER);
  add('last', '# The end');
  add(undefined, FILLER);
  return { text: `${parts.join('\n\n')}\n`, lines };
}

const HTML = [
  '<!doctype html>',
  '<html>',
  '<body>',
  '<!-- <h1>hidden</h1> -->',
  '<h1>Page <em>title</em></h1>',
  '<p>text</p>',
  '<section>',
  '<h2>Section</h2>',
  ...Array.from({ length: 80 }, (_, i) => `<p>Paragraph ${String(i + 1)}</p>`),
  '<h3>Late heading</h3>',
  '<h6>Smallest</h6>',
  '</section>',
  '</body>',
  '</html>',
  '',
].join('\n');

function payload(content: string, languageId: string, displayName: string): DocOpenPayload {
  return { docId: 'd1', displayName, languageId, newLineEol: 'lf', content, version: 1, readOnly: false };
}

async function open(page: Page, doc: DocOpenPayload, mode: ViewMode): Promise<void> {
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), doc);
  await page.evaluate(([d, m]) => window.__folioHost.emit('view.setMode', { docId: d, mode: m }), [doc.docId, mode] as const);
  await waitRendered(page, 1);
}

async function openOutline(page: Page): Promise<void> {
  await page.locator('#folio-outline-toggle').click();
  await expect(page.locator('#folio-outline')).toBeVisible();
}

const items = (page: Page): ReturnType<Page['locator']> => page.locator('.folio-outline-item');

async function lastView(page: Page): Promise<ViewStatePayload['state'] | undefined> {
  return ((await page.evaluate(() => window.__folioHost.events('view.state'))) as ViewStatePayload[]).at(-1)?.state;
}

/** Distance in px from the preview pane's top edge to the top of the heading whose source line is `line`. */
async function previewOffset(page: Page, line: number): Promise<number | undefined> {
  return page.evaluate((l) => {
    const pane = document.getElementById('folio-preview');
    const heading = pane?.querySelector(`.folio-markdown :is(h1,h2,h3,h4,h5,h6)[data-source-start="${String(l)}"]`);
    if (pane === null || heading === null || heading === undefined) return undefined;
    return heading.getBoundingClientRect().top - pane.getBoundingClientRect().top;
  }, line);
}

test.beforeEach(async ({ page }) => {
  await page.setViewportSize({ width: 1400, height: 800 });
});

test.describe('outline panel: availability and content', () => {
  test('no outline for plain text; a rail for Markdown that opens a list without fenced or front matter headings', async ({ page }) => {
    await openEditorPage(page);
    await open(page, payload('# not a heading in text\n', 'plaintext', 'a.txt'), 'raw');
    await expect(page.locator('#folio-outline-toggle')).toBeHidden();
    await expect(page.locator('#folio-outline')).toBeHidden();

    const doc = longMarkdown();
    await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload(doc.text, 'markdown', 'a.md'));
    await waitRendered(page, 2);
    await expect(page.locator('#folio-outline-toggle')).toBeVisible();
    await expect(page.locator('#folio-outline')).toBeHidden(); // closed until the user opens it
    await openOutline(page);

    await expect(items(page)).toHaveText(['Intro to Folio', 'Same', 'Setext title', 'Same', 'Deep code heading', 'The end']);
    const meta = await items(page).evaluateAll((els) => els.map((e) => [e.getAttribute('data-depth'), e.getAttribute('data-line')]));
    expect(meta).toEqual([
      ['1', String(doc.lines['intro'])],
      ['2', String(doc.lines['same1'])],
      ['2', String(doc.lines['setext'])],
      ['2', String(doc.lines['same2'])],
      ['3', String(doc.lines['deep'])],
      ['1', String(doc.lines['last'])],
    ]);
  });

  test('HTML headings are listed from the source, without commented ones', async ({ page }) => {
    await openEditorPage(page);
    await open(page, payload(HTML, 'html', 'a.html'), 'raw');
    await openOutline(page);
    await expect(items(page)).toHaveText(['Page title', 'Section', 'Late heading', 'Smallest']);
    expect(await items(page).evaluateAll((els) => els.map((e) => e.getAttribute('data-depth')))).toEqual(['1', '2', '3', '6']);
  });

  test('the open state survives a page reload', async ({ page }) => {
    await openEditorPage(page);
    await open(page, payload('# A\n', 'markdown', 'a.md'), 'raw');
    await openOutline(page);
    await page.reload();
    await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload('# A\n', 'markdown', 'a.md'));
    await expect(page.locator('#folio-outline')).toBeVisible();
    await expect(items(page)).toHaveText(['A']);
    await expect(page.locator('#folio-outline-toggle')).toBeHidden();
    await page.locator('#folio-outline-close').click();
    await expect(page.locator('#folio-outline')).toBeHidden();
    await expect(page.locator('#folio-outline-toggle')).toBeVisible();

    // Alt+Shift+O with the caret in the editor. On a Mac the key is the shell's, and the page leaves it alone.
    await page.locator('#folio-editor').click({ position: { x: 120, y: 40 } });
    if (OUTLINE === undefined) {
      await page.keyboard.press('Control+Meta+KeyO');
      await expect(page.locator('#folio-outline')).toBeHidden();
      return;
    }
    await page.keyboard.press(OUTLINE);
    await expect(page.locator('#folio-outline')).toBeVisible();
    await page.keyboard.press(OUTLINE);
    await expect(page.locator('#folio-outline')).toBeHidden();
  });

  test('closed, the panel takes no room: the preview spans the whole page', async ({ page }) => {
    await openEditorPage(page);
    await open(page, payload('# A\n', 'markdown', 'a.md'), 'rendered');
    const app = await page.locator('#app').boundingBox();
    const closed = await page.locator('#folio-preview').boundingBox();
    expect(closed?.width).toBe(app?.width);
    await openOutline(page);
    const opened = await page.locator('#folio-preview').boundingBox();
    expect(Math.round((closed?.width ?? 0) - (opened?.width ?? 0))).toBe(240);
  });
});

test.describe('outline panel: live updates', () => {
  test('typing in the editor updates the list, and a host edit does too', async ({ page }) => {
    await openEditorPage(page);
    await open(page, payload('# One\n\ntext\n', 'markdown', 'a.md'), 'raw');
    await openOutline(page);
    await expect(items(page)).toHaveText(['One']);

    await page.locator('#folio-editor').click({ position: { x: 120, y: 40 } });
    await page.keyboard.press(DOCUMENT_END);
    await page.keyboard.type('\n## Typed heading\n');
    await expect(items(page)).toHaveText(['One', 'Typed heading']);

    const version = (await (await page.evaluate(() => window.__folioHost.request('doc.getText', { docId: 'd1' }))).payload) as { version: number };
    await page.evaluate(
      (v) =>
        window.__folioHost.request('doc.applyEdits', {
          docId: 'd1',
          baseVersion: v,
          edits: [{ range: { startLine: 1, startColumn: 1, endLine: 1, endColumn: 6 }, text: '# Renamed by an agent' }],
          reason: 'reload',
          highlight: true,
          keepScroll: true,
        }),
      version.version,
    );
    await expect(items(page)).toHaveText(['Renamed by an agent', 'Typed heading']);
  });
});

test.describe('outline panel: click to navigate', () => {
  test('Raw: the caret goes to the heading and its line is at the top of the editor; duplicates go to their own line', async ({ page }) => {
    const doc = longMarkdown();
    await openEditorPage(page);
    await open(page, payload(doc.text, 'markdown', 'a.md'), 'raw');
    await openOutline(page);
    await expect(page.locator('#folio-preview')).toBeHidden();

    for (const [index, key] of [
      [5, 'last'],
      [4, 'deep'],
      [3, 'same2'],
      [2, 'setext'],
      [1, 'same1'],
      [0, 'intro'],
    ] as const) {
      await items(page).nth(index).click();
      const line = doc.lines[key] ?? -1;
      await expect.poll(async () => (await lastView(page))?.selections[0]?.active.line, { message: `caret for ${key}` }).toBe(line);
      await expect.poll(async () => (await lastView(page))?.firstVisibleLine, { message: `top line for ${key}` }).toBe(line);
      await expect(items(page).nth(index)).toHaveAttribute('aria-current', 'location');
    }
  });

  test('Raw: Enter on a focused entry navigates, arrow keys move between entries', async ({ page }) => {
    const doc = longMarkdown();
    await openEditorPage(page);
    await open(page, payload(doc.text, 'markdown', 'a.md'), 'raw');
    await openOutline(page);
    await items(page).first().focus();
    await page.keyboard.press('ArrowDown');
    await page.keyboard.press('ArrowDown');
    await expect(items(page).nth(2)).toBeFocused();
    await page.keyboard.press('Enter');
    await expect.poll(async () => (await lastView(page))?.selections[0]?.active.line).toBe(doc.lines['setext']);
  });

  test('Rendered: the preview scrolls the heading to its top edge', async ({ page }) => {
    const doc = longMarkdown();
    await openEditorPage(page);
    await open(page, payload(doc.text, 'markdown', 'a.md'), 'rendered');
    await openOutline(page);
    await expect(page.locator('#folio-editor')).toBeHidden();
    expect(await page.locator('#folio-preview').evaluate((e) => e.scrollTop)).toBe(0);

    for (const [index, key] of [
      [4, 'deep'],
      [3, 'same2'],
      [2, 'setext'],
    ] as const) {
      await items(page).nth(index).click();
      const line = doc.lines[key] ?? -1;
      await expect.poll(async () => Math.abs((await previewOffset(page, line)) ?? 1e6), { message: `preview top for ${key}` }).toBeLessThanOrEqual(3);
    }

    // The last heading cannot reach the top when the end of the document is nearer than a pane height; it is still in view.
    await items(page).nth(5).click();
    await expect
      .poll(async () => {
        const off = await previewOffset(page, doc.lines['last'] ?? -1);
        const height = await page.locator('#folio-preview').evaluate((e) => e.clientHeight);
        return off !== undefined && off >= -3 && off < height;
      })
      .toBe(true);
  });

  test('Split: the editor and the preview both show the heading', async ({ page }) => {
    const doc = longMarkdown();
    await openEditorPage(page);
    await open(page, payload(doc.text, 'markdown', 'a.md'), 'split');
    await openOutline(page);
    await expect(page.locator('#folio-editor')).toBeVisible();
    await expect(page.locator('#folio-preview')).toBeVisible();

    const line = doc.lines['same2'] ?? -1;
    await items(page).nth(3).click();
    await expect.poll(async () => (await lastView(page))?.selections[0]?.active.line).toBe(line);
    await expect.poll(async () => (await lastView(page))?.firstVisibleLine).toBe(line);
    await expect.poll(async () => Math.abs((await previewOffset(page, line)) ?? 1e6), { message: 'preview top' }).toBeLessThanOrEqual(40);

    // Scroll sync must not drag either side away afterwards.
    await page.waitForTimeout(600);
    expect((await lastView(page))?.firstVisibleLine).toBe(line);
    expect(Math.abs((await previewOffset(page, line)) ?? 1e6)).toBeLessThanOrEqual(40);
  });

  test('LaTeX sections are listed from the source, nested, and a click moves the editor to the command (folio-06s.4)', async ({ page }) => {
    const tex = [
      '\\documentclass{article}',
      '% \\section{Commented out}',
      '\\begin{document}',
      '\\section{Intro to \\emph{Folio}}',
      ...Array.from({ length: 60 }, (_, i) => `Filler ${String(i + 1)}.`),
      '\\begin{verbatim}',
      '\\section{In verbatim}',
      '\\end{verbatim}',
      '\\subsection*[Short]{Late subsection}',
      '\\end{document}',
      '',
    ].join('\n');
    const lateLine = tex.split('\n').findIndex((l) => l.startsWith('\\subsection')) + 1;
    await openEditorPage(page);
    await open(page, payload(tex, 'latex', 'a.tex'), 'raw');
    await expect(page.locator('#folio-outline-toggle')).toBeVisible();
    await openOutline(page);
    await expect(items(page)).toHaveText(['Intro to Folio', 'Late subsection']);
    expect(await items(page).evaluateAll((els) => els.map((e) => e.getAttribute('data-depth')))).toEqual(['3', '4']);
    await items(page).nth(1).click();
    await expect.poll(async () => (await lastView(page))?.selections[0]?.active.line).toBe(lateLine);
    expect(await page.evaluate(() => window.__folioHost.events('view.revealPreview'))).toEqual([]);
  });

  test('HTML: the editor goes to the heading line and the host is asked to scroll its rendered view (folio-y2u.7)', async ({ page }) => {
    await openEditorPage(page);
    await open(page, payload(HTML, 'html', 'a.html'), 'raw');
    await openOutline(page);
    const lateLine = HTML.split('\n').findIndex((l) => l.startsWith('<h3>')) + 1;
    await items(page).nth(2).click();
    await expect.poll(async () => (await lastView(page))?.selections[0]?.active.line).toBe(lateLine);
    await expect.poll(async () => (await lastView(page))?.firstVisibleLine).toBe(lateLine);
    await items(page).nth(0).click();
    await expect.poll(async () => (await lastView(page))?.selections[0]?.active.line).toBe(5);
    // The page has no HTML preview: the isolated view is the host's, so the page names the heading by its position.
    expect(await page.evaluate(() => window.__folioHost.events('view.revealPreview'))).toEqual([
      { docId: 'd1', headingIndex: 2, line: lateLine },
      { docId: 'd1', headingIndex: 0, line: 5 },
    ]);
  });

  test('Markdown entries never ask the host to scroll', async ({ page }) => {
    await openEditorPage(page);
    await open(page, payload('# A\n\n## B\n', 'markdown', 'a.md'), 'split');
    await openOutline(page);
    await items(page).nth(1).click();
    await expect.poll(async () => (await lastView(page))?.selections[0]?.active.line).toBe(3);
    expect(await page.evaluate(() => window.__folioHost.events('view.revealPreview'))).toEqual([]);
  });

  test('view.toggleOutline from the host opens and closes the panel (View > Outline, folio-y2u.7)', async ({ page }) => {
    await openEditorPage(page);
    await open(page, payload(HTML, 'html', 'a.html'), 'raw');
    await expect(page.locator('#folio-outline')).toBeHidden();
    await page.evaluate(() => window.__folioHost.emit('view.toggleOutline', { docId: 'd1' }));
    await expect(page.locator('#folio-outline')).toBeVisible();
    await expect(items(page)).toHaveCount(4);
    await page.evaluate(() => window.__folioHost.emit('view.toggleOutline', { docId: 'd1', open: true }));
    await expect(page.locator('#folio-outline')).toBeVisible();
    await page.evaluate(() => window.__folioHost.emit('view.toggleOutline', { docId: 'other' }));
    await expect(page.locator('#folio-outline')).toBeVisible();
    await page.evaluate(() => window.__folioHost.emit('view.toggleOutline', { docId: 'd1' }));
    await expect(page.locator('#folio-outline')).toBeHidden();
    await expect(page.locator('#folio-outline-toggle')).toBeVisible();
  });
});
