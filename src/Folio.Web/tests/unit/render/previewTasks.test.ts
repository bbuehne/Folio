// @vitest-environment jsdom
// Clickable task checkboxes in the live preview (folio-7aq.12, ADR 0280-0283): which boxes are enabled,
// what a click asks the editor for, refusal of a stale preview, and the offsets surviving a keyed patch.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { TaskToggleOutcome, TaskToggleRequest } from '../../../src/editor/taskToggle';
import { LivePreview, type PreviewDocument, type RenderBackend } from '../../../src/render/preview';
import { MarkdownRenderer, type RenderRequest, type RenderResponse } from '../../../src/render/renderer';

class Backend implements RenderBackend {
  readonly renderer = new MarkdownRenderer();
  render(request: RenderRequest): Promise<RenderResponse> {
    return Promise.resolve(this.renderer.render(request));
  }

  dispose(): void {
    // nothing to release
  }
}

const SOURCE = '# Tasks\n\n- [ ] one\n- [x] two\n  - [ ] nested\n\ntext <input type="checkbox" disabled> raw\n';

function doc(text: string, version: number, readOnly: boolean | undefined): PreviewDocument {
  return { docId: 'd1', seq: 1, version, languageId: 'markdown', getText: () => text, ...(readOnly === undefined ? {} : { readOnly }) };
}

interface Setup {
  root: HTMLElement;
  preview: LivePreview;
  requests: TaskToggleRequest[];
  answer: { outcome: TaskToggleOutcome };
}

function setup(withHandler = true): Setup {
  document.body.replaceChildren();
  const root = document.createElement('div');
  document.body.append(root);
  const requests: TaskToggleRequest[] = [];
  const answer: { outcome: TaskToggleOutcome } = { outcome: { toggled: true, checked: true } };
  const preview = new LivePreview({
    root,
    backend: new Backend(),
    emit: () => undefined,
    setPending: () => undefined,
    schedule: (fn) => {
      fn();
    },
    ...(withHandler
      ? {
          toggleTask: (request: TaskToggleRequest): TaskToggleOutcome => {
            requests.push(request);
            return answer.outcome;
          },
        }
      : {}),
  });
  return { root, preview, requests, answer };
}

const boxes = (root: HTMLElement): HTMLInputElement[] => [...root.querySelectorAll<HTMLInputElement>('.folio-markdown input')];
const taskBoxes = (root: HTMLElement): HTMLInputElement[] => boxes(root).filter((b) => b.hasAttribute('data-task-marker'));

async function shown(s: Setup, readOnly: boolean | undefined, version = 1, text = SOURCE): Promise<void> {
  s.preview.setMode('rendered');
  s.preview.open(doc(text, version, readOnly));
  await vi.runAllTimersAsync();
}

beforeEach(() => {
  vi.useFakeTimers();
});

afterEach(() => {
  vi.useRealTimers();
});

