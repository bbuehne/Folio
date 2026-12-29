/**
 * Changed-region highlight and "What changed" after an automatic reload (folio-e33.7, ADR 0352 to 0359): the built page under
 * the app origin and the fake host sending `doc.applyEdits { reason: 'reload', highlight: true }`, which is what the real host
 * sends after the change monitor reloaded a clean document. Real Monaco and the real preview.
 */
import { expect, test, type Page } from '@playwright/test';
import type { DiffStatePayload, DocChangedPayload, DocOpenPayload, HelloResult, TextEdit, ViewMode, ViewStatePayload } from '../../src/bridge/protocol';
import { DEFAULT_HELLO, openEditorPage, waitRendered } from './harness';
import { nextControl } from './keys';

/** `# Title`, then 100 one-line paragraphs: paragraph N is on line 2N + 1 (blocks are two lines apart). */
const PARAGRAPHS = 100;
const BASE = ['# Title', '', ...Array.from({ length: PARAGRAPHS }, (_, i) => `Paragraph ${String(i + 1)} text.\n`)].join('\n');
/** The line paragraph `n` is on. */
const lineOf = (n: number): number => 2 * n + 1;

function docOpen(overrides: Partial<DocOpenPayload> = {}): DocOpenPayload {
  return { docId: 'd1', displayName: 'notes.md', languageId: 'markdown', newLineEol: 'lf', content: BASE, version: 1, readOnly: false, ...overrides };
}

async function request(page: Page, type: string, payload: unknown): Promise<{ payload?: unknown; error?: { code: string; message: string } }> {
  return page.evaluate(([t, p]) => window.__folioHost.request(t, p), [type, payload] as const);
}

async function emit(page: Page, type: string, payload: unknown): Promise<void> {
  await page.evaluate(([t, p]) => window.__folioHost.emit(t, p), [type, payload] as const);
}

async function open(page: Page, payload: DocOpenPayload = docOpen(), mode: ViewMode = 'raw'): Promise<void> {
  await request(page, 'doc.open', payload);
  await waitRendered(page, 1);
  if (mode !== 'raw') await emit(page, 'view.setMode', { docId: payload.docId, mode });
  if (mode !== 'raw') await expect(page.locator('#folio-preview .folio-markdown')).not.toBeEmpty();
}

interface ReloadOptions {
  reason?: 'reload' | 'revert';
  highlight?: boolean;
  keepScroll?: boolean;
  followEnd?: boolean;
}

/** One reload edit against the model's current version (the test tracks it, starting at 1 after `doc.open`). */
async function reload(page: Page, edits: TextEdit[], options: ReloadOptions = {}): Promise<void> {
  const current = ((await request(page, 'doc.getText', { docId: 'd1' })).payload as { version: number }).version;
  const reply = await request(page, 'doc.applyEdits', {
    docId: 'd1',
    baseVersion: current,
    edits,
    reason: options.reason ?? 'reload',
    highlight: options.highlight ?? true,
    keepScroll: options.keepScroll ?? true,
    ...(options.followEnd === undefined ? {} : { followEnd: options.followEnd }),
  });
  expect(reply.error).toBeUndefined();
}

/** Replaces the whole of `line` (its text, not its break). */
function replaceLine(line: number, oldLength: number, text: string): TextEdit {
  return { range: { startLine: line, startColumn: 1, endLine: line, endColumn: oldLength + 1 }, text };
}

const paragraphLength = (n: number): number => `Paragraph ${String(n)} text.`.length;

/** The texts of the lines Monaco decorates with the change highlight, in the viewport. */
async function highlightedLines(page: Page): Promise<string[]> {
  return page.evaluate(() => {
    const topOf = (el: Element): string | undefined => el.closest<HTMLElement>('[style*="top"]')?.style.top;
    const lines = new Map<string, string>();
    for (const row of document.querySelectorAll<HTMLElement>('.monaco-editor .view-lines .view-line')) lines.set(row.style.top, row.textContent.replaceAll(String.fromCharCode(160), ' '));
    const out: string[] = [];
    for (const el of document.querySelectorAll('.monaco-editor .view-overlays .folio-host-change')) {
      const top = topOf(el);
      out.push(top === undefined ? '?' : (lines.get(top) ?? '?'));
    }

    return out;
  });
}

async function states(page: Page): Promise<ViewStatePayload[]> {
  return (await page.evaluate(() => window.__folioHost.events('view.state'))) as ViewStatePayload[];
}

