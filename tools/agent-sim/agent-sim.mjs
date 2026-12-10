#!/usr/bin/env node
// Agent simulator: rewrites a file repeatedly using the save patterns real agents
// and editors use, so Folio's external change detection (SPEC 5.4) can be tested.
// No dependencies. See README.md. Exit codes: 0 ok, 1 runtime error, 2 usage error,
// 3 safety refusal (target inside fixtures/).

import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';

export const PATTERNS = [
  'inplace', 'truncate-write', 'temp-rename', 'temp-delete-rename', 'delete-create',
  'rename-away', 'stream-append', 'noop', 'vscode', 'git-checkout', 'vim',
];
// rename-away is terminal (the file never comes back), so `mixed` excludes it.
export const MIXED_CYCLE = PATTERNS.filter((p) => p !== 'rename-away');
export const MUTATIONS = ['append', 'modify-middle', 'insert-heading', 'replace'];
export const ENCODINGS = ['utf8', 'utf8bom', 'utf16le', 'utf16be'];

class UsageError extends Error {}
class SafetyError extends Error {}

const HERE = path.dirname(fileURLToPath(import.meta.url));
const FIXTURES_DIR = path.resolve(HERE, '..', '..', 'fixtures');

// ---------- helpers ----------
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const sha256 = (buf) => crypto.createHash('sha256').update(buf).digest('hex');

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

function realPathLoose(p) {
  // realpath of p, or of its nearest existing ancestor plus the remainder.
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
  if (isInside(real, fx)) {
    throw new SafetyError(`refusing to touch ${real}: it is inside the fixtures folder (${fx}). Use --from <fixture> to work on a copy.`);
  }
  return real;
}

// ---------- byte-level text model (encoding / BOM / EOL preserving) ----------
export function detectEncoding(buf) {
  if (buf.length >= 3 && buf[0] === 0xef && buf[1] === 0xbb && buf[2] === 0xbf) return 'utf8bom';
  if (buf.length >= 2 && buf[0] === 0xff && buf[1] === 0xfe) return 'utf16le';
  if (buf.length >= 2 && buf[0] === 0xfe && buf[1] === 0xff) return 'utf16be';
  return 'utf8';
}

export function decodeText(buf, enc) {
  switch (enc) {
    case 'utf8bom': return new TextDecoder('utf-8', { fatal: true }).decode(buf.subarray(3));
    case 'utf16le': return buf.subarray(2, buf.length - ((buf.length - 2) % 2)).toString('utf16le');
    case 'utf16be': {
      const body = Buffer.from(buf.subarray(2, buf.length - ((buf.length - 2) % 2)));
      return body.swap16().toString('utf16le');
    }
    default: return new TextDecoder('utf-8', { fatal: true }).decode(buf);
  }
}

export function encodeText(text, enc) {
  switch (enc) {
    case 'utf8bom': return Buffer.concat([Buffer.from([0xef, 0xbb, 0xbf]), Buffer.from(text, 'utf8')]);
    case 'utf16le': return Buffer.concat([Buffer.from([0xff, 0xfe]), Buffer.from(text, 'utf16le')]);
    case 'utf16be': return Buffer.concat([Buffer.from([0xfe, 0xff]), Buffer.from(text, 'utf16le').swap16()]);
    default: return Buffer.from(text, 'utf8');
  }
}

/** Split text into [{t, e}] keeping each line's own terminator ('' for an unterminated last line). */
export function splitLines(text) {
  const lines = [];
  let i = 0;
  while (i < text.length) {
    let j = i;
    while (j < text.length && text[j] !== '\n' && text[j] !== '\r') j++;
    let e = '';
    if (j < text.length) {
      e = text[j] === '\r' && text[j + 1] === '\n' ? '\r\n' : text[j];
    }
    lines.push({ t: text.slice(i, j), e });
    i = j + e.length;
  }
  return lines;
}
const joinLines = (lines) => lines.map((l) => l.t + l.e).join('');

