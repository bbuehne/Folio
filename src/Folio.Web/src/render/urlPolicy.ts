/**
 * Interim URL policy for the live preview (folio-7aq.14, ADR 0216) until folio-7aq.5 (sanitizer,
 * link opening, remote-content bar) replaces it. A hast transform for the Markdown module's
 * `hastTransforms` seam (ADR 0212), so it runs in the render worker; `isSafeHref` is checked again
 * on the page when the DOM is built.
 *
 * - Images never load: `src` moves to `data-folio-blocked-src` (and the element gets the class
 *   `folio-blocked-image` plus a title), except `data:image/...` URLs, which carry their bytes inline
 *   and fetch nothing. Remote images need the opt-in of folio-7aq.5 (SPEC 4.1); relative images need
 *   the document-folder host, which is not built (ARCHITECTURE 7), and would otherwise resolve
 *   against the app origin.
 * - Link targets are kept for http, https, mailto, in-document `#fragment` and relative URLs (the
 *   page blocks navigation for all of them; opening is folio-7aq.5). Any other scheme
 *   (`javascript:`, `data:`, `vbscript:`, `file:` ...) moves to `data-folio-blocked-href`.
 *
 * DOM-free.
 */
import type { Element, Root as HastRoot, RootContent, ElementContent } from 'hast';

const SCHEME = /^([a-z][a-z0-9+.-]*):/i;
// Browsers drop ASCII tab and newline anywhere in a URL and trim C0 controls and spaces at the ends,
// so `java\nscript:` is `javascript:`. Check the scheme on the string the browser would see.
// eslint-disable-next-line no-control-regex
const STRIPPED = /[\u0000- ]/g;

const LINK_SCHEMES = new Set(['http', 'https', 'mailto']);

/** The URL's scheme in lower case, or null for a relative URL or fragment. */
export function urlScheme(url: string): string | null {
  const match = SCHEME.exec(url.replace(STRIPPED, ''));
  return match?.[1]?.toLowerCase() ?? null;
}

/** True for link targets the preview may keep in `href`. */
export function isSafeHref(href: string): boolean {
  const scheme = urlScheme(href);
  return scheme === null || LINK_SCHEMES.has(scheme);
}

/** True for image sources that fetch nothing (`data:image/...`). */
export function isInlineImage(src: string): boolean {
  return /^data:image\//i.test(src.replace(STRIPPED, ''));
}

function visitElements(parent: HastRoot | Element, fn: (el: Element) => void): void {
  const children: (RootContent | ElementContent)[] = parent.children;
  for (const child of children) {
    if (child.type !== 'element') continue;
    fn(child);
    visitElements(child, fn);
  }
}

/** The hast transform. Mutates `tree`. */
export function applyPreviewUrlPolicy(tree: HastRoot): void {
  visitElements(tree, (el) => {
    const props = el.properties;
    if (el.tagName === 'img') {
      const src = props['src'];
      if (typeof src === 'string' && isInlineImage(src)) return;
      delete props['src'];
      if (typeof src === 'string') {
        props['dataFolioBlockedSrc'] = src;
        if (props['title'] === undefined) props['title'] = `Image not loaded: ${src}`;
      }

      const classes = Array.isArray(props['className']) ? props['className'] : [];
      props['className'] = [...classes, 'folio-blocked-image'];
      return;
    }

    if (el.tagName === 'a') {
      const href = props['href'];
      if (typeof href === 'string' && !isSafeHref(href)) {
        delete props['href'];
        props['dataFolioBlockedHref'] = href;
      }
    }
  });
}
