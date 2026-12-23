/**
 * Waits for the images of the preview to load or fail (ARCHITECTURE 10.1, folio-7aq.18).
 *
 * The render-complete signal covers every image the render shows: a screenshot or a test that waited on
 * `data-folio-render-state="complete"` must not see an image half loaded. An image that fails counts as
 * settled (the browser shows its broken-image state). WebKit can finish an image whose request was refused without sending either
 * event, so `complete` is looked at as well (folio-kgc.12); a timeout bounds the rest, so one stuck request cannot keep the page
 * pending for ever. Images are not blocks and not errors of the render:
 * nothing is reported for them.
 */

export const DEFAULT_IMAGE_TIMEOUT_MS = 10_000;

/** How often images that sent no event are looked at. */
export const IMAGE_CHECK_MS = 100;

/** Images under `root` whose load has not finished. */
export function unsettledImages(root: Element): HTMLImageElement[] {
  const result: HTMLImageElement[] = [];
  for (const img of root.querySelectorAll('img')) {
    if (img.getAttribute('src') !== null && !img.complete) result.push(img);
  }

  return result;
}

/**
 * Resolves when every image under `root` that is still loading has loaded, failed, or `timeoutMs` passed.
 * Returns undefined (no promise) when nothing is loading, so the common render stays synchronous.
 */
export function whenImagesSettled(root: Element, timeoutMs: number = DEFAULT_IMAGE_TIMEOUT_MS): Promise<void> | undefined {
  const images = unsettledImages(root);
  if (images.length === 0) return undefined;
  return new Promise<void>((resolve) => {
    const left = new Set(images);
    const cleanups: (() => void)[] = [];
    const finish = (): void => {
      clearTimeout(timer);
      clearInterval(check);
      for (const c of cleanups) c();
      resolve();
    };
    const settled = (img: HTMLImageElement): void => {
      if (left.delete(img) && left.size === 0) finish();
    };
    const timer = setTimeout(finish, timeoutMs);
    const check = setInterval(() => {
      for (const img of [...left]) if (img.complete) settled(img);
    }, IMAGE_CHECK_MS);
    for (const img of images) {
      const done = (): void => {
        settled(img);
      };
      img.addEventListener('load', done, { once: true });
      img.addEventListener('error', done, { once: true });
      cleanups.push(() => {
        img.removeEventListener('load', done);
        img.removeEventListener('error', done);
      });
    }
  });
}
