/**
 * A notebook as the blocks of the preview (folio-d64.9, ADR 0875). Runs in the render worker, before the async-block stage: every cell is
 * one top-level element, so the page draws only the cells that changed.
 *
 * What comes from the notebook reaches the tree in one of three ways: through the preview's own sanitizer (Markdown and HTML), as a text
 * node, or as the `data:` address of an image whose format this module has checked. Nothing is executed. Cells and their parts are
 * marked with `data-folio-nb`, which no notebook can set, because the sanitizer drops the `data-*` of the document's HTML.
 *
 * | `data-folio-nb` | what it is                                                                    |
 * |-----------------|-------------------------------------------------------------------------------|
 * | `code`, `markdown`, `raw` | a cell; `data-folio-cell` holds its id when it has one              |
 * | `in`, `prompt`  | the code of a cell, and the number it was run as                              |
 * | `out`, `error`, `stderr` | an output; `label` names the last two                                |
 * | `note`          | Folio's own words: what was left out, and why                                 |
 *
 * `data-folio-more` marks a part that opens on demand, with its place in the cell.
 */
import type { Element, ElementContent, Properties, Root as HastRoot, RootContent } from 'hast';
import type { Nodes as MdastNodes } from 'mdast';
import type { ContentPolicy } from '../bridge/protocol';
import { cut, displayText } from '../log/display';
import { prettyJson, readJsonLine } from '../log/jsonLine';
import { parse, toHast } from '../markdown';
import { grammarFor } from '../render/highlight';
import { sanitizePreviewTree, type SanitizeCounts } from '../render/sanitize';
import { type RasterFormat, rasterInfo } from './imageSize';
import { type JsonObject, type Notebook, type NotebookCell, type NotebookOutput, objectIn, textOf } from './model';

/** Lines and characters of a text output shown at once, and behind "Show more". */
export const SHOWN_LINES = 200;
export const SHOWN_CHARS = 20_000;
export const MORE_LINES = 2_000;
export const MORE_CHARS = 200_000;
/** Outputs of one cell that are shown. */
export const MAX_OUTPUTS = 100;
export const MAX_HTML_CHARS = 500_000;
export const MAX_SVG_CHARS = 2_000_000;
/** Pixels of one picture: 100 MB decoded. */
export const MAX_PIXELS = 25_000_000;
/** Elements inside each other: far above what anyone writes, far below what a call stack takes. */
const MAX_DEPTH = 300;

interface Context {
  readonly policy: ContentPolicy;
  readonly counts: SanitizeCounts;
  readonly language: string | undefined;
  /** Cells with footnotes so far: their ids would be the same in every cell. */
  footnoteCells: number;
}

/** Numbers the parts of a cell that open on demand. */
interface CellState {
  more: number;
}

const el = (tagName: string, properties: Properties, children: ElementContent[] = []): Element => ({ type: 'element', tagName, properties, children });
const words = (value: string): ElementContent => ({ type: 'text', value });
const note = (text: string): Element => el('p', { dataFolioNb: 'note' }, [words(text)]);
const count = (n: number): string => n.toLocaleString('en-US');

export function renderNotebook(notebook: Notebook, policy: ContentPolicy, counts: SanitizeCounts): HastRoot {
  const context: Context = { policy, counts, language: notebook.language, footnoteCells: 0 };
  const children: RootContent[] = [];
  if (notebook.major > 4) children.push(note(`This notebook has a newer format (nbformat ${String(notebook.major)}) than Folio knows. Parts of it may be missing here.`));
  else if (notebook.major < 3) children.push(note(`This notebook has an old format (nbformat ${String(notebook.major)}). Parts of it may be missing here.`));
  if (notebook.cells.length === 0) children.push(note('This notebook has no cells.'));
  for (const cell of notebook.cells) children.push(cellElement(cell, context));
  return { type: 'root', children };
}

const LABELS = { code: 'Code cell', markdown: 'Text cell', raw: 'Raw cell' } as const;

function cellElement(cell: NotebookCell, context: Context): Element {
  const run = cell.kind !== 'code' ? '' : cell.run === undefined ? ', not run' : `, run ${String(cell.run)}`;
  const properties: Properties = { dataFolioNb: cell.kind, role: 'group', ariaLabel: LABELS[cell.kind] + run, dataSourceStart: cell.startLine, dataSourceEnd: cell.endLine };
  if (cell.id !== undefined) properties['dataFolioCell'] = cell.id;
  let children: ElementContent[];
  try {
    children = cellBody(cell, context);
    if (isTooDeep(children)) throw new RangeError();
  } catch (e) {
    children = [note(e instanceof RangeError ? 'This cell cannot be shown: its content is nested too deeply. Switch to Raw to see it.' : 'This cell cannot be shown. Switch to Raw to see it.')];
  }

  return el('div', properties, children);
}

