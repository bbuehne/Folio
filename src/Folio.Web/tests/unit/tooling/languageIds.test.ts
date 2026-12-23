/**
 * The host picks the editor language id (Folio.ViewModels `FormatInfo`); the page must know every
 * id it can send, or that format silently shows as plain text. Reads the C# source on purpose.
 */
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { describe, expect, it } from 'vitest';
import { FOLIO_GRAMMARS } from '../../../src/editor/grammars';
import { FOLIO_LANGUAGE_IDS, isSupportedLanguageId, MONACO_LANGUAGE_IDS, resolveLanguageId } from '../../../src/editor/languageIds';

const formatInfo = resolve(import.meta.dirname, '../../../../Folio.ViewModels/Documents/FormatInfo.cs');

describe('language ids', () => {
  it('cover every LanguageId Folio.ViewModels FormatInfo sends', () => {
    const source = readFileSync(formatInfo, 'utf8');
    const ids = [...source.matchAll(/new\(FormatKind\.\w+, "([^"]+)"/g)].map((m) => m[1] ?? '');
    expect(ids.length).toBeGreaterThan(10);
    expect(ids.filter((id) => !isSupportedLanguageId(id))).toEqual([]);
  });

  it('resolve case-insensitively and fall back to plain text', () => {
    expect(resolveLanguageId('Markdown')).toBe('markdown');
    expect(resolveLanguageId(' latex ')).toBe('latex');
    expect(resolveLanguageId('brainfuck')).toBe('plaintext');
    expect(isSupportedLanguageId('brainfuck')).toBe(false);
    expect(resolveLanguageId('svg')).toBe('xml');
    expect(resolveLanguageId('image')).toBe('plaintext');
  });

  it('have one Folio grammar per Folio id and no overlap with Monaco ids', () => {
    expect(FOLIO_GRAMMARS.map((g) => g.id).sort()).toEqual([...FOLIO_LANGUAGE_IDS].sort());
    expect(MONACO_LANGUAGE_IDS.filter((id) => (FOLIO_LANGUAGE_IDS as readonly string[]).includes(id))).toEqual([]);
  });
});
