/**
 * The preview's first sanitizer (folio-7aq.5, ADR 0230): a hast stage in the render worker.
 *
 * `toHast` keeps raw HTML (`rawHtml: 'keep'`) and leaves out source positions; this stage then
 *
 * 1. re-parses the tree with its raw HTML through parse5 (`hast-util-raw`, as rehype-raw does), so an
 *    inline `<span style="color:red">` and its closing tag become one element around the Markdown
 *    between them, exactly as a browser would nest them, and entity-obfuscated URLs are decoded;
 * 2. runs `hast-util-sanitize` with Folio's allowlist schema (GitHub's, narrowed: no forms, no media,
 *    no SVG or MathML, no iframes at all, no `data-*` beyond footnotes; `<script>`, `<style>` and the
 *    other raw-text or embedding elements are dropped with their content);
 * 3. adds the `data-source-*` positions (the Markdown module's stage), after the sanitizer, so every
 *    such attribute is Folio's and none comes from the document's HTML;
 * 3b. adds `data-task-marker` (the offset of the `[ ]` of each task item) to its checkbox, the same way
 *    (ADR 0280);
 * 4. prefixes `id`, `name` and ARIA id references with `user-content-` (idempotently, so Markdown
 *    heading ids are not prefixed twice), filters `class` to the classes Folio's own Markdown output
 *    uses, filters `style` (`styleFilter.ts`), and applies the URL policy (`urlPolicy.ts`).
 *
 * The result holds only allowlisted elements and attributes, and every URL in it is one the page may
 * load under the policy. The page checks all of it again (`patch.ts` and DOMPurify, ADR 0230), and
 * the host's request filter and the page CSP stand behind both (ADR 0234).
 *
 * DOM-free: tested in the node Vitest project.
 */
import type { Element, ElementContent, Properties, Root as HastRoot, RootContent } from 'hast';
import { raw } from 'hast-util-raw';
import { defaultSchema, sanitize, type Schema } from 'hast-util-sanitize';
import { VFile } from 'vfile';
import type { ContentPolicy } from '../bridge/protocol';
import { addSourcePositions, addTaskMarkers } from '../markdown';
import { ALLOWED_CLASS, ALLOWED_TAGS, CLOBBER_PREFIX } from './allowlist';
import { sanitizeStyle } from './styleFilter';
import { blockedImageTitle, decideImage, isSafeHref } from './urlPolicy';

export { CLOBBER_PREFIX };

/**
 * Elements removed together with their content (not unwrapped): raw-text elements whose text would
 * otherwise show as page text, and everything that embeds, scripts or navigates.
 */
const STRIPPED_TAGS = [
  'script', 'style', 'template', 'noscript', 'noembed', 'noframes', 'iframe', 'frame', 'frameset',
  'object', 'embed', 'applet', 'svg', 'math', 'title', 'textarea', 'xmp', 'plaintext', 'select',
  'option', 'button', 'portal', 'video', 'audio', 'canvas', 'map', 'head', 'meta', 'link', 'base',
];

const GLOBAL_ATTRIBUTES = [
  'abbr', 'align', 'alt', 'ariaDescribedBy', 'ariaHidden', 'ariaLabel', 'ariaLabelledBy', 'axis',
  'border', 'cellPadding', 'cellSpacing', 'char', 'charOff', 'className', 'clear', 'color', 'colSpan',
  'compact', 'dateTime', 'dir', 'headers', 'height', 'hrefLang', 'hSpace', 'id', 'itemProp', 'lang',
  'name', 'noShade', 'noWrap', 'open', 'rev', 'role', 'rowSpan', 'rules', 'scope', 'size', 'span',
  'start', 'style', 'summary', 'title', 'type', 'vAlign', 'value', 'vSpace', 'width',
];