/** The newest `view.state` after the throttle (200 ms) had a chance to send one. */
async function viewState(page: Page): Promise<ViewStatePayload['state']> {
  await page.waitForTimeout(400);
  const state = (await states(page)).at(-1)?.state;
  if (state === undefined) throw new Error('no view.state');
  return state;
}

async function diffStates(page: Page): Promise<DiffStatePayload[]> {
  return (await page.evaluate(() => window.__folioHost.events('diff.state'))) as DiffStatePayload[];
}

async function changes(page: Page): Promise<DocChangedPayload[]> {
  return (await page.evaluate(() => window.__folioHost.events('doc.changed'))) as DocChangedPayload[];
}

async function modelText(page: Page): Promise<string> {
  return ((await request(page, 'doc.getText', { docId: 'd1' })).payload as { content: string }).content;
}

const bar = (page: Page): ReturnType<Page['locator']> => page.locator('.folio-whatchanged');

/** These specs test the 1.8 s flash itself (ADR 0353), which is the `fade` mode; the lasting marks are in changeMarks.spec.ts (ADR 0834). */
const FADE: HelloResult = { ...DEFAULT_HELLO, settings: { ...DEFAULT_HELLO.settings, changeMarks: 'fade' } };
const REDUCED: HelloResult = { ...FADE, theme: { ...DEFAULT_HELLO.theme, reducedMotion: true } };
const ANIMATED: HelloResult = { ...FADE, theme: { ...DEFAULT_HELLO.theme, reducedMotion: false } };

test.describe('changed-region highlight in the raw view', () => {
  test('marks exactly the lines the reload changed, then clears them', async ({ page }) => {
    const env = await openEditorPage(page, { hello: FADE });
    await open(page);
    // Paragraph 2 changes (one line), paragraph 4 gains a line (a replaced line and an inserted one).
    await reload(page, [replaceLine(lineOf(2), paragraphLength(2), 'Paragraph 2 rewritten.'), replaceLine(lineOf(4), paragraphLength(4), 'Paragraph 4 first.\nParagraph 4 second.')]);
    await expect.poll(() => highlightedLines(page)).toEqual(['Paragraph 2 rewritten.', 'Paragraph 4 first.', 'Paragraph 4 second.']);
    await expect(page.locator('.folio-host-change-margin')).toHaveCount(3);
    // Untouched lines are not marked; the fade ends and the decorations go away.
    await expect(page.locator('.folio-host-change')).toHaveCount(0, { timeout: 5000 });
    expect(env.errors).toEqual([]);
  });

  test('a pure deletion marks the line the text was removed at; highlight false marks nothing and shows no bar', async ({ page }) => {
    await openEditorPage(page, { hello: FADE });
    await open(page);
    await reload(page, [{ range: { startLine: lineOf(3), startColumn: 1, endLine: lineOf(3) + 2, endColumn: 1 }, text: '' }]);
    await expect.poll(() => highlightedLines(page)).toEqual(['Paragraph 4 text.']);
    await expect(page.locator('.folio-host-change')).toHaveCount(0, { timeout: 5000 });
    await reload(page, [replaceLine(lineOf(2), paragraphLength(2), 'quiet')], { highlight: false });
    await page.waitForTimeout(300);
    expect(await highlightedLines(page)).toEqual([]);
    await expect(page.locator('.folio-host-change')).toHaveCount(0);
  });

  test('animates with a fade, and only shows the tint when reduced motion is on (host flag or OS preference)', async ({ page }) => {
    await openEditorPage(page, { hello: ANIMATED });
    await page.emulateMedia({ reducedMotion: 'no-preference' });
    await open(page);
    await reload(page, [replaceLine(lineOf(2), paragraphLength(2), 'x')]);
    const animation = (): Promise<string> => page.locator('.folio-host-change').first().evaluate((e) => getComputedStyle(e).animationName);
    await expect.poll(animation).toBe('folio-changed-fade');
    await expect(page.locator('.folio-host-change')).toHaveCount(0, { timeout: 5000 });

    // The OS preference alone turns the animation off; the highlight itself stays.
    await page.emulateMedia({ reducedMotion: 'reduce' });
    await reload(page, [replaceLine(lineOf(2), 1, 'y')]);
    await expect.poll(animation).toBe('none');
    expect(await highlightedLines(page)).toEqual(['y']);
    await expect(page.locator('.folio-host-change')).toHaveCount(0, { timeout: 5000 });
  });

  test('the host reduced-motion flag turns the animation off too', async ({ page }) => {
    await openEditorPage(page, { hello: REDUCED });
    await page.emulateMedia({ reducedMotion: 'no-preference' });
    await open(page);
    await reload(page, [replaceLine(lineOf(2), paragraphLength(2), 'x')]);
    await expect(page.locator('.folio-host-change').first()).toBeAttached();
    expect(await page.locator('.folio-host-change').first().evaluate((e) => getComputedStyle(e).animationName)).toBe('none');
    expect(await page.evaluate(() => document.documentElement.dataset['folioReducedMotion'])).toBe('true');
  });
});

