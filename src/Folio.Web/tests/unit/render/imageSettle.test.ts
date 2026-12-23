// @vitest-environment jsdom
// Images are part of render-complete (ARCHITECTURE 10.1, folio-7aq.18): the preview stays pending until the
// images of the newest render loaded or failed. jsdom does not load images, so `complete` is scripted.
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import type { RenderCompletedPayload } from '../../../src/bridge/protocol';
import { IMAGE_CHECK_MS, unsettledImages, whenImagesSettled } from '../../../src/render/imageSettle';
import { LivePreview, type RenderBackend } from '../../../src/render/preview';
import { MarkdownRenderer, type RenderRequest, type RenderResponse } from '../../../src/render/renderer';

let renderer: MarkdownRenderer;
beforeAll(async () => {
  renderer = new MarkdownRenderer();
  await renderer.renderAsync({ id: 0, text: 'x', baseId: null });
});

/** Images count as loading until the test says otherwise. */
const loading = new WeakSet<HTMLImageElement>();
const released = new WeakSet<HTMLImageElement>();
let everyImageLoading = false;
const original = Object.getOwnPropertyDescriptor(HTMLImageElement.prototype, 'complete');
function installLoadingImages(): void {
  Object.defineProperty(HTMLImageElement.prototype, 'complete', {
    configurable: true,
    get(this: HTMLImageElement) {
      return released.has(this) || !(loading.has(this) || everyImageLoading);
    },
  });
}

afterEach(() => {
  everyImageLoading = false;
  vi.useRealTimers();
  if (original !== undefined) Object.defineProperty(HTMLImageElement.prototype, 'complete', original);
  else Reflect.deleteProperty(HTMLImageElement.prototype, 'complete');
});

function image(src: string | null, isLoading: boolean): HTMLImageElement {
  const img = document.createElement('img');
  if (src !== null) img.setAttribute('src', src);
  if (isLoading) loading.add(img);
  return img;
}

describe('whenImagesSettled', () => {
  it('is synchronous when no image is loading (none, loaded, or without a source)', () => {
    installLoadingImages();
    const root = document.createElement('div');
    expect(whenImagesSettled(root)).toBeUndefined();
    root.append(image('a.png', false), image(null, true));
    expect(unsettledImages(root)).toHaveLength(0);
    expect(whenImagesSettled(root)).toBeUndefined();
  });

  it('waits for every loading image to load or fail', async () => {
    installLoadingImages();
    const root = document.createElement('div');
    const a = image('a.png', true);
    const b = image('b.png', true);
    root.append(a, b);
    let done = false;
    void whenImagesSettled(root)?.then(() => (done = true));
    await Promise.resolve();
    expect(done).toBe(false);
    a.dispatchEvent(new Event('load'));
    await Promise.resolve();
    expect(done).toBe(false);
    b.dispatchEvent(new Event('error'));
    await vi.waitFor(() => {
      expect(done).toBe(true);
    });
  });

  it('sees an image that finished without an event, as WebKit does for a refused request', async () => {
    vi.useFakeTimers();
    installLoadingImages();
    const root = document.createElement('div');
    const a = image('a.png', true);
    const b = image('b.png', true);
    root.append(a, b);
    let done = false;
    void whenImagesSettled(root)?.then(() => (done = true));
    released.add(a);
    await vi.advanceTimersByTimeAsync(1000);
    a.dispatchEvent(new Event('error')); // late: `a` counts once
    await vi.advanceTimersByTimeAsync(1000);
    expect(done).toBe(false);
    released.add(b);
    await vi.advanceTimersByTimeAsync(IMAGE_CHECK_MS);
    expect(done).toBe(true);
    expect(vi.getTimerCount()).toBe(0);
  });

  it('gives up after the timeout so one stuck request cannot hold the page pending', async () => {
    vi.useFakeTimers();
    installLoadingImages();
    const root = document.createElement('div');
    root.append(image('a.png', true));
    let done = false;
    void whenImagesSettled(root, 500)?.then(() => (done = true));
    await vi.advanceTimersByTimeAsync(499);
    expect(done).toBe(false);
    await vi.advanceTimersByTimeAsync(2);
    expect(done).toBe(true);
  });
});

describe('LivePreview and images', () => {
  class Backend implements RenderBackend {
    render(request: RenderRequest): Promise<RenderResponse> {
      return renderer.renderAsync(request);
    }
    dispose(): void {}
  }

  it('reports render.completed only after the images of the render settled', async () => {
    installLoadingImages();
    everyImageLoading = true;
    const base = 'https://doc-0123456789abcdef.folio.invalid/';
    const root = document.createElement('div');
    document.body.replaceChildren(root);
    const completed: RenderCompletedPayload[] = [];
    const pending: boolean[] = [];
    const preview = new LivePreview({ root, backend: new Backend(), emit: (p) => completed.push(p), setPending: (p) => pending.push(p), schedule: (fn) => { fn(); } });
    preview.setContentPolicy('d', { resourceBase: base, remoteAllowed: false });
    preview.setMode('rendered');
    preview.open({ docId: 'd', seq: 1, version: 1, languageId: 'markdown', getText: () => '# T\n\n![a](images/a.png)\n' });
    await vi.waitFor(() => {
      expect(root.querySelector('img')?.getAttribute('src')).toBe(`${base}images/a.png`);
    });
    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(completed).toEqual([]);
    expect(pending.at(-1)).toBe(true);
    const img = root.querySelector('img');
    if (img === null) throw new Error('no image');
    loading.delete(img);
    released.add(img);
    img.dispatchEvent(new Event('error'));
    await vi.waitFor(() => {
      expect(completed).toHaveLength(1);
    });
    expect(completed[0]).toEqual(expect.objectContaining({ docId: 'd', version: 1, blockErrors: 0 }));
    expect(pending.at(-1)).toBe(false);
    preview.dispose();
  });
});
