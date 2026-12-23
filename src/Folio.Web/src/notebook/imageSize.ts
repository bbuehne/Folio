/**
 * The format and the size in pixels of a raster image, read from its header without decoding it (ADR 0875): a few kilobytes can ask for
 * gigabytes of pixels, so the size is known before the browser gets the image. DOM-free.
 */
export type RasterFormat = 'png' | 'jpeg' | 'gif' | 'webp';

export interface RasterInfo {
  readonly format: RasterFormat;
  readonly width: number;
  readonly height: number;
}

/** The image of `bytes` (its start is enough when it holds the header); undefined when it is not one of the four formats. */
export function rasterInfo(bytes: Uint8Array): RasterInfo | undefined {
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  const found = png(view) ?? gif(view) ?? webp(view) ?? jpeg(view);
  return found !== undefined && found.width > 0 && found.height > 0 ? found : undefined;
}

function ascii(view: DataView, at: number, text: string): boolean {
  if (at + text.length > view.byteLength) return false;
  for (let i = 0; i < text.length; i++) if (view.getUint8(at + i) !== text.charCodeAt(i)) return false;
  return true;
}

function png(view: DataView): RasterInfo | undefined {
  if (view.byteLength < 24 || view.getUint32(0) !== 0x89504e47 || view.getUint32(4) !== 0x0d0a1a0a || !ascii(view, 12, 'IHDR')) return undefined;
  return { format: 'png', width: view.getUint32(16), height: view.getUint32(20) };
}

/** The first picture may be larger than the screen the header names, and browsers then take the larger size. */
function gif(view: DataView): RasterInfo | undefined {
  if (!(ascii(view, 0, 'GIF87a') || ascii(view, 0, 'GIF89a')) || view.byteLength < 13) return undefined;
  const width = view.getUint16(6, true);
  const height = view.getUint16(8, true);
  const flags = view.getUint8(10);
  let at = 13 + ((flags & 0x80) !== 0 ? 3 << ((flags & 7) + 1) : 0);
  while (at + 1 < view.byteLength) {
    const block = view.getUint8(at);
    if (block === 0x2c && at + 9 <= view.byteLength) {
      return {
        format: 'gif',
        width: Math.max(width, view.getUint16(at + 1, true) + view.getUint16(at + 5, true)),
        height: Math.max(height, view.getUint16(at + 3, true) + view.getUint16(at + 7, true)),
      };
    }

    if (block !== 0x21) return undefined;
    at += 2;
    while (at < view.byteLength && view.getUint8(at) !== 0) at += view.getUint8(at) + 1;
    at++;
  }

  return undefined;
}

function webp(view: DataView): RasterInfo | undefined {
  if (!ascii(view, 0, 'RIFF') || !ascii(view, 8, 'WEBP') || view.byteLength < 30) return undefined;
  const u24 = (at: number): number => view.getUint16(at, true) | (view.getUint8(at + 2) << 16);
  if (ascii(view, 12, 'VP8X')) return { format: 'webp', width: u24(24) + 1, height: u24(27) + 1 };
  if (ascii(view, 12, 'VP8L') && view.getUint8(20) === 0x2f) {
    const bits = view.getUint32(21, true);
    return { format: 'webp', width: (bits & 0x3fff) + 1, height: ((bits >>> 14) & 0x3fff) + 1 };
  }

  if (ascii(view, 12, 'VP8 ') && u24(23) === 0x2a019d) return { format: 'webp', width: view.getUint16(26, true) & 0x3fff, height: view.getUint16(28, true) & 0x3fff };
  return undefined;
}

function jpeg(view: DataView): RasterInfo | undefined {
  if (view.byteLength < 4 || view.getUint16(0) !== 0xffd8) return undefined;
  let at = 2;
  while (at + 4 <= view.byteLength) {
    if (view.getUint8(at) !== 0xff) return undefined;
    const marker = view.getUint8(at + 1);
    if (marker === 0xff) {
      at++; // a fill byte
      continue;
    }

    if (marker === 0x01 || (marker >= 0xd0 && marker <= 0xd7)) {
      at += 2; // no length
      continue;
    }

    if (marker >= 0xc0 && marker <= 0xcf && marker !== 0xc4 && marker !== 0xc8 && marker !== 0xcc) {
      return at + 9 <= view.byteLength ? { format: 'jpeg', width: view.getUint16(at + 7), height: view.getUint16(at + 5) } : undefined;
    }

    if (marker === 0xda || marker === 0xd9) return undefined; // the picture data starts, or the file ends, without a size
    at += 2 + Math.max(2, view.getUint16(at + 2));
  }

  return undefined;
}
