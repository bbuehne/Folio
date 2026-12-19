/**
 * Copy as rich text, the RTF form (folio-u6y.3, ADR 0620): for programs that do not read the HTML clipboard format, a WPF
 * RichTextBox first among them (it pastes XAML, RTF and text only), and WordPad.
 *
 * Written from the cleaned copy (`clean.ts`) with a small, fixed vocabulary: paragraphs, headings (bold, 20/16/14/12/11/10 pt),
 * bold, italic, underline, strike, superscript, subscript, monospace code (Consolas), hyperlinks (a `HYPERLINK` field, http,
 * https and mailto only, as `clean.ts` left them), lists (`\listtable`, one list per top-level list, nine levels, bullets
 * or numbers), tables (`\trowd`, single borders), quotes (indented), rules (a bottom border) and line breaks.
 *
 * Every piece of text is escaped here: `\`, `{`, `}` are escaped, characters outside ASCII are `\uN?` (signed 16-bit, so
 * astral characters are their two surrogate halves), control characters other than tab and line feed are dropped. Nothing
 * from the document can therefore start a control word or a group. An image the host resolves is the group
 * `{\*\folioimage <token>}` (ignored by any reader if it stayed), which the host replaces with a picture or with the escaped
 * alt text (ADR 0622); other images are their alt text.
 */
import { IMAGE_TOKEN } from '../export/assemble';
import { BLOCK_PICTURE_TOKEN } from './blockPictures';

const HEADING_HALF_POINTS: Readonly<Record<string, number>> = { h1: 40, h2: 32, h3: 28, h4: 24, h5: 22, h6: 20 };
const BODY = 22;
const CODE = 20;
const LIST_INDENT = 360;
const QUOTE_INDENT = 567;
/** The usable width table columns share (6.5 in, in twips). */
const TABLE_WIDTH = 9360;

/** Escapes text for RTF (see the module comment). */
export function escapeRtf(text: string): string {
  let out = '';
  for (let i = 0; i < text.length; i++) {
    const code = text.charCodeAt(i);
    const ch = text[i] ?? '';
    if (ch === '\\' || ch === '{' || ch === '}') out += `\\${ch}`;
    else if (ch === '\t') out += '\\tab ';
    else if (ch === '\n') out += '\\line ';
    else if (code < 0x20 || code === 0x7f) continue;
    else if (code < 0x80) out += ch;
    else out += `\\u${String(code > 0x7fff ? code - 0x10000 : code)}?`;
  }

  return out;
}

interface ListLevel {
  readonly ordered: boolean;
}

interface ListDefinition {
  readonly id: number;
  readonly levels: ListLevel[];
  readonly start: number;
}

interface InlineState {
  readonly code: boolean;
}

class RtfWriter {
  readonly #lists: ListDefinition[] = [];
  #body = '';

  /** The document: header (fonts, colours, lists) and body. */
  document(): string {
    const fonts = '{\\fonttbl{\\f0\\fswiss\\fcharset0 Calibri;}{\\f1\\fmodern\\fcharset0 Consolas;}}';
    const colours = '{\\colortbl;\\red5\\green99\\blue193;\\red87\\green96\\blue106;\\red208\\green215\\blue222;}';
    let lists = '';
    if (this.#lists.length > 0) {
      lists = `{\\*\\listtable${this.#lists.map((l) => this.#listDefinition(l)).join('')}}`;
      lists += `{\\*\\listoverridetable${this.#lists.map((l) => `{\\listoverride\\listid${String(l.id)}\\listoverridecount0\\ls${String(l.id)}}`).join('')}}`;
    }

    return `{\\rtf1\\ansi\\ansicpg1252\\deff0\\uc1${fonts}${colours}${lists}\\f0\\fs${String(BODY)}\n${this.#body}}`;
  }

  #listDefinition(list: ListDefinition): string {
    let levels = '';
    for (let level = 0; level < 9; level++) {
      const ordered = list.levels[level]?.ordered ?? false;
      const indent = LIST_INDENT * (level + 2);
      const start = level === 0 ? list.start : 1;
      const text = ordered ? `{\\leveltext\\'02\\'0${String(level)}.;}{\\levelnumbers\\'01;}` : `{\\leveltext\\'01\\u8226 ?;}{\\levelnumbers;}`;
      levels += `{\\listlevel\\levelnfc${ordered ? '0' : '23'}\\levelnfcn${ordered ? '0' : '23'}\\leveljc0\\leveljcn0\\levelfollow0\\levelstartat${String(start)}${text}\\fi-${String(LIST_INDENT)}\\li${String(indent)}\\lin${String(indent)}}`;
    }