test.describe('scroll and cursor stay put across a reload', () => {
  /** Opens with paragraph `top` at the top of the viewport and the caret on paragraph `caret`. */
  /** Monaco's own for a font of 14 px: 1.35 times it, on macOS 1.5 times. */
  const LINE_HEIGHT = process.platform === 'darwin' ? 21 : 19;

  async function openScrolled(page: Page, top: number, caret: number): Promise<{ firstLine: number; scrollTop: number }> {
    await open(
      page,
      docOpen({
        viewState: {
          cursor: { line: lineOf(caret), column: 1 },
          selections: [{ anchor: { line: lineOf(caret), column: 1 }, active: { line: lineOf(caret), column: 1 } }],
          firstVisibleLine: lineOf(top),
          scrollTop: (lineOf(top) - 1) * LINE_HEIGHT,
          zoom: 1,
          viewMode: 'raw',
        },
      }),
    );
    await expect.poll(async () => (await viewState(page)).firstVisibleLine).toBe(lineOf(top));
    const state = await viewState(page);
    return { firstLine: state.firstVisibleLine, scrollTop: state.scrollTop };
  }

  test('a reload above the viewport keeps the same text in view and the caret on the same text', async ({ page }) => {
    await openEditorPage(page, { hello: FADE });
    const before = await openScrolled(page, 50, 52);
    await emit(page, 'view.setMode', { docId: 'd1', mode: 'raw' });
    // Three lines are added above the viewport (paragraph 5 grows to four lines).
    await reload(page, [replaceLine(lineOf(5), paragraphLength(5), 'Paragraph 5 a.\nPara 5 b.\nPara 5 c.\nPara 5 d.')]);
    // The same paragraph is still the first one in view, three lines further down, at the same pixel offset within the view.
    await expect.poll(async () => (await viewState(page)).firstVisibleLine).toBe(before.firstLine + 3);
    const after = await viewState(page);
    expect(Math.abs(after.scrollTop - (before.scrollTop + 3 * LINE_HEIGHT))).toBeLessThanOrEqual(2);
    expect(after.cursor).toEqual({ line: lineOf(52) + 3, column: 1 });
    expect(await modelText(page)).toContain('Paragraph 52 text.');
  });

  test('a reload below the viewport changes neither the scroll position nor the caret', async ({ page }) => {
    await openEditorPage(page, { hello: FADE });
    const before = await openScrolled(page, 20, 22);
    await reload(page, [replaceLine(lineOf(90), paragraphLength(90), 'Paragraph 90 rewritten\nand longer.')]);
    const after = await viewState(page);
    expect(after.firstVisibleLine).toBe(before.firstLine);
    expect(Math.abs(after.scrollTop - before.scrollTop)).toBeLessThanOrEqual(2);
    expect(after.cursor).toEqual({ line: lineOf(22), column: 1 });
  });
});

