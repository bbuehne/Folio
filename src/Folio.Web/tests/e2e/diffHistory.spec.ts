/**
 * Comparing the buffer with an older version and putting single changes back (folio-d64.5, ADR 0868): the diff view's kind
 * `history`, how it shares the page with the read-only version views, and what a revert sends to the host.
 */
import { expect, test, type Page } from '@playwright/test';
import type { DiffStatePayload, DocChangedPayload, DocOpenPayload, HistoryStatePayload, TextEdit, ViewMode } from '../../src/bridge/protocol';
import { openEditorPage, waitRendered, type HostMessage } from './harness';

const NOW = ['one', 'TWO', 'three', 'four', 'FIVE', 'six', 'seven', 'eight', 'nine', 'ten', 'EXTRA', 'eleven', ''].join('\n');
const BEFORE = ['one', 'two', 'three', 'four', 'five', 'six', 'seven', 'eight', 'nine', 'ten', 'eleven', ''].join('\n');
const LABEL = 'Before the outside write at 14:02:33';

function docOpen(overrides: Partial<DocOpenPayload> = {}): DocOpenPayload {
  return { docId: 'd1', displayName: 'notes.md', languageId: 'markdown', newLineEol: 'lf', content: NOW, version: 1, readOnly: false, ...overrides };
}

async function request(page: Page, type: string, payload: unknown): Promise<HostMessage> {
  return page.evaluate(([t, p]) => window.__folioHost.request(t, p), [type, payload] as const);
}

async function emit(page: Page, type: string, payload: unknown): Promise<void> {
  await page.evaluate(([t, p]) => window.__folioHost.emit(t, p), [type, payload] as const);
}

async function open(page: Page, payload: DocOpenPayload = docOpen(), seq = 1): Promise<void> {
  await request(page, 'doc.open', payload);
  await waitRendered(page, seq);
}

async function compare(page: Page, text: string, hunks: number): Promise<HostMessage> {
  const reply = await request(page, 'diff.open', { docId: 'd1', diskText: text, diskLabel: LABEL, kind: 'history' });
  await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', String(hunks));
  return reply;
}

async function text(page: Page): Promise<string> {
  return ((await request(page, 'doc.getText', { docId: 'd1' })).payload as { content: string }).content;
}

const events = async <T>(page: Page, type: string): Promise<T[]> => (await page.evaluate((t) => window.__folioHost.events(t), type)) as T[];
const changes = (page: Page): Promise<DocChangedPayload[]> => events<DocChangedPayload>(page, 'doc.changed');
const diffStates = (page: Page): Promise<DiffStatePayload[]> => events<DiffStatePayload>(page, 'diff.state');
const action = (page: Page, id: string): ReturnType<Page['locator']> => page.locator(`.folio-diff-button[data-folio-diff-action="${id}"]`);
const hunks = (page: Page, count: number): Promise<void> => expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', String(count));