function cellBody(cell: NotebookCell, context: Context): ElementContent[] {
  if (cell.kind === 'markdown') return markdown(cell.source, context, cell.attachments);
  if (cell.kind === 'raw') return cell.source === '' ? [] : [code(cell.source, undefined)];
  const body: ElementContent[] = [
    el('div', { dataFolioNb: 'in' }, [
      el('span', { dataFolioNb: 'prompt', ariaHidden: 'true' }, [words(`[${cell.run === undefined ? ' ' : String(cell.run)}]`)]),
      code(cell.source, languageOf(cell, context.language)),
    ]),
  ];
  const state: CellState = { more: 0 };
  const outputs = joinStreams(cell.outputs);
  for (const output of outputs.slice(0, MAX_OUTPUTS)) body.push(outputElement(output, context, state));
  if (outputs.length > MAX_OUTPUTS) body.push(note(`${count(outputs.length - MAX_OUTPUTS)} more outputs of this cell are not shown. Switch to Raw to see them.`));
  return body;
}

// ---- Code ---------------------------------------------------------------------------------------

function code(text: string, language: string | undefined): Element {
  return el('pre', {}, [el('code', language === undefined ? {} : { className: [`language-${language}`] }, [words(text)])]);
}

/** A first line that says the cell is in another language, as IPython knows them. */
const CELL_MAGIC = /^\s*%%(bash|sh|html|javascript|js|latex|markdown|perl|ruby|sql|r|svg)\b/i;

/** The grammar for a cell; undefined for a language without one (it is then shown without colours, never drawn as a diagram). */
function languageOf(cell: NotebookCell, notebook: string | undefined): string | undefined {
  const name = (CELL_MAGIC.exec(cell.source)?.[1] ?? cell.language ?? notebook ?? '').toLowerCase();
  return grammarFor(name === 'ipython' ? 'python' : name) ?? undefined;
}

// ---- Markdown -----------------------------------------------------------------------------------

function markdown(source: string, context: Context, attachments: JsonObject): ElementContent[] {
  const text = `\n${source}`; // a cell has no front matter, whatever its first line is
  const { tree } = parse(text);
  if (Object.keys(attachments).length > 0 || source.includes('attachment:')) attach(tree, attachments);
  return clean(toHast(tree, { rawHtml: 'keep', sourcePositions: false }), text, context);
}

/** The sanitizer of the preview. The positions it adds are those of the cell's own text, not of the file, so they go. */
function clean(tree: HastRoot, source: string, context: Context): ElementContent[] {
  const children = sanitizePreviewTree(tree, source, context.policy, context.counts).children.filter((c) => c.type === 'element' || c.type === 'text');
  const found = { footnotes: false };
  each(children, (e) => {
    for (const name of ['dataSourceStart', 'dataSourceEnd', 'dataSourceOffsetStart', 'dataSourceOffsetEnd', 'dataTaskMarker']) Reflect.deleteProperty(e.properties, name);
    if (e.properties['dataFootnotes'] !== undefined) found.footnotes = true;
  });
  if (found.footnotes && ++context.footnoteCells > 1) renameFootnotes(children, context.footnoteCells);
  return children;
}