function dominantEol(lines) {
  let crlf = 0, lf = 0, cr = 0;
  for (const l of lines) { if (l.e === '\r\n') crlf++; else if (l.e === '\n') lf++; else if (l.e === '\r') cr++; }
  if (crlf === 0 && lf === 0 && cr === 0) return '\n';
  if (crlf >= lf && crlf >= cr) return '\r\n';
  return lf >= cr ? '\n' : '\r';
}

const WORDS = ['alpha', 'bravo', 'charlie', 'delta', 'echo', 'foxtrot', 'golf', 'hotel', 'india', 'juliet',
  'kilo', 'lima', 'mike', 'november', 'oscar', 'papa', 'quebec', 'romeo', 'sierra', 'tango', 'uniform',
  'victor', 'whiskey', 'xray', 'yankee', 'zulu', 'café', '日本語'];
const sentence = (rng, n) => Array.from({ length: n }, () => WORDS[Math.floor(rng() * WORDS.length)]).join(' ');

/** Returns new lines array. Deterministic given rng. */
export function mutateLines(lines, kind, seq, rng) {
  const out = lines.map((l) => ({ ...l }));
  const eol = dominantEol(out);
  const hadTrailing = out.length === 0 || out[out.length - 1].e !== '';
  const finish = () => {
    if (out.length) out[out.length - 1].e = hadTrailing ? (out[out.length - 1].e || eol) : '';
    return out;
  };
  switch (kind) {
    case 'append': {
      if (out.length && out[out.length - 1].e === '') out[out.length - 1].e = eol;
      const n = 1 + Math.floor(rng() * 3);
      for (let k = 0; k < n; k++) out.push({ t: `Agent line ${seq}.${k}: ${sentence(rng, 6)}`, e: eol });
      return finish();
    }
    case 'modify-middle': {
      if (!out.length) { out.push({ t: `Agent edited line ${seq}`, e: eol }); return finish(); }
      const mid = out[Math.floor(out.length / 2)];
      mid.t = `Agent edited line ${seq}: ${sentence(rng, 5)}`;
      return finish();
    }
    case 'insert-heading': {
      const idx = out.length ? Math.floor(rng() * out.length) : 0;
      out.splice(idx, 0, { t: `## Agent heading ${seq}`, e: eol });
      return finish();
    }
    case 'replace': {
      const n = 5 + Math.floor(rng() * 10);
      const fresh = [{ t: `# Agent rewrite ${seq}`, e: eol }, { t: '', e: eol }];
      for (let k = 0; k < n; k++) fresh.push({ t: `Paragraph ${k}: ${sentence(rng, 10)}`, e: eol });
      out.length = 0; out.push(...fresh);
      return finish();
    }
    default: throw new UsageError(`unknown mutation: ${kind}`);
  }
}

// ---------- fs ops with Windows-aware retry ----------
const TRANSIENT = new Set(['EPERM', 'EBUSY', 'EACCES']);

/** Runs a sync fs op, retrying on EPERM/EBUSY/EACCES (a watcher or the app holding the file without FILE_SHARE_DELETE). */
export async function withRetry(ctx, label, fn) {
  for (let attempt = 0; ; attempt++) {
    try { return fn(); } catch (err) {
      if (!TRANSIENT.has(err.code) || attempt >= ctx.retries) {
        err.message = `${label} failed after ${attempt} retr${attempt === 1 ? 'y' : 'ies'}: ${err.message}`;
        throw err;
      }
      ctx.retriesThisWrite++;
      ctx.errorCodesThisWrite.add(err.code);
      // Every retry is reported (folio-53e: a collision is never hidden); the budget is bounded and ends in a thrown error.
      ctx.emit?.({ type: 'retry', seq: ctx.seq, label, code: err.code, attempt: attempt + 1, maxRetries: ctx.retries, timestamp: new Date().toISOString() });
      await sleep(ctx.retryDelayMs);
    }
  }
}

