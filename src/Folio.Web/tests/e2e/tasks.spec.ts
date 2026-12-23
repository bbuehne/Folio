/**
 * Clickable task lists in the built page, in Edge (folio-7aq.12, ADR 0280-0283): a click or Space on a
 * checkbox in the preview changes exactly the `[ ]` / `[x]` characters in Monaco's model, as one undo step
 * and an ordinary `user` edit that the host learns through `doc.changed`. Read-only documents and Raw mode
 * never toggle, and raw HTML in the document cannot create a clickable control.
 */
import { expect, test, type Page } from '@playwright/test';
import type { DocChangedPayload, DocOpenPayload } from '../../src/bridge/protocol';
import { openEditorPage, waitRendered, type HostMessage } from './harness';
import { DOCUMENT_START } from './keys';

function docOpen(content: string, overrides: Partial<DocOpenPayload> = {}): DocOpenPayload {
  return { docId: 'd1', displayName: 'tasks.md', languageId: 'markdown', newLineEol: 'lf', content, version: 1, readOnly: false, ...overrides };
}

async function request(page: Page, type: string, payload: unknown): Promise<HostMessage> {
  return page.evaluate(([t, p]) => window.__folioHost.request(t, p), [type, payload] as const);
}

async function open(page: Page, content: string, mode: 'raw' | 'rendered' | 'split' = 'split', overrides: Partial<DocOpenPayload> = {}): Promise<void> {
  await openEditorPage(page);
  await request(page, 'doc.open', docOpen(content, overrides));
  await page.evaluate((m) => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: m }), mode);
  await waitRendered(page, 1);
}

async function text(page: Page): Promise<string> {
  const reply = await request(page, 'doc.getText', { docId: 'd1' });
  return (reply.payload as { content: string }).content;
}

async function changes(page: Page): Promise<DocChangedPayload[]> {
  return (await page.evaluate(() => window.__folioHost.events('doc.changed'))) as DocChangedPayload[];
}

const boxes = (page: Page): ReturnType<Page['locator']> => page.locator('#folio-preview .folio-markdown input[type="checkbox"]');

const DOC = '# Tasks\n\n- [ ] one\n- [x] two\n- [X] three\n  - [ ] nested\n\n1. [ ] ordered\n\n> - [ ] quoted\n';

