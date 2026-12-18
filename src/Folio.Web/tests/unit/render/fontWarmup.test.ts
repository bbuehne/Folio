// The preview font warm-up (folio-3h5, ADR 0807): a hidden sample laid out once and removed in the same task.
import { afterEach, describe, expect, it, vi } from 'vitest';
import { warmPreviewFonts, warmPreviewFontsWhenIdle } from '../../../src/render/fontWarmup';

function pane(): HTMLElement {
  const el = document.createElement('div');
  el.className = 'folio-pane folio-pane-preview';
  el.style.display = 'none';
  document.body.appendChild(el);
  return el;
}

afterEach(() => {
  document.body.replaceChildren();
  vi.restoreAllMocks();
  vi.useRealTimers();
});

describe('warmPreviewFonts', () => {
  it('lays out a hidden sample with the pane classes outside the pane and removes it again', () => {
    const p = pane();
    const seen: { cls: string; hidden: string | null; visibility: string; inPane: boolean; tags: string[] }[] = [];
    vi.spyOn(HTMLElement.prototype, 'getBoundingClientRect').mockImplementation(function (this: HTMLElement) {
      if (this.dataset['folioFontWarmup'] !== undefined) {
        seen.push({
          cls: this.className,
          hidden: this.getAttribute('aria-hidden'),
          visibility: this.style.visibility,
          inPane: p.contains(this),
          tags: [...this.querySelectorAll('*')].map((e) => e.tagName.toLowerCase()),
        });
      }

      return new DOMRect();
    });
    warmPreviewFonts(p);
    expect(seen).toHaveLength(1);
    expect(seen[0]?.cls).toBe('folio-pane folio-pane-preview');
    expect(seen[0]?.hidden).toBe('true');
    expect(seen[0]?.visibility).toBe('hidden');
    expect(seen[0]?.inPane).toBe(false);
    expect(seen[0]?.tags).toEqual(expect.arrayContaining(['article', 'h1', 'p', 'strong', 'em', 'code', 'pre', 'table', 'th', 'td']));
    expect(document.querySelector('[data-folio-font-warmup]')).toBeNull();
    expect(document.body.children).toHaveLength(1);
  });

  it('runs once when idle', () => {
    vi.useFakeTimers();
    const p = pane();
    const options: (IdleRequestOptions | undefined)[] = [];
    const idle = vi.fn((cb: () => void, o?: IdleRequestOptions) => {
      options.push(o);
      cb();
      return 1;
    });
    vi.stubGlobal('requestIdleCallback', idle);
    try {
      warmPreviewFontsWhenIdle(p, 500);
      expect(idle).toHaveBeenCalledTimes(1);
      expect(options).toEqual([{ timeout: 500 }]);
      expect(document.querySelector('[data-folio-font-warmup]')).toBeNull();
    } finally {
      vi.unstubAllGlobals();
    }
  });
});