function writeBytes(file, bytes, { fsync = false, flag = 'w' } = {}) {
  const fd = fs.openSync(file, flag);
  try {
    if (bytes.length) fs.writeSync(fd, bytes, 0, bytes.length);
    if (fsync) fs.fsyncSync(fd);
  } finally { fs.closeSync(fd); }
}

const tmpName = (target, seq, tag = 'tmp') => path.join(path.dirname(target), `.${path.basename(target)}.${tag}-${process.pid}-${seq}`);

const PATTERN_IMPL = {
  async inplace(ctx, target, bytes) {
    await withRetry(ctx, 'in-place write', () => writeBytes(target, bytes));
  },
  async noop(ctx, target, bytes) {
    await withRetry(ctx, 'no-op rewrite', () => writeBytes(target, bytes));
  },
  async 'truncate-write'(ctx, target, bytes) {
    await withRetry(ctx, 'truncate', () => fs.truncateSync(target, 0));
    await sleep(ctx.gapMs);
    await withRetry(ctx, 'write', () => writeBytes(target, bytes));
  },
  async 'temp-rename'(ctx, target, bytes, seq) {
    const tmp = tmpName(target, seq);
    writeBytes(tmp, bytes);
    try { await withRetry(ctx, 'rename temp over target', () => fs.renameSync(tmp, target)); }
    catch (e) { fs.rmSync(tmp, { force: true }); throw e; }
  },
  async 'temp-delete-rename'(ctx, target, bytes, seq) {
    const tmp = tmpName(target, seq);
    writeBytes(tmp, bytes);
    try {
      await withRetry(ctx, 'delete target', () => fs.unlinkSync(target));
      await sleep(ctx.gapMs);
      await withRetry(ctx, 'rename temp to target', () => fs.renameSync(tmp, target));
    } catch (e) { fs.rmSync(tmp, { force: true }); throw e; }
  },
  async 'delete-create'(ctx, target, bytes) {
    await withRetry(ctx, 'delete target', () => fs.unlinkSync(target));
    await sleep(ctx.delayMs);
    await withRetry(ctx, 'create target', () => writeBytes(target, bytes));
  },
  async 'rename-away'(ctx, target, _bytes, seq) {
    const dest = `${target}.moved-${seq}`;
    await withRetry(ctx, 'rename away', () => fs.renameSync(target, dest));
    ctx.note = `renamed to ${dest}`;
  },
  async 'stream-append'(ctx, target, bytes, seq, oldBytes) {
    if (!(bytes.length > oldBytes.length && bytes.subarray(0, oldBytes.length).equals(oldBytes))) {
      return PATTERN_IMPL.inplace(ctx, target, bytes);
    }
    const delta = bytes.subarray(oldBytes.length);
    const chunks = Math.max(1, Math.min(ctx.streamChunks, Math.floor(delta.length / 2)));
    const size = Math.ceil(delta.length / chunks / 2) * 2; // keep 2-byte alignment for UTF-16
    for (let off = 0; off < delta.length; off += size) {
      const part = delta.subarray(off, off + size);
      await withRetry(ctx, 'append chunk', () => {
        const fd = fs.openSync(target, 'a');
        try { fs.writeSync(fd, part); } finally { fs.closeSync(fd); }
      });
      if (off + size < delta.length) await sleep(ctx.streamGapMs);
    }
  },
  // VS Code default save: open with truncate, write, fsync, close. Same inode, no rename.
  async vscode(ctx, target, bytes) {
    await withRetry(ctx, 'vscode-style write', () => writeBytes(target, bytes, { fsync: true }));
  },
  // git checkout/restore: unlink the file and recreate it immediately (exclusive create), new inode, no delay.
  async 'git-checkout'(ctx, target, bytes) {
    await withRetry(ctx, 'unlink', () => fs.unlinkSync(target));
    await withRetry(ctx, 'exclusive create', () => writeBytes(target, bytes, { flag: 'wx' }));
    const now = new Date();
    fs.utimesSync(target, now, now);
  },
  // vim (backupcopy=no): rename original to name~, write a fresh file, remove the backup.
  async vim(ctx, target, bytes) {
    const backup = `${target}~`;
    await withRetry(ctx, 'rename to backup', () => fs.renameSync(target, backup));
    await sleep(ctx.gapMs);
    await withRetry(ctx, 'write new file', () => writeBytes(target, bytes, { flag: 'wx' }));
    await withRetry(ctx, 'delete backup', () => fs.rmSync(backup, { force: true }));
  },
};