const FOOTNOTE_ID = /^(#?user-content-)(fn-|fnref-|footnote-label)/;

function renameFootnotes(children: ElementContent[], cell: number): void {
  const renamed = (value: unknown): unknown => {
    if (Array.isArray(value)) return value.map(renamed);
    return typeof value === 'string' ? value.replace(FOOTNOTE_ID, `$1c${String(cell)}-$2`) : value;
  };
  each(children, (e) => {
    for (const name of ['id', 'href', 'ariaDescribedBy', 'ariaLabelledBy']) {
      const value = e.properties[name];
      if (value !== undefined) e.properties[name] = renamed(value) as Properties[string];
    }
  });
}

function each(children: readonly ElementContent[], fn: (e: Element) => void): void {
  const open = [...children];
  for (let next = open.pop(); next !== undefined; next = open.pop()) {
    if (next.type !== 'element') continue;
    fn(next);
    open.push(...next.children);
  }
}

function isTooDeep(children: readonly ElementContent[]): boolean {
  let level = children;
  for (let depth = 0; level.length > 0; depth++) {
    if (depth > MAX_DEPTH) return true;
    level = level.flatMap((c) => (c.type === 'element' ? c.children : []));
  }

  return false;
}

/** Puts the attached images in place of `attachment:name`; one that is missing or cannot be shown becomes words. */
function attach(tree: MdastNodes, attachments: JsonObject): void {
  const open: MdastNodes[] = [tree];
  for (let node = open.pop(); node !== undefined; node = open.pop()) {
    if ('children' in node) open.push(...node.children);
    if ((node.type === 'image' || node.type === 'definition') && node.url.startsWith('attachment:')) {
      const found = attachment(node.url.slice('attachment:'.length), attachments);
      if ('src' in found) node.url = found.src;
      else if (node.type === 'image') Object.assign(node, { type: 'text', value: `[${found.problem}]` });
    } else if (node.type === 'html') {
      node.value = node.value.replace(/(\bsrc\s*=\s*)(["'])attachment:([^"'<>]*)\2/gi, (whole: string, before: string, _quote: string, name: string) => {
        const found = attachment(name, attachments);
        return 'src' in found ? `${before}"${found.src}"` : whole;
      });
    }
  }
}

function attachment(name: string, attachments: JsonObject): { readonly src: string } | { readonly problem: string } {
  let decoded = name;
  try {
    decoded = decodeURIComponent(name);
  } catch {
    // not encoded
  }

  const key = [name, decoded].find((n) => Object.hasOwn(attachments, n));
  const shown = cut(decoded, 80);
  if (key === undefined) return { problem: `Attachment ${shown} is missing` };
  const bundle = objectIn(attachments, key);
  for (const mime of PICTURES) {
    if (!Object.hasOwn(bundle, mime)) continue;
    const found = picture(mime, bundle[mime]);
    return 'src' in found ? found : { problem: `Attachment ${shown} is not shown: ${found.problem}` };
  }

  return { problem: `Attachment ${shown} is not a picture Folio shows` };
}

// ---- Pictures -----------------------------------------------------------------------------------

const PICTURES = ['image/svg+xml', 'image/png', 'image/jpeg', 'image/gif', 'image/webp'] as const;

interface Picture {
  readonly src: string;
  readonly width?: number;
  readonly height?: number;
}

const FORMAT_NAMES: Record<RasterFormat, string> = { png: 'PNG', jpeg: 'JPEG', gif: 'GIF', webp: 'WebP' };

/** The address of a picture. An `<img>` neither runs nor loads anything an SVG holds. */
function picture(mime: (typeof PICTURES)[number], value: unknown): Picture | { readonly problem: string } {
  const text = textOf(value) ?? '';
  if (mime === 'image/svg+xml') {
    if (text.length > MAX_SVG_CHARS) return { problem: `the SVG is larger than ${count(MAX_SVG_CHARS)} characters` };
    const root = /<svg\b[^<>]*>/i.exec(text)?.[0];
    if (root === undefined) return { problem: 'it is not an SVG picture' };
    // An `<img>` reads it as XML, which needs the namespace that HTML does without.
    const xml = /\sxmlns\s*=/.test(root) ? text : text.replace(/<svg\b/i, '<svg xmlns="http://www.w3.org/2000/svg"');
    try {
      return { src: `data:image/svg+xml;charset=utf-8,${encodeURIComponent(xml)}` };
    } catch {
      return { problem: 'its text is damaged' };
    }
  }

  const base64 = text.replace(/\s+/g, '');
  const info = headerOf(base64);
  if (info === undefined) return { problem: 'it is damaged, or not a PNG, JPEG, GIF or WebP picture' };
  if (info.width * info.height > MAX_PIXELS) {
    return { problem: `the ${FORMAT_NAMES[info.format]} has ${count(info.width)} × ${count(info.height)} pixels, and Folio shows at most ${count(MAX_PIXELS)}` };
  }

  return { src: `data:image/${info.format};base64,${base64}`, width: info.width, height: info.height };
}

/** Most headers are at the start; a photo with a preview inside may need all of it. */
const HEADER_CHARS = 64 * 1024;

function headerOf(base64: string): ReturnType<typeof rasterInfo> {
  if (!/^[A-Za-z0-9+/]+={0,2}$/.test(base64)) return undefined;
  try {
    const read = (chars: string): ReturnType<typeof rasterInfo> => rasterInfo(Uint8Array.from(atob(chars), (c) => c.charCodeAt(0)));
    return (base64.length > HEADER_CHARS ? read(base64.slice(0, HEADER_CHARS)) : undefined) ?? read(base64);
  } catch {
    return undefined; // a length no Base64 has
  }
}

// ---- Outputs ------------------------------------------------------------------------------------

/** Joins the pieces a stream was saved in. */
function joinStreams(outputs: readonly NotebookOutput[]): NotebookOutput[] {
  const joined: NotebookOutput[] = [];
  for (const output of outputs) {
    const last = joined.at(-1);
    if (output.kind === 'text' && last?.kind === 'text' && last.stream === output.stream) joined[joined.length - 1] = { ...last, text: last.text + output.text };
    else joined.push(output);
  }

  return joined;
}

function outputElement(output: NotebookOutput, context: Context, state: CellState): Element {
  if (output.kind === 'error') return el('div', { dataFolioNb: 'error' }, [label('Error'), ...textParts(output.text, state)]);
  if (output.kind === 'text') {
    return output.stream === 'stderr'
      ? el('div', { dataFolioNb: 'stderr' }, [label('stderr'), ...textParts(output.text, state)])
      : el('div', { dataFolioNb: 'out' }, textParts(output.text, state));
  }

  return el('div', { dataFolioNb: 'out' }, dataParts(output, context, state));
}

const label = (text: string): Element => el('span', { dataFolioNb: 'label' }, [words(text)]);

/** A line as a terminal would leave it: what was written over with a carriage return is gone. */
function terminalLine(line: string): string {
  if (!line.includes('\r')) return displayText(line);
  return displayText(line.split('\r').findLast((part) => part !== '') ?? '');
}

/** A text output: its start, more of it on demand, and a word about the rest. */
function textParts(text: string, state: CellState): ElementContent[] {
  return shownText(text.replace(/\r?\n$/, '').split('\n').map(terminalLine).join('\n'), state);
}

function shownText(text: string, state: CellState): ElementContent[] {
  const first = pieceEnd(text, 0, SHOWN_LINES, SHOWN_CHARS);
  const parts: ElementContent[] = [code(text.slice(0, first), undefined)];
  if (first === text.length) return parts;
  const from = text[first] === '\n' ? first + 1 : first;
  const end = pieceEnd(text, from, MORE_LINES, MORE_CHARS);
  const more = text.slice(from, end);
  const n = more.split('\n').length;
  const lines = from === first ? 'Show more' : n === 1 ? 'Show 1 more line' : `Show ${count(n)} more lines`;
  parts.push(el('details', { dataFolioMore: String(state.more++) }, [el('summary', {}, [words(lines)]), code(more, undefined)]));
  if (end < text.length) parts.push(note('This output is longer. Switch to Raw to see all of it.'));
  return parts;
}

/** Where a piece of at most `maxLines` lines and `maxChars` characters ends that starts at `from`: at a line break when it can. */
function pieceEnd(text: string, from: number, maxLines: number, maxChars: number): number {
  let end = from;
  for (let lines = 0; lines < maxLines; lines++) {
    const at = text.indexOf('\n', lines === 0 ? from : end + 1);
    const next = at < 0 ? text.length : at;
    if (next - from > maxChars) return lines === 0 ? from + cut(text.slice(from, from + maxChars + 1), maxChars).length : end;
    end = next;
    if (at < 0) break;
  }

  return end;
}

/** The forms of an output, the one that shows most first. */
const FORMS = ['text/html', 'text/markdown', 'text/latex', ...PICTURES, 'application/json', 'text/plain'] as const;
type Form = (typeof FORMS)[number];

const isPicture = (form: Form): form is (typeof PICTURES)[number] => (PICTURES as readonly string[]).includes(form);

type DataOutput = Extract<NotebookOutput, { kind: 'data' }>;

function dataParts(output: DataOutput, context: Context, state: CellState): ElementContent[] {
  const left = leftOut(Object.keys(output.data));
  const problems: string[] = [];
  let shown: ElementContent[] | undefined;
  for (const form of FORMS) {
    if (!Object.hasOwn(output.data, form)) continue;
    const result = formParts(form, output, context, state);
    if ('problem' in result) {
      if (result.problem !== undefined) problems.push(result.problem);
      if (result.active === true) left.push('scripts');
      continue;
    }

    if (result.active === true) left.push('scripts and other active parts');
    shown = result.parts;
    break;
  }

  const notes = problems.map(note);
  if (left.length > 0) notes.push(note(`Left out: ${[...new Set(left)].join(', ')}. Folio does not run code from a notebook.`));
  if (shown === undefined && notes.length === 0) {
    const types = Object.keys(output.data).slice(0, 5).map((t) => cut(displayText(t), 60));
    notes.push(note(types.length === 0 ? 'This output is empty.' : `This output has no form Folio can show (${types.join(', ')}).`));
  }

  return [...(shown ?? []), ...notes];
}

/** The forms that only code can show. */
function leftOut(types: readonly string[]): string[] {
  const left: string[] = [];
  for (const type of types) {
    if (/^(?:application|text)\/(?:x-)?(?:java|ecma)script\b/i.test(type)) left.push('JavaScript');
    else if (/^application\/vnd\.jupyter\.widget/i.test(type)) left.push('an interactive widget');
    else if (/^application\/vnd\.(?:plotly|bokeh|holoviews|vega|altair)/i.test(type)) left.push('an interactive chart');
  }

  return left;
}

type FormResult = { readonly parts: ElementContent[]; readonly active?: boolean } | { readonly problem: string | undefined; readonly active?: boolean };

/** What the sanitizer takes out of an HTML output that a reader would miss. Styles are not worth a word: every table of pandas has them. */
const ACTIVE_HTML = /<(?:script|iframe|object|embed|svg|canvas|video|audio|form|button|select|textarea)\b|\son[a-z]+\s*=/i;

function formParts(form: Form, output: DataOutput, context: Context, state: CellState): FormResult {
  if (form === 'application/json') {
    const json = output.json(form);
    if (json === undefined) return { problem: undefined };
    if (readJsonLine(json).kind === 'raw') return { parts: textParts(json, state) };
    return { parts: shownText(prettyJson(json, SHOWN_CHARS + MORE_CHARS + 1).text, state) };
  }

  const text = textOf(output.data[form]);
  if (text === undefined) return { problem: undefined };
  if (isPicture(form)) {
    const found = picture(form, text);
    if ('problem' in found) return { problem: `The picture is not shown: ${found.problem}.` };
    return { parts: [pictureElement(found, form, output)] };
  }

  switch (form) {
    case 'text/html': {
      if (text.length > MAX_HTML_CHARS) return { problem: `The HTML of this output is not shown: it is longer than ${count(MAX_HTML_CHARS)} characters.` };
      const parts = clean({ type: 'root', children: [{ type: 'raw', value: text }] }, text, context);
      const active = ACTIVE_HTML.test(text);
      return showsSomething(parts) ? { parts, active } : { problem: undefined, active };
    }

    case 'text/markdown':
      return { parts: markdown(text, context, {}) };
    case 'text/latex':
      return { parts: latex(text, context) };
    case 'text/plain':
      return { parts: textParts(text, state) };
  }
}

function showsSomething(parts: readonly ElementContent[]): boolean {
  const open = [...parts];
  for (let next = open.pop(); next !== undefined; next = open.pop()) {
    if (next.type === 'text' && next.value.trim() !== '') return true;
    if (next.type !== 'element') continue;
    if (next.tagName === 'img' || next.tagName === 'hr' || next.tagName === 'input') return true;
    open.push(...next.children);
  }

  return false;
}

const FORMULA = [/^\$\$((?:(?!\$\$)[\s\S])*)\$\$$/, /^\$([^$]+)\$$/, /^\\\[((?:(?!\\\])[\s\S])*)\\\]$/, /^\\\(((?:(?!\\\))[\s\S])*)\\\)$/];

