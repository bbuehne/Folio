// @vitest-environment jsdom
// jsdom, like preview.test.ts: the preview builds blocks through DOMPurify, which needs jsdom (ADR 0230).
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { showBlockError } from '../../../src/render/asyncBlockHost';
import { LivePreview, type PreviewDocument, type RenderBackend } from '../../../src/render/preview';
import { MarkdownRenderer, type RenderRequest, type RenderResponse } from '../../../src/render/renderer';
import { MAX_PROBLEM_TEXT, MAX_PROBLEMS, scanRenderProblems } from '../../../src/render/renderReport';

/** render.report (folio-8mi, ADR 0713): the problem list read from the preview DOM, and LivePreview.report. */

function html(markup: string): HTMLElement {
  const root = document.createElement('article');
  root.innerHTML = markup;
  return root;
}

const never = (): boolean => false;

describe('scanRenderProblems', () => {
  it('reports a math error box with its message, formula and the line of its element', () => {
    const root = html(
      '<div class="folio-math folio-math-display folio-block-error" data-folio-block="math" data-source-start="7" data-source-end="9">' +
        '<span class="folio-block-error-title">Math error</span> KaTeX parse error: Expected group after \'^\' <code class="folio-block-error-source">x^</code></div>',
    );
    expect(scanRenderProblems(root, never)).toEqual({
      problems: [{ kind: 'math', line: 7, message: "KaTeX parse error: Expected group after '^'", source: 'x^' }],
      omitted: 0,
    });
  });

  it('gives an inline error the line of its paragraph', () => {
    const root = html(
      '<p data-source-start="3" data-source-end="3">see <span class="folio-math folio-math-inline folio-block-error" data-folio-block="math">' +
        '<span class="folio-block-error-title">Math error</span> bad <code class="folio-block-error-source">\\frac{</code></span></p>',
    );
    expect(scanRenderProblems(root, never).problems).toEqual([{ kind: 'math', line: 3, message: 'bad', source: '\\frac{' }]);
  });

  it('reports a Mermaid block the page replaced with an error box, by its kind and line', () => {
    const root = html('<div class="folio-mermaid" data-folio-block="mermaid" data-source-start="12" data-source-end="15"><pre>graph TD; A--></pre></div>');
    showBlockError(root.querySelector('div') as HTMLElement, 'mermaid', 'Parse error on line 1: Expecting NODE');
    expect(scanRenderProblems(root, never).problems).toEqual([{ kind: 'mermaid', line: 12, message: 'Parse error on line 1: Expecting NODE' }]);
  });

  it('reports remote images left out, images outside the folder, images that did not load and refused links', () => {
    const root = html(
      '<p data-source-start="2"><img alt="r" class="folio-blocked-image" data-folio-remote-src="https://example.com/a.png"></p>' +
        '<p data-source-start="4"><img alt="o" class="folio-blocked-image" data-folio-blocked-src="../../secret.png" title="Outside the document folder"></p>' +
        '<p data-source-start="6"><img alt="m" src="https://doc.folio.invalid/missing.png"></p>' +
        '<p data-source-start="8"><img alt="ok" src="https://doc.folio.invalid/ok.png"></p>' +
        '<p data-source-start="10"><a data-folio-blocked-href="javascript:alert(1)">x</a></p>',
    );
    const failed = (img: HTMLImageElement): boolean => img.getAttribute('src')?.endsWith('missing.png') === true;
    expect(scanRenderProblems(root, failed).problems).toEqual([
      { kind: 'image', line: 2, message: 'Remote image left out: remote content is not allowed for this document.', source: 'https://example.com/a.png' },
      { kind: 'image', line: 4, message: 'Outside the document folder', source: '../../secret.png' },
      { kind: 'image', line: 6, message: 'The image could not be loaded (the file is missing or is not an image).', source: 'https://doc.folio.invalid/missing.png' },
      { kind: 'link', line: 10, message: 'Link refused: Folio follows only web, mail and document links.', source: 'javascript:alert(1)' },
    ]);
  });

  it('sorts by line, keeps document order on ties, puts problems without a line last, and reports a nested box once', () => {
    const root = html(
      '<span class="folio-block-error" data-folio-block="math"><span class="folio-block-error-title">Math error</span> no line</span>' +
        '<div data-source-start="9" class="folio-block-error" data-folio-block="vega"><span class="folio-block-error-title">Vega error</span> second' +
        '<span class="folio-block-error"><span class="folio-block-error-title">Math error</span> nested copy</span></div>' +
        '<div data-source-start="5" class="folio-block-error" data-folio-block="map"><span class="folio-block-error-title">Map error</span> first</div>',
    );
    expect(scanRenderProblems(root, never).problems.map((p) => [p.kind, p.line, p.message])).toEqual([
      ['map', 5, 'first'],
      ['vega', 9, 'second nested copy'],
      ['math', undefined, 'no line'],
    ]);
  });

  it('cuts long text and caps the list, counting the rest', () => {
    const long = 'x'.repeat(MAX_PROBLEM_TEXT + 50);
    const boxes = Array.from({ length: MAX_PROBLEMS + 3 }, (_, i) => `<p data-source-start="${String(i + 1)}" class="folio-block-error">${long}</p>`);
    const result = scanRenderProblems(html(boxes.join('')), never);
    expect(result.problems).toHaveLength(MAX_PROBLEMS);
    expect(result.omitted).toBe(3);
    expect(result.problems[0]?.message).toHaveLength(MAX_PROBLEM_TEXT + 1);
    expect(result.problems[0]?.kind).toBe('block');
  });

  it('ignores an unexpected data-folio-block value rather than echoing it as a kind', () => {
    const root = html('<div class="folio-block-error" data-folio-block="Not A Kind!"><span class="folio-block-error-title">Error</span> m</div>');
    expect(scanRenderProblems(root, never).problems[0]?.kind).toBe('block');
  });
});

