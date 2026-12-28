/**
 * Find and Replace in the built editor page (folio-6ov, ADR 0824), in Edge against the fake host of harness.ts:
 *
 * - With the host's find chords forwarded (Ctrl+F, F3, Shift+F3, Ctrl+H), the keys become `command.invoke` with the region
 *   they were pressed in, and Monaco does not also handle them.
 * - The host's answer, `editor.action` `find:` / `findNext:` / `replace:` ..., drives Monaco's find and replace widget; a
 *   replace is an ordinary undoable edit that reaches the host as `doc.changed`.
 * - In the rendered view the find bar counts and highlights matches across inline elements, tables, code and footnotes, moves
 *   with wrap-around, honours Match case and Whole word, clears every highlight on Esc, and keeps its query through a re-render.
 *
 * The host's own part (the commands, which view a key targets, the WebView2 accelerator keys) is tested in the .NET suites.
 */
import { expect, test, type Page } from '@playwright/test';
import type { DocChangedPayload, DocOpenPayload, HelloResult, TextEdit } from '../../src/bridge/protocol';
import { DEFAULT_HELLO, openEditorPage, waitRendered, type HostMessage } from './harness';

const HELLO: HelloResult = {
  ...DEFAULT_HELLO,
  forwardedShortcuts: [
    ...DEFAULT_HELLO.forwardedShortcuts,
    { chord: 'Ctrl+KeyF', commandId: 'search.find' },
    { chord: 'F3', commandId: 'search.findNext' },
    { chord: 'Shift+F3', commandId: 'search.findPrevious' },
    { chord: 'Ctrl+KeyH', commandId: 'search.replace' },
  ],
};

const TEXT_DOC: DocOpenPayload = {
  docId: 'd1',
  displayName: 'notes.txt',
  languageId: 'plaintext',
  newLineEol: 'lf',
  content: 'alpha beta\nalpha gamma\nALPHA delta\n',
  version: 1,
  readOnly: false,
};

const MARKDOWN = [
  '# Finding things',
  '',
  'Some **bold** text, a [linked needle](https://example.invalid/) and *bold*er words.',
  '',
  '| Column | Other |',
  '| --- | --- |',
  '| needle | Needle |',
  '',
  '```js',
  'const needle = 1;',
  '```',
  '',
  'A footnote reference.[^1] Needles are not needle.',
  '',
  '[^1]: The needle in a note.',
  '',
].join('\n');

const MD_DOC: DocOpenPayload = { ...TEXT_DOC, displayName: 'find.md', languageId: 'markdown', content: MARKDOWN };

async function emit(page: Page, type: string, payload: unknown): Promise<void> {
  await page.evaluate(([t, p]) => window.__folioHost.emit(t, p), [type, payload] as const);
}

async function request(page: Page, type: string, payload: unknown): Promise<HostMessage> {
  return page.evaluate(([t, p]) => window.__folioHost.request(t, p), [type, payload] as const);
}

async function action(page: Page, text: string): Promise<void> {
  await emit(page, 'editor.action', { docId: 'd1', action: text });
}

async function openText(page: Page): Promise<void> {
  await openEditorPage(page, { hello: HELLO });
  await request(page, 'doc.open', TEXT_DOC);
  await waitRendered(page, 1);
}

async function openMarkdown(page: Page, mode: 'rendered' | 'split'): Promise<void> {
  await openEditorPage(page, { hello: HELLO });
  await request(page, 'doc.open', MD_DOC);
  await waitRendered(page, 1);
  await emit(page, 'view.setMode', { docId: 'd1', mode });
  await expect(page.locator('#folio-preview .folio-markdown table')).toBeVisible();
}

/** The editor's visible text with Monaco's non-breaking spaces as spaces. */
async function viewText(page: Page): Promise<string> {
  return (await page.locator('#folio-editor .view-lines').innerText()).replaceAll(' ', ' ');
}

/** The text of every highlighted range and of the current one, read from the CSS highlight registry. */
async function highlights(page: Page): Promise<{ all: string[]; current: string[] }> {
  return page.evaluate(() => {
    const read = (name: string): string[] => {
      const h = CSS.highlights.get(name);
      return h === undefined ? [] : [...h].map((r) => (r instanceof Range ? r.toString() : ''));
    };
    return { all: read('folio-find-match'), current: read('folio-find-current') };
  });
}

