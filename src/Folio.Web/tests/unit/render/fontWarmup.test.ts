// The preview font warm-up (folio-3h5, ADR 0807): a hidden sample laid out in parts, each removed in its own task.
import { afterEach, describe, expect, it, vi } from 'vitest';
import { FONT_WARMUP_PARTS, warmPreviewFontsWhenIdle } from '../../../src/render/fontWarmup';

function pane(): HTMLElement {
  const el = document.createElement('div');
  el.className = 'folio-pane folio-pane-preview';
  el.style.display = 'none';
  document.body.appendChild(el);
  return el;
}

/** Records a copy of every sample at the moment its layout is forced. */
function recordSamples(p: HTMLElement): { host: HTMLElement; inPane: boolean }[] {
  const seen: { host: HTMLElement; inPane: boolean }[] = [];
  vi.spyOn(HTMLElement.prototype, 'getBoundingClientRect').mockImplementation(function (this: HTMLElement) {
    if (this.dataset['folioFontWarmup'] !== undefined) seen.push({ host: this.cloneNode(true) as HTMLElement, inPane: p.contains(this) });
    return new DOMRect();
  });
  return seen;
}

afterEach(() => {
  document.body.replaceChildren();
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
});

describe('warmPreviewFontsWhenIdle', () => {
  it('lays out hidden samples with the pane classes outside the pane and removes them again', async () => {
    const p = pane();
    const seen = recordSamples(p);
    await warmPreviewFontsWhenIdle(p);
    expect(seen).toHaveLength(FONT_WARMUP_PARTS);
    for (const { host, inPane } of seen) {
      expect(host.className).toBe('folio-pane folio-pane-preview');
      expect(host.getAttribute('aria-hidden')).toBe('true');
      expect(host.style.visibility).toBe('hidden');
      expect(inPane).toBe(false);
    }

    const tags = seen.flatMap(({ host }) => [...host.querySelectorAll('*')]).map((e) => e.tagName.toLowerCase());
    expect(tags).toEqual(expect.arrayContaining(['article', 'h1', 'p', 'strong', 'em', 'code', 'pre', 'table', 'th', 'td']));
    expect(document.querySelector('[data-folio-font-warmup]')).toBeNull();
    expect(document.body.children).toHaveLength(1);
  });

  it('shows the other scripts in every weight and slant, not only in body text', async () => {
    const p = pane();
    const seen = recordSamples(p);
    await warmPreviewFontsWhenIdle(p);
    for (const selector of ['p', 'strong', 'em', 'strong > em', 'h1', 'h2', 'h3', 'h4', 'h5', 'h6', 'p > code', '.fi', '.fb']) {
      const text = seen
        .flatMap(({ host }) => [...host.querySelectorAll(selector)])
        .map((e) => e.textContent)
        .join('');
      for (const sample of ['ABC', 'العربية', '日本語', '한국어', '📄']) expect(text, `${sample} in ${selector}`).toContain(sample);
    }
  });

  it('goes on in the next idle callback when the idle time is used up', async () => {
    const p = pane();
    const seen = recordSamples(p);
    const idle: { run: IdleRequestCallback; options: IdleRequestOptions | undefined }[] = [];
    vi.stubGlobal('requestIdleCallback', (run: IdleRequestCallback, options?: IdleRequestOptions) => idle.push({ run, options }));
    const done = warmPreviewFontsWhenIdle(p, 500);
    for (let i = 0; i < FONT_WARMUP_PARTS; i++) {
      expect(idle).toHaveLength(i + 1);
      expect(seen).toHaveLength(i);
      expect(idle[i]?.options).toEqual({ timeout: 500 });
      idle[i]?.run({ didTimeout: false, timeRemaining: () => 0 });
      await new Promise((resolve) => setTimeout(resolve, 0));
    }

    await done;
    expect(idle).toHaveLength(FONT_WARMUP_PARTS);
    expect(seen).toHaveLength(FONT_WARMUP_PARTS);
  });

  it('lays out several parts in one callback while it has idle time left', async () => {
    const seen = recordSamples(pane());
    const callbacks = vi.fn((run: IdleRequestCallback) => {
      const until = seen.length + 5;
      run({ didTimeout: false, timeRemaining: () => (seen.length < until ? 50 : 0) });
      return 1;
    });
    vi.stubGlobal('requestIdleCallback', callbacks);
    await warmPreviewFontsWhenIdle(document.body);
    expect(seen).toHaveLength(FONT_WARMUP_PARTS);
    expect(callbacks).toHaveBeenCalledTimes(Math.ceil(FONT_WARMUP_PARTS / 5));
  });
});