// ---------- main runner ----------
export async function run(opts, emit = () => {}) {
  const {
    pattern = 'mixed', mutation = 'mixed', count = 5, intervalMs = 500, burst = 1, jitterMs = 0,
    seed = 1, gapMs = 50, delayMs = 500, streamChunks = 20, streamGapMs = 20,
    mutateEncoding = false, mutateEol = false, retries = 200, retryDelayMs = 25,
  } = opts;
  if (pattern !== 'mixed' && !PATTERNS.includes(pattern)) throw new UsageError(`unknown --pattern "${pattern}". Valid: mixed, ${PATTERNS.join(', ')}`);
  if (mutation !== 'mixed' && !MUTATIONS.includes(mutation)) throw new UsageError(`unknown --mutation "${mutation}". Valid: mixed, ${MUTATIONS.join(', ')}`);

  // Resolve and validate the target (and copy a fixture if asked).
  let target;
  if (opts.from) {
    const src = path.resolve(opts.from);
    if (!fs.existsSync(src) || !fs.statSync(src).isFile()) throw new UsageError(`--from: not a file: ${src}`);
    const workDir = opts.workDir ? path.resolve(opts.workDir) : fs.mkdtempSync(path.join(os.tmpdir(), 'folio-agent-sim-'));
    assertOutsideFixtures(workDir);
    fs.mkdirSync(workDir, { recursive: true });
    target = path.join(workDir, path.basename(src));
    assertOutsideFixtures(target);
    fs.copyFileSync(src, target);
  } else {
    if (!opts.target) throw new UsageError('give a target file path, or --from <fixture>');
    target = path.resolve(opts.target);
    assertOutsideFixtures(target);
    if (!fs.existsSync(target) || !fs.statSync(target).isFile()) throw new UsageError(`target is not an existing file: ${target}`);
  }
  target = assertOutsideFixtures(target); // real path

  const rng = mulberry32(seed);
  const ctx = { gapMs, delayMs, streamChunks, streamGapMs, retries, retryDelayMs, emit, seq: 0 };
  let bytes = fs.readFileSync(target);
  const origEnc = detectEncoding(bytes);
  let seq = 0, mixedIdx = 0, lastHash = sha256(bytes), terminal = false;
  const started = { type: 'start', timestamp: new Date().toISOString(), path: target, bytes: bytes.length, sha256: lastHash, encoding: origEnc, pattern, seed };
  emit(started);

  const totalWrites = count;
  while (seq < totalWrites && !terminal) {
    const inBurst = Math.min(burst, totalWrites - seq);
    for (let b = 0; b < inBurst && !terminal; b++) {
      seq++;
      const pat = pattern === 'mixed' ? MIXED_CYCLE[mixedIdx++ % MIXED_CYCLE.length] : pattern;
      const mut = pat === 'stream-append' ? 'append' : (mutation === 'mixed' ? MUTATIONS[Math.floor(rng() * MUTATIONS.length)] : mutation);
      const oldBytes = bytes;
      let newBytes = bytes;
      let mutationUsed = 'none';
      if (pat !== 'noop' && pat !== 'rename-away') {
        const enc = detectEncoding(oldBytes);
        const text = decodeText(oldBytes, enc);
        let lines = mutateLines(splitLines(text), mut, seq, rng);
        let outEnc = enc;
        if (mutateEncoding) outEnc = ENCODINGS[(ENCODINGS.indexOf(origEnc) + seq) % ENCODINGS.length];
        if (mutateEol) {
          const eol = seq % 2 ? '\r\n' : '\n';
          lines = lines.map((l) => ({ t: l.t, e: l.e ? eol : '' }));
        }
        newBytes = encodeText(joinLines(lines), outEnc);
        mutationUsed = mut;
      }
      ctx.seq = seq; ctx.retriesThisWrite = 0; ctx.errorCodesThisWrite = new Set(); ctx.note = undefined;
      await PATTERN_IMPL[pat](ctx, target, newBytes, seq, oldBytes);
      const exists = fs.existsSync(target);
      let after = null, size = 0;
      if (exists) {
        const onDisk = fs.readFileSync(target);
        after = sha256(onDisk); size = onDisk.length;
        if (pat !== 'rename-away' && after !== sha256(newBytes)) throw new Error(`verification failed: file on disk after ${pat} write does not match intended content (something else modified ${target}?)`);
        bytes = onDisk;
      }
      if (pat === 'rename-away') terminal = true;
      lastHash = after;
      const ev = { type: 'write', seq, pattern: pat, mutation: mutationUsed, timestamp: new Date().toISOString(), path: target, sha256AfterWrite: after, bytes: size, targetExists: exists };
      if (ctx.retriesThisWrite) { ev.retries = ctx.retriesThisWrite; ev.transientErrors = [...ctx.errorCodesThisWrite]; }
      if (ctx.note) ev.note = ctx.note;
      emit(ev);
    }
    if (seq < totalWrites && !terminal) {
      const wait = intervalMs + (jitterMs ? Math.floor(rng() * (jitterMs + 1)) : 0);
      if (wait > 0) await sleep(wait);
    }
  }
  const final = { type: 'final', timestamp: new Date().toISOString(), path: target, writes: seq, finalSha256: lastHash, targetExists: fs.existsSync(target), stoppedEarly: terminal && seq < totalWrites };
  emit(final);
  return final;
}