/** Folio's sanitizer schema, built on hast-util-sanitize's GitHub schema (ADR 0230). */
export const FOLIO_SCHEMA: Schema = {
  ...defaultSchema,
  tagNames: [...ALLOWED_TAGS],
  strip: STRIPPED_TAGS,
  // Folio prefixes ids itself (idempotently, below); the library would prefix Markdown's
  // `user-content-` heading ids a second time.
  clobber: [],
  ancestors: defaultSchema.ancestors ?? {},
  attributes: {
    '*': GLOBAL_ATTRIBUTES,
    a: ['href', 'dataFootnoteRef', 'dataFootnoteBackref'],
    font: ['face'],
    img: ['src'],
    input: [['disabled', true], ['type', 'checkbox'], 'checked'],
    ol: ['reversed'],
    section: ['dataFootnotes'],
  },
  protocols: {
    href: ['http', 'https', 'mailto'],
    src: ['http', 'https', 'data'],
  },
  required: { input: { disabled: true, type: 'checkbox' } },
  allowComments: false,
  allowDoctypes: false,
};

const CLOBBER_PROPERTIES = new Set(['id', 'name', 'ariaDescribedBy', 'ariaLabelledBy']);

function prefixed(value: string): string {
  return value.startsWith(CLOBBER_PREFIX) ? value : CLOBBER_PREFIX + value;
}

function walk(parent: HastRoot | Element, fn: (el: Element) => void): void {
  const children: (RootContent | ElementContent)[] = parent.children;
  for (const child of children) {
    if (child.type !== 'element') continue;
    fn(child);
    walk(child, fn);
  }
}

function filterAttributes(el: Element, policy: ContentPolicy, counts: SanitizeCounts): void {
  const props: Properties = el.properties;
  for (const key of CLOBBER_PROPERTIES) {
    const value = props[key];
    if (typeof value === 'string') props[key] = prefixed(value);
    else if (Array.isArray(value)) props[key] = value.map((v) => prefixed(String(v)));
  }

  const classes = props['className'];
  if (classes !== undefined) {
    const kept = (Array.isArray(classes) ? classes : [classes]).map(String).filter((c) => ALLOWED_CLASS.test(c));
    if (kept.length === 0) delete props['className'];
    else props['className'] = kept;
  }

  const style = props['style'];
  if (style !== undefined) {
    const clean = typeof style === 'string' ? sanitizeStyle(style) : null;
    if (clean === null) delete props['style'];
    else props['style'] = clean;
  }

  if (el.tagName === 'a') {
    const href = props['href'];
    if (href !== undefined && (typeof href !== 'string' || !isSafeHref(href))) {
      delete props['href'];
      if (typeof href === 'string') props['dataFolioBlockedHref'] = href;
    }
  }

  if (el.tagName === 'img') {
    const src = props['src'];
    delete props['src'];
    if (typeof src !== 'string') return;
    const decision = decideImage(src, policy);
    if (decision.kind === 'load') {
      props['src'] = decision.src;
      if (decision.remote) counts.remoteLoaded++;
      return;
    }

    if (decision.reason === 'remote') {
      counts.remoteBlocked++;
      props['dataFolioRemoteSrc'] = src;
    } else {
      props['dataFolioBlockedSrc'] = src;
    }

    if (props['title'] === undefined) props['title'] = blockedImageTitle(decision.reason, src);
    const classes = Array.isArray(props['className']) ? props['className'] : [];
    props['className'] = [...classes, 'folio-blocked-image'];
  }
}

export interface SanitizeCounts {
  /** Remote images left out because the policy does not allow remote content (drives the bar). */
  remoteBlocked: number;
  /** Remote images kept because the policy allows them. */
  remoteLoaded: number;
}

/**
 * The hast for the preview: `tree` is `toHast(..., { rawHtml: 'keep', sourcePositions: false })` of
 * `source` (positions are offsets into it). Returns a new tree; `tree` must not be used afterwards.
 */
export function sanitizePreviewTree(tree: HastRoot, source: string, policy: ContentPolicy, counts: SanitizeCounts): HastRoot {
  const parsed = raw(tree, { file: new VFile(source) });
  const root: HastRoot = parsed.type === 'root' ? parsed : { type: 'root', children: [parsed] };
  const clean = sanitize(root, FOLIO_SCHEMA);
  const result: HastRoot = clean.type === 'root' ? clean : { type: 'root', children: [] };
  addSourcePositions(result);
  addTaskMarkers(result, source);
  walk(result, (el) => {
    filterAttributes(el, policy, counts);
  });
  return result;
}
