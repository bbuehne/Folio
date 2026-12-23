/**
 * A keystroke racing a host edit, page side (folio-4mr, ADR 0510-0512). The fake host plays the part of a host that sent its
 * edit (or its line-ending switch) without having seen the user's latest keystroke. The page must keep the keystroke in
 * every order: a stale `doc.applyEdits` is refused with `conflict` and leaves the text alone, and a `doc.setOptions.eol`
 * switch keeps every typed character.
 */
import { expect, test, type Page } from '@playwright/test';
import type { DocChangedPayload, DocOpenPayload } from '../../src/bridge/protocol';
import { openEditorPage, waitRendered, type HostMessage } from './harness';
import { DOCUMENT_START } from './keys';

function docOpen(overrides: Partial<DocOpenPayload> = {}): DocOpenPayload {
  return { docId: 'd1', displayName: 'race.md', languageId: 'markdown', newLineEol: 'lf', content: 'one\ntwo\n', version: 1, readOnly: false, ...overrides };
}

async function request(page: Page, type: string, payload: unknown): Promise<HostMessage> {
  return page.evaluate(([t, p]) => window.__folioHost.request(t, p), [type, payload] as const);
}

async function emit(page: Page, type: string, payload: unknown): Promise<void> {
  await page.evaluate(([t, p]) => window.__folioHost.emit(t, p), [type, payload] as const);
}

async function changes(page: Page): Promise<DocChangedPayload[]> {
  return (await page.evaluate(() => window.__folioHost.events('doc.changed'))) as DocChangedPayload[];
}

async function text(page: Page): Promise<{ version: number; content: string }> {
  return (await request(page, 'doc.getText', { docId: 'd1' })).payload as { version: number; content: string };
}

async function openAt(page: Page, payload: DocOpenPayload): Promise<void> {
  await openEditorPage(page);
  await request(page, 'doc.open', payload);
  await waitRendered(page, 1);
  await page.locator('.monaco-editor .view-lines').click();
}

/** Types at the start of line `line` and waits for the page to report it. */
async function typeAtLineStart(page: Page, line: number, keys: string): Promise<void> {
  const before = (await changes(page)).length;
  await page.keyboard.press(DOCUMENT_START);
  for (let i = 1; i < line; i++) await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Home');
  await page.keyboard.type(keys);
  await expect.poll(async () => (await changes(page)).length).toBeGreaterThan(before);
}

const reload = (baseVersion: number): unknown => ({
  docId: 'd1',
  baseVersion,
  edits: [{ range: { startLine: 2, startColumn: 1, endLine: 2, endColumn: 4 }, text: 'TWO' }],
  reason: 'reload',
  highlight: true,
  keepScroll: true,
});

test.describe('a keystroke racing a host edit', () => {
  test('explicit Reload sent before the host saw a keystroke: refused, the keystroke kept, nothing marked', async ({ page }) => {
    await openAt(page, docOpen());
    await typeAtLineStart(page, 1, 'Y'); // the page is now at version 2; the host's reload was built on version 1

    const reply = await request(page, 'doc.applyEdits', reload(1));

    expect(reply.error).toMatchObject({ code: 'conflict', details: { currentVersion: 2 } });
    expect(await text(page)).toEqual({ version: 2, content: 'Yone\ntwo\n' });
    expect((await changes(page)).filter((c) => c.origin === 'host')).toHaveLength(0);
    await expect(page.locator('.folio-host-change')).toHaveCount(0);
    await expect(page.locator('.folio-whatchanged')).toBeHidden();
  });

  test('explicit Reload applied, then a keystroke: the keystroke lands on the reloaded text, after the echo', async ({ page }) => {
    await openAt(page, docOpen());

    const reply = await request(page, 'doc.applyEdits', reload(1));
    expect(reply.payload).toEqual({ version: 2 });
    await typeAtLineStart(page, 2, 'Y');

    expect(await text(page)).toEqual({ version: 3, content: 'one\nYTWO\n' });
    const sent = await changes(page);
    expect(sent.map((c) => [c.origin, c.baseVersion, c.version])).toEqual([
      ['host', 1, 2],
      ['user', 2, 3],
    ]);
  });

  test('a host that converges after the conflict: its rebased edit applies on top of the keystroke', async ({ page }) => {
    await openAt(page, docOpen());
    await typeAtLineStart(page, 1, 'Y');
    expect((await request(page, 'doc.applyEdits', reload(1))).error).toMatchObject({ code: 'conflict' });

    // The host (ADR 0510) takes the keystroke, moves its edit past it (line 2 is untouched by it) and sends it again.
    const again = await request(page, 'doc.applyEdits', reload(2));

    expect(again.payload).toEqual({ version: 3 });
    expect(await text(page)).toEqual({ version: 3, content: 'Yone\nTWO\n' });
  });

  test('Change Line Endings switching to CRLF while the user types: every keystroke kept, later breaks are CRLF', async ({ page }) => {
    await openAt(page, docOpen());
    await typeAtLineStart(page, 1, 'Y'); // typed before the switch reached the page

    await emit(page, 'doc.setOptions', { docId: 'd1', eol: 'crlf' });
    await page.keyboard.press('End');
    await page.keyboard.press('Enter');
    await page.keyboard.type('Z');

    await expect.poll(async () => (await text(page)).content).toBe('Yone\r\nZ\r\ntwo\r\n');
    const sent = await changes(page);
    expect(sent.every((c) => c.origin === 'user')).toBe(true);
    // The switch itself is not reported as an edit (the host made it); each keystroke is, in order, with no gap.
    sent.forEach((c, i) => {
      expect(c.baseVersion).toBe(i + 1);
      expect(c.version).toBe(i + 2);
    });
  });

  test('Change Line Endings racing a host edit that was built before a keystroke: the edit is refused, the switch still applies', async ({ page }) => {
    await openAt(page, docOpen());
    await typeAtLineStart(page, 2, 'Y');

    expect((await request(page, 'doc.applyEdits', reload(1))).error).toMatchObject({ code: 'conflict' });
    await emit(page, 'doc.setOptions', { docId: 'd1', eol: 'crlf' });

    await expect.poll(async () => (await text(page)).content).toBe('one\r\nYtwo\r\n');
    expect((await text(page)).version).toBe(2);
  });
});