// ---------- CLI ----------
const HELP = `Usage: node agent-sim.mjs [options] <target-file>
       node agent-sim.mjs [options] --from <fixture> [--work-dir <dir>]

Rewrites a file repeatedly to mimic AI agents / editors (SPEC 5.4 testing).
Refuses to touch anything inside the repo's fixtures/ folder.

  --from <file>         copy this file (e.g. a fixture) into --work-dir (default: new OS temp dir) and operate on the copy
  --work-dir <dir>      destination for --from
  --pattern <p>         ${PATTERNS.join(' | ')} | mixed (default mixed: cycles all but rename-away)
  --mutation <m>        ${MUTATIONS.join(' | ')} | mixed (default mixed, seeded)
  --count <n>           total writes (default 5)
  --interval-ms <n>     wait between writes/bursts (default 500)
  --burst <n>           writes per burst, back-to-back with no delay (default 1)
  --jitter-ms <n>       add 0..n random ms to each interval (seeded)
  --seed <n>            PRNG seed for deterministic content/jitter (default 1)
  --gap-ms <n>          gap inside truncate-write / temp-delete-rename / vim (default 50)
  --delay-ms <n>        delay between delete and create in delete-create (default 500)
  --stream-chunks <n>   appends per stream-append save (default 20); --stream-gap-ms <n> (default 20)
  --mutate-encoding     rotate encoding (utf8, utf8bom, utf16le, utf16be) each write; default keeps encoding/BOM
  --mutate-eol          alternate CRLF/LF each write; default keeps each line's original EOL
  --retries <n>         retries on EPERM/EBUSY/EACCES (default 200, 25 ms apart: a 5 s budget), --retry-delay-ms <n> (default 25); every retry is reported as a retry event
  --json                one JSON event per line (types: start, write, final)
  --help

Exit codes: 0 ok, 1 runtime error, 2 usage error, 3 refused (fixtures/ path).`;

function num(v, name, dflt) {
  if (v === undefined) return dflt;
  const n = Number(v);
  if (!Number.isFinite(n) || n < 0) throw new UsageError(`--${name} must be a non-negative number, got "${v}"`);
  return n;
}

