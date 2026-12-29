/**
 * Issue ids in the rendered view (folio-7f1.1, ADR 0880): the built page with a fake host. The dotted lines are painted ranges, so the
 * article's HTML is the same with and without them. The rules for what an id is are in tests/unit/render/issueMarks.test.ts.
 */
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, ExportHtmlResult, IssueInfo } from '../../src/bridge/protocol';
import { openEditorPage, waitRendered } from './harness';
import { nextControl } from './keys';

const TEXT = [
  '# Work on folio-a1',
  '',
  'First [folio-b2](https://example.com/) and folio-b2.9, then folio-a1.',
  '',
  '```js',
  'const a = 1; // see folio-c3.1',
  '```',
  '',
  ...Array.from({ length: 60 }, (_, i) => `Filler ${String(i)}.\n`),
  'The end: folio-c3.1',
  '',
].join('\n');

const ISSUES: IssueInfo[] = [
  { id: 'folio-a1', title: 'The <b>first</b> & only', state: 'inProgress' },
  { id: 'folio-b2', title: 'Second', state: 'closed' },
  { id: 'folio-c3.1', title: '', state: 'other' },
];

const emit = (page: Page, type: string, payload: unknown): Promise<void> => page.evaluate(([t, p]) => { void window.__folioHost.emit(t, p); }, [type, payload] as const);
const send = (page: Page, issues = ISSUES, docId = 'd1'): Promise<void> => emit(page, 'issues.marks', { docId, issues, source: 'From .beads/issues.jsonl, as of today' });
const marked = (page: Page): Promise<string[]> => page.evaluate(() => [...(CSS.highlights.get('folio-issue') ?? [])].map((r) => (r as Range).toString()));
const articleHtml = (page: Page): Promise<string> => page.locator('#folio-preview .folio-markdown').evaluate((el) => el.innerHTML);
const card = (page: Page) => page.locator('.folio-issue-card');

async function open(page: Page, content = TEXT): Promise<void> {
  await openEditorPage(page);
  const payload: DocOpenPayload = { docId: 'd1', displayName: 'notes.md', languageId: 'markdown', newLineEol: 'lf', content, version: 1, readOnly: false };
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload);
  await emit(page, 'view.setMode', { docId: 'd1', mode: 'rendered' });
  await waitRendered(page, 1);
}

/** The middle of the `n`th mark, on the screen. */
const middle = (page: Page, n: number): Promise<{ x: number; y: number }> =>
  page.evaluate((i) => {
    const r = ([...(CSS.highlights.get('folio-issue') ?? [])][i] as Range).getBoundingClientRect();
    return { x: r.left + r.width / 2, y: r.top + r.height / 2 };
  }, n);

test('marks the ids and leaves the document as it is', async ({ page }) => {
  await open(page);
  const before = await articleHtml(page);
  await send(page);
  await expect.poll(() => marked(page)).toEqual(['folio-a1', 'folio-b2', 'folio-a1', 'folio-c3.1', 'folio-c3.1']);
  expect(await articleHtml(page)).toBe(before);
  const exported = await page.evaluate(() => window.__folioHost.request('export.html', { docId: 'd1', theme: 'light' }));
  const { html } = exported.payload as ExportHtmlResult;
  expect(html).toContain('folio-a1');
  expect(html).not.toContain('folio-issue');
  await send(page, []);
  expect(await marked(page)).toEqual([]);
});

test('ignores the issues of another document and forgets them with the document', async ({ page }) => {
  await open(page);
  await send(page, ISSUES, 'other');
  await page.waitForTimeout(100);
  expect(await marked(page)).toEqual([]);
  await send(page);
  await expect.poll(async () => (await marked(page)).length).toBe(5);
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), { docId: 'd2', displayName: 'b.md', languageId: 'markdown', newLineEol: 'lf', content: 'folio-a1\n', version: 1, readOnly: false });
  await waitRendered(page, 2);
  expect(await marked(page)).toEqual([]);
});

for (const zoom of [1, 1.5]) {
  test(`pointing at an id shows its issue as plain text (zoom ${String(zoom)})`, async ({ page }) => {
    await open(page);
    await page.evaluate((z) => { document.documentElement.style.setProperty('--folio-content-zoom', String(z)); }, zoom);
    await send(page);
    await expect.poll(async () => (await marked(page)).length).toBe(5);
    const at = await middle(page, 0);
    await page.mouse.move(at.x, at.y);
    await expect(card(page)).toBeVisible();
    await expect(card(page).locator('.folio-issue-id')).toHaveText('folio-a1 · In progress');
    await expect(card(page).locator('.folio-issue-title')).toHaveText('The <b>first</b> & only');
    await expect(card(page).locator('.folio-issue-source')).toHaveText('From .beads/issues.jsonl, as of today');
    await expect(card(page).locator('b')).toHaveCount(0);
    // The pointer may go to the card; Escape closes it.
    const box = await card(page).boundingBox();
    if (box === null) throw new Error('no card');
    await page.mouse.move(box.x + 20, box.y + 10, { steps: 4 });
    await page.waitForTimeout(500);
    await expect(card(page)).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(card(page)).toBeHidden();
    // Beside the text, on its line: nothing.
    const line = await middle(page, 2);
    await page.mouse.move(line.x + 200, line.y);
    await page.waitForTimeout(500);
    await expect(card(page)).toBeHidden();
  });
}

