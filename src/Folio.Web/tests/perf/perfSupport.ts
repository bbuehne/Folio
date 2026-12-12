/** Shared helpers for the performance specs: generated documents (tools/largefile) and result rows. */
import { mkdtempSync, readFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
// @ts-expect-error -- plain ESM tool script without type declarations (tools/largefile, folio-53h.8).
import { generate } from '../../../../tools/largefile/generate-large.mjs';

export interface Timed {
  name: string;
  ms: number;
}

const dir = mkdtempSync(join(tmpdir(), 'folio-perf-web-'));
const cache = new Map<string, string>();

/** A deterministic generated document of at least `size` bytes, in the OS temp folder (never fixtures/). */
export function generateDocument(size: number, kind: 'markdown' | 'csv' = 'markdown', seed = 1): string {
  const key = `${kind}-${String(size)}-${String(seed)}`;
  let text = cache.get(key);
  if (text === undefined) {
    const out = join(dir, `${key}.${kind === 'csv' ? 'csv' : 'md'}`);
    (generate as (o: { out: string; size: number; kind: string; seed: number }) => unknown)({ out, size, kind, seed });
    text = readFileSync(out, 'utf8');
    cache.set(key, text);
  }

  return text;
}

export const generateMarkdown = (size: number): string => generateDocument(size, 'markdown');

export function percentile(values: readonly number[], p: number): number {
  const sorted = [...values].sort((a, b) => a - b);
  if (sorted.length === 0) return Number.NaN;
  return sorted[Math.min(sorted.length - 1, Math.floor((p / 100) * sorted.length))] ?? Number.NaN;
}
