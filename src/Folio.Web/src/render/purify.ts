/**
 * DOMPurify for the preview (SPEC 4.1, folio-7aq.5, ADR 0230): the page-side sanitizer every new
 * preview block passes before it enters the page's document. It runs on a block the page built in an
 * inert document (`patch.ts`), in place, with Folio's allowlist (`allowlist.ts`) and two hooks: `style`
 * goes through the style filter, `href` and `src` through the URL and content policies.
 *
 * A dedicated DOMPurify instance (hooks are per instance; Monaco bundles its own copy). If DOMPurify
 * reports the environment unsupported it would return its input unchanged, so that is an error here:
 * nothing is shown rather than something unsanitized.
 */
import createDOMPurify, { type Config, type DOMPurify } from 'dompurify';
import type { ContentPolicy } from '../bridge/protocol';
import { ALLOWED_ATTRIBUTES, ALLOWED_TAGS, checkedAttributeValue } from './allowlist';
import { sanitizeStyle } from './styleFilter';
import { isLoadableImageSrc, isSafeHref, NO_CONTENT } from './urlPolicy';

/** http, https and mailto, or no scheme at all (DOMPurify's default pattern without ftp, tel, sms ...). */
const ALLOWED_URI = /^(?:(?:https?|mailto):|[^a-z]|[a-z+.-]+(?:[^a-z+.\-:]|$))/i;

const CONFIG: Config = {
  IN_PLACE: true,
  ALLOWED_TAGS: [...ALLOWED_TAGS],
  ALLOWED_ATTR: [...ALLOWED_ATTRIBUTES],
  ALLOW_DATA_ATTR: true,
  ALLOW_ARIA_ATTR: false,
  ALLOW_UNKNOWN_PROTOCOLS: false,
  ALLOWED_URI_REGEXP: ALLOWED_URI,
  FORBID_ATTR: ['srcset', 'srcdoc', 'formaction', 'action', 'background', 'poster', 'ping', 'xlink:href', 'lowsrc', 'dynsrc'],
  KEEP_CONTENT: true,
  SANITIZE_DOM: true,
  SAFE_FOR_XML: true,
};

let purifier: DOMPurify | undefined;
let current: ContentPolicy = NO_CONTENT;

function instance(): DOMPurify {
  if (purifier !== undefined) return purifier;
  const p = createDOMPurify(window);
  if (!p.isSupported) throw new Error('DOMPurify is not supported in this environment; the preview is not shown unsanitized.');
  p.addHook('uponSanitizeAttribute', (node, data) => {
    const name = data.attrName;
    if (name === 'style') {
      const clean = sanitizeStyle(data.attrValue);
      if (clean === null) data.keepAttr = false;
      else data.attrValue = clean;
    } else if (name === 'href') {
      if (node.nodeName !== 'A' || !isSafeHref(data.attrValue)) data.keepAttr = false;
    } else if (name === 'src') {
      if (node.nodeName !== 'IMG' || !isLoadableImageSrc(data.attrValue, current)) data.keepAttr = false;
    } else if (name.startsWith('on')) {
      data.keepAttr = false;
    } else {
      const clean = checkedAttributeValue(node.nodeName.toLowerCase(), name, data.attrValue);
      if (clean === null) data.keepAttr = false;
      else data.attrValue = clean;
    }
  });
  purifier = p;
  return p;
}

/** Sanitizes `root` (an allowed element, usually a `div` wrapper) and its subtree in place under `policy`. */
export function purifyInPlace(root: Element, policy: ContentPolicy): void {
  const p = instance();
  current = policy;
  try {
    p.sanitize(root, CONFIG);
  } finally {
    current = NO_CONTENT;
  }
}
