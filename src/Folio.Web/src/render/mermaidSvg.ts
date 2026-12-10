/**
 * Mermaid's SVG to safe DOM (folio-7aq.7; ADR 0291). The page renderer (`mermaid.ts`) passes the string
 * `mermaid.render` returns through here; nothing of it reaches the preview any other way.
 *
 * 1. The string is parsed by `DOMParser` as HTML: an inert document (no browsing context, so nothing loads and no
 *    script or handler runs), the same parser rules the page would apply (SVG names keep their case).
 * 2. A new tree is built element by element with the mermaid scope's allowlist (`mermaidPolicy.ts`) bound to this
 *    diagram's id: every element must be an allowed SVG element in the SVG namespace, every attribute must pass its
 *    grammar, ids are prefixed into the diagram (`scopedId`) and `url(#...)` / `aria-*by` references follow them,
 *    `xlink:href` on `a` becomes `href` only through the link policy, and the `<style>` element's text is rebuilt
 *    rule by rule (`sanitizeMermaidCss`). Text is copied as text.
 * 3. The caller then runs the scoped DOMPurify pass (`purifyScopeContent`, kind `mermaid`) on the result, and only
 *    then adopts it into the page.
 *
 * DOM, no Mermaid import: unit-tested in jsdom on recorded Mermaid output.
 */
import { dedupeGanttAxisTicks } from './mermaidGantt';
import { isDiagramId, MERMAID_SVG_TAGS, mermaidAttributeValue, sanitizeMermaidCss, scopedId } from './mermaidPolicy';
import { isSafeHref } from './urlPolicy';

const SVG_NS = 'http://www.w3.org/2000/svg';
const XLINK_NS = 'http://www.w3.org/1999/xlink';

/** Above this the SVG string is refused (a pathological diagram; Mermaid's own limits normally stop it sooner). */
export const MAX_MERMAID_SVG_CHARS = 8_000_000;
/** Above this many elements the diagram is refused. */
export const MAX_MERMAID_ELEMENTS = 100_000;
const MAX_DEPTH = 256;

export class MermaidSvgError extends Error {
  constructor(message: string) {
    super(message);
    this.name = 'MermaidSvgError';
  }
}

const URL_REFS = /url\(\s*(['"]?)#([^'")\s]{1,260})\1\s*\)/g;

/**
 * Builds the sanitized diagram (`div.folio-mermaid-diagram > svg`) for `svg`, rendered by Mermaid with id `diagramId`,
 * in `doc` (normally an inert document; the caller adopts it). Throws {@link MermaidSvgError} when the output is
 * not a single SVG with that id, or too large.
 */
export function sanitizeMermaidSvg(svg: string, diagramId: string, doc: Document): HTMLElement {
  if (!isDiagramId(diagramId)) throw new MermaidSvgError(`Not a Folio diagram id: ${diagramId}`);
  if (svg.length > MAX_MERMAID_SVG_CHARS) throw new MermaidSvgError('The diagram is too large to show.');
  const parsed = new DOMParser().parseFromString(`<!doctype html><html><body>${svg}</body></html>`, 'text/html');
  const source = parsed.body.firstElementChild;
  if (source === null || source.namespaceURI !== SVG_NS || source.localName !== 'svg' || source.getAttribute('id') !== diagramId || parsed.body.childNodes.length !== 1) {
    throw new MermaidSvgError('Mermaid did not return a single SVG diagram.');
  }

  dedupeGanttAxisTicks(source); // axes with several ticks per label (folio-124, ADR 0391)

  // Pass 1: every id in the diagram and the id it gets here.
  const ids = new Map<string, string>();
  const taken = new Set<string>();
  let count = 0;
  for (const el of [source, ...source.querySelectorAll('*')]) {
    if (++count > MAX_MERMAID_ELEMENTS) throw new MermaidSvgError('The diagram has too many elements to show.');
    const id = el.getAttribute('id');
    if (id === null || ids.has(id)) continue;
    const mapped = scopedId(id, diagramId);
    if (mapped !== null && !taken.has(mapped)) {
      ids.set(id, mapped);
      taken.add(mapped);
    }
  }

  const rewriteRefs = (value: string): string =>
    value.replace(URL_REFS, (whole, _q: string, id: string) => {
      const mapped = ids.get(id);
      return mapped === undefined ? whole : `url(#${mapped})`;
    });

  const build = (node: Element, depth: number): Element | null => {
    if (depth > MAX_DEPTH) throw new MermaidSvgError('The diagram is nested too deeply to show.');
    if (node.namespaceURI !== SVG_NS) return null; // foreignObject's HTML, anything not SVG
    const lower = node.localName.toLowerCase();
    const canonical = MERMAID_SVG_TAGS.get(lower);
    if (canonical === undefined) return null; // foreignObject, script, image, use, feImage, animate ... with content
    const el = doc.createElementNS(SVG_NS, canonical);
    for (const attr of node.attributes) {
      let name = attr.name;
      let value = attr.value;
      if (attr.namespaceURI === XLINK_NS && attr.localName === 'href') {
        if (lower !== 'a') continue;
        name = 'href';
      } else if (attr.namespaceURI !== null || name.includes(':')) {
        continue; // xmlns, xml:space, other namespaced attributes
      }

      if (name === 'href') {
        if (lower !== 'a' || !isSafeHref(value)) continue;
      } else if (name === 'id') {
        const mapped = ids.get(value);
        if (mapped === undefined) continue;
        value = mapped;
      } else if (name === 'aria-labelledby' || name === 'aria-describedby') {
        value = value
          .split(/\s+/)
          .map((i) => ids.get(i) ?? i)
          .join(' ');
      } else {
        value = rewriteRefs(value);
      }

      const kept = mermaidAttributeValue(lower, name, value, false, diagramId);
      if (kept !== null) el.setAttribute(name, kept);
    }

    if (lower === 'style') {
      const css = sanitizeMermaidCss(rewriteRefs(node.textContent), diagramId);
      if (css.length === 0) return null;
      el.textContent = css;
      return el;
    }

    for (const child of node.childNodes) {
      if (child.nodeType === 3) el.appendChild(doc.createTextNode(child.nodeValue ?? ''));
      else if (child.nodeType === 1) {
        const built = build(child as Element, depth + 1);
        if (built !== null) el.appendChild(built);
      }
    }

    return el;
  };

  const root = build(source, 0);
  if (root === null) throw new MermaidSvgError('Mermaid did not return a single SVG diagram.');
  const wrapper = doc.createElement('div');
  wrapper.className = 'folio-mermaid-diagram';
  wrapper.appendChild(root);
  return wrapper;
}
