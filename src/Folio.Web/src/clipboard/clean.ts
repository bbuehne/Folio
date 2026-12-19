/**
 * Copy as rich text, step 2 (folio-u6y.3, ADR 0620 to 0622): turns the copied selection into clipboard HTML.
 *
 * The cleaning is the export's (`prepareContent`, ADR 0600, 0601): app UI, page attributes and everything that could run or
 * fetch go, and each image the preview loads gets a token the host resolves. Around it, what differs from a file:
 *
 * - **Before:** formulas become their TeX (`$...$` inline, a `$$` code block for display), diagrams, charts and maps their
 *   source as a code block (ADR 0621): pasted into Word or Outlook, KaTeX's HTML needs its fonts and CSS and inline SVG
 *   often does not show at all. Task checkboxes become the characters U+2610 / U+2611 (mail and word processors drop form
 *   controls). HTML comments go (they could imitate the CF_HTML fragment markers).
 * - **After:** there is no stylesheet on the clipboard, so classes and page attributes go and the few styles that carry
 *   meaning are written inline: monospace code, table borders, the quote bar, code colours of the light theme. Links keep
 *   only http, https and mailto targets (a relative or `#` link means nothing in another program; its text stays). An image
 *   the preview does not show (blocked, no `src`) becomes its alt text.
 */
import type { ContentPolicy, RichClipboardImage } from '../bridge/protocol';
import { prepareContent } from '../export/assemble';
import { isSafeHref } from '../render/urlPolicy';
import type { BlockSource, ExtractedSelection } from './extract';
import { SOURCE_BLOCK_KINDS } from './extract';

export interface CleanedSelection {
  /** The cleaned copy (the extracted root, changed in place): one `div`. */
  readonly root: HTMLElement;
  /** The images the host resolves, one per token, in document order. */
  readonly images: RichClipboardImage[];
  /** Each formula, diagram, chart or map of the copy as its source element in `root`, in document order (folio-u6y.6). */
  readonly blocks: readonly CleanedBlock[];
}

/** A source block of the copy: what stands in `root` for it, what it is, and the live preview element it came from. */
export interface CleanedBlock {
  /** The `code` (inline math) or `pre` (everything else) in `root` holding the source. */
  readonly element: Element;
  readonly source: BlockSource;
  /** The live element in the preview; undefined when the copy could not be paired with one. */
  readonly live?: Element;
}

/** Attributes kept per element after cleaning (everything else, `class` and `style` included, goes). */
const KEPT_ATTRIBUTES: Readonly<Record<string, readonly string[]>> = {
  a: ['href', 'title'],
  img: ['src', 'alt', 'title', 'width', 'height'],
  ol: ['start', 'type'],
  li: ['value'],
  td: ['colspan', 'rowspan'],
  th: ['colspan', 'rowspan', 'scope'],
  col: ['span'],
  colgroup: ['span'],
};

const MONO = "font-family:Consolas,'Courier New',monospace";

/** Inline styles written per element (no stylesheet travels with a clipboard fragment). */
const INLINE_STYLES: Readonly<Record<string, string>> = {
  pre: `${MONO};font-size:10pt;background:#f6f8fa;padding:8px;white-space:pre-wrap`,
  code: MONO,
  kbd: MONO,
  samp: MONO,
  table: 'border-collapse:collapse',
  th: 'border:1px solid #d0d7de;padding:4px 8px;font-weight:bold',
  td: 'border:1px solid #d0d7de;padding:4px 8px',
  blockquote: 'border-left:3px solid #d0d7de;margin-left:0;padding-left:12px;color:#57606a',
};

/** Shiki's font-style classes (highlight.ts) and what they mean. */
const CODE_FONT_CLASSES: Readonly<Record<string, string>> = { fi: 'font-style:italic', fb: 'font-weight:bold', fu: 'text-decoration:underline', fs: 'text-decoration:line-through' };

const HEX_COLOUR = /^#[0-9a-fA-F]{3,8}$/;

function isSourceBlock(el: Element): boolean {
  const kind = el.getAttribute('data-folio-block');
  return kind !== null && (SOURCE_BLOCK_KINDS as readonly string[]).includes(kind);
}

/** The clipboard form of one source block (ADR 0621). */
function sourceElement(doc: Document, block: BlockSource): Element {
  const code = doc.createElement('code');
  if (block.kind === 'math') {
    const tex = block.source.trim();
    if (!block.display) {
      code.textContent = `$${tex}$`;
      return code;
    }

    code.textContent = `$$\n${tex}\n$$`;
  } else {
    code.textContent = block.source.replace(/\n$/, '');
  }

  const pre = doc.createElement('pre');
  pre.append(code);
  return pre;
}

/** Replaces every source block of `root` with its source (the live blocks' sources, paired by document order). */
function replaceBlocks(root: Element, blocks: readonly BlockSource[], live: readonly Element[]): CleanedBlock[] {
  const doc = root.ownerDocument;
  const copies = [...root.querySelectorAll('[data-folio-block]')].filter(isSourceBlock);
  return copies.map((copy, i) => {
    // The pairing holds by construction (extract.ts); should it not, the copy's own label or text is the fallback.
    const known = blocks[i];
    const paired = known?.kind === copy.getAttribute('data-folio-block');
    const block: BlockSource = paired
      ? known
      : { kind: copy.getAttribute('data-folio-block') ?? '', source: copy.getAttribute('aria-label') ?? copy.textContent, display: copy.localName !== 'span' };
    const element = sourceElement(doc, block);
    copy.replaceWith(element);
    const liveElement = paired ? live[i] : undefined;
    return liveElement === undefined ? { element, source: block } : { element, source: block, live: liveElement };
  });
}