test.describe('toggling from the preview', () => {
  test('a click toggles the marker in the source, as one user edit, and the preview follows', async ({ page }) => {
    await open(page, DOC);
    const first = boxes(page).nth(0);
    await expect(first).toBeEnabled();
    await expect(first).not.toBeChecked();
    await first.click();
    await expect.poll(() => text(page)).toBe(DOC.replace('[ ] one', '[x] one'));
    await expect(boxes(page).nth(0)).toBeChecked();

    const events = await changes(page);
    expect(events).toHaveLength(1);
    expect(events[0]?.origin).toBe('user');
    expect(events[0]?.changes).toHaveLength(1);
    expect(events[0]?.changes[0]?.text).toBe('x');
  });

  test('checked boxes ([x] and [X]) uncheck; every kind of item toggles in place', async ({ page }) => {
    await open(page, DOC);
    await boxes(page).nth(1).click();
    await expect.poll(() => text(page)).toBe(DOC.replace('[x] two', '[ ] two'));
    await boxes(page).nth(2).click();
    await expect.poll(() => text(page)).toBe(DOC.replace('[x] two', '[ ] two').replace('[X] three', '[ ] three'));
    await boxes(page).nth(3).click(); // nested
    await boxes(page).nth(4).click(); // ordered
    await boxes(page).nth(5).click(); // blockquote
    const expected = DOC.replace('[x] two', '[ ] two').replace('[X] three', '[ ] three').replace('[ ] nested', '[x] nested').replace('[ ] ordered', '[x] ordered').replace('[ ] quoted', '[x] quoted');
    await expect.poll(() => text(page)).toBe(expected);
  });

  test('one undo step per toggle, and the undo is reflected in the preview', async ({ page }) => {
    await open(page, DOC);
    await boxes(page).nth(0).click();
    await expect.poll(() => text(page)).toBe(DOC.replace('[ ] one', '[x] one'));
    await boxes(page).nth(3).click();
    await expect.poll(() => text(page)).toBe(DOC.replace('[ ] one', '[x] one').replace('[ ] nested', '[x] nested'));

    await page.locator('#folio-editor .monaco-editor .view-lines').click({ position: { x: 5, y: 5 } });
    await page.keyboard.press('ControlOrMeta+z');
    await expect.poll(() => text(page)).toBe(DOC.replace('[ ] one', '[x] one'));
    await expect(boxes(page).nth(3)).not.toBeChecked();
    await page.keyboard.press('ControlOrMeta+z');
    await expect.poll(() => text(page)).toBe(DOC);
    await expect(boxes(page).nth(0)).not.toBeChecked();
  });

  test('Space on a focused checkbox toggles it and focus stays on it', async ({ page }) => {
    await open(page, DOC);
    await boxes(page).nth(0).focus();
    await page.keyboard.press('Space');
    await expect.poll(() => text(page)).toBe(DOC.replace('[ ] one', '[x] one'));
    await expect(boxes(page).nth(0)).toBeChecked();
    await expect(boxes(page).nth(0)).toBeFocused();
    await page.keyboard.press('Space');
    await expect.poll(() => text(page)).toBe(DOC);
    await expect(boxes(page).nth(0)).toBeFocused();
  });

  test('CRLF documents keep every line break, and offsets after CJK and emoji line up', async ({ page }) => {
    const crlf = '日本語 😀 title\r\n\r\n- [ ] 日本語 😀\r\n- [x] after 👍🏽 emoji\r\n  - [ ] 漢字 nested\r\n\r\ntail without newline';
    await open(page, crlf, 'split', { newLineEol: 'crlf' });
    await boxes(page).nth(2).click();
    await expect.poll(() => text(page)).toBe(crlf.replace('[ ] 漢字', '[x] 漢字'));
    await boxes(page).nth(0).click();
    await expect.poll(() => text(page)).toBe(crlf.replace('[ ] 漢字', '[x] 漢字').replace('[ ] 日本語', '[x] 日本語'));
    await boxes(page).nth(1).click();
    const final = crlf.replace('[ ] 漢字', '[x] 漢字').replace('[ ] 日本語', '[x] 日本語').replace('[x] after', '[ ] after');
    await expect.poll(() => text(page)).toBe(final);
    expect((await text(page)).length).toBe(crlf.length);
  });

  test('every cursor and selection stays where it was', async ({ page }) => {
    await open(page, DOC);
    await page.locator('#folio-editor .monaco-editor .view-lines').click({ position: { x: 5, y: 5 } });
    await page.keyboard.press(DOCUMENT_START);
    await page.keyboard.press('ControlOrMeta+Alt+ArrowDown');
    await page.keyboard.press('ControlOrMeta+Alt+ArrowDown');
    await page.keyboard.press('ControlOrMeta+Alt+ArrowDown'); // cursors at column 1 of lines 1 to 4
    await boxes(page).nth(0).click();
    await expect.poll(() => text(page)).toBe(DOC.replace('[ ] one', '[x] one'));
    // Back into the editor without moving the cursors: typing now shows where each one is.
    await page.locator('#folio-editor .monaco-editor').locator('.native-edit-context, textarea').first().focus();
    await page.keyboard.type('Z');
    const lines = (await text(page)).split('\n');
    expect(lines.slice(0, 4)).toEqual(['Z# Tasks', 'Z', 'Z- [x] one', 'Z- [x] two']);
  });
});