const bar = (page: Page) => page.locator('#folio-find-bar');
const count = (page: Page) => bar(page).locator('.folio-find-count');
const input = (page: Page) => bar(page).getByRole('searchbox', { name: 'Find' });

test.beforeEach(async ({ page }) => {
  await page.setViewportSize({ width: 1400, height: 800 });
});

test.describe('the find chords', () => {
  test('are forwarded with the region they were pressed in, and Monaco does not open its own widget', async ({ page }) => {
    await openText(page);
    await page.locator('#folio-editor .monaco-editor .view-lines').click();
    await page.keyboard.press('ControlOrMeta+f');
    await page.keyboard.press('F3');
    await page.keyboard.press('Shift+F3');
    await page.keyboard.press('ControlOrMeta+h');
    await expect.poll(() => page.evaluate(() => window.__folioHost.events('command.invoke'))).toEqual([
      { commandId: 'search.find', args: { from: 'editor' } },
      { commandId: 'search.findNext', args: { from: 'editor' } },
      { commandId: 'search.findPrevious', args: { from: 'editor' } },
      { commandId: 'search.replace', args: { from: 'editor' } },
    ]);
    await expect(page.locator('#folio-editor .find-widget.visible')).toHaveCount(0);
  });

  test('pressed in the rendered view name the preview', async ({ page }) => {
    await openMarkdown(page, 'split');
    await page.locator('#folio-preview').focus();
    await page.keyboard.press('ControlOrMeta+f');
    await expect.poll(() => page.evaluate(() => window.__folioHost.events('command.invoke'))).toEqual([{ commandId: 'search.find', args: { from: 'preview' } }]);
  });
});

test.describe('Monaco find and replace through the bridge command', () => {
  test('find opens the widget with the query; findNext and findPrevious move through the matches', async ({ page }) => {
    await openText(page);
    await action(page, 'find:editor:alpha');
    const widget = page.locator('#folio-editor .find-widget');
    await expect(widget).toHaveClass(/visible/);
    await expect(widget.locator('.matchesCount')).toHaveText('1 of 3');
    await action(page, 'findNext:editor');
    await expect(widget.locator('.matchesCount')).toHaveText('2 of 3');
    await action(page, 'findPrevious:editor');
    await action(page, 'findPrevious:editor');
    await expect(widget.locator('.matchesCount')).toHaveText('3 of 3'); // wrapped
  });

  test('replace reveals the replace input; Replace All is one undoable edit sent as doc.changed', async ({ page }) => {
    await openText(page);
    await action(page, 'replace:editor:alpha');
    const widget = page.locator('#folio-editor .find-widget');
    await expect(widget).toHaveClass(/replaceToggled/);
    await widget.getByRole('textbox', { name: 'Replace' }).fill('omega');
    await widget.getByRole('button', { name: /Replace All/u }).click();
    await expect.poll(async () => ((await page.evaluate(() => window.__folioHost.events('doc.changed'))) as DocChangedPayload[]).length).toBeGreaterThan(0);
    await expect.poll(() => viewText(page)).toContain('omega beta');
    expect(await viewText(page)).toContain('omega delta'); // case-insensitive by default, as Monaco's own

    await page.locator('#folio-editor .monaco-editor .view-lines').click();
    await page.keyboard.press('ControlOrMeta+z');
    await expect.poll(() => viewText(page)).toContain('alpha beta');
    expect(await viewText(page)).toContain('ALPHA delta');
  });

  test('an empty pane in Raw view is the editor', async ({ page }) => {
    await openText(page);
    await action(page, 'find::beta');
    await expect(page.locator('#folio-editor .find-widget .matchesCount')).toHaveText('1 of 1');
  });
});