/** One formula, or text with formulas in it. */
function latex(text: string, context: Context): ElementContent[] {
  const trimmed = text.trim();
  if (trimmed.startsWith('\\begin{') && trimmed.endsWith('}')) return [code(trimmed, 'math')];
  for (const pattern of FORMULA) {
    const formula = pattern.exec(trimmed)?.[1];
    if (formula !== undefined) return [code(formula, 'math')];
  }

  return markdown(trimmed, context, {});
}

function pictureElement(found: Picture, form: Form, output: DataOutput): Element {
  const own = objectIn(output.metadata, form);
  const size = (value: unknown): number | undefined => (typeof value === 'number' && value >= 1 && value <= 20_000 ? Math.round(value) : undefined);
  const width = size(own['width']);
  const height = size(own['height']);
  const properties: Properties = { src: found.src, alt: cut((textOf(output.data['text/plain']) ?? '').replace(/\s+/g, ' ').trim(), 200) || 'Picture made by the cell' };
  // The size is known before the picture is decoded, so nothing below it moves. The notebook may ask for another one.
  const ratio = found.width !== undefined && found.height !== undefined ? found.height / found.width : undefined;
  const w = width ?? (height !== undefined && ratio !== undefined ? Math.max(1, Math.round(height / ratio)) : found.width);
  const h = height ?? (width !== undefined && ratio !== undefined ? Math.max(1, Math.round(width * ratio)) : found.height);
  if (w !== undefined) properties['width'] = w;
  if (h !== undefined) properties['height'] = h;
  return el('p', { dataFolioNb: 'picture' }, [el('img', properties)]);
}
