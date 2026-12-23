/**
 * Loads a picture into an `<img>` that is not in the page (ADR 0875). Its size is checked before anything decodes it: a small file can
 * claim a size that takes gigabytes. The host checked the size too, but the file may have been written again since.
 *
 * An `<img>` is also what makes an SVG harmless: the browser runs no script in it and loads nothing it refers to.
 */

/**
 * The most pixels a picture may have (about 400 MB decoded). The same number as `RasterImage.MaxPixels` in Folio.Core; a unit test
 * compares them.
 */
export const MAX_PIXELS = 100_000_000;

export interface LoadedPicture {
  readonly element: HTMLImageElement;
  readonly width: number;
  readonly height: number;
}

export type PictureResult = LoadedPicture | { readonly failure: 'broken' } | { readonly failure: 'tooManyPixels'; readonly width: number; readonly height: number };

export async function loadPicture(doc: Document, url: string): Promise<PictureResult> {
  const element = doc.createElement('img');
  const loaded = await new Promise<boolean>((resolve) => {
    element.addEventListener('load', () => {
      resolve(true);
    });
    element.addEventListener('error', () => {
      resolve(false);
    });
    element.src = url;
  });
  const { naturalWidth: width, naturalHeight: height } = element;
  if (!loaded || width === 0 || height === 0) return { failure: 'broken' };
  if (width * height > MAX_PIXELS) {
    element.removeAttribute('src');
    return { failure: 'tooManyPixels', width, height };
  }

  try {
    await element.decode();
  } catch {
    return { failure: 'broken' };
  }

  return { element, width, height };
}

/** `text` as an address for an `<img>`. A `data:` address and not a `blob:` one: the browser never opens it as a page of its own. */
export function svgAddress(text: string): string {
  const wellFormed = new TextDecoder().decode(new TextEncoder().encode(text)); // half a character would make the next call throw
  return `data:image/svg+xml;charset=utf-8,${encodeURIComponent(wellFormed)}`;
}
