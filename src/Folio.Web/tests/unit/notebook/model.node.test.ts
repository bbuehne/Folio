import { describe, expect, it } from 'vitest';
import { type Notebook, readNotebook, type Unreadable } from '../../../src/notebook/model';
import { code, md, nb } from './helpers';

function read(text: string): Notebook {
  const result = readNotebook(text);
  if ('reason' in result) throw new Error(result.reason);
  return result;
}

const reason = (text: string): string => (readNotebook(text) as Unreadable).reason;

describe('readNotebook', () => {
  it('reads the cells with the lines they take in the file, whatever its line breaks are', () => {
    const text = nb([md('# A'), code('x = 1')]);
    const { cells } = read(text);
    const lines = text.split('\n');
    expect(cells.map((c) => c.source)).toEqual(['# A', 'x = 1']);
    for (const cell of cells) {
      expect(lines[cell.startLine - 1]).toBe('  {');
      expect(lines[cell.endLine - 1]).toMatch(/^ {2}\},?$/);
    }

    expect(cells[1]?.startLine).toBe((cells[0]?.endLine ?? 0) + 1);
    for (const br of ['\r\n', '\r']) expect(read(text.replaceAll('\n', br)).cells.map((c) => [c.startLine, c.endLine])).toEqual(cells.map((c) => [c.startLine, c.endLine]));
  });

  it('joins a source that is a list, and leaves out what is not text in it', () => {
    expect(read(nb([md('x'), { cell_type: 'markdown', source: ['a\n', 7, 'b'] }])).cells[1]?.source).toBe('a\nb');
  });

  it('takes the last of a repeated key for the cells and for their place', () => {
    const text = '{"cells":[{"cell_type":"markdown","source":"old"}],\n"cells":[\n{"cell_type":"markdown","source":"new"}],"nbformat":4}';
    expect(read(text).cells.map((c) => [c.source, c.startLine])).toEqual([['new', 3]]);
  });

  it('takes an id only when it is well-formed and the first of its kind', () => {
    const { cells } = read(nb([md('a', { id: 'one' }), md('b', { id: 'one' }), md('c', { id: 'x"] *' }), md('d', { id: 5 })]));
    expect(cells.map((c) => c.id)).toEqual(['one', undefined, undefined, undefined]);
  });

  it('survives cells, outputs and metadata of any type', () => {
    const { cells } = read(nb([null, 5, 'x', [], {}, { cell_type: 'code', outputs: {}, source: {}, metadata: [], execution_count: '1' }, { cell_type: 'code', outputs: [null, 3, { output_type: 5 }] }], { metadata: null }));
    expect(cells).toHaveLength(7);
    expect(cells[5]).toMatchObject({ kind: 'code', source: '', run: undefined, outputs: [] });
    expect(cells[6]?.outputs).toHaveLength(3);
  });

  it('does not take what every object inherits for content', () => {
    expect(reason('{"__proto__":{"cells":[]}}')).toMatch(/no list of cells/);
    expect(read(nb([{ cell_type: 'code', source: 'x', outputs: [{ output_type: 'display_data', data: {} }] }])).cells[0]?.outputs[0]).toMatchObject({ kind: 'data', data: {} });
  });

  it('reads nbformat 3: sheets, input, prompt numbers, headings, and outputs without a bundle', () => {
    const text = JSON.stringify({
      nbformat: 3,
      metadata: {},
      worksheets: [
        {
          cells: [
            { cell_type: 'heading', level: 2, source: 'Old\nstyle' },
            {
              cell_type: 'code', language: 'python', input: ['1+1'], prompt_number: 7,
              outputs: [{ output_type: 'pyout', prompt_number: 7, text: ['2'] }, { output_type: 'stream', stream: 'stderr', text: 'careful' }, { output_type: 'pyerr', ename: 'E', evalue: 'v', traceback: [] }],
            },
          ],
        },
        { cells: [{ cell_type: 'markdown', source: 'second sheet' }] },
      ],
    }, null, 1);
    const { cells, major } = read(text);
    expect(major).toBe(3);
    expect(cells.map((c) => c.source)).toEqual(['## Old style', '1+1', 'second sheet']);
    expect(cells[1]).toMatchObject({ kind: 'code', run: 7, language: 'python' });
    expect(cells[1]?.outputs).toMatchObject([{ kind: 'data', data: { 'text/plain': ['2'] } }, { kind: 'text', stream: 'stderr', text: 'careful' }, { kind: 'error', text: 'E: v' }]);
  });

  it('says why a file cannot be read', () => {
    expect(reason('')).toBe('This file is empty.');
    expect(reason(' \n')).toBe('This file is empty.');
    const half = nb([md('a'), md('b')]).slice(0, 90);
    expect(reason(half)).toBe(`This file is not a complete notebook: its JSON cannot be read (line ${String(half.split('\n').length)}).`);
    expect(reason('[1,2]')).toMatch(/other JSON/);
    expect(reason('{"a":1}')).toMatch(/no list of cells/);
    expect(reason('{"cells":{}}')).toMatch(/no list of cells/);
  });

  it('is not stopped by deep nesting', () => {
    const deep = `{"cells":[{"cell_type":"raw","source":"x","metadata":{"a":${'['.repeat(3000)}${']'.repeat(3000)}}}]}`;
    expect(read(deep).cells[0]?.source).toBe('x');
  });
});