test.describe('comparing the buffer with an older version', () => {
  test('says which way the text goes, names both sides and reports its kind', async ({ page }) => {
    const env = await openEditorPage(page);
    await open(page);
    expect((await compare(page, BEFORE, 3)).payload).toEqual({ version: 1 });
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-kind', 'history');
    await expect(page.locator('#folio-diff')).toHaveAttribute('aria-label', 'An older version compared with your buffer');
    await expect(page.locator('.folio-diff-title')).toHaveText('Compare with your buffer');
    await expect(page.locator('.folio-diff-sides')).toHaveText(`Left: ${LABEL}   Right: Your buffer`);
    await expect(action(page, 'accept')).toHaveText('Revert change');
    await expect(action(page, 'acceptAll')).toHaveText('Revert all');
    for (const id of ['accept', 'acceptAll']) await expect(action(page, id)).toHaveAttribute('title', /older version \(left\) back into your buffer .* you can undo it/);
    await expect(page.locator('#folio-diff .original-in-monaco-diff-editor [role="textbox"]')).toHaveAttribute('aria-label', `${LABEL} (left, read-only)`);
    await expect.poll(() => diffStates(page)).toEqual([{ docId: 'd1', open: true, hunkCount: 3, kind: 'history' }]);
    expect(await changes(page)).toEqual([]);
    await page.keyboard.press('Escape');
    await expect(page.locator('#folio-diff')).toBeHidden();
    await expect(page.locator('#folio-editor :focus')).toHaveCount(1);
    expect((await diffStates(page)).at(-1)).toEqual({ docId: 'd1', open: false, hunkCount: 0, closeReason: 'user', kind: 'history' });
    expect(env.blocked).toEqual([]);
    expect(env.errors).toEqual([]);
  });

  test('both sides wrap long lines, also after the view was one column', async ({ page }) => {
    const long = `start ${'word '.repeat(80)}end`;
    const wrapping = (side: string): Promise<boolean> =>
      page.evaluate((s) => {
        const lines = document.querySelectorAll(`.${s}-in-monaco-diff-editor .view-line`);
        return lines.length > 3;
      }, side);
    await openEditorPage(page);
    await open(page, docOpen({ content: `${long} new\n`, languageId: 'plaintext' }));
    await emit(page, 'doc.setOptions', { docId: 'd1', wordWrap: true });
    await compare(page, `${long} old\n`, 1);
    await expect.poll(() => wrapping('original')).toBe(true);
    await expect.poll(() => wrapping('modified')).toBe(true);

    // The panel is resized, not the window: Monaco stays in one column on purpose while a window is being widened.
    const panelWidth = (width: string): Promise<void> =>
      page.locator('#folio-diff .folio-diff-editor').evaluate((e, w) => {
        (e as HTMLElement).style.width = w;
      }, width);
    await panelWidth('600px');
    await expect(page.locator('#folio-diff .monaco-diff-editor.side-by-side')).toHaveCount(0);
    await panelWidth('');
    await expect(page.locator('#folio-diff .monaco-diff-editor.side-by-side')).toHaveCount(1);
    await expect.poll(() => wrapping('original')).toBe(true);

    // The read-only comparison of two versions has the same rule.
    const version = (text: string, label: string): object => ({ text, label, languageId: 'plaintext' });
    await request(page, 'history.openDiff', { docId: 'd1', left: version(`${long} a\n`, '14:01'), right: version(`${long} b\n`, '14:02') });
    await expect(page.locator('#folio-diff')).toBeHidden();
    await expect.poll(() => wrapping('original')).toBe(true);
  });

  test('puts one change back and keeps the rest; one undo brings the other text back', async ({ page }) => {
    await openEditorPage(page);
    await open(page);
    await compare(page, BEFORE, 3);
    await page.keyboard.press('F8'); // the second change
    await page.keyboard.press('Alt+Enter');
    await hunks(page, 2);
    expect(await text(page)).toBe(NOW.replace('FIVE', 'five'));
    const sent = await changes(page);
    expect(sent).toHaveLength(1);
    expect(sent[0]).toMatchObject({ baseVersion: 1, version: 2, origin: 'user' });
    expect(sent[0]?.changes).toEqual([{ range: { startLine: 5, startColumn: 1, endLine: 5, endColumn: 5 }, text: 'five' }]);
    await page.keyboard.press('ControlOrMeta+z');
    await hunks(page, 3);
    expect(await text(page)).toBe(NOW);
    expect((await changes(page)).at(-1)).toMatchObject({ origin: 'undo' });
  });

  test('the kind reload is refused; the wording of a disk diff comes back when it replaces the comparison', async ({ page }) => {
    await openEditorPage(page);
    await open(page);
    const refused = await request(page, 'diff.open', { docId: 'd1', diskText: BEFORE, kind: 'reload' });
    expect(refused.error?.code).toBe('bad_request');
    await expect(page.locator('#folio-diff')).toBeHidden();
    await compare(page, BEFORE, 3);
    await request(page, 'diff.open', { docId: 'd1', diskText: BEFORE.replace('three', 'THREE'), diskLabel: 'On disk' });
    await expect(action(page, 'accept')).toHaveText('Accept change');
    await expect(page.locator('.folio-diff-title')).toHaveText('Changes');
    await expect(page.locator('#folio-diff')).toHaveAttribute('aria-label', 'Changes on disk compared with your buffer');
    await expect.poll(async () => (await diffStates(page)).at(-1)?.kind).toBeUndefined();
  });

  test('one view at a time: a version replaces the comparison, a diff replaces a version', async ({ page }) => {
    await openEditorPage(page);
    await open(page);
    const version = { text: BEFORE, label: '14:02', languageId: 'plaintext' };
    await compare(page, BEFORE, 3);
    await request(page, 'history.openVersion', { docId: 'd1', version });
    await expect(page.locator('#folio-history')).toBeVisible();
    await expect(page.locator('#app')).not.toHaveAttribute('data-folio-diff', 'open');
    expect((await diffStates(page)).at(-1)).toMatchObject({ open: false, closeReason: 'host', kind: 'history' });

    await compare(page, BEFORE, 3);
    await expect(page.locator('#folio-diff')).toBeVisible();
    await expect(page.locator('#folio-history')).toBeHidden();
    expect((await events<HistoryStatePayload>(page, 'history.state')).at(-1)).toEqual({ docId: 'd1', open: false, closeReason: 'host' });
    await expect(page.locator('#folio-diff .modified-in-monaco-diff-editor :focus')).toHaveCount(1);

    // The disk diff of the change banner is not hidden behind a version either.
    await request(page, 'history.openVersion', { docId: 'd1', version });
    await request(page, 'diff.open', { docId: 'd1', diskText: BEFORE });
    await expect(page.locator('#folio-diff')).toBeVisible();
    await expect(page.locator('#folio-history')).toBeHidden();

    // An unknown document changes nothing of what is shown.
    await request(page, 'history.openVersion', { docId: 'd1', version });
    expect((await request(page, 'diff.open', { docId: 'nope', diskText: 'x', kind: 'history' })).error?.code).toBe('not_found');
    await expect(page.locator('#folio-history')).toBeVisible();
  });

  test('a reload from disk while it is open is applied and compared again', async ({ page }) => {
    await openEditorPage(page);
    await open(page);
    await compare(page, BEFORE, 3);
    const edit: TextEdit = { range: { startLine: 8, startColumn: 1, endLine: 8, endColumn: 6 }, text: 'EIGHT' };
    await request(page, 'doc.applyEdits', { docId: 'd1', baseVersion: 1, reason: 'reload', highlight: true, keepScroll: true, edits: [edit] });
    await hunks(page, 4);
    await expect(page.locator('#folio-diff')).toBeVisible();
    expect(await text(page)).toBe(NOW.replace('eight', 'EIGHT'));
    await expect.poll(async () => (await diffStates(page)).at(-1)).toEqual({ docId: 'd1', open: true, hunkCount: 4, kind: 'history' });
  });

  for (const mode of ['rendered', 'split'] as ViewMode[]) {
    test(`replaces the panes in ${mode} mode and gives them back`, async ({ page }) => {
      await openEditorPage(page);
      await open(page);
      await emit(page, 'view.setMode', { docId: 'd1', mode });
      await compare(page, BEFORE, 3);
      await expect(page.locator('#folio-preview')).toBeHidden();
      await emit(page, 'diff.close', { docId: 'd1' });
      await expect(page.locator('#folio-diff')).toBeHidden();
      await expect(page.locator('#folio-preview')).toBeVisible();
    });
  }

  test('a read-only document can be compared but not changed', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen({ readOnly: true }));
    await compare(page, BEFORE, 3);
    await expect(action(page, 'accept')).toBeDisabled();
    await page.keyboard.press('Alt+Shift+Enter');
    expect(await changes(page)).toEqual([]);
  });

  // The ranges sent here are the ones RevertedChangeTests (Folio.Core.Tests) applies to files with mixed line endings.
  test('whole lines are put back, so no other line is part of the edit', async ({ page }) => {
    const pairs: { name: string; before: string; now: string; edit: TextEdit }[] = [
      { name: 'a removed line', before: 'a\nX\nb\nc\n', now: 'a\nb\r\nc\r\n', edit: { range: { startLine: 2, startColumn: 1, endLine: 2, endColumn: 1 }, text: 'X\n' } },
      { name: 'an added line', before: 'a\nb\nc', now: 'a\nNEW\r\nb\r\nc', edit: { range: { startLine: 2, startColumn: 1, endLine: 3, endColumn: 1 }, text: '' } },
      { name: 'the first line', before: 'X\na\nb\n', now: 'a\nb\r\n', edit: { range: { startLine: 1, startColumn: 1, endLine: 1, endColumn: 1 }, text: 'X\n' } },
      { name: 'the last line', before: 'a\nb\nlast', now: 'a\nb\r\nLAST', edit: { range: { startLine: 3, startColumn: 1, endLine: 3, endColumn: 5 }, text: 'last' } },
      { name: 'a missing last line', before: 'a\nb\nlast', now: 'a\nb', edit: { range: { startLine: 2, startColumn: 2, endLine: 2, endColumn: 2 }, text: '\nlast' } },
    ];
    await openEditorPage(page);
    let seq = 0;
    for (const { name, before, now, edit } of pairs) {
      seq++;
      await open(page, docOpen({ content: now, newLineEol: 'crlf' }), seq);
      await compare(page, before, 1);
      await action(page, 'accept').click();
      await hunks(page, 0);
      const sent = (await changes(page)).slice(seq - 1);
      expect(sent.map((c) => c.changes.map((e) => ({ range: e.range, text: e.text.replaceAll('\r\n', '\n') }))), name).toEqual([[edit]]);
      expect((await text(page)).replaceAll('\r\n', '\n'), name).toBe(before);
    }
  });

  test('Revert all with more than a thousand changes never sends the lines between them, and is one undo', async ({ page }) => {
    await openEditorPage(page);
    const count = 1100;
    const before = Array.from({ length: count * 3 }, (_, i) => `line ${String(i)}`);
    const now = before.map((l, i) => (i % 3 === 1 ? `${l} changed` : l));
    await open(page, docOpen({ content: `${now.join('\n')}\n`, languageId: 'plaintext' }));
    await compare(page, `${before.join('\n')}\n`, count);
    await action(page, 'acceptAll').click();
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', '0', { timeout: 20_000 });
    const sent = (await changes(page)).flatMap((c) => c.changes);
    expect(sent).toHaveLength(count);
    expect(sent.every((c) => c.range.startLine === c.range.endLine)).toBe(true);
    expect((await text(page)) === `${before.join('\n')}\n`).toBe(true);
    await page.locator('#folio-diff .modified-in-monaco-diff-editor .view-lines').click();
    await page.keyboard.press('ControlOrMeta+z');
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', String(count), { timeout: 20_000 });
    expect((await text(page)) === `${now.join('\n')}\n`).toBe(true);
  });
});