async function main(argv) {
  let parsed;
  try {
    parsed = parseArgs({
      args: argv, allowPositionals: true,
      options: {
        from: { type: 'string' }, 'work-dir': { type: 'string' }, pattern: { type: 'string' }, mutation: { type: 'string' },
        count: { type: 'string' }, 'interval-ms': { type: 'string' }, burst: { type: 'string' }, 'jitter-ms': { type: 'string' },
        seed: { type: 'string' }, 'gap-ms': { type: 'string' }, 'delay-ms': { type: 'string' },
        'stream-chunks': { type: 'string' }, 'stream-gap-ms': { type: 'string' }, retries: { type: 'string' }, 'retry-delay-ms': { type: 'string' },
        'mutate-encoding': { type: 'boolean' }, 'mutate-eol': { type: 'boolean' }, json: { type: 'boolean' }, help: { type: 'boolean' },
      },
    });
  } catch (e) { throw new UsageError(e.message); }
  const { values: v, positionals } = parsed;
  if (v.help) { console.log(HELP); return 0; }
  if (positionals.length > 1) throw new UsageError('only one target path allowed');
  if (v.from && positionals.length) throw new UsageError('give either a target path or --from, not both');
  const opts = {
    target: positionals[0], from: v.from, workDir: v['work-dir'], pattern: v.pattern ?? 'mixed', mutation: v.mutation ?? 'mixed',
    count: num(v.count, 'count', 5), intervalMs: num(v['interval-ms'], 'interval-ms', 500), burst: Math.max(1, num(v.burst, 'burst', 1)),
    jitterMs: num(v['jitter-ms'], 'jitter-ms', 0), seed: num(v.seed, 'seed', 1), gapMs: num(v['gap-ms'], 'gap-ms', 50),
    delayMs: num(v['delay-ms'], 'delay-ms', 500), streamChunks: Math.max(1, num(v['stream-chunks'], 'stream-chunks', 20)),
    streamGapMs: num(v['stream-gap-ms'], 'stream-gap-ms', 20), retries: num(v.retries, 'retries', 200), retryDelayMs: num(v['retry-delay-ms'], 'retry-delay-ms', 25),
    mutateEncoding: !!v['mutate-encoding'], mutateEol: !!v['mutate-eol'],
  };
  const json = !!v.json;
  const emit = (ev) => {
    if (json) { console.log(JSON.stringify(ev)); return; }
    if (ev.type === 'start') console.log(`[agent-sim] target ${ev.path} (${ev.bytes} bytes, ${ev.encoding}, sha256 ${ev.sha256})`);
    else if (ev.type === 'retry') console.log(`[agent-sim] #${ev.seq} retry ${ev.attempt}/${ev.maxRetries} ${ev.label}: ${ev.code}`);
    else if (ev.type === 'write') console.log(`[agent-sim] #${ev.seq} ${ev.pattern}/${ev.mutation} ${ev.timestamp} ${ev.targetExists ? `${ev.bytes} bytes sha256 ${ev.sha256AfterWrite}` : 'target absent'}${ev.retries ? ` (retried ${ev.retries}x: ${ev.transientErrors.join(',')})` : ''}${ev.note ? ` ${ev.note}` : ''}`);
  };
  const final = await run(opts, emit);
  if (!json) console.log(`final sha256: ${final.finalSha256 ?? '(target no longer exists)'}`);
  return 0;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  main(process.argv.slice(2)).then((code) => { process.exitCode = code; }, (err) => {
    if (err instanceof SafetyError) { console.error(`agent-sim: REFUSED: ${err.message}`); process.exitCode = 3; }
    else if (err instanceof UsageError) { console.error(`agent-sim: ${err.message}\nRun with --help for usage.`); process.exitCode = 2; }
    else { console.error(`agent-sim: error: ${err.message}${err.code ? ` [${err.code}]` : ''}`); process.exitCode = 1; }
  });
}
