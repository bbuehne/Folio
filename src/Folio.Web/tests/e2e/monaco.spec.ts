/**
 * The Monaco raw editor end to end (folio-7aq.3), against the built bundle served as the real app
 * origin with a fake host behind `chrome.webview` (see harness.ts).
 */
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { expect, test, type Page } from '@playwright/test';
import type { DocChangedPayload, DocOpenPayload, EolKind, TextEdit, ViewStatePayload } from '../../src/bridge/protocol';
import { DEFAULT_HELLO, openEditorPage, waitRendered, type HostMessage } from './harness';
import { DOCUMENT_END, DOCUMENT_START, EDITOR_REPLACE, REDO, keyHere } from './keys';

interface RoundTripCase {
  name: string;
  before: string;
  newLineEol: EolKind;
  actions: ({ goto: [number, number] } | { keys: string[] } | { insert: string })[];
  events: { origin: string; changes: TextEdit[] }[];
  after: string;
  flush: { lfSha256: string; length: number };
}

const roundTrip = JSON.parse(readFileSync(resolve(import.meta.dirname, '../../../../tests/bridge-contract/text/editor-roundtrip.json'), 'utf8')) as { cases: RoundTripCase[] };

const READ_ONLY_TEXT = 'This document is read-only. Folio will not change this file.';

function docOpen(overrides: Partial<DocOpenPayload> = {}): DocOpenPayload {
  return { docId: 'd1', displayName: 'test.txt', languageId: 'plaintext', newLineEol: 'lf', content: 'hello\nworld\n', version: 1, readOnly: false, ...overrides };
}

async function request(page: Page, type: string, payload: unknown): Promise<HostMessage> {
  return page.evaluate(([t, p]) => window.__folioHost.request(t, p), [type, payload] as const);
}

async function open(page: Page, payload: DocOpenPayload, seq: number): Promise<HostMessage> {
  const reply = await request(page, 'doc.open', payload);
  await waitRendered(page, seq);
  return reply;
}

async function changes(page: Page): Promise<DocChangedPayload[]> {
  return (await page.evaluate(() => window.__folioHost.events('doc.changed'))) as DocChangedPayload[];
}

async function focusEditor(page: Page): Promise<void> {
  await page.locator('.monaco-editor .view-lines').click();
}

async function goto(page: Page, line: number, column: number): Promise<void> {
  await page.keyboard.press(DOCUMENT_START);
  for (let i = 1; i < line; i++) await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Home');
  for (let i = 1; i < column; i++) await page.keyboard.press('ArrowRight');
}