test.describe('the find bar of the rendered view', () => {
  test('is a search landmark that counts matches across inline elements, a table, code and a footnote', async ({ page }) => {
    await openMarkdown(page, 'rendered');
    await action(page, 'find:preview');
    await expect(bar(page)).toBeVisible();
    await expect(page.getByRole('search', { name: 'Find in rendered view' })).toBeVisible();
    await expect(input(page)).toBeFocused();
    await expect(count(page)).toHaveAttribute('role', 'status');

    await page.keyboard.type('needle');
    // linked needle, two table cells, the code block, "not needle." and the footnote ("Needles" is a match too).
    // Polled: the bar searches while one types, and on a slow machine "ne", which is there seven times too, was still shown.
    await expect.poll(async () => (await highlights(page)).all).toEqual(['needle', 'needle', 'Needle', 'needle', 'Needle', 'needle', 'needle']);
    await expect(count(page)).toHaveText('1 of 7');

    await input(page).fill('bold text');
    await expect(count(page)).toHaveText('1 of 1');
    expect((await highlights(page)).current).toEqual(['bold text']); // "**bold** text": across the <strong>
  });

  test('Enter and Shift+Enter move with wrap-around; Match case and Whole word narrow the matches', async ({ page }) => {
    await openMarkdown(page, 'rendered');
    await action(page, 'find:preview:needle');
    await expect(count(page)).toHaveText('1 of 7');
    await page.keyboard.press('Shift+Enter');
    await expect(count(page)).toHaveText('7 of 7');
    await page.keyboard.press('Enter');
    await expect(count(page)).toHaveText('1 of 7');
    await page.keyboard.press('Enter');
    await expect(count(page)).toHaveText('2 of 7');

    await bar(page).getByRole('button', { name: 'Whole word' }).click();
    await expect(bar(page).getByRole('button', { name: 'Whole word' })).toHaveAttribute('aria-pressed', 'true');
    await expect(count(page)).toHaveText(/of 6$/u); // not "Needles"
    await bar(page).getByRole('button', { name: 'Match case' }).click();
    await expect(bar(page).getByRole('button', { name: 'Match case' })).toHaveAttribute('aria-pressed', 'true');
    await expect(count(page)).toHaveText(/of 5$/u); // not the table's "Needle" either
    expect((await highlights(page)).all).toEqual(['needle', 'needle', 'needle', 'needle', 'needle']);

    await input(page).fill('no such text');
    await expect(count(page)).toHaveText('No results');
  });

  test('findNext and findPrevious from the host move the bar; Esc closes it and clears every highlight', async ({ page }) => {
    await openMarkdown(page, 'split');
    await action(page, 'find:preview:needle');
    await expect(count(page)).toHaveText('1 of 7');
    await action(page, 'findNext:preview');
    await expect(count(page)).toHaveText('2 of 7');
    await action(page, 'findPrevious:preview');
    await expect(count(page)).toHaveText('1 of 7');

    await input(page).focus();
    await page.keyboard.press('Escape');
    await expect(bar(page)).toBeHidden();
    expect(await highlights(page)).toEqual({ all: [], current: [] });
    await expect(page.locator('#folio-preview')).toBeFocused();
    // The rendered document never got an element of the find bar's.
    expect(await page.locator('#folio-preview .folio-markdown mark, #folio-preview .folio-markdown [class*="find"]').count()).toBe(0);

    // F3 with the bar closed reopens it with the same query.
    await action(page, 'findNext:preview');
    await expect(bar(page)).toBeVisible();
    await expect(input(page)).toHaveValue('needle');
    await expect(count(page)).toHaveText(/of 7$/u);
  });

  test('keeps the query and recounts when the document is re-rendered', async ({ page }) => {
    await openMarkdown(page, 'rendered');
    await action(page, 'find:preview:needle');
    await expect(count(page)).toHaveText('1 of 7');

    // An agent rewrote the file: the host reloads the buffer, the preview re-renders.
    const version = ((await request(page, 'doc.getText', { docId: 'd1' })).payload as { version: number }).version;
    const edit: TextEdit = { range: { startLine: 1, startColumn: 1, endLine: 1, endColumn: 17 }, text: '# Finding needle and needle' };
    const reply = await request(page, 'doc.applyEdits', { docId: 'd1', baseVersion: version, edits: [edit], reason: 'reload', highlight: true, keepScroll: true });
    expect(reply.error).toBeUndefined();

    await expect(page.locator('#folio-preview h1')).toHaveText('Finding needle and needle');
    await expect(count(page)).toHaveText(/of 9$/u);
    await expect(input(page)).toHaveValue('needle');
    expect((await highlights(page)).all).toHaveLength(9);
  });

  test('replace from the rendered view goes to Monaco with the bar query', async ({ page }) => {
    await openMarkdown(page, 'split');
    await action(page, 'find:preview:needle');
    await expect(count(page)).toHaveText('1 of 7');
    await action(page, 'replace:editor');
    const widget = page.locator('#folio-editor .find-widget');
    await expect(widget).toHaveClass(/replaceToggled/);
    await expect(widget.getByRole('textbox', { name: 'Find' })).toHaveValue('needle');
  });
});