// Split view: the reader scrolled the preview, then the file was rewritten (folio-w6kt). The preview is the side that counts.
test.describe('the preview keeps its place in Split view across a reload', () => {
  /** Where paragraph `text` is, in pixels below the top of the preview pane. */
  const offsetOf = (page: Page, text: string): Promise<number> =>
    page.evaluate((wanted) => {
      const pane = document.getElementById('folio-preview');
      const p = [...document.querySelectorAll('#folio-preview .folio-markdown p')].find((e) => e.textContent === wanted);
      return pane === null || p === undefined ? Number.NaN : p.getBoundingClientRect().top - pane.getBoundingClientRect().top;
    }, text);

  for (const [where, changed] of [['above', 5], ['below', 95]] as const) {
    test(`a change ${where} the visible part`, async ({ page }) => {
      await openEditorPage(page, { hello: FADE });
      await open(page, docOpen(), 'split');
      const pane = page.locator('#folio-preview');
      const box = await pane.boundingBox();
      if (box === null) throw new Error('no preview');
      await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
      // Not a whole number of paragraphs: the first one in view is cut off.
      await page.mouse.wheel(0, 1613);
      await expect.poll(() => pane.evaluate((e) => e.scrollTop)).toBe(1613);
      await expect.poll(async () => (await viewState(page)).firstVisibleLine).toBeGreaterThan(lineOf(10));
      const reading = await page.evaluate(() => {
        const top = document.getElementById('folio-preview')?.getBoundingClientRect().top ?? 0;
        return [...document.querySelectorAll('#folio-preview .folio-markdown p')].find((e) => e.getBoundingClientRect().bottom > top + 1)?.textContent ?? '';
      });
      const before = await offsetOf(page, reading);
      await reload(page, [replaceLine(lineOf(changed), paragraphLength(changed), 'New one.\n\nNew two.\n\nNew three.\n\nNew four.')]);
      await expect(pane.getByText('New four.')).toBeAttached();
      await page.waitForTimeout(500); // a late sync would move it now
      const after = await offsetOf(page, reading);
      console.log(`[split place] ${where}: "${reading}" at ${String(before)} px, then ${String(after)} px`);
      expect(Math.abs(after - before)).toBeLessThanOrEqual(1);
    });
  }
});

// Follow end (folio-a0n.3, ADR 0846): a growing log keeps its end in view while the reader is at the end, and keeps the reader's
// place while they read above. Real Monaco decides what is in view (it renders only the visible lines).
test.describe('follow end', () => {
  const LOG = Array.from({ length: 200 }, (_, i) => `line ${String(i + 1)}`).join('\n');
  // Monaco draws spaces as no-break spaces.
  const shown = async (page: Page): Promise<string> =>
    // Line by line: WebKit puts no line breaks between the lines, which Monaco places one by one.
    (await page.locator('.monaco-editor .view-line').allInnerTexts()).join('\n').replaceAll(String.fromCharCode(160), ' ');
  /** Appends lines `added from` .. `added from+count-1` after the current last line (`line 200`, then `added from-1`). */
  const append = (from: number, count: number): TextEdit => {
    const lastLine = 200 + from - 1;
    const column = (from === 1 ? 'line 200' : `added ${String(from - 1)}`).length + 1;
    return {
      range: { startLine: lastLine, startColumn: column, endLine: lastLine, endColumn: column },
      text: Array.from({ length: count }, (_, i) => `\nadded ${String(from + i)}`).join(''),
    };
  };

  test('a log opened with followEnd shows its end, and appended lines stay in view', async ({ page }) => {
    await openEditorPage(page, { hello: FADE });
    await open(page, docOpen({ displayName: 'app.log', languageId: 'plaintext', content: LOG, followEnd: true }));
    await expect.poll(() => shown(page)).toContain('line 200');
    await reload(page, [append(1, 5)], { followEnd: true });
    await expect.poll(() => shown(page)).toContain('added 5');
    await reload(page, [append(6, 5)], { followEnd: true });
    await expect.poll(() => shown(page)).toContain('added 10');
  });

  test('a reader scrolled away from the end keeps their place', async ({ page }) => {
    await openEditorPage(page, { hello: FADE });
    await open(page, docOpen({ displayName: 'app.log', languageId: 'plaintext', content: LOG }));
    await expect.poll(() => shown(page)).toMatch(/^line 1$/m);
    await reload(page, [append(1, 5)], { followEnd: true });
    await page.waitForTimeout(300);
    expect(await shown(page)).toMatch(/^line 1$/m);
    expect(await shown(page)).not.toContain('added 5');
  });
});

