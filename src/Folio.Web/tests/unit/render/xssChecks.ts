/**
 * What "nothing executable survives" means for the preview (folio-7aq.5, ADR 0230), as checks over a
 * tree of tag + attributes + children. Used on the worker's light tree (node), on the page DOM built by
 * `buildNode` (jsdom) and on the DOM Edge shows (Playwright, serialized to this shape).
 */
import type { ContentPolicy } from '../../../src/bridge/protocol';
import { ALLOWED_TAGS } from '../../../src/render/allowlist';
import { sanitizeStyle } from '../../../src/render/styleFilter';
import { isLoadableImageSrc, isSafeHref } from '../../../src/render/urlPolicy';

export interface CheckedElement {
  readonly tag: string;
  readonly attrs: readonly (readonly [string, string])[];
  readonly children: readonly CheckedElement[];
}

const TAGS = new Set(ALLOWED_TAGS);
const FOLIO_DATA = new Set([
  'data-source-start', 'data-source-end', 'data-source-offset-start', 'data-source-offset-end',
  'data-task-marker', 'data-folio-blocked-src', 'data-folio-blocked-href', 'data-folio-remote-src',
  'data-footnote-ref', 'data-footnote-backref', 'data-footnotes',
]);
const ALLOWED_CLASS = /^(?:markdown-alert(?:-(?:note|tip|important|warning|caution|title))?|task-list-item|contains-task-list|language-[A-Za-z0-9_+#.-]{1,64}|footnotes|data-footnote-backref|sr-only|folio-blocked-image)$/;
const DANGEROUS_CSS = /url\s*\(|expression|image-set|@import|position|z-index|transform|behavior|binding|\\/i;

export function violations(elements: readonly CheckedElement[], policy: ContentPolicy): string[] {
  const out: string[] = [];
  const visit = (el: CheckedElement): void => {
    if (!TAGS.has(el.tag)) out.push(`element <${el.tag}>`);
    for (const [name, value] of el.attrs) {
      const where = `<${el.tag} ${name}="${value}">`;
      if (name.startsWith('on')) out.push(`handler ${where}`);
      else if (name === 'data-task-marker' && (el.tag !== 'input' || !/^\d{1,10}$/.test(value))) out.push(`spoofed ${where}`);
      else if (name.startsWith('data-') && !FOLIO_DATA.has(name)) out.push(`data attribute ${where}`);
      else if (['srcset', 'srcdoc', 'formaction', 'action', 'xlink:href', 'ping', 'background', 'poster', 'lowsrc', 'dynsrc', 'target', 'rel'].includes(name)) out.push(`attribute ${where}`);
      else if (name === 'href' && (el.tag !== 'a' || !isSafeHref(value))) out.push(`href ${where}`);
      else if (name === 'src' && (el.tag !== 'img' || !isLoadableImageSrc(value, policy))) out.push(`src ${where}`);
      else if (name === 'style' && (DANGEROUS_CSS.test(value) || sanitizeStyle(value) !== value)) out.push(`style ${where}`);
      else if ((name === 'id' || name === 'name') && !value.startsWith('user-content-')) out.push(`unprefixed ${where}`);
      else if ((name === 'aria-describedby' || name === 'aria-labelledby') && value.split(/\s+/).some((t) => !t.startsWith('user-content-'))) out.push(`unprefixed ${where}`);
      else if (name === 'class' && value.split(/\s+/).some((c) => c.length > 0 && !ALLOWED_CLASS.test(c))) out.push(`class ${where}`);
      else if ((name === 'data-folio-remote-src' || name === 'data-folio-blocked-src') && el.tag !== 'img') out.push(`spoofed ${where}`);
    }

    for (const child of el.children) visit(child);
  };
  for (const el of elements) visit(el);
  return out;
}

/** A DOM subtree in the checked shape (elements only). */
export function fromDom(root: Element): CheckedElement[] {
  const convert = (el: Element): CheckedElement => ({
    tag: el.tagName.toLowerCase(),
    attrs: el.getAttributeNames().map((n) => [n, el.getAttribute(n) ?? ''] as const),
    children: [...el.children].map(convert),
  });
  return [...root.children].map(convert);
}
