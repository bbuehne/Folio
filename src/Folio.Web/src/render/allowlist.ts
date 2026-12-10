/**
 * The preview's element and attribute allowlist (folio-7aq.5, ADR 0230), shared by the worker's hast
 * sanitizer (`sanitize.ts`) and the page's DOM checks (`patch.ts`, DOMPurify). No dependencies, so the
 * page bundle does not pull in the worker's parser.
 */

/** Elements the preview may show (raw HTML and Markdown output alike). No form, media, SVG, MathML or frame elements. */
export const ALLOWED_TAGS: readonly string[] = [
  'a', 'abbr', 'address', 'article', 'aside', 'b', 'bdi', 'bdo', 'big', 'blockquote', 'br', 'caption',
  'center', 'cite', 'code', 'col', 'colgroup', 'dd', 'del', 'details', 'dfn', 'div', 'dl', 'dt', 'em',
  'figcaption', 'figure', 'font', 'footer', 'h1', 'h2', 'h3', 'h4', 'h5', 'h6', 'header', 'hgroup', 'hr',
  'i', 'img', 'input', 'ins', 'kbd', 'li', 'main', 'mark', 'nav', 'ol', 'p', 'pre', 'q', 'rp', 'rt',
  'ruby', 's', 'samp', 'section', 'small', 'span', 'strike', 'strong', 'sub', 'summary', 'sup', 'table',
  'tbody', 'td', 'tfoot', 'th', 'thead', 'time', 'tr', 'tt', 'u', 'ul', 'var', 'wbr',
];

/**
 * HTML attribute names the page keeps (besides `data-*`, which the worker limits to Folio's own and the
 * footnote markers). URL attributes are only `href` (on `a`) and `src` (on `img`), each checked against
 * the URL policy; `style` is checked by the style filter.
 */
export const ALLOWED_ATTRIBUTES: readonly string[] = [
  'abbr', 'align', 'alt', 'aria-describedby', 'aria-hidden', 'aria-label', 'aria-labelledby', 'axis',
  'border', 'cellpadding', 'cellspacing', 'char', 'charoff', 'checked', 'class', 'clear', 'color',
  'colspan', 'compact', 'datetime', 'dir', 'disabled', 'face', 'headers', 'height', 'href', 'hreflang',
  'hspace', 'id', 'itemprop', 'lang', 'name', 'noshade', 'nowrap', 'open', 'rev', 'reversed', 'role',
  'rowspan', 'rules', 'scope', 'size', 'span', 'src', 'start', 'style', 'summary', 'title', 'type',
  'valign', 'value', 'vspace', 'width',
];

const TAG_SET = new Set(ALLOWED_TAGS);
const ATTRIBUTE_SET = new Set(ALLOWED_ATTRIBUTES);
const DATA_ATTRIBUTE = /^data-[a-z0-9-]+$/;

export function isAllowedTag(tag: string): boolean {
  return TAG_SET.has(tag);
}

/** True for an allowed attribute name (lower case) on any allowed element; values are checked elsewhere. */
export function isAllowedAttributeName(name: string): boolean {
  return ATTRIBUTE_SET.has(name) || DATA_ATTRIBUTE.test(name);
}

/** Prefix of every document-supplied id and name (GitHub's convention), so no app id can be clobbered. */
export const CLOBBER_PREFIX = 'user-content-';

/** Classes Folio's own Markdown output uses; any other class is dropped (no app class can be borrowed). */
export const ALLOWED_CLASS = /^(?:markdown-alert(?:-(?:note|tip|important|warning|caution|title))?|task-list-item|contains-task-list|language-[A-Za-z0-9_+#.-]{1,64}|math-inline|math-display|footnotes|data-footnote-backref|sr-only)$/;

/** The worker's marker on an image it did not load (added after the class filter). */
export const BLOCKED_IMAGE_CLASS = 'folio-blocked-image';

/** Attributes whose value names (or is) an id: they must carry {@link CLOBBER_PREFIX}. */
const ID_REFERENCES = new Set(['id', 'name', 'aria-describedby', 'aria-labelledby']);

/**
 * The page's check of an attribute value that is not a URL or a style (ADR 0230): ids and id references
 * must already be prefixed (the worker prefixes them), classes must be Folio's own (plus the
 * blocked-image marker), and an `input` is only ever a task-list checkbox (`data-task-marker` is valid on it alone). Returns the value to keep,
 * or null to drop the attribute.
 */
export function checkedAttributeValue(tag: string, name: string, value: string): string | null {
  if (ID_REFERENCES.has(name)) {
    const tokens = value.split(/\s+/).filter((t) => t.length > 0);
    return tokens.length > 0 && tokens.every((t) => t.startsWith(CLOBBER_PREFIX)) ? value : null;
  }

  if (name === 'class') {
    const kept = value.split(/\s+/).filter((c) => ALLOWED_CLASS.test(c) || c === BLOCKED_IMAGE_CLASS);
    return kept.length > 0 ? kept.join(' ') : null;
  }

  // The worker's offset of a task item's `[ ]` (ADR 0280): a plain number, and only on a checkbox.
  if (name === 'data-task-marker') return tag === 'input' && /^\d{1,10}$/.test(value) ? value : null;
  if (tag === 'input' && name === 'type') return value === 'checkbox' ? value : null;
  if (tag === 'input' && (name === 'value' || name === 'name')) return null;
  return value;
}