test.describe('changed-region highlight in the rendered view', () => {
  const marked = (page: Page): Promise<string[]> =>
    page.locator('#folio-preview .folio-markdown > [data-folio-changed]').evaluateAll((els) => els.map((e) => e.textContent.trim()));

  test('marks the blocks whose source lines changed, then clears them', async ({ page }) => {
    const env = await openEditorPage(page, { hello: FADE });
    await open(page, docOpen(), 'rendered');
    await reload(page, [replaceLine(lineOf(2), paragraphLength(2), 'Paragraph 2 rewritten.'), replaceLine(lineOf(4), paragraphLength(4), 'Paragraph 4 changed.')]);
    await expect.poll(() => marked(page)).toEqual(['Paragraph 2 rewritten.', 'Paragraph 4 changed.']);
    await expect(page.locator('#folio-preview .folio-markdown > .folio-changed')).toHaveCount(2);
    await expect(page.locator('#folio-preview [data-folio-changed]')).toHaveCount(0, { timeout: 5000 });
    expect(env.errors).toEqual([]);
  });

  test('a reload without highlight marks nothing', async ({ page }) => {
    await openEditorPage(page, { hello: FADE });
    await open(page, docOpen(), 'rendered');
    await reload(page, [replaceLine(lineOf(2), paragraphLength(2), 'quiet')], { highlight: false });
    await expect(page.locator('#folio-preview .folio-markdown')).toContainText('quiet');
    expect(await marked(page)).toEqual([]);
  });

  test('both panes are marked in split mode', async ({ page }) => {
    await openEditorPage(page, { hello: FADE });
    await open(page, docOpen(), 'split');
    await reload(page, [replaceLine(lineOf(2), paragraphLength(2), 'Paragraph 2 rewritten.')]);
    await expect.poll(() => marked(page)).toEqual(['Paragraph 2 rewritten.']);
    await expect.poll(() => highlightedLines(page)).toEqual(['Paragraph 2 rewritten.']);
  });

  test('the preview keeps its place across a reload above and below the viewport', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 'rendered');
    const pane = page.locator('#folio-preview');
    await pane.evaluate((e) => {
      e.scrollTop = 2500;
    });
    await page.waitForTimeout(150);
    const topBlock = (): Promise<{ text: string; offset: number }> =>
      pane.evaluate((e) => {
        const base = e.getBoundingClientRect().top;
        for (const block of e.querySelectorAll('.folio-markdown > *')) {
          const box = block.getBoundingClientRect();
          if (box.bottom > base) return { text: block.textContent.trim(), offset: box.top - base };
        }

        return { text: '', offset: 0 };
      });
    const before = await topBlock();
    expect(before.text).toMatch(/^Paragraph \d+ text\.$/);

    await reload(page, [replaceLine(lineOf(3), paragraphLength(3), 'Paragraph 3 a.\n\nParagraph 3 b.\n\nParagraph 3 c.')]); // above
    await expect.poll(async () => (await page.evaluate(() => window.__folioHost.events('render.completed')) as { version: number }[]).at(-1)?.version).toBe(2);
    const above = await topBlock();
    expect(above.text).toBe(before.text);
    expect(Math.abs(above.offset - before.offset)).toBeLessThanOrEqual(2);

    await reload(page, [replaceLine(lineOf(95) + 4, paragraphLength(95), 'Paragraph 95 rewritten.')]); // below
    await expect.poll(async () => (await page.evaluate(() => window.__folioHost.events('render.completed')) as { version: number }[]).at(-1)?.version).toBe(3);
    const below = await topBlock();
    expect(below.text).toBe(before.text);
    expect(Math.abs(below.offset - before.offset)).toBeLessThanOrEqual(2);
  });
});

