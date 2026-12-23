/**
 * The read-only version views end to end (folio-d64.1.3, ADR 0833): the built bundle under the app origin, a fake host behind
 * `chrome.webview`, Monaco's real diff editor and the preview's real renderer. Two versions left and right, or one version
 * rendered or as text; nothing in them can be edited and closing gives back the layout and focus exactly.
 */
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, HistoryStatePayload, ThemeInfo, ViewMode } from '../../src/bridge/protocol';
import { openEditorPage, waitRendered, type HostMessage } from './harness';
import { REDO } from './keys';

const NEWER = ['one', 'TWO', 'three', 'four', 'FIVE', 'six', 'seven', 'eight', 'nine', 'ten', 'eleven', 'twelve', 'thirteen', 'fourteen', 'fifteen', 'EXTRA', 'sixteen', ''].join('\n');
const OLDER = ['one', 'two', 'three', 'four', 'five', 'six', 'seven', 'eight', 'nine', 'ten', 'eleven', 'twelve', 'thirteen', 'fourteen', 'fifteen', 'sixteen', ''].join('\n');
const LIVE = '# Live document\n\nThe buffer the user is editing.\n';

function docOpen(overrides: Partial<DocOpenPayload> = {}): DocOpenPayload {
  return { docId: 'd1', displayName: 'notes.md', languageId: 'markdown', newLineEol: 'lf', content: LIVE, version: 1, readOnly: false, ...overrides };
}

const version = (text: string, label: string, languageId = 'markdown'): { text: string; label: string; languageId: string } => ({ text, label, languageId });

async function request(page: Page, type: string, payload: unknown): Promise<HostMessage> {
  return page.evaluate(([t, p]) => window.__folioHost.request(t, p), [type, payload] as const);
}

async function emit(page: Page, type: string, payload: unknown): Promise<void> {
  await page.evaluate(([t, p]) => window.__folioHost.emit(t, p), [type, payload] as const);
}

async function open(page: Page, payload: DocOpenPayload, seq: number): Promise<void> {
  await request(page, 'doc.open', payload);
  await waitRendered(page, seq);
}

async function openDiff(page: Page, changes: number, overrides: Record<string, unknown> = {}): Promise<HostMessage> {
  const reply = await request(page, 'history.openDiff', {
    docId: 'd1',
    left: version(OLDER, '14:02 · agent'),
    right: version(NEWER, '14:09 · you'),
    ...overrides,
  });
  await expect(page.locator('#folio-history')).toHaveAttribute('data-folio-history-changes', String(changes));
  return reply;
}

async function liveText(page: Page): Promise<string> {
  const reply = await request(page, 'doc.getText', { docId: 'd1' });
  return (reply.payload as { content: string }).content;
}

async function states(page: Page): Promise<HistoryStatePayload[]> {
  return (await page.evaluate(() => window.__folioHost.events('history.state'))) as HistoryStatePayload[];
}

async function sent(page: Page, type: string): Promise<unknown[]> {
  return page.evaluate((t) => window.__folioHost.events(t), type);
}

/** Gives the Raw editor the keyboard (Monaco 0.58 takes keys in an edit-context element or, read-only, a textarea). */
async function focusEditor(page: Page): Promise<void> {
  await page.locator('#folio-editor .monaco-editor').locator('.native-edit-context, textarea').first().focus();
}

const status = (page: Page): ReturnType<Page['locator']> => page.locator('.folio-history-status');
const waitRender = async (page: Page): Promise<void> => {
  await expect(page.locator('.folio-history-rendered')).toHaveAttribute('data-folio-history-render', 'complete');
};