test.describe('where it must not toggle', () => {
  test('a read-only document shows disabled boxes and refuses a forced click', async ({ page }) => {
    await open(page, DOC, 'split', { readOnly: true });
    await expect(boxes(page).first()).toBeDisabled();
    await boxes(page).first().evaluate((el: HTMLInputElement) => {
      el.click();
    });
    await page.waitForTimeout(200);
    expect(await text(page)).toBe(DOC);
    expect(await changes(page)).toHaveLength(0);
  });

  test('doc.setOptions readOnly disables and re-enables the boxes without a re-render', async ({ page }) => {
    await open(page, DOC);
    await expect(boxes(page).first()).toBeEnabled();
    await page.evaluate(() => window.__folioHost.emit('doc.setOptions', { docId: 'd1', readOnly: true }));
    await expect(boxes(page).first()).toBeDisabled();
    await boxes(page).first().evaluate((el: HTMLInputElement) => {
      el.click();
    });
    await page.waitForTimeout(200);
    expect(await text(page)).toBe(DOC);
    await page.evaluate(() => window.__folioHost.emit('doc.setOptions', { docId: 'd1', readOnly: false }));
    await expect(boxes(page).first()).toBeEnabled();
  });

  test('switching to Raw disables the boxes, and a forced click edits nothing', async ({ page }) => {
    await open(page, DOC);
    await expect(boxes(page).first()).toBeEnabled();
    await page.evaluate(() => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: 'raw' }));
    await expect(page.locator('#folio-preview')).toBeHidden();
    await expect(boxes(page).first()).toBeDisabled();
    await boxes(page).first().evaluate((el: HTMLInputElement) => {
      el.click();
    });
    await page.waitForTimeout(200);
    expect(await text(page)).toBe(DOC);
    expect(await changes(page)).toHaveLength(0);
  });

  test('a document opened in Raw has no rendered boxes at all', async ({ page }) => {
    await open(page, DOC, 'raw');
    await expect(boxes(page)).toHaveCount(0);
  });

  test('raw HTML inputs stay inert: text inputs are stripped, a raw checkbox stays disabled even with a forged marker', async ({ page }) => {
    const hostile = '<input type="text" value="x"> <input type="checkbox" data-task-marker="2">\n\n- [ ] real\n';
    await open(page, hostile);
    await expect(page.locator('#folio-preview input[type="text"]')).toHaveCount(0);
    await expect(boxes(page)).toHaveCount(2);
    await expect(boxes(page).first()).toBeDisabled();
    await expect(boxes(page).first()).not.toHaveAttribute('data-task-marker', /./);
    await expect(boxes(page).nth(1)).toBeEnabled();
    await boxes(page).first().evaluate((el: HTMLInputElement) => {
      el.click();
    });
    await page.waitForTimeout(200);
    expect(await text(page)).toBe(hostile);
  });

  test('an edit above moves the offsets: the next click still lands on the right item', async ({ page }) => {
    await open(page, DOC);
    // Insert a line above (a host edit), wait for the re-render, then click: the item hit is still the right one.
    const outcome = await page.evaluate(() => {
      const box = document.querySelector<HTMLInputElement>('#folio-preview .folio-markdown input[data-task-marker]');
      const host = window.__folioHost;
      void host.request('doc.applyEdits', {
        docId: 'd1',
        baseVersion: 1,
        edits: [{ range: { startLine: 1, startColumn: 1, endLine: 1, endColumn: 1 }, text: 'inserted\n\n' }],
        reason: 'reload',
        highlight: false,
        keepScroll: false,
      });
      return box?.getAttribute('data-task-marker') ?? null;
    });
    expect(outcome).not.toBeNull();
    await expect.poll(async () => (await text(page)).startsWith('inserted')).toBe(true);
    // After the re-render the preview carries the shifted offset, and a click edits the right item.
    await expect(boxes(page).first()).toHaveAttribute('data-task-marker', String(Number(outcome) + 'inserted\n\n'.length));
    await boxes(page).first().click();
    await expect.poll(() => text(page)).toBe('inserted\n\n' + DOC.replace('[ ] one', '[x] one'));
  });
});
