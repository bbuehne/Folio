/**
 * Self-contained HTML export, the content half (folio-u6y.2, ADR 0600, 0601): turns a copy of rendered preview content
 * into what goes into the file. Works on any DOM (`Document` passed in), so Vitest runs it under jsdom.
 *
 * What changes between the preview and the file:
 * - App UI goes: the code block toolbar, the hidden sources of finished diagrams, charts and maps, every page-only
 *   attribute (source positions, block state, task offsets, the blocked-image markers).
 * - Nothing that could run or fetch survives, even though the preview's sanitizers already removed it: `script`,
 *   `iframe`, `object`, `embed`, `link`, `meta`, `base`, `form`, `style` outside SVG, every `on*` attribute, an SVG
 *   `href` that is not a fragment or `data:`, a `srcset`. This is defence in depth; the file's own CSP
 *   (`default-src 'none'`, `document.ts`) is the second wall.
 * - Images the preview loads (document folder, allowed remote) get a token in `src` that the host replaces with a
 *   `data:` URL (ADR 0601); inline `data:image/` images stay; blocked images stay as the preview shows them, the alt
 *   text in a dashed box, with their explaining `title`.
 * - Links: http, https, mailto and relative links are kept as they are; `#fragment` links point at the prefixed heading
 *   ids (`user-content-`), which the preview resolves by script.
 * - Task checkboxes are disabled (the file is not an editor).
 */
import type { ContentPolicy, ExportImage } from '../bridge/protocol';
import { toBridgeAddress } from '../bridge/documentAddress';
import { isInlineImage, isLoadableImageSrc } from '../render/urlPolicy';

/** Elements removed with their content wherever they appear (outside SVG `style`, see below). */
const DROPPED_ELEMENTS = ['script', 'noscript', 'iframe', 'frame', 'frameset', 'object', 'embed', 'applet', 'link', 'meta', 'base', 'form', 'template', 'portal'];

/** App UI inside rendered blocks. */
const APP_UI_SELECTOR = '.folio-code-tools';

/** The hidden sources of page-rendered blocks, removed once the block rendered. */
const SOURCE_SELECTOR = ':scope > pre.folio-mermaid-source, :scope > pre.folio-vega-source, :scope > pre.folio-map-source';

/**
 * Page-only attributes (exact names, plus every `data-source-*` position). `data-folio-block-state` stays: the block
 * styles select on it, and after the export render settled it is `done` or `error`, never `pending`.
 */
const PAGE_ATTRIBUTES = ['data-folio-page-error', 'data-folio-vega-spec', 'data-task-marker', 'data-folio-remote-src', 'data-folio-blocked-src', 'data-folio-code-action', 'data-folio-copied'];

function isPageAttribute(name: string): boolean {
  return name.startsWith('data-source-') || PAGE_ATTRIBUTES.includes(name);
}

const SVG_NS = 'http://www.w3.org/2000/svg';
const XLINK_NS = 'http://www.w3.org/1999/xlink';

/** A token for one image: `folio-export-image-<nonce>-<n>`. The nonce is 32 lowercase hex digits. */
export const IMAGE_TOKEN = /^folio-export-image-[0-9a-f]{32}-\d+$/;

/** A fresh nonce for one export (32 hex digits from the platform's random source). */
export function newNonce(random: (bytes: Uint8Array<ArrayBuffer>) => void = (b) => crypto.getRandomValues(b)): string {
  const bytes = new Uint8Array(16);
  random(bytes);
  return Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
}

export interface PreparedContent {
  /** The images whose bytes the host embeds, in document order. */
  readonly images: ExportImage[];
  /** Images that stay out of the file as the alt-text box (blocked in the preview). */
  readonly blockedImages: number;
  /** True when the content holds KaTeX output (its fonts must then be embedded). */
  readonly hasMath: boolean;
}

function removeAll(root: Element, selector: string): void {
  for (const el of [...root.querySelectorAll(selector)]) el.remove();
}

function isSvg(el: Element): boolean {
  return el.namespaceURI === SVG_NS;
}

/** True for a URL an SVG reference may keep: a same-document fragment or inline data. */
function isInertReference(value: string): boolean {
  const v = value.trim();
  return v.startsWith('#') || /^data:/i.test(v);
}

/**
 * Cleans `root` (a detached copy of the preview's article) in place for the file and replaces the `src` of every image the
 * preview loads with a token. `policy` is the one the content was rendered with.
 */
export function prepareContent(root: Element, policy: ContentPolicy, nonce: string): PreparedContent {
  if (!/^[0-9a-f]{32}$/.test(nonce)) throw new Error('The export nonce must be 32 lowercase hex digits.');
  // Dropped elements first, so nothing below looks inside them. A `style` element survives only inside SVG (Mermaid
  // writes its diagram styles there; its own sanitizer allowed them).
  removeAll(root, DROPPED_ELEMENTS.join(','));
  for (const style of [...root.querySelectorAll('style')]) {
    if (!isSvg(style)) style.remove();
  }

  removeAll(root, APP_UI_SELECTOR);
  for (const block of root.querySelectorAll('[data-folio-block]')) {
    if (block.getAttribute('data-folio-block-state') === 'done') {
      for (const source of [...block.querySelectorAll(SOURCE_SELECTOR)]) source.remove();
    }
  }

  const ids = new Set<string>();
  for (const el of root.querySelectorAll('[id]')) ids.add(el.getAttribute('id') ?? '');

  const images: ExportImage[] = [];
  let blockedImages = 0;
  for (const el of [root, ...root.querySelectorAll('*')]) {
    for (const attr of [...el.attributes]) {
      const name = attr.name.toLowerCase();
      if (name.startsWith('on') || name === 'srcset' || name === 'formaction' || name === 'ping' || isPageAttribute(name)) {
        el.removeAttributeNode(attr);
        continue;
      }

      if (isSvg(el) && (name === 'href' || name === 'xlink:href' || (attr.localName === 'href' && attr.namespaceURI === XLINK_NS))) {
        if (!isInertReference(attr.value)) el.removeAttributeNode(attr);
      }
    }

    const tag = el.localName;
    if (tag === 'img' && !isSvg(el)) {
      const src = el.getAttribute('src');
      if (src === null) {
        blockedImages++;
        continue;
      }

      if (isInlineImage(src)) continue;
      if (!isLoadableImageSrc(src, policy)) {
        // Should not happen (the preview put it there under this policy): keep it out of the file.
        el.removeAttribute('src');
        blockedImages++;
        continue;
      }

      const token = `folio-export-image-${nonce}-${String(images.length)}`;
      images.push({ token, url: toBridgeAddress(src) });
      el.setAttribute('src', token);
      el.removeAttribute('loading');
      continue;
    }

    if (tag === 'a' && !isSvg(el)) {
      const href = el.getAttribute('href');
      if (href?.startsWith('#') === true && href.length > 1) {
        const id = decodeFragment(href.slice(1));
        const prefixed = `user-content-${id}`;
        if (!ids.has(id) && ids.has(prefixed)) el.setAttribute('href', `#${encodeURIComponent(prefixed)}`);
      }

      el.removeAttribute('target');
      continue;
    }

    if (tag === 'input') {
      el.setAttribute('disabled', '');
    }
  }

  const hasMath = root.querySelector('.katex') !== null;
  return { images, blockedImages, hasMath };
}

function decodeFragment(fragment: string): string {
  try {
    return decodeURIComponent(fragment);
  } catch {
    return fragment;
  }
}