test.describe('history diff view', () => {
  test('shows two versions side by side, names them, reports its state and leaves the live document alone', async ({ page }) => {
    const env = await openEditorPage(page);
    await open(page, docOpen(), 1);
    const reply = await openDiff(page, 3);
    expect(reply.payload).toEqual({ kind: 'diff' });
    await expect(page.locator('#app')).toHaveAttribute('data-folio-history', 'open');
    await expect(page.locator('#folio-history')).toBeVisible();
    await expect(page.locator('#folio-editor')).toBeHidden();
    await expect(page.locator('.folio-history-sides')).toContainText('14:02 · agent');
    await expect(page.locator('.folio-history-sides')).toContainText('14:09 · you');
    await expect(status(page)).toHaveText('Change 1 of 3');
    await expect(page.locator('#folio-history .original-in-monaco-diff-editor .view-lines')).toContainText('five');
    await expect(page.locator('#folio-history .modified-in-monaco-diff-editor .view-lines')).toContainText('FIVE');
    // The live model is untouched, nothing was edited, and the host was told once what is open.
    expect(await liveText(page)).toBe(LIVE);
    expect(await sent(page, 'doc.changed')).toEqual([]);
    await expect.poll(async () => await states(page)).toEqual([{ docId: 'd1', open: true, kind: 'diff', changeCount: 3, currentChange: 1 }]);
    expect(env.blocked).toEqual([]);
    expect(env.errors).toEqual([]);
  });

  test('has no accept or revert action at all', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    await openDiff(page, 3);
    const actions = await page.locator('.folio-history-button').evaluateAll((els) => els.map((e) => (e as HTMLElement).dataset['folioHistoryAction']));
    expect(actions).toEqual(['previous', 'next', 'close']);
    await expect(page.locator('#folio-history').getByRole('button', { name: /accept|revert|restore/i })).toHaveCount(0);
    for (const chord of ['Alt+Enter', 'Alt+Shift+Enter']) {
      await page.keyboard.press(chord);
      expect(await liveText(page)).toBe(LIVE);
    }

    await expect(page.locator('#folio-history')).toHaveAttribute('data-folio-history-changes', '3');
  });

  test('both sides are read-only: typing, pasting and undo change neither side nor the live document', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    await openDiff(page, 3);
    const original = page.locator('#folio-history .original-in-monaco-diff-editor .view-lines');
    const modified = page.locator('#folio-history .modified-in-monaco-diff-editor .view-lines');
    // The unchanged middle is folded a moment after the changes are known; the text is only settled after that.
    for (const side of [original, modified]) {
      await expect(side).toContainText('eight');
      await expect(side).not.toContainText('nine');
    }

    const before = { original: await original.innerText(), modified: await modified.innerText() };
    for (const side of [original, modified]) {
      await side.click();
      await page.keyboard.type('XYZ');
      await page.keyboard.press('ControlOrMeta+a');
      await page.keyboard.press('Delete');
      await page.keyboard.press('Backspace');
      await page.keyboard.press('Enter');
      await page.keyboard.press('ControlOrMeta+x');
      await page.keyboard.press('ControlOrMeta+z');
      await page.keyboard.press(REDO);
    }

    expect({ original: await original.innerText(), modified: await modified.innerText() }).toEqual(before);
    await expect(page.locator('#folio-history .view-lines').first()).not.toContainText('XYZ');
    await expect(page.locator('#folio-history .view-lines').last()).not.toContainText('XYZ');
    expect(await liveText(page)).toBe(LIVE);
    expect(await sent(page, 'doc.changed')).toEqual([]);
    // Monaco itself reports both text boxes read-only.
    const readOnly = await page.locator('#folio-history textarea').evaluateAll((els) => els.map((e) => (e as HTMLTextAreaElement).readOnly));
    expect(readOnly).toEqual([true, true]);
    // Nothing was accepted, so all the changes are still there.
    await expect(page.locator('#folio-history')).toHaveAttribute('data-folio-history-changes', '3');
  });

  test('F8 and Shift+F8 move between changes and wrap; the status is a polite live region', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    await openDiff(page, 3);
    await expect(status(page)).toHaveAttribute('role', 'status');
    await expect(status(page)).toHaveAttribute('aria-live', 'polite');
    await page.keyboard.press('F8');
    await expect(status(page)).toHaveText('Change 2 of 3');
    await page.keyboard.press('F8');
    await expect(status(page)).toHaveText('Change 3 of 3');
    await page.keyboard.press('F8');
    await expect(status(page)).toHaveText('Change 1 of 3');
    await page.keyboard.press('Shift+F8');
    await expect(status(page)).toHaveText('Change 3 of 3');
    await page.locator('.folio-history-button[data-folio-history-action="previous"]').click();
    await expect(status(page)).toHaveText('Change 2 of 3');
    await expect.poll(async () => (await states(page)).at(-1)).toEqual({ docId: 'd1', open: true, kind: 'diff', changeCount: 3, currentChange: 2 });
    expect(await liveText(page)).toBe(LIVE);
  });

  test('says there are no differences, and when versions differ only in line endings or encoding', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    await openDiff(page, 0, { left: version('a\nb\n', 'v1'), right: version('a\nb\n', 'v2') });
    await expect(status(page)).toHaveText('No differences');
    await expect(page.locator('.folio-history-button[data-folio-history-action="next"]')).toBeDisabled();
    await openDiff(page, 0, { left: version('a\r\nb\r\n', 'v1'), right: version('a\nb\n', 'v2'), differsOnlyInEncoding: true });
    await expect(status(page)).toHaveText('Differs only in line endings or encoding');
  });

  test('opening again replaces the versions shown', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    await openDiff(page, 3);
    await openDiff(page, 1, { left: version('a\nb\nc\nd\ne\nf\ng\nh\n', 'v1'), right: version('a\nb\nC\nd\ne\nf\ng\nh\n', 'v2') });
    await expect(page.locator('.folio-history-sides')).toContainText('v2');
    await expect(status(page)).toHaveText('Change 1 of 1');
    expect(await sent(page, 'doc.changed')).toEqual([]);
  });

  for (const mode of ['raw', 'rendered', 'split'] as ViewMode[]) {
    test(`Escape closes it in ${mode} mode and gives back the same layout and focus`, async ({ page }) => {
      await openEditorPage(page);
      await open(page, docOpen(), 1);
      await emit(page, 'view.setMode', { docId: 'd1', mode });
      await expect(page.locator('#app')).toHaveAttribute('data-folio-view-mode', mode);
      if (mode === 'rendered') await page.locator('#folio-preview').focus();
      else await focusEditor(page);
      // Tag whatever has the focus so the same element can be recognised afterwards.
      await page.evaluate(() => {
        document.activeElement?.setAttribute('data-test-focus', 'before');
      });
      const snapshot = async (): Promise<unknown> =>
        page.evaluate(() => {
          const hidden = (id: string): boolean => (document.getElementById(id) as HTMLElement).hidden === true;
          const box = (id: string): number[] => {
            const r = document.getElementById(id)?.getBoundingClientRect();
            return r === undefined ? [] : [Math.round(r.x), Math.round(r.width)];
          };
          return {
            mode: document.getElementById('app')?.dataset['folioViewMode'],
            attrs: Object.keys(document.getElementById('app')?.dataset ?? {}).sort(),
            hidden: ['folio-editor', 'folio-splitter', 'folio-preview', 'folio-diff', 'folio-history'].map(hidden),
            boxes: ['folio-editor', 'folio-splitter', 'folio-preview'].map(box),
            focus: document.activeElement?.getAttribute('data-test-focus'),
          };
        });
      const before = await snapshot();
      await openDiff(page, 3);
      await expect(page.locator('#folio-editor')).toBeHidden();
      await expect(page.locator('#folio-preview')).toBeHidden();
      await expect(page.locator('#folio-splitter')).toBeHidden();
      // The keyboard is inside the view now (the newer side), and Escape closes it.
      await expect(page.locator('#folio-history .modified-in-monaco-diff-editor :focus')).toHaveCount(1);
      await page.keyboard.press('Escape');
      await expect(page.locator('#folio-history')).toBeHidden();
      await expect.poll(snapshot).toEqual(before);
      expect((await states(page)).at(-1)).toEqual({ docId: 'd1', open: false, closeReason: 'user' });
      expect(await liveText(page)).toBe(LIVE);
    });
  }

  test('over an open disk diff it leaves that diff exactly as it was', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen({ content: NEWER }), 1);
    await request(page, 'diff.open', { docId: 'd1', diskText: OLDER });
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', '3');
    await page.keyboard.press('F8');
    await expect(page.locator('.folio-diff-status')).toHaveText('Change 2 of 3');
    await openDiff(page, 3);
    await expect(page.locator('#folio-diff')).toBeHidden();
    await page.locator('.folio-history-button[data-folio-history-action="close"]').click();
    await expect(page.locator('#folio-history')).toBeHidden();
    await expect(page.locator('#folio-diff')).toBeVisible();
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', '3');
    await expect(page.locator('.folio-diff-status')).toHaveText('Change 2 of 3');
    await expect(page.locator('#folio-diff .modified-in-monaco-diff-editor :focus')).toHaveCount(1);
    expect(await liveText(page)).toBe(NEWER);
    expect(await sent(page, 'doc.changed')).toEqual([]);
  });

  test('history.close from the host and a new doc.open close it and say why', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    await openDiff(page, 3);
    await emit(page, 'history.close', { docId: 'd1' });
    await expect(page.locator('#folio-history')).toBeHidden();
    await openDiff(page, 3);
    await open(page, docOpen({ docId: 'd2', content: 'fresh\n', displayName: 'other.md' }), 2);
    await expect(page.locator('#folio-history')).toBeHidden();
    await expect(page.locator('#folio-editor .view-lines')).toContainText('fresh');
    expect((await states(page)).filter((s) => !s.open).map((s) => s.closeReason)).toEqual(['host', 'documentReplaced']);
  });

  test('refuses a document that is not open', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    const refused = await request(page, 'history.openDiff', { docId: 'nope', left: version('a', 'x'), right: version('b', 'y') });
    expect(refused.error?.code).toBe('not_found');
    const refusedOne = await request(page, 'history.openVersion', { docId: 'nope', version: version('a', 'x') });
    expect(refusedOne.error?.code).toBe('not_found');
    await expect(page.locator('#folio-history')).toBeHidden();
  });

  test('themes: light, dark and high contrast style the bar and both Monaco sides', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    await openDiff(page, 3);
    const bar = page.locator('.folio-history-bar');
    const theme = async (mode: ThemeInfo['mode']): Promise<void> => {
      await emit(page, 'theme.changed', { mode, accent: '#0078d4', reducedMotion: true });
      await expect(page.locator('html')).toHaveAttribute('data-folio-theme', mode);
    };

    await expect(bar).toHaveCSS('background-color', 'rgb(243, 243, 243)');
    await expect(page.locator('#folio-history .modified-in-monaco-diff-editor').first()).toHaveClass(/(^|\s)vs(\s|$)/);
    await theme('dark');
    await expect(bar).toHaveCSS('background-color', 'rgb(37, 37, 38)');
    await expect(page.locator('#folio-history .modified-in-monaco-diff-editor').first()).toHaveClass(/vs-dark/);
    await expect(page.locator('#folio-history .original-in-monaco-diff-editor').first()).toHaveClass(/vs-dark/);
    await theme('highContrast');
    await expect(bar).toHaveCSS('background-color', 'rgb(0, 0, 0)');
    await expect(page.locator('#folio-history .modified-in-monaco-diff-editor').first()).toHaveClass(/hc-black/);
  });

  test('a large version arrives through chunked transfer and is compared', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    const lineCount = 60_000;
    const older = Array.from({ length: lineCount }, (_, i) => `line ${String(i + 1)} of the generated version`);
    const newer = [...older];
    newer[100] = 'edited near the top';
    newer[40_000] = 'edited further down';
    const olderText = `${older.join('\n')}\n`;
    const newerText = `${newer.join('\n')}\n`;
    expect(Buffer.byteLength(JSON.stringify({ olderText, newerText }), 'utf8')).toBeGreaterThan(1_048_576);
    await request(page, 'history.openDiff', { docId: 'd1', left: version(olderText, 'old', 'plaintext'), right: version(newerText, 'new', 'plaintext') });
    await expect(page.locator('#folio-history')).toHaveAttribute('data-folio-history-changes', '2', { timeout: 30_000 });
    await expect(status(page)).toHaveText('Change 1 of 2');
  });
});