function removeComments(root: Element): void {
  const walker = root.ownerDocument.createTreeWalker(root, NodeFilter.SHOW_COMMENT);
  const comments: Node[] = [];
  for (let n = walker.nextNode(); n !== null; n = walker.nextNode()) comments.push(n);
  for (const c of comments) c.parentNode?.removeChild(c);
}

function replaceTaskBoxes(root: Element): void {
  for (const input of [...root.querySelectorAll('input')]) {
    if (input.getAttribute('type') === 'checkbox') {
      input.replaceWith(root.ownerDocument.createTextNode(input.hasAttribute('checked') ? '☑' : '☐'));
    } else {
      input.remove();
    }
  }
}

function unwrap(el: Element): void {
  el.replaceWith(...el.childNodes);
}

/** The inline style of a Shiki token span (`--sl` is the light theme's colour), or null. */
function codeTokenStyle(el: Element): string | null {
  const parts: string[] = [];
  const match = /(?:^|;)\s*--sl\s*:\s*([^;]+)/.exec(el.getAttribute('style') ?? '');
  const colour = match?.[1]?.trim();
  if (colour !== undefined && HEX_COLOUR.test(colour)) parts.push(`color:${colour}`);
  for (const cls of el.classList) {
    const style = CODE_FONT_CLASSES[cls];
    if (style !== undefined) parts.push(style);
  }

  return parts.length === 0 ? null : parts.join(';');
}

/** After `prepareContent`: links, blocked images, attributes and inline styles. */
function finish(root: Element): void {
  const doc = root.ownerDocument;
  // Inline SVG (raw HTML in the document) does not paste into most programs and is the one place a raw-text element
  // (an SVG `style`) could survive; MathML becomes its text. Controls and media have no clipboard form.
  for (const el of [...root.querySelectorAll('svg, textarea, select, button, audio, video, canvas, noembed, xmp, plaintext')]) el.remove();
  for (const el of [...root.querySelectorAll('math')]) el.replaceWith(doc.createTextNode(el.textContent));
  for (const a of [...root.querySelectorAll('a')]) {
    const href = a.getAttribute('href');
    if (href === null || !/^(https?|mailto):/i.test(href.trim()) || !isSafeHref(href)) unwrap(a);
  }

  for (const img of [...root.querySelectorAll('img')]) {
    const src = img.getAttribute('src');
    if (src === null || src === '') {
      const alt = img.getAttribute('alt') ?? '';
      img.replaceWith(doc.createTextNode(alt === '' ? '' : `[${alt}]`));
    }
  }

  for (const el of [root, ...root.querySelectorAll('*')]) {
    const tag = el.localName;
    const tokenStyle = tag === 'span' && el.closest('pre') !== null ? codeTokenStyle(el) : null;
    const align = tag === 'td' || tag === 'th' ? (el.getAttribute('align') ?? /text-align\s*:\s*(left|right|center)/.exec(el.getAttribute('style') ?? '')?.[1] ?? null) : null;
    const kept = KEPT_ATTRIBUTES[tag] ?? [];
    for (const attr of [...el.attributes]) {
      if (!kept.includes(attr.name.toLowerCase())) el.removeAttributeNode(attr);
    }

    const alignStyle = align !== null ? `text-align:${align}` : tag === 'th' ? 'text-align:left' : undefined;
    const styles = [INLINE_STYLES[tag], tokenStyle, alignStyle].filter((s): s is string => s !== undefined && s !== null);
    if (styles.length > 0) el.setAttribute('style', styles.join(';'));
  }

  // A code element inside pre takes the pre's font; its own style would only repeat it.
  for (const code of root.querySelectorAll('pre > code')) code.removeAttribute('style');
}

/**
 * Cleans an extracted selection in place for the clipboard. `policy` is the one the preview renders with; `nonce` is 32
 * lowercase hex digits (the export's token rule, ADR 0601).
 */
export function cleanSelection(extracted: ExtractedSelection, policy: ContentPolicy, nonce: string): CleanedSelection {
  const { root } = extracted;
  removeComments(root);
  const blocks = replaceBlocks(root, extracted.blocks, extracted.blockElements);
  replaceTaskBoxes(root);

  // Image sizes pair with the copies by order; take them before prepareContent drops blocked images' attributes.
  const images = [...root.querySelectorAll('img')];
  const sizes = new Map(images.map((img, i) => [img, extracted.imageSizes[i] ?? {}]));
  const prepared = prepareContent(root, policy, nonce);
  const byToken = new Map<string, RichClipboardImage>();
  for (const image of prepared.images) byToken.set(image.token, { token: image.token, url: image.url, alt: '' });
  for (const img of root.querySelectorAll('img')) {
    const entry = byToken.get(img.getAttribute('src') ?? '');
    const size = sizes.get(img) ?? {};
    if (size.width !== undefined && size.height !== undefined) {
      img.setAttribute('width', String(size.width));
      img.setAttribute('height', String(size.height));
    }

    if (entry === undefined) continue;
    const alt = img.getAttribute('alt') ?? '';
    byToken.set(entry.token, size.width !== undefined && size.height !== undefined ? { ...entry, alt, width: size.width, height: size.height } : { ...entry, alt });
  }

  finish(root);
  return { root, images: prepared.images.map((i) => byToken.get(i.token) ?? { token: i.token, url: i.url, alt: '' }), blocks };
}
