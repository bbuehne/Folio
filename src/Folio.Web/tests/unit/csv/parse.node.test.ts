import { describe, expect, it } from 'vitest';
import { columnLabel, parseDelimited, parseWith, sniffCsvDelimiter } from '../../../src/csv/parse';

const csv = (text: string): string[][] => parseDelimited(text, 'csv').rows;
const tsv = (text: string): string[][] => parseDelimited(text, 'tsv').rows;

describe('CSV parser (RFC 4180)', () => {
  it('parses plain records with LF, CRLF and CR separators', () => {
    const expected = [['a', 'b', 'c'], ['1', '2', '3']];
    expect(csv('a,b,c\n1,2,3')).toEqual(expected);
    expect(csv('a,b,c\r\n1,2,3')).toEqual(expected);
    expect(csv('a,b,c\r1,2,3')).toEqual(expected);
  });

  it('does not start a record after a trailing line break', () => {
    expect(csv('a,b\n1,2\n')).toEqual([['a', 'b'], ['1', '2']]);
    expect(csv('a,b\r\n1,2\r\n')).toEqual([['a', 'b'], ['1', '2']]);
  });

  it('returns no rows for an empty file, an all-blank file and a lone BOM', () => {
    expect(parseDelimited('', 'csv')).toMatchObject({ rows: [], lineCount: 1 });
    expect(csv('\n\n\r\n')).toEqual([]);
    expect(csv('﻿')).toEqual([]);
  });

  it('strips a stray leading BOM (Core normally does)', () => {
    expect(csv('﻿id,name\n1,x')[0]).toEqual(['id', 'name']);
  });

  it('keeps delimiters, quotes and line breaks inside quoted fields', () => {
    expect(csv('"a,b",c')).toEqual([['a,b', 'c']]);
    expect(csv('"say ""hi""",x')).toEqual([['say "hi"', 'x']]);
    expect(csv('"""",x')).toEqual([['"', 'x']]);
    expect(csv('"line1\nline2",x\ny,z')).toEqual([['line1\nline2', 'x'], ['y', 'z']]);
  });

  it('normalises CRLF and CR inside quotes to LF in the value', () => {
    expect(csv('"a\r\nb",1')).toEqual([['a\nb', '1']]);
    expect(csv('"a\rb",1')).toEqual([['a\nb', '1']]);
    expect(csv('"a\nb",1')).toEqual([['a\nb', '1']]);
  });

  it('handles empty fields, a trailing delimiter and a delimiter-only line', () => {
    expect(csv('a,,c')).toEqual([['a', '', 'c']]);
    expect(csv('a,b,')).toEqual([['a', 'b', '']]);
    expect(csv('a,b,\n1,2,3')).toEqual([['a', 'b', ''], ['1', '2', '3']]);
    expect(csv(',')).toEqual([['', '']]);
    expect(csv('""')).toEqual([['']]);
    expect(csv('"",""')).toEqual([['', '']]);
  });

  it('keeps ragged rows as they are', () => {
    expect(csv('a,b,c\n1\n1,2,3,4')).toEqual([['a', 'b', 'c'], ['1'], ['1', '2', '3', '4']]);
  });

  it('skips blank lines between records', () => {
    expect(csv('a,b\n\n1,2\r\n\r\n3,4')).toEqual([['a', 'b'], ['1', '2'], ['3', '4']]);
  });

  it('is lenient about quotes in the wrong place', () => {
    expect(csv('a"b,c')).toEqual([['a"b', 'c']]); // a quote inside an unquoted field is data
    expect(csv('"ab"cd,e')).toEqual([['abcd', 'e']]); // text after the closing quote is kept
    expect(csv('"open,still\nopen')).toEqual([['open,still\nopen']]); // unterminated quote runs to the end
  });

  it('keeps whitespace around fields (no trimming)', () => {
    expect(csv(' a , b ')).toEqual([[' a ', ' b ']]);
    expect(csv('"  a  ",b')).toEqual([['  a  ', 'b']]);
  });

  it('keeps non-BMP characters and combining marks intact', () => {
    expect(csv('😀,"é́"')).toEqual([['😀', 'é́']]);
  });

  it('parses the sample fixture shape', () => {
    const text = 'id,name,city,score,price,notes\n1,"Smith, John",Dallas,88,12.50,"Likes ""quotes"" and, commas"\n3,"O\'Brien, Mary",Boston,72,100.00,"multi\nline note"\n';
    const rows = csv(text);
    expect(rows).toHaveLength(3);
    expect(rows[1]).toEqual(['1', 'Smith, John', 'Dallas', '88', '12.50', 'Likes "quotes" and, commas']);
    expect(rows[2]?.[5]).toBe('multi\nline note');
  });
});