    return `{\\list\\listtemplateid${String(list.id)}\\listhybrid${levels}{\\listname ;}\\listid${String(list.id)}}`;
  }

  // ---- blocks ----

  /** Writes the block children of `parent`; loose inline content between blocks becomes its own paragraph. */
  blocks(parent: Node, context: BlockContext): void {
    let inline: Node[] = [];
    const flush = (): void => {
      if (inline.some((n) => (n.textContent ?? '').trim() !== '' || (n instanceof Element && (n.localName === 'img' || n.querySelector('img') !== null)))) {
        this.#paragraph(inline, context, `\\fs${String(BODY)}`);
      }

      inline = [];
    };

    for (const child of parent.childNodes) {
      if (child instanceof Element && isBlock(child)) {
        flush();
        this.#block(child, context);
      } else {
        inline.push(child);
      }
    }

    flush();
  }

  #block(el: Element, context: BlockContext): void {
    const tag = el.localName;
    const heading = HEADING_HALF_POINTS[tag];
    if (heading !== undefined) {
      this.#paragraph([...el.childNodes], context, `\\b\\fs${String(heading)}\\sb240`);
      return;
    }

    switch (tag) {
      case 'p':
      case 'dt':
      case 'figcaption':
      case 'summary':
        this.#paragraph([...el.childNodes], context, tag === 'dt' ? `\\b\\fs${String(BODY)}` : `\\fs${String(BODY)}`);
        return;
      case 'pre':
        this.#paragraph([...el.childNodes], context, `\\f1\\fs${String(CODE)}`, true);
        return;
      case 'hr':
        this.#body += `{\\pard\\plain${context.indent()}\\brdrb\\brdrs\\brdrw10\\brsp20\\sa120\\par}\n`;
        return;
      case 'blockquote':
        this.blocks(el, context.quote());
        return;
      case 'dd':
        this.blocks(el, context.quote());
        return;
      case 'ul':
      case 'ol':
        this.#list(el, context);
        return;
      case 'table':
        this.#table(el, context);
        return;
      default:
        // div, section, li outside a list, thead/tbody outside a table...: their content.
        this.blocks(el, context);
    }
  }

  #paragraph(nodes: readonly Node[], context: BlockContext, format: string, pre = false, listPrefix = ''): void {
    let text = '';
    for (const node of nodes) text += this.#inline(node, { code: pre }, pre);
    text = pre ? text.replace(/(?:\\line )+$/, '') : text.replace(/^ +/, '');
    this.#body += `{\\pard\\plain${listPrefix === '' ? context.indent() : listPrefix}\\sa120${format} ${text}\\par}\n`;
  }

  #list(list: Element, context: BlockContext): void {
    const definition = context.list ?? this.#newList(list);
    const level = context.list === undefined ? 0 : context.level + 1;
    // A level's kind is fixed by the first list at that depth (the list table has one kind per level).
    const known: ListLevel | undefined = definition.levels[level];
    const ordered = known === undefined ? list.localName === 'ol' : known.ordered;
    definition.levels[level] = { ordered };
    let number = level === 0 ? definition.start : 1;
    for (const item of list.children) {
      if (item.localName !== 'li') continue;
      const marker = ordered ? `${String(number)}.` : '\\u8226 ?';
      number++;
      const indent = LIST_INDENT * (Math.min(level, 8) + 2) + context.quoteIndent;
      const prefix = `\\ls${String(definition.id)}\\ilvl${String(Math.min(level, 8))}\\fi-${String(LIST_INDENT)}\\li${String(indent)}{\\listtext ${marker}\\tab}`;
      const nested = context.inList(definition, level);
      // The item's first paragraph carries the marker; later ones are indented to the item's text.
      const state = { first: true };
      let inline: Node[] = [];
      const flush = (): void => {
        if (!state.first && inline.every((n) => (n.textContent ?? '').trim() === '')) {
          inline = [];
          return;
        }

        this.#paragraph(inline, nested, `\\fs${String(BODY)}`, false, state.first ? prefix : `\\li${String(indent)}`);
        state.first = false;
        inline = [];
      };

      for (const child of item.childNodes) {
        if (child instanceof Element && (child.localName === 'ul' || child.localName === 'ol')) {
          flush();
          this.#list(child, nested);
        } else if (child instanceof Element && child.localName === 'p') {
          inline.push(...child.childNodes);
          flush();
        } else if (child instanceof Element && isBlock(child)) {
          flush();
          this.#block(child, nested.quote());
        } else {
          inline.push(child);
        }
      }

      if (inline.length > 0 || state.first) flush();
    }
  }

  #newList(list: Element): ListDefinition {
    const start = Number.parseInt(list.getAttribute('start') ?? '1', 10);
    const definition: ListDefinition = { id: this.#lists.length + 1, levels: [], start: Number.isFinite(start) && start >= 0 ? Math.min(start, 32767) : 1 };
    this.#lists.push(definition);
    return definition;
  }

  #table(table: Element, context: BlockContext): void {
    const rows = [...table.querySelectorAll('tr')].filter((r) => r.closest('table') === table);
    const columns = Math.max(1, ...rows.map((r) => [...r.children].filter((c) => c.localName === 'td' || c.localName === 'th').length));
    const width = Math.floor((TABLE_WIDTH - context.quoteIndent) / columns);
    const border = '\\brdrs\\brdrw10\\brdrcf3';
    for (const row of rows) {
      const cells = [...row.children].filter((c) => c.localName === 'td' || c.localName === 'th');
      let line = `\\trowd\\trgaph108\\trleft${String(context.quoteIndent)}`;
      for (let i = 0; i < columns; i++) {
        line += `\\clbrdrt${border}\\clbrdrl${border}\\clbrdrb${border}\\clbrdrr${border}\\cellx${String(context.quoteIndent + width * (i + 1))}`;
      }

      line += '\n';
      for (let i = 0; i < columns; i++) {
        const cell = cells[i];
        const header = cell?.localName === 'th';
        let text = '';
        if (cell !== undefined) for (const node of cell.childNodes) text += this.#inline(node, { code: false }, false);
        const align = /text-align:(left|right|center)/.exec(cell?.getAttribute('style') ?? '')?.[1];
        const alignWord = align === 'right' ? '\\qr' : align === 'center' ? '\\qc' : '\\ql';
        line += `\\pard\\plain\\intbl${alignWord}\\fs${String(BODY)}${header ? '\\b' : ''} ${text.trim()}\\cell\n`;
      }

      this.#body += `${line}\\row\n`;
    }

    this.#body += `{\\pard\\plain\\sa120\\fs8 \\par}\n`;
  }

  // ---- inline ----

  #inline(node: Node, state: InlineState, pre: boolean): string {
    if (node.nodeType === Node.TEXT_NODE) {
      const value = node.nodeValue ?? '';
      return escapeRtf(pre ? value : value.replace(/[\t\n\r ]+/g, ' '));
    }

    if (!(node instanceof Element)) return '';
    const tag = node.localName;
    const children = (inner: InlineState = state): string => [...node.childNodes].map((c) => this.#inline(c, inner, pre)).join('');
    switch (tag) {
      case 'br':
        return '\\line ';
      case 'img': {
        const src = node.getAttribute('src') ?? '';
        const alt = node.getAttribute('alt') ?? '';
        if (IMAGE_TOKEN.test(src)) return `{\\*\\folioimage ${src}}`;
        // A formula or diagram the host pictures (folio-u6y.6): its picture, or its source in code font.
        if (BLOCK_PICTURE_TOKEN.test(src)) return `{\\*\\folioblock ${src}}`;
        return alt === '' ? '' : escapeRtf(`[${alt}]`);
      }
      case 'strong':
      case 'b':
        return `{\\b ${children()}}`;
      case 'em':
      case 'i':
      case 'cite':
      case 'dfn':
        return `{\\i ${children()}}`;
      case 'u':
      case 'ins':
        return `{\\ul ${children()}}`;
      case 'del':
      case 's':
      case 'strike':
        return `{\\strike ${children()}}`;
      case 'sup':
        return `{\\super ${children()}}`;
      case 'sub':
        return `{\\sub ${children()}}`;
      case 'mark':
        return `{\\highlight7 ${children()}}`;
      case 'code':
      case 'kbd':
      case 'samp':
        return state.code ? children() : `{\\f1 ${children({ code: true })}}`;
      case 'a': {
        const href = node.getAttribute('href') ?? '';
        const inner = children();
        if (!/^(https?|mailto):/i.test(href)) return inner;
        // Inside the field instruction the URL is a quoted string: escape it like text and drop quotes.
        const target = escapeRtf(href.replace(/"/g, '%22'));
        return `{\\field{\\*\\fldinst{HYPERLINK "${target}"}}{\\fldrslt{\\ul\\cf1 ${inner}}}}`;
      }
      default:
        return children();
    }
  }
}

/** Where a block is written: its indent (quotes) and the list it belongs to. */
class BlockContext {
  constructor(
    readonly quoteIndent: number,
    readonly list: ListDefinition | undefined,
    readonly level: number,
  ) {}

  indent(): string {
    return this.quoteIndent === 0 ? '' : `\\li${String(this.quoteIndent)}`;
  }

  quote(): BlockContext {
    return new BlockContext(this.quoteIndent + QUOTE_INDENT, this.list, this.level);
  }

  inList(list: ListDefinition, level: number): BlockContext {
    return new BlockContext(this.quoteIndent, list, level);
  }
}

const BLOCK_TAGS = new Set(['p', 'div', 'h1', 'h2', 'h3', 'h4', 'h5', 'h6', 'pre', 'blockquote', 'ul', 'ol', 'li', 'table', 'thead', 'tbody', 'tfoot', 'tr', 'hr', 'dl', 'dt', 'dd', 'figure', 'figcaption', 'details', 'summary', 'section', 'article', 'header', 'footer', 'aside', 'nav']);

function isBlock(el: Element): boolean {
  return BLOCK_TAGS.has(el.localName);
}

/** The RTF form of a cleaned selection. */
export function toRtf(root: Element): string {
  const writer = new RtfWriter();
  writer.blocks(root, new BlockContext(0, undefined, -1));
  return writer.document();
}