test('the card goes when the pointer leaves', async ({ page }) => {
  await open(page);
  await send(page);
  await expect.poll(async () => (await marked(page)).length).toBe(5);
  const at = await middle(page, 1);
  await page.mouse.move(at.x, at.y);
  await expect(card(page)).toContainText('Second');
  await page.mouse.move(at.x, at.y + 300);
  await expect(card(page)).toBeHidden();
});

test('the keyboard goes from id to id', async ({ page, browserName }) => {
  await open(page);
  await send(page);
  await expect.poll(async () => (await marked(page)).length).toBe(5);
  const list = page.getByRole('listbox', { name: 'Issues in this document' });
  const active = (): Promise<string | null> => list.evaluate((el) => document.getElementById(el.getAttribute('aria-activedescendant') ?? '')?.getAttribute('aria-label') ?? null);
  await page.locator('#folio-preview').focus();
  await page.keyboard.press('Tab');
  await expect(list).toBeFocused();
  expect(await page.locator('#folio-preview').evaluate((el) => el.scrollTop)).toBe(0);
  expect(await active()).toBe('folio-a1, In progress: The <b>first</b> & only');
  await expect(card(page)).toBeVisible();
  await expect(page.locator('.folio-issue-ring')).toBeVisible();
  await page.keyboard.press('ArrowDown');
  expect(await active()).toBe('folio-b2, Closed: Second');
  await page.keyboard.press('End');
  expect(await active()).toBe('folio-c3.1');
  await expect(list.getByRole('option')).toHaveAttribute('aria-posinset', '5');
  const ring = await page.locator('.folio-issue-ring').boundingBox();
  const at = await middle(page, 4);
  expect(ring).not.toBeNull();
  if (ring !== null) {
    expect(at.x).toBeGreaterThan(ring.x);
    expect(at.x).toBeLessThan(ring.x + ring.width);
    expect(at.y).toBeGreaterThan(ring.y);
    expect(at.y).toBeLessThan(ring.y + ring.height);
  }

  await expect(card(page)).toBeInViewport({ ratio: 1 });
  await page.keyboard.press('Escape');
  await expect(card(page)).toBeHidden();
  await expect(list).toBeFocused();
  await page.keyboard.press('Home');
  await expect(card(page)).toBeVisible();
  await page.keyboard.press(nextControl(browserName)); // on to the document's own link
  await expect(page.locator('#folio-preview a[href="https://example.com/"]')).toBeFocused();
  await expect(card(page)).toBeHidden();
  await expect(page.locator('.folio-issue-ring')).toBeHidden();
});

test('follows a rewrite of the file, and the keyboard stays at its id', async ({ page }) => {
  await open(page);
  await send(page);
  await expect.poll(async () => (await marked(page)).length).toBe(5);
  await page.getByRole('listbox').focus();
  await page.keyboard.press('ArrowDown');
  await page.evaluate((p) => window.__folioHost.request('doc.applyEdits', p), {
    docId: 'd1', baseVersion: 1, reason: 'reload', highlight: false, keepScroll: true, edits: [{ range: { startLine: 1, startColumn: 1, endLine: 1, endColumn: 1 }, text: 'New folio-c3.1\n\n' }],
  });
  await expect.poll(() => marked(page)).toEqual(['folio-c3.1', 'folio-a1', 'folio-b2', 'folio-a1', 'folio-c3.1', 'folio-c3.1']);
  const list = page.getByRole('listbox');
  await expect(list).toBeFocused();
  await expect(list.getByRole('option')).toHaveAttribute('aria-label', 'folio-b2, Closed: Second');
  await expect(list.getByRole('option')).toHaveAttribute('aria-posinset', '3');
});

test('Select All and find see the document alone', async ({ page }) => {
  await open(page);
  await send(page);
  await expect.poll(async () => (await marked(page)).length).toBe(5);
  await page.getByRole('listbox').focus();
  await expect(card(page)).toBeVisible();
  const selected = await page.evaluate(() => {
    getSelection()?.selectAllChildren(document.querySelector('#folio-preview') as Element);
    return getSelection()?.toString() ?? '';
  });
  expect(selected).toContain('Work on folio-a1');
  expect(selected).not.toContain('issues.jsonl');
});