describe('TSV (no quoting, ADR 0250)', () => {
  it('splits on tabs and treats quotes as data', () => {
    expect(tsv('a\tb\tc\n1\t"2\t3')).toEqual([['a', 'b', 'c'], ['1', '"2', '3']]);
    expect(tsv('"a,b"\tc')).toEqual([['"a,b"', 'c']]);
  });

  it('keeps commas as data and handles empty fields and a trailing tab', () => {
    expect(tsv('a,b\tc\t\t')).toEqual([['a,b', 'c', '', '']]);
  });

  it('never lets a field span lines', () => {
    expect(tsv('"a\nb"\tc')).toEqual([['"a'], ['b"', 'c']]);
  });

  it('uses CRLF and CR separators and skips blank lines', () => {
    expect(tsv('a\tb\r\n\r\n1\t2\r3\t4')).toEqual([['a', 'b'], ['1', '2'], ['3', '4']]);
  });
});

describe('source lines', () => {
  it('maps each record to the lines it starts and ends on', () => {
    const t = parseDelimited('h1,h2\n1,2\n"a\nb\nc",3\n4,5\n', 'csv');
    expect(t.startLines).toEqual([1, 2, 3, 6]);
    expect(t.endLines).toEqual([1, 2, 5, 6]);
    expect(t.lineCount).toBe(7); // the editor shows an empty line 7 after the trailing line break
  });

  it('counts blank lines, CRLF and lone CR as one line each', () => {
    const t = parseDelimited('a,b\r\n\r\n1,2\r3,4', 'csv');
    expect(t.startLines).toEqual([1, 3, 4]);
    expect(t.lineCount).toBe(4);
  });

  it('counts a CRLF inside quotes once', () => {
    const t = parseDelimited('"x\r\ny",1\n2,3', 'csv');
    expect(t.startLines).toEqual([1, 3]);
    expect(t.endLines).toEqual([2, 3]);
  });

  it('counts TSV lines the same way', () => {
    const t = parseDelimited('a\tb\n\n1\t2\n', 'tsv');
    expect(t.startLines).toEqual([1, 3]);
    expect(t.lineCount).toBe(4);
  });

  it('stops at maxRecords', () => {
    expect(parseWith('a\nb\nc\nd', ',', true, { maxRecords: 2 }).rows).toEqual([['a'], ['b']]);
  });
});

describe('delimiter sniffing for .csv (ADR 0250)', () => {
  it('keeps the comma for ordinary files and ambiguous input', () => {
    expect(sniffCsvDelimiter('a,b,c\n1,2,3')).toBe(',');
    expect(sniffCsvDelimiter('single column\nanother')).toBe(',');
    expect(sniffCsvDelimiter('')).toBe(',');
  });

  it('picks the semicolon for semicolon files, also with decimal commas', () => {
    expect(sniffCsvDelimiter('name;price\nfoo;1,50\nbar;2,25')).toBe(';');
    expect(parseDelimited('name;price\nfoo;1,50', 'csv').rows).toEqual([['name', 'price'], ['foo', '1,50']]);
  });

  it('is not fooled by semicolons inside quoted fields', () => {
    expect(sniffCsvDelimiter('a,b\n"x;y",z\n"p;q",r')).toBe(',');
  });

  it('never sniffs TSV', () => {
    expect(parseDelimited('a;b\tc', 'tsv').delimiter).toBe('\t');
  });
});

describe('columnLabel', () => {
  it('counts like a spreadsheet', () => {
    expect([0, 1, 25, 26, 27, 51, 52, 701, 702].map(columnLabel)).toEqual(['A', 'B', 'Z', 'AA', 'AB', 'AZ', 'BA', 'ZZ', 'AAA']);
  });
});
