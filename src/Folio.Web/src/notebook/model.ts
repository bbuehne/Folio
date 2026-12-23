/**
 * Reads the JSON of a Jupyter notebook (folio-d64.9, ADR 0875): its cells, in order, each with the lines it takes in the file. nbformat 4,
 * and 3 brought to the shape of 4. Every value is checked where it is used: the file may hold anything. DOM-free.
 */
import { itemsAt, memberAt, skipSpace } from '../json/scan';

export type JsonObject = Readonly<Record<string, unknown>>;

export interface NotebookCell {
  readonly kind: 'code' | 'markdown' | 'raw';
  /** The id of nbformat 4.5, when it is well-formed and no other cell has it. */
  readonly id: string | undefined;
  readonly startLine: number;
  readonly endLine: number;
  readonly source: string;
  /** The number the code was run as. */
  readonly run: number | undefined;
  /** The language the cell itself names. */
  readonly language: string | undefined;
  readonly attachments: JsonObject;
  readonly outputs: readonly NotebookOutput[];
}

export type NotebookOutput =
  | { readonly kind: 'text'; readonly stream: string; readonly text: string }
  | { readonly kind: 'error'; readonly text: string }
  | {
      readonly kind: 'data';
      /** The forms of the output by MIME type. */
      readonly data: JsonObject;
      readonly metadata: JsonObject;
      /** The characters the file has for the JSON form `mime`. */
      readonly json: (mime: string) => string | undefined;
    };

export interface Notebook {
  readonly cells: readonly NotebookCell[];
  /** The language of the code, as the notebook names it. */
  readonly language: string | undefined;
  readonly major: number;
}

/** A file that cannot be read as a notebook now; `reason` is a sentence for the user. */
export interface Unreadable {
  readonly reason: string;
}

const NOTHING: JsonObject = {};

