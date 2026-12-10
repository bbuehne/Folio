/**
 * What "nothing executable survives" means for the preview (folio-7aq.5, ADR 0230), as checks over a
 * tree of tag + attributes + children. Used on the worker's light tree (node), on the page DOM built by
 * `buildNode` (jsdom) and on the DOM Edge shows (Playwright, serialized to this shape).
 */
import type { ContentPolicy } from '../../../src/bridge/protocol';
import { ALLOWED_TAGS } from '../../../src/render/allowlist';
import { BLOCK_ATTRIBUTE, blockKindOf, type BlockKind, isScopedTag, scopedAttributeValue } from '../../../src/render/blockPolicy';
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
  // An async-block scope (ADR 0260) is checked against its own allowlist, never the general one.
  const visitScoped = (el: CheckedElement, kind: BlockKind, isRoot: boolean): void => {
    if (!isScopedTag(kind, el.tag)) out.push(`${kind} scope element <${el.tag}>`);
    for (const [name, value] of el.attrs) {
      const where = `<${el.tag} ${name}="${value}">`;
      // aria-label of a formula is its TeX source as text (the accessible name), never a URL.
      const checked = name === 'aria-label' ? '' : value;
      // A chart's SVG (kind vega, ADR 0302) has ids on its clip paths and gradients (the page prefixes them per chart)
      // and refers to them as `url(#id)`. Mermaid diagrams (ADR 0291) carry ids prefixed into the diagram, same-diagram
      // url(#...) references and links that passed the link policy. Nothing else in any scope may carry an id or a url.
      const vegaReference = kind === 'vega' && ((name === 'id' && /^fv\d+-[A-Za-z][\w-]*$/.test(value)) || /^url\(#fv\d+-[A-Za-z][\w-]*\)$/.test(value));
      const mermaidOk =
        kind === 'mermaid' &&
        ((name === 'id' && value.startsWith('user-content-mermaid-')) ||
          (name === 'href' && el.tag === 'a' && isSafeHref(value)) ||
          (!/^(?:on|href|src|xlink|id$|name$)/i.test(name) && !/javascript:|expression\(/i.test(checked) && [...checked.matchAll(/url\(([^)]*)\)/gi)].every((m) => /^#user-content-mermaid-/.test(m[1] ?? ''))));
      if (vegaReference) {
        if (scopedAttributeValue(kind, el.tag, name, value, isRoot) !== value) out.push(`${kind} scope attribute ${where}`);
      } else if (!mermaidOk && (/^(?:on|href|src|xlink|id$|name$)/i.test(name) || /javascript:|url\(|expression\(/i.test(checked))) out.push(`${kind} scope attribute ${where}`);
      else if (scopedAttributeValue(kind, el.tag, name, value, isRoot) !== value) out.push(`${kind} scope attribute ${where}`);
    }

    for (const child of el.children) visitScoped(child, kind, false);
  };
  const visit = (el: CheckedElement): void => {
    const opened = el.attrs.find(([n]) => n === BLOCK_ATTRIBUTE);
    if (opened !== undefined) {
      const kind = blockKindOf(opened[1]);
      if (kind === null) out.push(`unknown scope <${el.tag} ${BLOCK_ATTRIBUTE}="${opened[1]}">`);
      else visitScoped(el, kind, true);
      return;
    }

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