test.describe('editor page with a host', () => {
  test('boots under the app origin, connects, and loads nothing from elsewhere', async ({ page }) => {
    const env = await openEditorPage(page);
    await expect(page.locator('html')).toHaveAttribute('data-folio-render-state', 'complete');
    const hello = await page.evaluate(() => window.__folioHost.received.find((m) => m.type === 'bridge.hello'));
    expect(hello?.payload).toMatchObject({ protocolVersion: 1, page: 'editor' });
    const reply = await open(page, docOpen(), 1);
    expect(reply.payload).toEqual({ version: 1 });
    await expect(page.locator('.view-lines')).toContainText('hello');
    expect(env.blocked).toEqual([]);
    expect(env.errors).toEqual([]);
  });

  test('render state: pending then complete for the doc.open seq, with view.ready', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    await expect(page.locator('html')).toHaveAttribute('data-folio-render-seq', '1');
    await open(page, docOpen({ content: 'second', version: 5 }), 2);
    await expect(page.locator('.view-lines')).toContainText('second');
    const ready = await page.evaluate(() => window.__folioHost.events('view.ready'));
    expect(ready).toEqual([
      { docId: 'd1', surface: 'editor', seq: 1 },
      { docId: 'd1', surface: 'editor', seq: 2 },
    ]);
  });

  test('Monaco breaks lines at lone CR as well as CRLF and LF, and opening sends no edit', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen({ content: 'a\rb\r\nc\nd\r', newLineEol: 'crlf' }), 1);
    const text = await request(page, 'doc.getText', { docId: 'd1' });
    // Five lines (the trailing CR ends line 4), shown with the model's single EOL.
    expect(text.payload).toEqual({ version: 1, content: 'a\r\nb\r\nc\r\nd\r\n' });
    await expect(page.locator('.view-line')).toHaveCount(5);
    expect(await changes(page)).toEqual([]);
    expect(await page.evaluate(() => window.__folioHost.events('error.report'))).toEqual([]);
  });

  for (const c of roundTrip.cases) {
    test(`golden round trip: ${c.name}`, async ({ page }) => {
      await openEditorPage(page);
      await open(page, docOpen({ content: c.before, newLineEol: c.newLineEol, version: 10 }), 1);
      await focusEditor(page);
      for (const action of c.actions) {
        if ('goto' in action) await goto(page, action.goto[0], action.goto[1]);
        else if ('keys' in action) for (const k of action.keys) await page.keyboard.press(keyHere(k));
        else await page.keyboard.insertText(action.insert);
      }

      await expect.poll(async () => (await changes(page)).length).toBe(c.events.length);
      const sent = await changes(page);
      expect(sent.map((e) => ({ origin: e.origin, changes: e.changes }))).toEqual(c.events);
      sent.forEach((e, i) => {
        expect(e).toMatchObject({ docId: 'd1', baseVersion: 10 + i, version: 11 + i });
      });
      const flush = await request(page, 'doc.flush', { docId: 'd1' });
      expect(flush.payload).toEqual({ version: 10 + c.events.length, ...c.flush });
      expect(await page.evaluate(() => window.__folioHost.events('error.report'))).toEqual([]);
    });
  }

  test('undo back to the opened state reports the opened version as altVersionId', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen({ version: 4 }), 1);
    await focusEditor(page);
    await page.keyboard.press(DOCUMENT_START);
    // Monaco reports typed text one character per content event; undo removes the whole word.
    await page.keyboard.insertText('abc');
    await page.keyboard.press('ControlOrMeta+Z');
    await expect.poll(async () => (await changes(page)).length).toBe(4);
    const sent = await changes(page);
    expect(sent.slice(0, 3).map((e) => [e.baseVersion, e.version, e.altVersionId, e.origin])).toEqual([
      [4, 5, 5, 'user'],
      [5, 6, 6, 'user'],
      [6, 7, 7, 'user'],
    ]);
    expect(sent[3]).toMatchObject({ baseVersion: 7, version: 8, altVersionId: 4, origin: 'undo', changes: [{ range: { startLine: 1, startColumn: 1, endLine: 1, endColumn: 4 }, text: '' }] });
  });

  test('undo and redo across a reload name the states on each side of it, also after a line-ending switch (ADR 0853)', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen({ content: 'one\ntwo', version: 1 }), 1);
    await focusEditor(page);
    await page.keyboard.press(DOCUMENT_START);
    await page.keyboard.insertText('m'); // version 2: the user's own edit
    await request(page, 'doc.applyEdits', {
      docId: 'd1', baseVersion: 2, edits: [{ range: { startLine: 1, startColumn: 1, endLine: 1, endColumn: 5 }, text: 'theirs' }], reason: 'reload', highlight: true, keepScroll: true,
    }); // version 3: the reload
    await page.evaluate(() => window.__folioHost.emit('doc.setOptions', { docId: 'd1', eol: 'crlf' }));
    await page.keyboard.press(DOCUMENT_END);
    await page.keyboard.insertText('x'); // version 4
    for (const key of ['ControlOrMeta+Z', 'ControlOrMeta+Z', 'ControlOrMeta+Z', REDO, REDO]) await page.keyboard.press(key);
    await expect.poll(async () => (await changes(page)).length).toBe(8);
    expect((await changes(page)).map((e) => [e.version, e.altVersionId, e.origin])).toEqual([
      [2, 2, 'user'],
      [3, 3, 'host'],
      [4, 4, 'user'],
      [5, 3, 'undo'], // the reloaded text
      [6, 2, 'undo'], // from before the reload
      [7, 1, 'undo'],
      [8, 2, 'redo'],
      [9, 3, 'redo'],
    ]);
  });

  test('read-only: typing changes nothing and shows the read-only message', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen({ readOnly: true }), 1);
    await focusEditor(page);
    await page.keyboard.insertText('nope');
    await page.keyboard.press('Enter');
    await expect(page.locator('.monaco-editor-overlaymessage')).toContainText(READ_ONLY_TEXT);
    expect(await changes(page)).toEqual([]);
    const text = await request(page, 'doc.getText', { docId: 'd1' });
    expect(text.payload).toEqual({ version: 1, content: 'hello\nworld\n' });

    // doc.setOptions lifts it.
    await page.evaluate(() => window.__folioHost.emit('doc.setOptions', { docId: 'd1', readOnly: false }));
    await focusEditor(page);
    await page.keyboard.press(DOCUMENT_START);
    await page.keyboard.insertText('k');
    await expect.poll(async () => (await changes(page)).length).toBe(1);
  });

  test('doc.applyEdits applies host edits, echoes one doc.changed tagged host, and refuses a stale base', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen({ content: 'one\r\ntwo\nthree', newLineEol: 'crlf', version: 3 }), 1);
    const ok = await request(page, 'doc.applyEdits', {
      docId: 'd1',
      baseVersion: 3,
      edits: [
        { range: { startLine: 1, startColumn: 1, endLine: 1, endColumn: 4 }, text: 'ONE' },
        { range: { startLine: 3, startColumn: 6, endLine: 3, endColumn: 6 }, text: '\nfour' },
      ],
      reason: 'reload',
      highlight: true,
      keepScroll: true,
    });
    expect(ok.payload).toEqual({ version: 4 });
    const sent = await changes(page);
    expect(sent).toHaveLength(1);
    expect(sent[0]).toMatchObject({ baseVersion: 3, version: 4, origin: 'host' });
    expect(sent[0]?.changes.map((e) => e.range)).toEqual([
      { startLine: 3, startColumn: 6, endLine: 3, endColumn: 6 },
      { startLine: 1, startColumn: 1, endLine: 1, endColumn: 4 },
    ]);
    await expect(page.locator('.folio-host-mark').first()).toBeAttached();
    const text = await request(page, 'doc.getText', { docId: 'd1' });
    expect(text.payload).toEqual({ version: 4, content: 'ONE\r\ntwo\r\nthree\r\nfour' });

    const stale = await request(page, 'doc.applyEdits', { docId: 'd1', baseVersion: 3, edits: [], reason: 'reload', highlight: false, keepScroll: false });
    expect(stale.error).toMatchObject({ code: 'conflict', details: { currentVersion: 4 } });
    const bad = await request(page, 'doc.applyEdits', { docId: 'd1', baseVersion: 4, edits: [{ range: { startLine: 9, startColumn: 1, endLine: 9, endColumn: 1 }, text: 'x' }], reason: 'reload', highlight: false, keepScroll: false });
    expect(bad.error).toMatchObject({ code: 'bad_request' });

    // Host edits are undoable like any edit, and the undo is a user-side change again.
    await focusEditor(page);
    await page.keyboard.press('ControlOrMeta+Z');
    await expect.poll(async () => (await changes(page)).length).toBe(2);
    expect((await changes(page))[1]).toMatchObject({ baseVersion: 4, version: 5, altVersionId: 3, origin: 'undo' });
  });

  test('find and replace with a regular expression', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen({ content: 'cat 12\ndog 345\nbird\n' }), 1);
    await focusEditor(page);
    await page.keyboard.press(EDITOR_REPLACE);
    const find = page.locator('.find-widget textarea[aria-label="Find"]');
    await expect(find).toBeFocused();
    // The box slides in after it has the keyboard. A click while it moves can press one thing and let go over another.
    const box = page.locator('.find-widget.visible');
    await expect(box).toBeVisible();
    await box.evaluate((e) => Promise.all(e.getAnimations().map((a) => a.finished)));
    const regex = page.locator('.find-widget [aria-label^="Use Regular Expression"]');
    await regex.click();
    await expect(regex).toBeChecked();
    await find.fill('(\\w+) (\\d+)');
    await page.locator('.find-widget textarea[aria-label="Replace"]').fill('$2:$1');
    await expect(find).toHaveValue('(\\w+) (\\d+)');
    await expect(page.locator('.find-widget .matchesCount')).toHaveText('1 of 2');
    await page.locator('.find-widget [aria-label^="Replace All"]').click();
    const text = await request(page, 'doc.getText', { docId: 'd1' });
    expect(text.payload).toMatchObject({ content: '12:cat\n345:dog\nbird\n' });
    await expect.poll(async () => (await changes(page)).length).toBe(1);
    expect((await changes(page))[0]?.changes).toHaveLength(2);
  });

  test('forwards host shortcuts as command.invoke and keeps editing keys in Monaco', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    await focusEditor(page);
    await page.keyboard.press('ControlOrMeta+S');
    await page.keyboard.press('ControlOrMeta+Shift+P');
    await expect.poll(() => page.evaluate(() => window.__folioHost.events('command.invoke'))).toEqual([{ commandId: 'file.save' }, { commandId: 'app.commandPalette' }]);
    // Ctrl+F stays Monaco's find.
    await page.keyboard.press('ControlOrMeta+F');
    await expect(page.locator('.find-widget.visible')).toBeVisible();
  });

  test('typing behind a shortcut that takes the keyboard away goes to the host, not into the document (ADR 0887)', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen({ content: 'one' }), 1);
    await focusEditor(page);
    await page.keyboard.press(DOCUMENT_START);
    await page.evaluate(() => window.__folioHost.emit('shortcuts.changed', { forwardedShortcuts: [{ chord: 'Ctrl+KeyJ', commandId: 'file.new', holdTyping: true }] }));
    const text = async (): Promise<unknown> => (await request(page, 'doc.getText', { docId: 'd1' })).payload;
    const before = await text();
    await page.keyboard.press('ControlOrMeta+J');
    await page.keyboard.type('a B');
    await page.keyboard.press('Enter');
    await page.keyboard.press('Backspace');
    await expect.poll(() => page.evaluate(() => window.__folioHost.events('command.typedAhead'))).toEqual(
      ['a', ' ', 'B', '\n', '\b'].map((key) => ({ commandId: 'file.new', text: key })),
    );
    expect(await text()).toEqual(before);

    // The page lost the keyboard and has it again: it takes typing as always.
    await page.evaluate(() => window.dispatchEvent(new FocusEvent('focus')));
    await page.keyboard.type('x');
    expect(await text()).not.toEqual(before);
  });

  test('shortcuts.changed takes effect in an open page, and the old chord is the editor\'s again (ADR 0866)', async ({ page }) => {
    const env = await openEditorPage(page);
    await open(page, docOpen({ content: 'one\ntwo\nthree\n' }), 1);
    await focusEditor(page);
    await page.keyboard.press(DOCUMENT_START);
    const commands = (): Promise<unknown[]> => page.evaluate(() => window.__folioHost.events('command.invoke'));
    const text = async (): Promise<unknown> => (await request(page, 'doc.getText', { docId: 'd1' })).payload;
    const use = async (table: { chord: string; commandId: string }[]): Promise<void> => {
      await page.evaluate((forwardedShortcuts) => window.__folioHost.emit('shortcuts.changed', { forwardedShortcuts }), table);
      await text(); // the page takes messages in order: once it has answered, it has the table
    };

    // Ctrl+Shift+K deletes the line in Monaco; a command takes it.
    await use([{ chord: 'Ctrl+Shift+KeyK', commandId: 'file.save' }]);
    await page.keyboard.press('ControlOrMeta+Shift+K');
    await expect.poll(commands).toEqual([{ commandId: 'file.save' }]);
    expect(await text()).toMatchObject({ content: 'one\ntwo\nthree\n' });

    // The command moves: its new chord runs it, the old one deletes the line, and Ctrl+= no longer zooms.
    await use([{ chord: 'Ctrl+KeyJ', commandId: 'file.save' }, { chord: 'Ctrl+Equal', commandId: '' }]);
    await page.keyboard.press('ControlOrMeta+J');
    await expect.poll(commands).toHaveLength(2);
    await page.keyboard.press('ControlOrMeta+Shift+K');
    await expect.poll(text).toMatchObject({ content: 'two\nthree\n' });
    await page.keyboard.press('ControlOrMeta+Equal');
    await page.keyboard.press('ControlOrMeta+J'); // after it, in order
    await expect.poll(commands).toHaveLength(3);
    expect(await page.locator('#app').getAttribute('data-folio-zoom')).not.toBe('1.1');
    expect(env.errors).toEqual([]);
  });

  test('view.state: one is sent as soon as a document opens (1:1), and the restored view is reported (folio-72m.26)', async ({ page }) => {
    await openEditorPage(page);
    const states = (): Promise<ViewStatePayload[]> => page.evaluate(() => window.__folioHost.events('view.state')) as Promise<ViewStatePayload[]>;
    await open(page, docOpen(), 1);
    // No caret movement and no wait for the throttle: the first event is already there.
    const first = await states();
    expect(first).toHaveLength(1);
    expect(first[0]).toMatchObject({ docId: 'd1', state: { cursor: { line: 1, column: 1 }, firstVisibleLine: 1, zoom: 1 } });

    const content = Array.from({ length: 200 }, (_, i) => `line ${String(i + 1)}`).join('\n');
    const selection = { anchor: { line: 120, column: 3 }, active: { line: 120, column: 5 } };
    await open(
      page,
      docOpen({ content, version: 2, viewState: { cursor: selection.active, selections: [selection], firstVisibleLine: 100, scrollTop: 1900, zoom: 1.2, viewMode: 'raw' } }),
      2,
    );
    await expect.poll(async () => (await states()).length).toBeGreaterThanOrEqual(2);
    const restored = (await states()).find((s) => s.state.cursor.line === 120);
    expect(restored?.state).toMatchObject({ cursor: { line: 120, column: 5 }, zoom: 1.2 });
    // scrollTop is the pixel-exact part of the restore; the first visible line follows from it and the zoomed line height.
    expect(restored?.state.scrollTop).toBe(1900);
    expect(restored?.state.firstVisibleLine).toBeGreaterThan(70);
  });

  test('view.reveal with an end selects the range in the middle of the view (folio-y2u.11, ADR 0532)', async ({ page }) => {
    await openEditorPage(page);
    const states = (): Promise<ViewStatePayload[]> => page.evaluate(() => window.__folioHost.events('view.state')) as Promise<ViewStatePayload[]>;
    const content = Array.from({ length: 300 }, (_, i) => (i === 199 ? '  the needle is here' : `line ${String(i + 1)}`)).join('\n');
    await open(page, docOpen({ content }), 1);
    await page.evaluate(() => window.__folioHost.emit('view.reveal', { docId: 'd1', line: 200, column: 7, endLine: 200, endColumn: 13 }));
    // The selection runs from the match start (anchor) to its end (caret), and the line is far from the top: centred.
    await expect
      .poll(async () => (await states()).at(-1)?.state.selections[0])
      .toEqual({ anchor: { line: 200, column: 7 }, active: { line: 200, column: 13 } });
    const last = (await states()).at(-1);
    expect(last?.state.cursor).toEqual({ line: 200, column: 13 });
    expect(last?.state.firstVisibleLine).toBeGreaterThan(150);
    expect(last?.state.firstVisibleLine).toBeLessThan(200);

    // Without an end only the caret moves (the older form, still sent for --line).
    await page.evaluate(() => window.__folioHost.emit('view.reveal', { docId: 'd1', line: 10, column: 3 }));
    await expect
      .poll(async () => (await states()).at(-1)?.state.selections[0])
      .toEqual({ anchor: { line: 10, column: 3 }, active: { line: 10, column: 3 } });
  });

  test('view.state reports where a smooth scroll ends, even when no animation frame has run yet (folio-a8y)', async ({ page }) => {
    await openEditorPage(page);
    const states = (): Promise<ViewStatePayload[]> => page.evaluate(() => window.__folioHost.events('view.state')) as Promise<ViewStatePayload[]>;
    // Smooth scrolling is on unless the host asks for reduced motion (the harness default does).
    await page.evaluate(() => window.__folioHost.emit('theme.changed', { mode: 'light', accent: '#0078d4', reducedMotion: false }));
    const content = Array.from({ length: 300 }, (_, i) => `Line ${String(i + 1)}`).join('\n');
    await open(page, docOpen({ content }), 1);
    await focusEditor(page);
    // A page whose frames stall (busy, hidden or occluded WebView2, as in a full App.Wpf run before a tab moved): Monaco's
    // smooth scroll only advances in animation frames, while the view.state throttle is a timer. Two real frames first, so
    // nothing Monaco already asked for is still pending; then frames are held until the report is in.
    await page.evaluate(
      () =>
        new Promise<void>((resolve) => {
          requestAnimationFrame(() => {
            requestAnimationFrame(() => {
              const w = window as unknown as { __held: FrameRequestCallback[]; __release: () => void };
              const native = window.requestAnimationFrame.bind(window);
              w.__held = [];
              window.requestAnimationFrame = (cb) => {
                w.__held.push(cb);
                return 0;
              };
              w.__release = () => {
                window.requestAnimationFrame = native;
                for (const cb of w.__held.splice(0)) native(cb);
              };
              resolve();
            });
          });
        }),
    );
    const before = (await states()).length;
    await page.keyboard.press(DOCUMENT_END);
    await expect.poll(async () => (await states()).slice(before).some((s) => s.state.cursor.line === 300)).toBe(true);
    const reported = (await states()).slice(before).find((s) => s.state.cursor.line === 300);

    // Frames run again: the scroll finishes at the end of the document and the page reports where it settled.
    await page.evaluate(() => {
      (window as unknown as { __release: () => void }).__release();
    });
    const shown = async (): Promise<string[]> => (await page.locator('.monaco-editor .view-line').allTextContents()).map((t) => t.replace(/\s/g, ' '));
    await expect.poll(shown).toContain('Line 300');
    const reports = (await states()).length;
    await page.keyboard.press('ArrowLeft'); // a later report, from the settled view
    await expect.poll(async () => (await states()).length).toBeGreaterThan(reports);
    const settled = (await states()).at(-1);
    // The report sent while no frame had run already named the settled position (the old code sent the top: 0 and line 1).
    expect(settled?.state.scrollTop).toBeGreaterThan(0);
    expect(reported?.state.scrollTop).toBe(settled?.state.scrollTop);
    expect(reported?.state.firstVisibleLine).toBe(settled?.state.firstVisibleLine);
  });

  test('zoom: Ctrl+wheel and Ctrl+= grow the font, Ctrl+0 resets, view.state reports it', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    const fontSize = (): Promise<string> => page.locator('.monaco-editor .view-lines').evaluate((el) => getComputedStyle(el).fontSize);
    expect(await fontSize()).toBe('14px');
    await page.locator('.monaco-editor .view-lines').hover();
    await page.keyboard.down('Control');
    await page.mouse.wheel(0, -100);
    await page.keyboard.up('Control');
    await expect.poll(fontSize).toBe('15.4px');
    await focusEditor(page);
    await page.keyboard.press('ControlOrMeta+Equal');
    // Preset zoom steps (ADR 0734, replacing ADR 0123's 0.1 steps): 100% -> 110% -> 125%.
    await expect.poll(fontSize).toBe('17.5px');
    await expect
      .poll(async () => ((await page.evaluate(() => window.__folioHost.events('view.state'))) as ViewStatePayload[]).at(-1)?.state.zoom)
      .toBe(1.25);
    await page.keyboard.press('ControlOrMeta+0');
    await expect.poll(fontSize).toBe('14px');
    // The page zoom itself did not change.
    expect(await page.evaluate(() => window.visualViewport?.scale)).toBe(1);
  });

  test('theme.changed switches Monaco between light, dark and high contrast', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen(), 1);
    const background = (): Promise<string> => page.locator('.monaco-editor .lines-content.monaco-editor-background').evaluate((el) => getComputedStyle(el).backgroundColor);
    const light = await background();
    await page.evaluate(() => window.__folioHost.emit('theme.changed', { mode: 'dark', accent: '#ff8800', reducedMotion: true }));
    await expect(page.locator('.monaco-editor')).toHaveClass(/vs-dark/);
    await expect(page.locator('html')).toHaveAttribute('data-folio-theme', 'dark');
    const dark = await background();
    expect(dark).not.toBe(light);
    await page.evaluate(() => window.__folioHost.emit('theme.changed', { mode: 'highContrast', accent: '#ff8800', reducedMotion: true }));
    await expect(page.locator('.monaco-editor')).toHaveClass(/hc-black/);
    await page.evaluate(() => window.__folioHost.emit('theme.changed', { mode: 'highContrastLight', accent: '#ff8800', reducedMotion: true }));
    await expect(page.locator('.monaco-editor')).toHaveClass(/hc-light/);
    expect(await background()).toBe('rgb(255, 255, 255)');
    await page.evaluate(() => window.__folioHost.emit('theme.changed', { mode: 'light', accent: '#0078d4', reducedMotion: true }));
    await expect(page.locator('.monaco-editor')).toHaveClass(/vs(\s|$)/);
    expect(await background()).toBe(light);
  });

  test('settings.changed and doc.setOptions drive word wrap, minimap and line numbers', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen({ content: `${'word '.repeat(400)}\nshort\n` }), 1);
    await expect(page.locator('.monaco-editor .minimap')).toBeHidden();
    // In the margin: where Monaco types into a textarea (WebKit), its cover has the same class.
    const lineNumbers = page.locator('.monaco-editor .margin .line-numbers');
    await expect(lineNumbers.first()).toBeVisible();
    await expect(page.locator('.view-line')).toHaveCount(3);
    await page.evaluate((s) => window.__folioHost.emit('settings.changed', { ...s, wordWrap: true, minimap: true, lineNumbers: false }), DEFAULT_HELLO.settings);
    await expect(page.locator('.monaco-editor .minimap')).toBeVisible();
    await expect(lineNumbers).toHaveCount(0);
    await expect.poll(() => page.locator('.view-line').count()).toBeGreaterThan(3);
    await page.evaluate(() => window.__folioHost.emit('doc.setOptions', { docId: 'd1', wordWrap: false, lineNumbers: true }));
    await expect(page.locator('.view-line')).toHaveCount(3);
    await expect(lineNumbers.first()).toBeVisible();
  });

  test('multi-cursor: Alt+click adds a cursor and typing edits both lines in one event', async ({ page }) => {
    await openEditorPage(page);
    await open(page, docOpen({ content: 'first\nsecond\n' }), 1);
    await focusEditor(page);
    await page.keyboard.press(DOCUMENT_START);
    const second = page.locator('.view-line').nth(1);
    const box = await second.boundingBox();
    if (box === null) throw new Error('no second line');
    await page.keyboard.down('Alt');
    await page.mouse.click(box.x + 1, box.y + box.height / 2);
    await page.keyboard.up('Alt');
    await page.keyboard.insertText('>');
    await expect.poll(async () => (await changes(page)).length).toBe(1);
    const [event] = await changes(page);
    expect(event?.changes).toEqual([
      { range: { startLine: 2, startColumn: 1, endLine: 2, endColumn: 1 }, text: '>' },
      { range: { startLine: 1, startColumn: 1, endLine: 1, endColumn: 1 }, text: '>' },
    ]);
  });

  test('LaTeX, Markdown and JSON get syntax highlighting', async ({ page }) => {
    await openEditorPage(page);
    const tokenClasses = async (): Promise<number> =>
      page.locator('.view-lines span[class^="mtk"]').evaluateAll((spans: Element[]) => new Set(spans.map((s) => s.getAttribute('class') ?? '')).size);
    await open(page, docOpen({ languageId: 'latex', content: '\\section{Intro} % note\n$x^2$ text\n' }), 1);
    await expect.poll(tokenClasses).toBeGreaterThan(2);
    await open(page, docOpen({ languageId: 'markdown', content: '# Title\n\n**bold** `code`\n' }), 2);
    await expect.poll(tokenClasses).toBeGreaterThan(2);
    await open(page, docOpen({ languageId: 'json', content: '{ "key": "value", "n": 1, "b": true }\n' }), 3);
    await expect.poll(tokenClasses).toBeGreaterThan(2);
  });

  test('the editor worker loads from the app origin', async ({ page }) => {
    const env = await openEditorPage(page);
    const workers: string[] = [];
    page.on('worker', (w) => workers.push(w.url()));
    await open(page, docOpen({ content: 'unicode space and word word\n' }), 1);
    await focusEditor(page);
    // The unicode highlighter and word highlighter both run in the editor worker.
    await expect.poll(() => workers.length).toBeGreaterThan(0);
    expect(workers.every((u) => u.startsWith('https://app.folio.invalid/'))).toBe(true);
    expect(env.errors).toEqual([]);
    expect(env.blocked).toEqual([]);
  });

  test('50 MB document: open time page-side, then a flush hash over all of it', async ({ page }) => {
    test.setTimeout(240_000);
    await openEditorPage(page);
    const timing = await page.evaluate(async () => {
      const line = 'The quick brown fox jumps over the lazy dog 0123456789 abcdefghijklmnopqrstuvwxyz\r\n';
      const content = line.repeat(Math.ceil((50 * 1024 * 1024) / line.length));
      const started = performance.now();
      const reply = await window.__folioHost.request('doc.open', { docId: 'big', displayName: 'big.txt', languageId: 'plaintext', newLineEol: 'crlf', content, version: 1, readOnly: false });
      const answered = performance.now();
      await new Promise<void>((done) => {
        const check = (): void => {
          if (document.documentElement.dataset['folioRenderState'] === 'complete' && document.documentElement.dataset['folioRenderSeq'] === '1') done();
          else requestAnimationFrame(check);
        };
        check();
      });
      const rendered = performance.now();
      const mark = (name: string): number => performance.getEntriesByName(name).at(-1)?.startTime ?? Number.NaN;
      return {
        length: content.length,
        reply,
        hostRoundTripMs: answered - started,
        hostToRenderedMs: rendered - started,
        pageModelMs: mark('folio:doc.open:model') - mark('folio:doc.open:start'),
        pageOpenToRenderedMs: mark('folio:doc.open:rendered') - mark('folio:doc.open:start'),
      };
    });
    expect(timing.reply.payload).toEqual({ version: 1 });
    expect(timing.length).toBeGreaterThanOrEqual(50 * 1024 * 1024);
    test.info().annotations.push({ type: '50MB', description: JSON.stringify({ ...timing, reply: undefined }) });
    console.log(`[50MB] ${JSON.stringify({ ...timing, reply: undefined })}`);
    await expect(page.locator('.view-lines')).toContainText('The quick brown fox');

    const flushStarted = Date.now();
    const flush = await request(page, 'doc.flush', { docId: 'big' });
    const flushMs = Date.now() - flushStarted;
    const expected = await page.evaluate(async () => {
      const line = 'The quick brown fox jumps over the lazy dog 0123456789 abcdefghijklmnopqrstuvwxyz\n';
      const lf = line.repeat(Math.ceil((50 * 1024 * 1024) / (line.length + 1)));
      const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(lf));
      return { lfSha256: Array.from(new Uint8Array(digest), (b) => b.toString(16).padStart(2, '0')).join(''), length: lf.length };
    });
    expect(flush.payload).toEqual({ version: 1, ...expected });
    console.log(`[50MB] flushMs=${String(flushMs)}`);
  });
});