function isObject(value: unknown): value is JsonObject {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function own(from: JsonObject, key: string): unknown {
  return Object.hasOwn(from, key) ? from[key] : undefined;
}

export function objectIn(from: JsonObject, key: string): JsonObject {
  const value = own(from, key);
  return isObject(value) ? value : NOTHING;
}

function listIn(from: JsonObject, key: string): readonly unknown[] {
  const value = own(from, key);
  return Array.isArray(value) ? value : [];
}

function nameIn(from: JsonObject, key: string): string | undefined {
  const value = own(from, key);
  return typeof value === 'string' && value.trim() !== '' ? value.trim() : undefined;
}

/** A text of the format: a string, or a list of strings that belong together. */
export function textOf(value: unknown): string | undefined {
  if (typeof value === 'string') return value;
  return Array.isArray(value) ? value.filter((v) => typeof v === 'string').join('') : undefined;
}

/** Counts lines as the editor does (CRLF, CR and LF each end one), going forward through the text. */
class LineCounter {
  readonly #text: string;
  #at = 0;
  #line = 1;

  constructor(text: string) {
    this.#text = text;
  }

  lineAt(offset: number): number {
    for (; this.#at < offset; this.#at++) {
      const c = this.#text.charCodeAt(this.#at);
      if (c === 10 || (c === 13 && this.#text.charCodeAt(this.#at + 1) !== 10)) this.#line++;
    }

    return this.#line;
  }
}

export function readNotebook(text: string): Notebook | Unreadable {
  if (text.trim() === '') return { reason: 'This file is empty.' };
  let root: unknown;
  try {
    root = JSON.parse(text);
  } catch (e) {
    const at = e instanceof Error ? /\bposition (\d+)/.exec(e.message)?.[1] : undefined;
    const where = at === undefined ? '' : ` (line ${String(new LineCounter(text).lineAt(Number(at)))})`;
    return { reason: `This file is not a complete notebook: its JSON cannot be read${where}.` };
  }

  if (!isObject(root)) return { reason: 'This file is not a notebook: it holds other JSON.' };
  const lists = cellLists(root, text);
  if (lists === undefined) return { reason: 'This file is not a notebook: it has no list of cells.' };

  const lines = new LineCounter(text);
  const ids = new Set<string>();
  const cells: NotebookCell[] = [];
  for (const { values, start } of lists) {
    itemsAt(text, start).forEach((item, i) => {
      const value = values[i];
      const startLine = lines.lineAt(item.start);
      const cell = readCell(isObject(value) ? value : NOTHING, text, item.start);
      const id = cell.id !== undefined && !ids.has(cell.id) ? cell.id : undefined;
      if (id !== undefined) ids.add(id);
      cells.push({ ...cell, id, startLine, endLine: lines.lineAt(item.end) });
    });
  }

  const metadata = objectIn(root, 'metadata');
  const major = own(root, 'nbformat');
  return {
    cells,
    language: nameIn(objectIn(metadata, 'language_info'), 'name') ?? nameIn(objectIn(metadata, 'kernelspec'), 'language'),
    major: typeof major === 'number' ? major : 4,
  };
}

interface CellList {
  readonly values: readonly unknown[];
  /** Where the list starts in the text. */
  readonly start: number;
}

function cellLists(root: JsonObject, text: string): CellList[] | undefined {
  const at = skipSpace(text, 0);
  const cells = own(root, 'cells');
  if (Array.isArray(cells)) return [{ values: cells, start: memberAt(text, at, 'cells')?.start ?? 0 }];
  const sheets = own(root, 'worksheets');
  if (!Array.isArray(sheets)) return undefined;
  const lists: CellList[] = [];
  itemsAt(text, memberAt(text, at, 'worksheets')?.start ?? 0).forEach((item, i) => {
    const sheet: unknown = sheets[i];
    const member = memberAt(text, item.start, 'cells');
    if (isObject(sheet) && member !== undefined) lists.push({ values: listIn(sheet, 'cells'), start: member.start });
  });
  return lists;
}

function readCell(cell: JsonObject, text: string, at: number): Omit<NotebookCell, 'startLine' | 'endLine'> {
  const type = own(cell, 'cell_type');
  const id = own(cell, 'id');
  const base = {
    id: typeof id === 'string' && /^[A-Za-z0-9_-]{1,64}$/.test(id) ? id : undefined,
    source: textOf(own(cell, 'source')) ?? textOf(own(cell, 'input')) ?? '',
    run: undefined,
    language: undefined,
    attachments: objectIn(cell, 'attachments'),
    outputs: [],
  };
  if (type === 'markdown') return { ...base, kind: 'markdown' };
  if (type === 'heading') {
    const level = own(cell, 'level');
    const marks = '#'.repeat(typeof level === 'number' ? Math.min(6, Math.max(1, Math.trunc(level))) : 1);
    return { ...base, kind: 'markdown', source: `${marks} ${base.source.replace(/\s+/g, ' ')}` };
  }

  if (type !== 'code') return { ...base, kind: 'raw' };
  const run = own(cell, 'execution_count') ?? own(cell, 'prompt_number');
  const starts = itemsAtMember(text, at, 'outputs');
  return {
    ...base,
    kind: 'code',
    run: typeof run === 'number' && Number.isSafeInteger(run) ? run : undefined,
    language: nameIn(objectIn(objectIn(cell, 'metadata'), 'vscode'), 'languageId') ?? nameIn(cell, 'language'),
    outputs: listIn(cell, 'outputs').map((o, i) => readOutput(isObject(o) ? o : NOTHING, text, starts[i])),
  };
}

function itemsAtMember(text: string, at: number, key: string): number[] {
  const member = memberAt(text, at, key);
  return member === undefined || text[member.start] !== '[' ? [] : itemsAt(text, member.start).map((i) => i.start);
}

/** The names nbformat 3 used for the forms of an output. */
const OLD_NAMES: readonly (readonly [string, string])[] = [
  ['html', 'text/html'], ['markdown', 'text/markdown'], ['latex', 'text/latex'], ['svg', 'image/svg+xml'], ['png', 'image/png'], ['jpeg', 'image/jpeg'],
  ['json', 'application/json'], ['javascript', 'application/javascript'], ['pdf', 'application/pdf'], ['text', 'text/plain'],
];

function readOutput(output: JsonObject, text: string, at: number | undefined): NotebookOutput {
  const type = own(output, 'output_type');
  if (type === 'stream') {
    return { kind: 'text', stream: nameIn(output, 'name') ?? nameIn(output, 'stream') ?? 'stdout', text: textOf(own(output, 'text')) ?? '' };
  }

  if (type === 'error' || type === 'pyerr') {
    const trace = listIn(output, 'traceback').filter((l) => typeof l === 'string');
    const name = nameIn(output, 'ename') ?? 'Error';
    const value = textOf(own(output, 'evalue')) ?? '';
    return { kind: 'error', text: trace.length > 0 ? trace.join('\n') : value === '' ? name : `${name}: ${value}` };
  }

  const metadata = objectIn(output, 'metadata');
  const data = own(output, 'data');
  if (isObject(data)) {
    return {
      kind: 'data',
      data,
      metadata,
      json: (mime) => {
        const bundle = at === undefined ? undefined : memberAt(text, at, 'data');
        const form = bundle === undefined ? undefined : memberAt(text, bundle.start, mime);
        return form === undefined ? undefined : text.slice(form.start, form.end);
      },
    };
  }

  const forms = OLD_NAMES.filter(([old]) => Object.hasOwn(output, old)).map(([old, mime]) => [mime, output[old]] as const);
  // nbformat 3 kept JSON as a string that holds the JSON text.
  return { kind: 'data', data: Object.fromEntries(forms), metadata, json: () => textOf(own(output, 'json')) };
}
