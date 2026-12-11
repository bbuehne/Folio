/**
 * A link fragment revealed as a heading (folio-dz3, ADR 0284), in the built editor page in Edge against the fake host of
 * harness.ts: the host sends `editor.action` `revealFragment:<fragment>` once the document is open (what `other.md#setup`
 * becomes after the host opened `other.md`), and the page moves the editor and the preview to the heading whose slug matches,
 * with the renderer's duplicate suffixes. No match leaves the document at the top.
 */
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, ViewMode, ViewStatePayload } from '../../src/bridge/protocol';
import { openEditorPage, waitRendered } from './harness';

const FILLER = Array.from({ length: 30 }, (_, i) => `Filler line ${String(i + 1)} of this section, long enough to make a paragraph of text.`).join('\n\n');

/** A tall document; returns the text and the 1-based line of each heading. */
function longMarkdown(): { text: string; lines: Record<string, number> } {
  const parts: string[] = [];
  const lines: Record<string, number> = {};
  let line = 1;
  const add = (key: string | undefined, block: string): void => {
    if (key !== undefined) lines[key] = line;
    parts.push(block);
    line += block.split('\n').length + 1;
  };

  add('top', '# Top');
  add(undefined, FILLER);
  add('setup1', '## Setup');
  add(undefined, FILLER);
  add('setup2', '## Setup');
  add(undefined, FILLER);
  add('cafe', '### Café au lait');
  add(undefined, FILLER);
  add('end', '# The end');
  add(undefined, FILLER);
  return { text: `${parts.join('\n\n')}\n`, lines };
}

function payload(content: string): DocOpenPayload {
  return { docId: 'd1', displayName: 'other.md', languageId: 'markdown', newLineEol: 'lf', content, version: 1, readOnly: false };
}

async function open(page: Page, text: string, mode: ViewMode): Promise<void> {
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload(text));
  await page.evaluate((m) => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: m }), mode);
  await waitRendered(page, 1);
}

async function reveal(page: Page, fragment: string, docId = 'd1'): Promise<void> {
  await page.evaluate(([d, f]) => window.__folioHost.emit('editor.action', { docId: d, action: `revealFragment:${f}` }), [docId, fragment] as const);
}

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

test.describe('link fragment reveal', () => {
  test('Split: the editor caret and the preview both go to the heading; a duplicate uses its -1 slug', async ({ page }) => {
    const doc = longMarkdown();
    await openEditorPage(page);
    await open(page, doc.text, 'split');

    await reveal(page, 'setup');
    await expect.poll(async () => (await lastView(page))?.selections[0]?.active.line).toBe(doc.lines['setup1']);
    await expect.poll(async () => Math.abs((await previewOffset(page, doc.lines['setup1'] ?? -1)) ?? 1e6), { message: 'preview top' }).toBeLessThanOrEqual(40);

    await reveal(page, 'setup-1');
    await expect.poll(async () => (await lastView(page))?.selections[0]?.active.line).toBe(doc.lines['setup2']);
    await expect.poll(async () => Math.abs((await previewOffset(page, doc.lines['setup2'] ?? -1)) ?? 1e6), { message: 'preview top' }).toBeLessThanOrEqual(40);
  });

  test('Rendered: the preview scrolls the heading to its top edge; a decoded non-ASCII fragment matches', async ({ page }) => {
    const doc = longMarkdown();
    await openEditorPage(page);
    await open(page, doc.text, 'rendered');
    expect(await page.locator('#folio-preview').evaluate((e) => e.scrollTop)).toBe(0);

    await reveal(page, 'café-au-lait'); // the host passes the decoded fragment of #caf%C3%A9-au-lait
    await expect.poll(async () => Math.abs((await previewOffset(page, doc.lines['cafe'] ?? -1)) ?? 1e6), { message: 'preview top' }).toBeLessThanOrEqual(3);
  });

  test('Raw: only the editor moves, the caret to the heading line', async ({ page }) => {
    const doc = longMarkdown();
    await openEditorPage(page);
    await open(page, doc.text, 'raw');
    await reveal(page, 'café-au-lait');
    await expect.poll(async () => (await lastView(page))?.selections[0]?.active.line).toBe(doc.lines['cafe']);
    await expect.poll(async () => (await lastView(page))?.firstVisibleLine).toBe(doc.lines['cafe']);
  });

  test('sent right after doc.open, before the preview has rendered, it still scrolls the preview once it has', async ({ page }) => {
    const doc = longMarkdown();
    await openEditorPage(page);
    await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload(doc.text));
    await page.evaluate(async () => {
      await window.__folioHost.emit('view.setMode', { docId: 'd1', mode: 'rendered' });
      await window.__folioHost.emit('editor.action', { docId: 'd1', action: 'revealFragment:the-end' });
    });
    await waitRendered(page, 1);
    // The last heading cannot reach the top when the end of the document is nearer than a pane height; it is in view.
    await expect
      .poll(async () => {
        const off = await previewOffset(page, doc.lines['end'] ?? -1);
        const height = await page.locator('#folio-preview').evaluate((e) => e.clientHeight);
        return off !== undefined && off >= -3 && off < height;
      })
      .toBe(true);
  });

  test('no matching heading, another document id, or an empty fragment: nothing moves', async ({ page }) => {
    const doc = longMarkdown();
    await openEditorPage(page);
    await open(page, doc.text, 'split');
    const before = await lastView(page);

    await reveal(page, 'nope');
    await reveal(page, 'setup', 'other');
    await reveal(page, '');
    // Give the page a moment to (wrongly) act, then check it did not.
    await page.waitForTimeout(500);
    const after = await lastView(page);
    expect(after?.selections[0]?.active.line ?? 1).toBe(before?.selections[0]?.active.line ?? 1);
    expect(await page.locator('#folio-preview').evaluate((e) => e.scrollTop)).toBe(0);
  });
});
