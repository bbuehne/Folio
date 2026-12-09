#!/usr/bin/env node
// Large text file generator for Folio large-file tests (SPEC 5.10). Streams to disk in
// ~256 KiB chunks so memory stays bounded. Deterministic for a given --seed/--kind/--size.
// Exit codes: 0 ok, 1 runtime error, 2 usage error, 3 refused (fixtures/ path).

import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { spawnSync } from 'node:child_process';

export const KINDS = ['markdown', 'plain', 'csv', 'log'];
const EXT = { markdown: 'md', plain: 'txt', csv: 'csv', log: 'log' };
const HERE = path.dirname(fileURLToPath(import.meta.url));
const FIXTURES_DIR = path.resolve(HERE, '..', '..', 'fixtures');
const CHUNK_BYTES = 256 * 1024;

class UsageError extends Error {}
class SafetyError extends Error {}

export function mulberry32(seed) {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

/** Parses "50MB", "10mb", "1.5GB", "200000" (bytes). Units are binary: 1MB = 1,048,576 bytes. */
export function parseSize(s) {
  const m = /^\s*(\d+(?:\.\d+)?)\s*(b|kb|mb|gb)?\s*$/i.exec(String(s));
  if (!m) throw new UsageError(`bad --size "${s}" (examples: 10MB, 50MB, 200MB, 1GB, 123456)`);
  const mult = { b: 1, kb: 1024, mb: 1024 ** 2, gb: 1024 ** 3 }[(m[2] ?? 'b').toLowerCase()];
  const n = Math.round(Number(m[1]) * mult);
  if (n < 1) throw new UsageError('--size must be at least 1 byte');
  return n;
}

function realPathLoose(p) {
  const abs = path.resolve(p);
  try { return fs.realpathSync.native(abs); } catch { /* fall through */ }
  const parent = path.dirname(abs);
  if (parent === abs) return abs;
  return path.join(realPathLoose(parent), path.basename(abs));
}
function isInside(child, parent) {
  const norm = (s) => (process.platform === 'win32' ? s.toLowerCase() : s);
  const rel = path.relative(norm(parent), norm(child));
  return rel === '' || (!rel.startsWith('..') && !path.isAbsolute(rel));
}
export function assertOutsideFixtures(p, fixturesDir = FIXTURES_DIR) {
  const real = realPathLoose(p);
  const fx = realPathLoose(fixturesDir);
  if (isInside(real, fx)) throw new SafetyError(`refusing to write ${real}: it is inside the fixtures folder (${fx}).`);
  return real;
}

const WORDS = ('lorem ipsum dolor sit amet consectetur adipiscing elit sed do eiusmod tempor incididunt ut labore et dolore magna aliqua '
  + 'render preview buffer watcher reload scroll outline heading table cache index token parser layout cursor syntax diff '
  + 'café naïve 日本語 über مرحبا \u{1F4C4}').split(' ');

// Each producer returns one logical line group as a string using '\n'; EOL conversion happens on write.
function makeProducer(kind, rng) {
  const pick = (a) => a[Math.floor(rng() * a.length)];
  const words = (n) => Array.from({ length: n }, () => pick(WORDS)).join(' ');
  const int = (n) => Math.floor(rng() * n);
  let n = 0;
  switch (kind) {
    case 'markdown':
      return () => {
        n++;
        const r = rng();
        if (n === 1) return '# Generated large document\n\n';
        if (r < 0.06) return `\n## Section ${n}: ${words(3)}\n\n`;
        if (r < 0.09) return `\n### Subsection ${n}: ${words(2)}\n\n`;
        if (r < 0.15) return `- ${words(6)}\n- ${words(5)}\n- [ ] ${words(4)}\n`;
        if (r < 0.19) return `\n\`\`\`js\nconst v${n} = ${int(1e6)}; // ${words(3)}\nconsole.log(v${n});\n\`\`\`\n\n`;
        if (r < 0.22) return `\n| id | name | value |\n|---:|------|-------|\n| ${n} | ${words(1)} | ${int(1000)} |\n| ${n + 1} | ${words(1)} | ${int(1000)} |\n\n`;
        if (r < 0.25) return `> ${words(12)}\n\n`;
        return `${words(20 + int(40))} **${words(1)}** and \`${words(1)}\` [link](https://example.com/${n}).\n\n`;
      };
    case 'plain':
      return () => `${words(8 + int(14))}.\n`;
    case 'csv': {
      let header = true;
      return () => {
        if (header) { header = false; return 'id,name,city,amount,note,active\n'; }
        n++;
        const note = rng() < 0.1 ? `"${words(3)}, with ""quotes"" and comma"` : words(3);
        return `${n},${pick(WORDS)}${int(999)},${pick(WORDS)},${(rng() * 10000).toFixed(2)},${note},${rng() < 0.5}\n`;
      };
    }
    case 'log': {
      const levels = ['DEBUG', 'INFO', 'INFO', 'INFO', 'WARN', 'ERROR'];
      let t = Date.UTC(2026, 0, 1);
      return () => {
        t += int(2000);
        return `${new Date(t).toISOString()} [${pick(levels)}] svc-${int(20)} req=${int(1e9).toString(16)} ${words(6 + int(8))}\n`;
      };
    }
    default: throw new UsageError(`unknown --kind "${kind}". Valid: ${KINDS.join(', ')}`);
  }
}

/** Generates the file. Returns {path, bytes, sha256, seconds, peakRssBytes}. */
export function generate({ out, size, kind = 'markdown', seed = 1, eol = 'lf' }) {
  if (!KINDS.includes(kind)) throw new UsageError(`unknown --kind "${kind}". Valid: ${KINDS.join(', ')}`);
  if (eol !== 'lf' && eol !== 'crlf') throw new UsageError('--eol must be lf or crlf');
  const target = assertOutsideFixtures(out);
  fs.mkdirSync(path.dirname(target), { recursive: true });
  const rng = mulberry32(seed);
  const next = makeProducer(kind, rng);
  const hash = crypto.createHash('sha256');
  const started = process.hrtime.bigint();
  let peak = process.memoryUsage().rss;
  let written = 0;
  const scratch = Buffer.allocUnsafe(CHUNK_BYTES * 4 + 65536); // reused for every chunk
  const fd = fs.openSync(target, 'w');
  try {
    while (written < size) {
      let chunk = '';
      // Build one chunk of whole lines; stop at ~256 KiB or when the target size is reached.
      let approx = 0;
      while (approx < CHUNK_BYTES && written + approx < size) {
        const piece = next();
        chunk += piece;
        approx += piece.length; // upper-bound-ish; exact byte count taken after encoding
      }
      if (eol === 'crlf') chunk = chunk.replace(/\n/g, '\r\n');
      const len = scratch.write(chunk, 0, 'utf8');
      fs.writeSync(fd, scratch, 0, len);
      hash.update(scratch.subarray(0, len));
      written += len;
      const rss = process.memoryUsage().rss;
      if (rss > peak) peak = rss;
    }
  } finally { fs.closeSync(fd); }
  return {
    path: target, kind, seed, requestedBytes: size, bytes: written, sha256: hash.digest('hex'),
    seconds: Number(process.hrtime.bigint() - started) / 1e9, peakRssBytes: peak,
  };
}

const HELP = `Usage: node generate-large.mjs [options]

Generates a large text file by streaming to disk (bounded memory, deterministic).

  --size <n>      10MB | 50MB | 200MB | 1GB | bytes (default 50MB; binary units, 1MB = 1048576 bytes)
  --kind <k>      ${KINDS.join(' | ')} (default markdown)
  --seed <n>      PRNG seed (default 1); same seed+kind+size+eol => identical bytes
  --out <path>    output file (default: <os temp>/folio-large-<kind>-<size>.<ext>); overwritten if present
  --eol <e>       lf | crlf (default lf)
  --json          print one JSON summary line
  --help

The file ends within a few hundred bytes of the requested size (a chunk boundary), never short of it.
Refuses (exit 3) to write inside the repo's fixtures/ folder. Exit codes: 0 ok, 1 error, 2 usage.`;

async function main(argv) {
  let parsed;
  try {
    parsed = parseArgs({ args: argv, allowPositionals: false, options: {
      size: { type: 'string' }, kind: { type: 'string' }, seed: { type: 'string' }, out: { type: 'string' },
      eol: { type: 'string' }, json: { type: 'boolean' }, help: { type: 'boolean' } } });
  } catch (e) { throw new UsageError(e.message); }
  const v = parsed.values;
  if (v.help) { console.log(HELP); return; }
  const sizeStr = v.size ?? '50MB';
  const size = parseSize(sizeStr);
  const kind = v.kind ?? 'markdown';
  if (!KINDS.includes(kind)) throw new UsageError(`unknown --kind "${kind}". Valid: ${KINDS.join(', ')}`);
  const seed = v.seed === undefined ? 1 : Number(v.seed);
  if (!Number.isFinite(seed)) throw new UsageError('--seed must be a number');
  const out = v.out ?? path.join(os.tmpdir(), `folio-large-${kind}-${sizeStr.toLowerCase()}.${EXT[kind]}`);
  const r = generate({ out, size, kind, seed, eol: v.eol ?? 'lf' });
  if (v.json) console.log(JSON.stringify(r));
  else console.log(`wrote ${r.path}\n${r.bytes} bytes (requested ${r.requestedBytes}) in ${r.seconds.toFixed(2)}s, peak RSS ${(r.peakRssBytes / 1048576).toFixed(0)} MiB\nsha256: ${r.sha256}`);
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  // V8's default young generation (up to 16 MiB x 3) lets ~90 MB of garbage pile up while generating text.
  // That cannot be changed at runtime, so re-run ourselves once with a 1 MiB semi-space; peak RSS then stays ~80 MB
  // even for multi-GB files. Set FOLIO_LARGEFILE_NO_REEXEC=1 to skip.
  if (!process.env.FOLIO_LARGEFILE_NO_REEXEC && !process.execArgv.some((a) => a.startsWith('--max-semi-space-size'))) {
    const r = spawnSync(process.execPath, ['--max-semi-space-size=1', ...process.execArgv, process.argv[1], ...process.argv.slice(2)], { stdio: 'inherit' });
    process.exit(r.status ?? 1);
  }
  main(process.argv.slice(2)).catch((err) => {
    if (err instanceof SafetyError) { console.error(`generate-large: REFUSED: ${err.message}`); process.exitCode = 3; }
    else if (err instanceof UsageError) { console.error(`generate-large: ${err.message}\nRun with --help for usage.`); process.exitCode = 2; }
    else { console.error(`generate-large: error: ${err.message}`); process.exitCode = 1; }
  });
}
