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
import { WEB_HOST, type WebHost } from '../bridge/webHost';
import { ALLOWED_ATTRIBUTES, ALLOWED_TAGS, checkedAttributeValue } from './allowlist';
import { BLOCK_ATTRIBUTE, type BlockKind, blockKindOf, scopedAttributeNames, scopedAttributeValue, scopedStyleText, scopeTagNames } from './blockPolicy';
import { sanitizeStyle } from './styleFilter';
import { isLoadableImageSrc, isSafeHref, NO_CONTENT } from './urlPolicy';

/**
 * http, https and mailto, or no scheme at all (DOMPurify's default pattern without ftp, tel, sms ...), and the scheme of the
 * document's pictures where this web view has one of its own. The hook below decides which attribute may have which address.
 */
export function allowedUri(host: WebHost = WEB_HOST): RegExp {
  const own = host.documentScheme === 'https' ? '' : `|${host.documentScheme}`;
  return new RegExp(String.raw`^(?:(?:https?|mailto${own}):|[^a-z]|[a-z+.-]+(?:[^a-z+.\-:]|$))`, 'i');
}

const CONFIG: Config = {
  IN_PLACE: true,
  ALLOWED_TAGS: [...ALLOWED_TAGS],
  ALLOWED_ATTR: [...ALLOWED_ATTRIBUTES],
  ALLOW_DATA_ATTR: true,
  ALLOW_ARIA_ATTR: false,
  ALLOW_UNKNOWN_PROTOCOLS: false,
  ALLOWED_URI_REGEXP: allowedUri(),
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

// ---- Async-block scopes (ADR 0260) ---------------------------------------------------------------

const scopedPurifiers = new Map<BlockKind, DOMPurify>();
let scopeRoot: Element | null = null;

function scopedConfig(kind: BlockKind): Config {
  const attributes = scopedAttributeNames(kind);
  return {
    IN_PLACE: true,
    // '#text': DOMPurify treats text nodes as a tag; without it every text node is removed.
    ALLOWED_TAGS: ['#text', ...scopeTagNames(kind)],
    ALLOWED_ATTR: attributes,
    // None of these is a URL; their values are checked by the hook (scopedAttributeValue).
    // `href` (mermaid's links, ADR 0291) is checked by the hook and still gets DOMPurify's own URI check.
    ADD_URI_SAFE_ATTR: attributes.filter((a) => a !== 'href'),
    ALLOW_DATA_ATTR: false,
    ALLOW_ARIA_ATTR: false,
    ALLOW_UNKNOWN_PROTOCOLS: false,
    KEEP_CONTENT: false,
    SANITIZE_DOM: true,
    SAFE_FOR_XML: true,
  };
}

function scopedInstance(kind: BlockKind): DOMPurify {
  const existing = scopedPurifiers.get(kind);
  if (existing !== undefined) return existing;
  const p = createDOMPurify(window);
  if (!p.isSupported) throw new Error('DOMPurify is not supported in this environment; the preview is not shown unsanitized.');
  p.addHook('uponSanitizeAttribute', (node, data) => {
    const clean = scopedAttributeValue(kind, node.nodeName.toLowerCase(), data.attrName, data.attrValue, node === scopeRoot);
    if (clean === null) data.keepAttr = false;
    else data.attrValue = clean;
  });
  // A `<style>` element (allowed in the mermaid scope only, ADR 0291): its rules are rebuilt by the scope's CSS
  // filter; in any other scope DOMPurify removes the element (not in ALLOWED_TAGS) and its text is emptied first.
  p.addHook('uponSanitizeElement', (node, data) => {
    if (data.tagName !== 'style') return;
    node.textContent = scopedStyleText(kind, node.textContent ?? '') ?? '';
  });
  scopedPurifiers.set(kind, p);
  return p;
}

/**
 * Sanitizes `el` and its subtree in place as content of a `kind` scope (no element of it is the scope root): the
 * scoped DOMPurify pass for what a page renderer builds inside an already mounted block (Mermaid's diagram, ADR 0291).
 */
export function purifyScopeContent(el: Element, kind: BlockKind): void {
  const doc = el.ownerDocument;
  const parent = el.parentNode;
  const next = el.nextSibling;
  const wrapper = doc.createElement('div');
  wrapper.appendChild(el);
  scopeRoot = null;
  scopedInstance(kind).sanitize(wrapper, scopedConfig(kind));
  if (wrapper.firstChild === el && parent !== null) parent.insertBefore(el, next);
}

/** Sanitizes the async-block scope root `el` (with its subtree) in place under its scope's allowlist. */
export function purifyScope(el: Element, kind: BlockKind): void {
  const doc = el.ownerDocument;
  const parent = el.parentNode;
  const next = el.nextSibling;
  const wrapper = doc.createElement('div');
  wrapper.appendChild(el);
  scopeRoot = el;
  try {
    scopedInstance(kind).sanitize(wrapper, scopedConfig(kind));
  } finally {
    scopeRoot = null;
  }

  // DOMPurify may have removed the root (it never does for a root `build` made): then nothing goes back.
  if (wrapper.firstChild === el && parent !== null) parent.insertBefore(el, next);
}

/**
 * Sanitizes `root` (an allowed element, usually a `div` wrapper) and its subtree in place under `policy`.
 *
 * Async-block scopes (`[data-folio-block]`, ADR 0260) are taken out first and replaced by empty slot
 * elements, the rest is sanitized with the general allowlist, then each scope is sanitized on its own
 * with its scope's allowlist and put back into its slot. The general pass therefore never sees (and
 * never widens for) math or code markup, and a scope's wider rules never apply outside it.
 */
export function purifyInPlace(root: Element, policy: ContentPolicy): void {
  const doc = root.ownerDocument;
  const scopes: { el: Element; kind: BlockKind | null; slot: Element }[] = [];
  for (const el of root.querySelectorAll(`[${BLOCK_ATTRIBUTE}]`)) {
    if (el.parentElement?.closest(`[${BLOCK_ATTRIBUTE}]`) !== null) continue; // nested: part of its outer scope
    const slot = doc.createElement('span');
    slot.setAttribute(SLOT_ATTRIBUTE, String(scopes.length));
    el.replaceWith(slot);
    scopes.push({ el, kind: blockKindOf(el.getAttribute(BLOCK_ATTRIBUTE)), slot });
  }

  const p = instance();
  current = policy;
  try {
    p.sanitize(root, CONFIG);
  } finally {
    current = NO_CONTENT;
  }

  for (const { el, kind, slot } of scopes) {
    if (!root.contains(slot)) continue; // the general pass removed the slot (or its parent)
    if (kind === null) {
      slot.remove(); // an unknown kind is never shown
      continue;
    }

    slot.replaceWith(el);
    purifyScope(el, kind);
  }

  for (const slot of root.querySelectorAll(`[${SLOT_ATTRIBUTE}]`)) slot.remove();
}

const SLOT_ATTRIBUTE = 'data-folio-scope-slot';