test.describe('the What changed bar and its diff', () => {
  test('appears after a reload with highlight, opens the diff of the previous text against now, and reports it', async ({ page }) => {
    const env = await openEditorPage(page);
    await open(page);
    await expect(bar(page)).toBeHidden();
    await reload(page, [replaceLine(lineOf(2), paragraphLength(2), 'Paragraph 2 rewritten.')]);
    await expect(bar(page)).toBeVisible();
    await expect(bar(page)).toContainText('File reloaded from disk.');

    await page.locator('.folio-whatchanged-button[data-folio-whatchanged="open"]').click();
    await expect(page.locator('#app')).toHaveAttribute('data-folio-diff', 'open');
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-kind', 'reload');
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', '1');
    await expect(page.locator('.folio-diff-title')).toHaveText('What changed');
    await expect(page.locator('.folio-diff-sides')).toContainText('Before the reload');
    await expect(page.locator('#folio-diff .original-in-monaco-diff-editor .view-lines')).toContainText('Paragraph 2 text.');
    await expect(page.locator('#folio-diff .modified-in-monaco-diff-editor .view-lines')).toContainText('Paragraph 2 rewritten.');
    await expect(bar(page)).toBeHidden();
    await expect.poll(async () => await diffStates(page)).toEqual([{ docId: 'd1', open: true, hunkCount: 1, kind: 'reload' }]);
    // Opening is not an edit.
    expect(await changes(page)).toHaveLength(1);

    await page.keyboard.press('Escape');
    await expect(page.locator('#folio-diff')).toBeHidden();
    await expect.poll(async () => (await diffStates(page)).at(-1)).toEqual({ docId: 'd1', open: false, hunkCount: 0, closeReason: 'user', kind: 'reload' });
    expect(env.errors).toEqual([]);
  });

  test('Revert all puts the text from before the reload back as one undoable user edit', async ({ page }) => {
    await openEditorPage(page);
    await open(page);
    await reload(page, [replaceLine(lineOf(2), paragraphLength(2), 'Paragraph 2 rewritten.'), replaceLine(lineOf(6), paragraphLength(6), 'Paragraph 6 rewritten.')]);
    await page.locator('.folio-whatchanged-button[data-folio-whatchanged="open"]').click();
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', '2');
    const all = page.locator('.folio-diff-button[data-folio-diff-action="acceptAll"]');
    await expect(all).toHaveText('Revert all');
    await all.click();
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', '0');
    expect(await modelText(page)).toBe(BASE);
    const sent = await changes(page);
    expect(sent).toHaveLength(2);
    expect(sent[1]).toMatchObject({ origin: 'user' });
  });

  test('is not offered for a reload without highlight or for another reason', async ({ page }) => {
    await openEditorPage(page);
    await open(page);
    await reload(page, [replaceLine(lineOf(2), paragraphLength(2), 'quiet')], { highlight: false });
    await page.waitForTimeout(200);
    await expect(bar(page)).toBeHidden();
    await reload(page, [replaceLine(lineOf(3), paragraphLength(3), 'reverted')], { reason: 'revert' });
    await page.waitForTimeout(200);
    await expect(bar(page)).toBeHidden();
  });

  test('goes away on dismiss, on Escape, on the next user edit and when another document opens', async ({ page }) => {
    await openEditorPage(page);
    await open(page);
    await reload(page, [replaceLine(lineOf(2), paragraphLength(2), 'one')]);
    await expect(bar(page)).toBeVisible();
    await page.locator('.folio-whatchanged-button[data-folio-whatchanged="dismiss"]').click();
    await expect(bar(page)).toBeHidden();

    await reload(page, [replaceLine(lineOf(3), paragraphLength(3), 'two')]);
    await expect(bar(page)).toBeVisible();
    await page.locator('.folio-whatchanged-button[data-folio-whatchanged="open"]').focus();
    await page.keyboard.press('Escape');
    await expect(bar(page)).toBeHidden();

    // A second reload brings it back; typing in the editor takes it away.
    await reload(page, [replaceLine(lineOf(4), paragraphLength(4), 'three')]);
    await expect(bar(page)).toBeVisible();
    await page.locator('.monaco-editor .view-lines').click();
    await page.keyboard.insertText('typed ');
    await expect(bar(page)).toBeHidden();

    await reload(page, [replaceLine(lineOf(5), paragraphLength(5), 'four')]);
    await expect(bar(page)).toBeVisible();
    await request(page, 'doc.open', docOpen({ docId: 'd2', content: 'other\n' }));
    await expect(bar(page)).toBeHidden();
  });

  test('is reachable and usable from the keyboard', async ({ page, browserName }) => {
    await openEditorPage(page);
    await open(page);
    await reload(page, [replaceLine(lineOf(2), paragraphLength(2), 'Paragraph 2 rewritten.')]);
    await expect(bar(page)).toBeVisible();
    await page.evaluate(() => {
      (document.activeElement as HTMLElement | null)?.blur();
    });
    await page.keyboard.press(nextControl(browserName));
    await expect(page.locator('.folio-whatchanged-button[data-folio-whatchanged="open"]')).toBeFocused();
    await page.keyboard.press('Enter');
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-kind', 'reload');
  });

  test('is shown over the rendered view too', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 'rendered');
    await reload(page, [replaceLine(lineOf(2), paragraphLength(2), 'Paragraph 2 rewritten.')]);
    await expect(bar(page)).toBeVisible();
    await page.locator('.folio-whatchanged-button[data-folio-whatchanged="open"]').click();
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', '1');
  });
});
