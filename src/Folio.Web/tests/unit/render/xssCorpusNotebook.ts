/**
 * Hostile notebooks (folio-d64.9, ADR 0875). Every case of the Markdown corpus is tried as a Markdown cell, an HTML output and a Markdown
 * output; the rest are attacks only a notebook can carry. Like `xssCorpus.ts` it is shared by the worker test, the jsdom test and Edge.
 */
import { XSS_CORPUS } from './xssCorpus';

export interface NotebookXssCase {
  readonly name: string;
  readonly notebook: string;
}

const P = 'window.__pwned=1';
const shows = (data: Record<string, unknown>, more: Record<string, unknown> = {}): unknown => ({ output_type: 'display_data', data, metadata: {}, ...more });
const cell = (outputs: unknown[], more: Record<string, unknown> = {}): unknown => ({ cell_type: 'code', execution_count: 1, metadata: {}, source: 'x', outputs, ...more });
const book = (cells: unknown[], more: Record<string, unknown> = {}): string => JSON.stringify({ cells, metadata: { language_info: { name: 'python' } }, nbformat: 4, nbformat_minor: 5, ...more });
const SVG = `<svg xmlns="http://www.w3.org/2000/svg" onload="${P}"><script>${P}</script><image href="https://evil.test/x.png"/><foreignObject><img xmlns="http://www.w3.org/1999/xhtml" src="x" onerror="${P}"/></foreignObject></svg>`;
const MARKUP = `"><img src=x onerror="${P}"><script>${P}</script>`;

export const NOTEBOOK_XSS_CORPUS: readonly NotebookXssCase[] = [
  { name: 'JavaScript output', notebook: book([cell([shows({ 'application/javascript': P, 'text/javascript': P, 'application/x-javascript': P })])]) },
  { name: 'widget output', notebook: book([cell([shows({ 'application/vnd.jupyter.widget-view+json': { model_id: MARKUP } })])]) },
  { name: 'SVG output', notebook: book([cell([shows({ 'image/svg+xml': SVG })])]) },
  { name: 'SVG output as a list that starts with HTML', notebook: book([cell([shows({ 'image/svg+xml': [MARKUP, SVG] })])]) },
  { name: 'HTML in the place of a PNG', notebook: book([cell([shows({ 'image/png': MARKUP })])]) },
  { name: 'HTML as Base64 in the place of a PNG', notebook: book([cell([shows({ 'image/png': btoa(MARKUP) })])]) },
  { name: 'markup in every text of an output', notebook: book([cell([{ output_type: 'stream', name: MARKUP, text: MARKUP }, { output_type: 'stream', name: 'stderr', text: MARKUP }, { output_type: 'error', ename: MARKUP, evalue: MARKUP, traceback: [MARKUP] }, shows({ 'text/plain': MARKUP })])]) },
  { name: 'markup as a MIME type', notebook: book([cell([shows({ [MARKUP]: MARKUP })])]) },
  { name: 'markup in JSON', notebook: book([cell([shows({ 'application/json': { [MARKUP]: MARKUP } })])]) },
  { name: 'markup in the text that describes a picture, and in its size', notebook: book([cell([shows({ 'image/svg+xml': '<svg/>', 'text/plain': MARKUP }, { metadata: { 'image/svg+xml': { width: MARKUP, height: MARKUP } } })])]) },
  { name: 'markup in ids, counts, languages and types', notebook: book([cell([], { id: MARKUP, execution_count: MARKUP, metadata: { vscode: { languageId: MARKUP } } }), { cell_type: MARKUP, source: MARKUP, id: 'a" onclick="x' }], { metadata: { language_info: { name: MARKUP }, kernelspec: { language: MARKUP } }, nbformat: MARKUP }) },
  { name: 'an attachment that is HTML', notebook: book([{ cell_type: 'markdown', source: '![a](attachment:a.png) <img src="attachment:a.png"> [x](attachment:a.png)', attachments: { 'a.png': { 'text/html': MARKUP, 'image/png': MARKUP } } }]) },
  { name: 'an attachment whose name is markup', notebook: book([{ cell_type: 'markdown', source: '![a](<attachment:"onerror=alert(1)>)', attachments: {} }]) },
  { name: 'an SVG attachment with script', notebook: book([{ cell_type: 'markdown', source: '![a](attachment:a.svg) <img src="attachment:a.svg">', attachments: { 'a.svg': { 'image/svg+xml': SVG } } }]) },
  { name: 'LaTeX with commands that make links and HTML', notebook: book([cell([shows({ 'text/latex': `$\\href{javascript:${P}}{x} \\htmlData{a=b}{y} \\includegraphics{https://evil.test/x.png}$` })])]) },
  { name: 'LaTeX that is HTML', notebook: book([cell([shows({ 'text/latex': MARKUP })])]) },
  { name: 'attributes only Folio may set', notebook: book([{ cell_type: 'markdown', source: '<div data-folio-nb="note" data-folio-cell="a" data-folio-more="0" data-folio-block="math" data-source-start="1">x</div>' }, cell([shows({ 'text/html': '<details data-folio-more="0" data-folio-nb="code" open><summary>s</summary>x</details>' })])]) },
  { name: 'nbformat 3 outputs', notebook: JSON.stringify({ nbformat: 3, metadata: {}, worksheets: [{ cells: [{ cell_type: 'code', input: 'x', outputs: [{ output_type: 'display_data', javascript: P, html: MARKUP, svg: SVG }, { output_type: 'pyout', json: MARKUP }] }] }] }) },
  ...XSS_CORPUS.map(({ name, markdown }) => ({
    name: `in cells and outputs: ${name}`,
    notebook: book([{ cell_type: 'markdown', source: markdown }, cell([shows({ 'text/html': markdown }), shows({ 'text/markdown': markdown })])]),
  })),
];


/** The attributes Folio puts on the parts of a notebook. The checks of `xssChecks.ts` refuse them, as the notebook must not set them itself. */
const OWN: Readonly<Record<string, RegExp>> = {
  'data-folio-nb': /^(?:code|markdown|raw|in|prompt|out|error|stderr|label|note|picture)$/,
  'data-folio-cell': /^[A-Za-z0-9_-]{1,64}$/,
  'data-folio-more': /^\d{1,3}$/,
};

/** True for an attribute only Folio's own code can have written with this value. */
export function isOwnAttribute(name: string, value: string): boolean {
  return OWN[name]?.test(value) === true;
}