test.describe('history version view', () => {
  const MARKDOWN = '# Version heading\n\nSome *emphasis* and a [local link](#target).\n\n- [x] done task\n- [ ] open task\n\n```js\nconst answer = 42;\n```\n\n## Target\n';

  test('renders a Markdown version read-only with a banner naming it, and Escape closes it', async ({ page }) => {
    const env = await openEditorPage(page);
    await open(page, docOpen(), 1);
    await emit(page, 'view.setMode', { docId: 'd1', mode: 'split' });
    await expect(page.locator('#folio-preview article.folio-markdown h1')).toHaveText('Live document');
    await waitRendered(page, 1);
    await focusEditor(page);
    await page.evaluate(() => {
      document.activeElement?.setAttribute('data-test-focus', 'before');
    });
    const renderedBefore = (await sent(page, 'render.completed')).length;
    // The version's preview is made on the first rendered version: until then the page has exactly one preview's bar and notice.
    await expect(page.locator('.folio-remote-bar')).toHaveCount(1);
    await expect(page.locator('.folio-history-rendered')).toBeHidden();
    const reply = await request(page, 'history.openVersion', { docId: 'd1', version: version(MARKDOWN, '14:02 · agent') });
    expect(reply.payload).toEqual({ kind: 'rendered' });
    await waitRender(page);
    const rendered = page.locator('.folio-history-rendered');
    await expect(rendered.locator('h1')).toHaveText('Version heading');
    await expect(rendered.locator('em')).toHaveText('emphasis');
    // The banner names the version and offers Close; the page's own preview and editor are hidden, not changed.
    await expect(page.locator('.folio-history-title')).toHaveText('Viewing version');
    await expect(page.locator('.folio-history-sides')).toHaveText('14:02 · agent');
    await expect(status(page)).toHaveText('Read-only rendered version');
    await expect(page.locator('.folio-history-button[data-folio-history-action="close"]')).toBeVisible();
    await expect(page.locator('.folio-history-button[data-folio-history-action="next"]')).toBeHidden();
    await expect(page.locator('#folio-preview')).toBeHidden();
    await expect(page.locator('#folio-editor')).toBeHidden();
    // Read-only: the task checkboxes cannot become an edit of anything.
    const boxes = rendered.locator('input[type="checkbox"][data-task-marker]');
    await expect(boxes).toHaveCount(2);
    for (const box of await boxes.all()) await expect(box).toBeDisabled();
    await boxes.first().click({ force: true });
    expect(await liveText(page)).toBe(LIVE);
    // A link never navigates the page or reaches the host.
    await rendered.getByRole('link', { name: 'local link' }).click();
    expect(page.url()).toContain('/editor.html');
    expect(await sent(page, 'link.open')).toEqual([]);
    // The live document is unchanged, and the version's render was not reported as a render of it.
    expect(await sent(page, 'doc.changed')).toEqual([]);
    expect((await sent(page, 'render.completed')).length).toBe(renderedBefore);
    expect((await states(page)).at(-1)).toEqual({ docId: 'd1', open: true, kind: 'rendered' });
    await page.keyboard.press('Escape');
    await expect(page.locator('#folio-history')).toBeHidden();
    await expect(page.locator('#folio-editor')).toBeVisible();
    await expect(page.locator('#folio-preview')).toBeVisible();
    await expect(page.locator('#folio-editor :focus')).toHaveCount(1);
    expect(await page.evaluate(() => document.activeElement?.getAttribute('data-test-focus'))).toBe('before');
    expect((await states(page)).at(-1)).toEqual({ docId: 'd1', open: false, closeReason: 'user' });
    expect(env.blocked).toEqual([]);
    expect(env.errors).toEqual([]);
  });

  test('renders what the preview renders, for a hostile version', async ({ page }) => {
    const env = await openEditorPage(page);
    const hostile = [
      '# Hostile',
      '',
      '<script>window.__pwned = 1</script>',
      '<img src="x" onerror="window.__pwned = 2">',
      '<iframe src="https://evil.example/"></iframe>',
      '<a href="javascript:window.__pwned = 3">js link</a>',
      '<svg onload="window.__pwned = 4"><circle r="5"/></svg>',
      '<style>body { display: none }</style>',
      '<div style="position:fixed;top:0;left:0;width:100vw;height:100vh;background:url(https://evil.example/x.png)">covers the page</div>',
      '<img src="https://evil.example/pixel.png">',
      '[data link](data:text/html;base64,PHNjcmlwdD5hbGVydCgxKTwvc2NyaXB0Pg==)',
      '',
      '<form action="https://evil.example/"><input name="q"><button>go</button></form>',
      '',
    ].join('\n');
    // The preview's own rendering of the same text, as a document in Rendered mode.
    await open(page, docOpen({ content: hostile }), 1);
    await emit(page, 'view.setMode', { docId: 'd1', mode: 'rendered' });
    await expect(page.locator('#folio-preview article.folio-markdown h1')).toHaveText('Hostile');
    await waitRendered(page, 1);
    const fromPreview = await page.locator('#folio-preview article.folio-markdown').innerHTML();
    await request(page, 'history.openVersion', { docId: 'd1', version: version(hostile, 'hostile') });
    await waitRender(page);
    await expect(page.locator('.folio-history-rendered h1')).toHaveText('Hostile');
    const fromHistory = await page.locator('.folio-history-rendered article.folio-markdown').innerHTML();
    expect(fromHistory).toBe(fromPreview);
    expect(fromHistory).not.toMatch(/<script|onerror|onload|javascript:|<iframe|<style|<form/i);
    expect(await page.evaluate(() => (window as unknown as { __pwned?: number }).__pwned)).toBeUndefined();
    expect(env.errors).toEqual([]);
  });

  test('shows the version of a format with no rendered view as read-only text, HTML included', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    const html = '<!doctype html>\n<p onclick="evil()">hello</p>\n<script>alert(1)</script>\n';
    const reply = await request(page, 'history.openVersion', { docId: 'd1', version: version(html, '14:02 · agent', 'html') });
    expect(reply.payload).toEqual({ kind: 'text' });
    const lines = page.locator('#folio-history .view-lines');
    await expect(lines).toContainText('hello');
    await expect(status(page)).toHaveText('Read-only text (an HTML version is shown as source)');
    // Nothing of it ran, and none of it became a node of the page.
    await expect(page.locator('#folio-history script')).toHaveCount(0);
    await expect(page.locator('#folio-history p')).toHaveCount(0);
    const before = await lines.innerText();
    await lines.click();
    await page.keyboard.type('XYZ');
    await page.keyboard.press('ControlOrMeta+a');
    await page.keyboard.press('Delete');
    expect(await lines.innerText()).toBe(before);
    expect(await page.locator('#folio-history textarea').evaluate((e) => (e as HTMLTextAreaElement).readOnly)).toBe(true);
    expect(await liveText(page)).toBe(LIVE);
    expect((await states(page)).at(-1)).toEqual({ docId: 'd1', open: true, kind: 'text' });
    // Monaco's own Escape comes first: it dismisses its "cannot edit in read-only editor" message and clears the selection (as
    // in the diff view), so a few presses may be needed. It must close within three, and never before the editor has let go.
    for (let i = 0; i < 3 && (await page.locator('#folio-history').isVisible()); i++) await page.keyboard.press('Escape');
    await expect(page.locator('#folio-history')).toBeHidden();
    await expect(page.locator('#folio-editor :focus')).toHaveCount(1);
  });

  test('switching versions replaces the view and focus still returns to where it was', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    await focusEditor(page);
    await request(page, 'history.openVersion', { docId: 'd1', version: version('# One\n', 'v1') });
    await waitRender(page);
    await expect(page.locator('.folio-history-rendered h1')).toHaveText('One');
    await request(page, 'history.openVersion', { docId: 'd1', version: version('# Two\n', 'v2') });
    await expect(page.locator('.folio-history-rendered h1')).toHaveText('Two');
    await request(page, 'history.openVersion', { docId: 'd1', version: version('plain text\n', 'v3', 'plaintext') });
    await expect(page.locator('#folio-history .view-lines')).toContainText('plain text');
    await expect(page.locator('.folio-history-rendered')).toBeHidden();
    await openDiff(page, 1, { left: version('a\nb\nc\nd\ne\nf\ng\nh\n', 'v4'), right: version('a\nb\nC\nd\ne\nf\ng\nh\n', 'v5') });
    await page.keyboard.press('Escape');
    await expect(page.locator('#folio-editor :focus')).toHaveCount(1);
    expect((await states(page)).filter((s) => !s.open)).toHaveLength(1);
  });

  test('themes: the rendered version follows light, dark and high contrast', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    await request(page, 'history.openVersion', { docId: 'd1', version: version(MARKDOWN, 'v1') });
    await waitRender(page);
    const rendered = page.locator('.folio-history-rendered');
    const theme = async (mode: ThemeInfo['mode']): Promise<void> => {
      await emit(page, 'theme.changed', { mode, accent: '#0078d4', reducedMotion: true });
      await expect(page.locator('html')).toHaveAttribute('data-folio-theme', mode);
    };

    await expect(rendered).toHaveCSS('background-color', 'rgb(255, 255, 255)');
    await theme('dark');
    await expect(rendered).not.toHaveCSS('background-color', 'rgb(255, 255, 255)');
    await expect(page.locator('.folio-history-bar')).toHaveCSS('background-color', 'rgb(37, 37, 38)');
    await theme('highContrast');
    await expect(rendered).toHaveCSS('background-color', 'rgb(0, 0, 0)');
    await expect(page.locator('.folio-history-bar')).toHaveCSS('background-color', 'rgb(0, 0, 0)');
  });
});