/** The real renderer behind promises the test answers (as in preview.test.ts). */
class ManualBackend implements RenderBackend {
  readonly renderer = new MarkdownRenderer();
  readonly #waiting: { request: RenderRequest; resolve: (r: RenderResponse) => void; reject: (e: Error) => void }[] = [];

  render(request: RenderRequest): Promise<RenderResponse> {
    return new Promise((resolve, reject) => this.#waiting.push({ request, resolve, reject }));
  }

  async answer(): Promise<void> {
    const next = this.#waiting.shift();
    if (next === undefined) throw new Error('nothing in flight');
    next.resolve(this.renderer.render(next.request));
    await Promise.resolve();
    await Promise.resolve();
  }

  async fail(message: string): Promise<void> {
    const next = this.#waiting.shift();
    if (next === undefined) throw new Error('nothing in flight');
    next.reject(new Error(message));
    await Promise.resolve();
    await Promise.resolve();
  }

  dispose(): void {
    // nothing to free
  }
}

function setup(): { backend: ManualBackend; preview: LivePreview } {
  document.body.replaceChildren();
  const root = document.createElement('div');
  document.body.append(root);
  const backend = new ManualBackend();
  const preview = new LivePreview({
    root,
    backend,
    emit: () => undefined,
    setPending: () => undefined,
    schedule: (fn) => {
      fn();
    },
  });
  return { backend, preview };
}

function doc(text: string, version = 1): PreviewDocument {
  return { docId: 'd1', seq: 1, version, languageId: 'markdown', getText: () => text };
}

describe('LivePreview.report', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    Object.defineProperty(HTMLImageElement.prototype, 'complete', { configurable: true, get: () => true });
  });

  afterEach(() => {
    vi.useRealTimers();
    Reflect.deleteProperty(HTMLImageElement.prototype, 'complete');
  });

  it('says hidden in raw mode and reports nothing', async () => {
    const { preview } = setup();
    preview.open(doc('$$\\frac{$$\n'));
    await vi.runAllTimersAsync();
    expect(preview.report('d1', never)).toEqual({ state: 'hidden', blockErrors: 0, remoteBlocked: 0, problems: [], problemsOmitted: 0 });
  });

  it('says pending while the render runs, then complete with the math error and the blocked remote image', async () => {
    const { backend, preview } = setup();
    preview.open(doc('# T\n\n$$\n\\frac{1}{\n$$\n\n![remote](https://example.com/x.png)\n', 3));
    preview.setMode('rendered');
    await vi.runAllTimersAsync();
    expect(preview.report('d1', never).state).toBe('pending');

    await backend.answer();
    await vi.runAllTimersAsync();
    const report = preview.report('d1', never);
    expect(report).toMatchObject({ state: 'complete', version: 3, blockErrors: 1, remoteBlocked: 1, problemsOmitted: 0 });
    expect(report.problems.map((p) => [p.kind, p.line])).toEqual([
      ['math', 3],
      ['image', 7],
    ]);
    expect(report.problems[0]?.source).toContain('\\frac{1}{');
    expect(report.problems[1]?.source).toBe('https://example.com/x.png');
  });

  it('reports a failed render as a notice with one render problem', async () => {
    const { backend, preview } = setup();
    preview.open(doc('# T\n'));
    preview.setMode('split');
    await vi.runAllTimersAsync();
    await backend.fail('worker crashed');
    await vi.runAllTimersAsync();
    const report = preview.report('d1', never);
    expect(report.state).toBe('notice');
    expect(report.notice).toContain('worker crashed');
    expect(report.problems).toEqual([{ kind: 'render', message: report.notice }]);
  });

  it('says pending for a document the preview does not show', async () => {
    const { backend, preview } = setup();
    preview.open(doc('# T\n'));
    preview.setMode('rendered');
    await vi.runAllTimersAsync();
    await backend.answer();
    await vi.runAllTimersAsync();
    expect(preview.report('other', never)).toMatchObject({ state: 'pending', blockErrors: 0, remoteBlocked: 0 });
  });
});
