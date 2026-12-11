/**
 * Copy as rich text, the plain-text form (folio-u6y.3, ADR 0620): what a program that takes only text gets. Built from the
 * cleaned copy (not `Selection.toString()`, which would repeat a formula's hidden text and the hidden source of every
 * diagram): blocks on their own lines with a blank line between paragraphs, list items as `- ` or `1. ` with their text
 * indented under the marker, quotes as `> `, table cells separated by a tab, code exactly as written, an image as its alt
 * text in brackets. Lines end with `\n` (the host writes CRLF).
 */

const BLOCKS = new Set(['p', 'div', 'h1', 'h2', 'h3', 'h4', 'h5', 'h6', 'pre', 'blockquote', 'ul', 'ol', 'li', 'table', 'thead', 'tbody', 'tfoot', 'tr', 'hr', 'dl', 'dt', 'dd', 'figure', 'figcaption', 'details', 'summary', 'section', 'article', 'header', 'footer', 'aside', 'nav']);

/** Blocks with a blank line before and after (the rest get a line break). */
const SPACED = new Set(['p', 'h1', 'h2', 'h3', 'h4', 'h5', 'h6', 'pre', 'blockquote', 'table', 'hr', 'dl', 'figure', 'details', 'ul', 'ol']);

/** Elements whose whitespace-only text children are source formatting, not content. */
const STRUCTURAL = new Set(['ul', 'ol', 'table', 'thead', 'tbody', 'tfoot', 'tr', 'blockquote', 'dl', 'div', 'details', 'figure', 'section', 'article']);

class TextBuilder {
  #out = '';
  #breaks = 0;
  #lineStart = true;
  /** Right after a list marker: the item's first block starts on the marker's line. */
  #afterMarker = false;
  /** Written at the start of every line (list indent, quote markers). */
  prefix = '';

  get text(): string {
    const text = this.#out.replace(/\n+$/, '');
    return text.length === 0 ? '' : `${text}\n`;
  }

  /** Asks for a line break (1) or a blank line (2) before the next text. */
  breakLine(count: 1 | 2): void {
    if (this.#out.length > 0 && !this.#afterMarker) this.#breaks = Math.max(this.#breaks, count);
  }

  #flushBreaks(): void {
    if (this.#breaks === 0) return;
    this.#out = this.#out.replace(/ +$/, '');
    const have = /\n*$/.exec(this.#out)?.[0].length ?? 0;
    this.#out += '\n'.repeat(Math.max(0, this.#breaks - have));
    this.#breaks = 0;
    this.#lineStart = true;
  }

  /** Starts a list item: the marker takes the place of the indent's end on this line. */
  marker(marker: string): void {
    this.#flushBreaks();
    if (!this.#lineStart) this.#out += '\n';
    this.#out += this.prefix.slice(0, Math.max(0, this.prefix.length - marker.length)) + marker;
    this.#lineStart = false;
    this.#afterMarker = true;
  }

  /** Writes text. Not `raw`: whitespace is already collapsed, and leading spaces of a line are dropped. */
  write(text: string, raw = false): void {
    const lines = text.split('\n');
    lines.forEach((line, i) => {
      if (i > 0) {
        this.#flushBreaks();
        this.#out += '\n';
        this.#lineStart = true;
      }

      let value = line;
      if (!raw && (this.#lineStart || this.#breaks > 0 || this.#out.endsWith(' '))) value = value.replace(/^ +/, '');
      if (value.length === 0) return;
      this.#flushBreaks();
      if (this.#lineStart) {
        this.#out += this.prefix;
        this.#lineStart = false;
      }

      this.#out += value;
      this.#afterMarker = false;
    });
  }
}

function listMarker(li: Element): string {
  const list = li.parentElement;
  if (list?.localName !== 'ol') return '- ';
  const start = Number.parseInt(list.getAttribute('start') ?? '1', 10);
  const index = [...list.children].filter((c) => c.localName === 'li').indexOf(li);
  return `${String((Number.isFinite(start) ? start : 1) + Math.max(0, index))}. `;
}

function walk(node: Node, out: TextBuilder, inPre: boolean): void {
  if (node.nodeType === Node.TEXT_NODE) {
    const value = node.nodeValue ?? '';
    if (inPre) {
      out.write(value, true);
      return;
    }

    const parent = node.parentElement?.localName ?? '';
    if (value.trim() === '' && STRUCTURAL.has(parent)) return;
    out.write(value.replace(/[\t\n\r ]+/g, ' '));
    return;
  }

  if (!(node instanceof Element)) return;
  const tag = node.localName;
  const children = (pre = inPre): void => {
    for (const child of node.childNodes) walk(child, out, pre);
  };

  switch (tag) {
    case 'br':
      out.write('\n', true);
      return;
    case 'img': {
      const alt = node.getAttribute('alt') ?? '';
      if (alt !== '') out.write(`[${alt}]`);
      return;
    }
    case 'hr':
      out.breakLine(2);
      out.write('---');
      out.breakLine(2);
      return;
    case 'td':
    case 'th':
      if (node.previousElementSibling !== null) out.write('\t', true);
      children();
      return;
    case 'li': {
      const marker = listMarker(node);
      const outer = out.prefix;
      out.breakLine(1);
      out.prefix = outer + ' '.repeat(marker.length);
      out.marker(marker);
      children();
      out.prefix = outer;
      out.breakLine(1);
      return;
    }
    case 'blockquote': {
      const outer = out.prefix;
      out.breakLine(2);
      out.prefix = `${outer}> `;
      children();
      out.prefix = outer;
      out.breakLine(2);
      return;
    }
    default:
      break;
  }

  const block = BLOCKS.has(tag);
  // A list inside a list item continues the item: a line break, not a blank line.
  const nestedList = (tag === 'ul' || tag === 'ol') && node.parentElement?.localName === 'li';
  const gap: 1 | 2 = SPACED.has(tag) && !nestedList ? 2 : 1;
  if (block) out.breakLine(gap);
  children(inPre || tag === 'pre');
  if (block) out.breakLine(gap);
}

/** The plain-text form of a cleaned selection. */
export function toPlainText(root: Element): string {
  const out = new TextBuilder();
  for (const child of root.childNodes) walk(child, out, false);
  return out.text;
}