describe('task checkboxes in the preview', () => {
  it('enables only the worker-marked checkboxes of a writable document; a raw checkbox stays disabled', async () => {
    const s = setup();
    await shown(s, false);
    const marked = taskBoxes(s.root);
    expect(marked).toHaveLength(3);
    expect(marked.every((b) => !b.disabled)).toBe(true);
    const raw = boxes(s.root).filter((b) => !b.hasAttribute('data-task-marker'));
    expect(raw).toHaveLength(1);
    expect(raw[0]?.disabled).toBe(true);
  });

  it('keeps every checkbox disabled for a read-only document, without a handler, and in raw mode', async () => {
    const readOnly = setup();
    await shown(readOnly, true);
    expect(boxes(readOnly.root).every((b) => b.disabled)).toBe(true);

    const unknown = setup();
    await shown(unknown, undefined);
    expect(boxes(unknown.root).every((b) => b.disabled)).toBe(true);

    const noHandler = setup(false);
    await shown(noHandler, false);
    expect(boxes(noHandler.root).every((b) => b.disabled)).toBe(true);

    const raw = setup();
    await shown(raw, false);
    raw.preview.setMode('raw');
    expect(boxes(raw.root).every((b) => b.disabled)).toBe(true);
    raw.preview.setMode('split');
    expect(taskBoxes(raw.root).every((b) => !b.disabled)).toBe(true);
  });

  it('follows a read-only change without rendering again', async () => {
    const s = setup();
    await shown(s, false);
    s.preview.readOnlyChanged(doc(SOURCE, 1, true));
    expect(boxes(s.root).every((b) => b.disabled)).toBe(true);
    s.preview.readOnlyChanged(doc(SOURCE, 1, false));
    expect(taskBoxes(s.root).every((b) => !b.disabled)).toBe(true);
  });

  it('gives each checkbox an accessible name from its item text', async () => {
    const s = setup();
    await shown(s, false);
    expect(taskBoxes(s.root)[0]?.getAttribute('aria-label')).toBe('one');
  });

  it('asks the editor to toggle the clicked marker, shows the version and state, and never flips the box itself', async () => {
    const s = setup();
    await shown(s, false, 7);
    const [first, second] = taskBoxes(s.root);
    first?.click();
    second?.click();
    expect(s.requests).toEqual([
      { docId: 'd1', version: 7, offset: SOURCE.indexOf('[ ] one'), checked: false },
      { docId: 'd1', version: 7, offset: SOURCE.indexOf('[x] two'), checked: true },
    ]);
    expect(first?.checked).toBe(false);
    expect(second?.checked).toBe(true);
  });

  it('refuses a click while the preview lags the document, and renders the newest text instead', async () => {
    const s = setup();
    await shown(s, false, 1);
    s.preview.changed(doc('new first line\n\n' + SOURCE, 2, false)); // render is scheduled, not applied yet
    taskBoxes(s.root)[0]?.click();
    expect(s.requests).toEqual([]);
    await vi.runAllTimersAsync();
    expect(taskBoxes(s.root)[0]?.getAttribute('data-task-marker')).toBe(String(SOURCE.indexOf('[ ] one') + 'new first line\n\n'.length));
  });

  it('accepts a click while only the content policy changed: the text and its offsets are the same', async () => {
    // Regression (folio-7aq.12 merge): the host sends content.policy right after the first render; a click
    // before that re-render ran was refused and lost although the markers were still right.
    const s = setup();
    await shown(s, false, 3);
    s.preview.setContentPolicy('d1', { resourceBase: 'https://doc-0123456789abcdef.folio.invalid/', remoteAllowed: false });
    taskBoxes(s.root)[0]?.click();
    expect(s.requests).toEqual([{ docId: 'd1', version: 3, offset: SOURCE.indexOf('[ ] one'), checked: false }]);
  });

  it('accepts a click while the same text renders again for another threshold: the mounted offsets are still right', async () => {
    // folio-6e8: a re-render of unchanged text (settings.changed with a new preview threshold, a refused toggle) cleared
    // what the preview "shows" until the worker answered, and a click in that window was refused and lost.
    const held: (() => void)[] = [];
    const renderer = new MarkdownRenderer();
    const backend: RenderBackend = {
      render: (request) =>
        new Promise((resolve) => {
          held.push(() => {
            resolve(renderer.render(request));
          });
        }),
      dispose: () => undefined,
    };
    const requests: TaskToggleRequest[] = [];
    const reports: string[] = [];
    document.body.replaceChildren();
    const root = document.createElement('div');
    document.body.append(root);
    const preview = new LivePreview({
      root,
      backend,
      emit: () => undefined,
      setPending: () => undefined,
      schedule: (fn) => {
        fn();
      },
      toggleTask: (request) => {
        requests.push(request);
        return { toggled: true, checked: true };
      },
      reportTaskClick: (message) => reports.push(message),
    });
    preview.setMode('rendered');
    preview.open(doc(SOURCE, 4, false));
    await vi.runAllTimersAsync();
    held.shift()?.();
    await vi.runAllTimersAsync();
    expect(taskBoxes(root)).toHaveLength(3);

    preview.setThresholdBytes(64 * 1024); // the same text is rendered again; the worker has not answered yet
    await vi.runAllTimersAsync();
    expect(held).toHaveLength(1);
    taskBoxes(root)[0]?.click();
    expect(requests).toEqual([{ docId: 'd1', version: 4, offset: SOURCE.indexOf('[ ] one'), checked: false }]);
    expect(reports).toEqual([]);
  });

  it('reports why a click did not become an edit', async () => {
    const reports: string[] = [];
    document.body.replaceChildren();
    const root = document.createElement('div');
    document.body.append(root);
    let outcome: TaskToggleOutcome = { toggled: false, reason: 'stale-preview' };
    const reporting = new LivePreview({
      root,
      backend: new Backend(),
      emit: () => undefined,
      setPending: () => undefined,
      schedule: (fn) => {
        fn();
      },
      toggleTask: () => outcome,
      reportTaskClick: (message) => reports.push(message),
    });
    reporting.setMode('rendered');
    reporting.open(doc(SOURCE, 1, false));
    await vi.runAllTimersAsync();

    taskBoxes(root)[0]?.click();
    expect(reports.at(-1)).toContain('refused by the editor: stale-preview');

    await vi.runAllTimersAsync();
    reporting.changed(doc('x\n\n' + SOURCE, 2, false)); // scheduled, not rendered yet
    taskBoxes(root)[0]?.click();
    expect(reports.at(-1)).toContain('the preview shows open 1 version 1, the document is at open 1 version 2');

    await vi.runAllTimersAsync();
    outcome = { toggled: true, checked: true };
    const count = reports.length;
    taskBoxes(root)[0]?.click();
    expect(reports).toHaveLength(count); // an applied toggle reports nothing
  });

  it('draws the preview again when the editor refuses a toggle, and leaves it alone for read-only', async () => {
    const s = setup();
    await shown(s, false);
    const firstRender = s.preview.lastRender?.id;
    s.answer.outcome = { toggled: false, reason: 'stale-preview' };
    taskBoxes(s.root)[0]?.click();
    await vi.runAllTimersAsync();
    expect(s.preview.lastRender?.id).not.toBe(firstRender);

    const again = s.preview.lastRender?.id;
    s.answer.outcome = { toggled: false, reason: 'read-only' };
    taskBoxes(s.root)[0]?.click();
    await vi.runAllTimersAsync();
    expect(s.preview.lastRender?.id).toBe(again);
  });

  it('does not ask for a toggle when the document is read-only, even if the box is clicked programmatically', async () => {
    const s = setup();
    await shown(s, true);
    taskBoxes(s.root)[0]?.click();
    expect(s.requests).toEqual([]);
  });

  it('shows the new state after the edit arrives, and moves the offsets of kept blocks with the text', async () => {
    const s = setup();
    await shown(s, false, 1);
    const edited = SOURCE.replace('[ ] one', '[x] one');
    s.preview.changed(doc(edited, 2, false));
    await vi.runAllTimersAsync();
    expect(taskBoxes(s.root)[0]?.hasAttribute('checked')).toBe(true);

    const shifted = 'x\n\n' + edited;
    s.preview.changed(doc(shifted, 3, false));
    await vi.runAllTimersAsync();
    expect(taskBoxes(s.root).map((b) => shifted.slice(Number(b.getAttribute('data-task-marker')), Number(b.getAttribute('data-task-marker')) + 3))).toEqual(['[x]', '[x]', '[ ]']);
  });

  it('puts focus back on the same checkbox after a re-render replaced it', async () => {
    const s = setup();
    await shown(s, false, 1);
    const box = taskBoxes(s.root)[0];
    box?.focus();
    expect(document.activeElement).toBe(box);
    const edited = SOURCE.replace('[ ] one', '[x] one');
    s.preview.changed(doc(edited, 2, false));
    await vi.runAllTimersAsync();
    const now = taskBoxes(s.root)[0];
    expect(now).not.toBe(box);
    expect(document.activeElement).toBe(now);
  });
});
