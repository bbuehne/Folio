// Run: node --test tools/
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import { spawn, spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { PATTERNS, decodeText, detectEncoding, withRetry } from './agent-sim.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const SIM = path.join(HERE, 'agent-sim.mjs');
const FIXTURES = path.resolve(HERE, '..', '..', 'fixtures');
const sha = (b) => crypto.createHash('sha256').update(b).digest('hex');
const tmp = () => fs.mkdtempSync(path.join(os.tmpdir(), 'folio-agent-sim-test-'));
const parseEvents = (out) => out.trim().split('\n').filter(Boolean).map((l) => JSON.parse(l));

const FAST = ['--interval-ms', '0', '--gap-ms', '5', '--delay-ms', '10', '--stream-gap-ms', '1', '--json'];

/** Run the CLI synchronously against a fresh copy of a fixture; returns {events, file, status, stderr}. */
function runOnCopy(fixture, extra) {
  const workDir = tmp();
  const r = spawnSync(process.execPath, [SIM, '--from', path.join(FIXTURES, fixture), '--work-dir', workDir, ...FAST, ...extra], { encoding: 'utf8' });
  const events = r.stdout ? parseEvents(r.stdout) : [];
  return { events, file: path.join(workDir, path.basename(fixture)), status: r.status, stderr: r.stderr, workDir };
}

test('refuses to touch files inside fixtures/ (exit 3) and leaves them unmodified', () => {
  const victim = path.join(FIXTURES, 'encoding', 'utf8-bom-lf.md');
  const before = sha(fs.readFileSync(victim));
  for (const target of [victim, path.join(FIXTURES, 'encoding', '..', 'encoding', 'utf8-bom-lf.md')]) {
    const r = spawnSync(process.execPath, [SIM, target, '--count', '1'], { encoding: 'utf8' });
    assert.equal(r.status, 3, r.stderr);
    assert.match(r.stderr, /fixtures/);
  }
  const r2 = spawnSync(process.execPath, [SIM, '--from', victim, '--work-dir', path.join(FIXTURES, 'encoding'), '--count', '1'], { encoding: 'utf8' });
  assert.equal(r2.status, 3);
  assert.equal(sha(fs.readFileSync(victim)), before);
});

test('refuses a symlink/junction that resolves into fixtures/', (t) => {
  const dir = tmp();
  const link = path.join(dir, 'link');
  try { fs.symlinkSync(path.join(FIXTURES, 'encoding'), link, 'junction'); } catch (e) { t.skip(`cannot create link: ${e.code}`); return; }
  const r = spawnSync(process.execPath, [SIM, path.join(link, 'utf8-bom-lf.md'), '--count', '1'], { encoding: 'utf8' });
  assert.equal(r.status, 3, r.stderr);
});

test('usage errors exit 2, missing target exits 2', () => {
  assert.equal(spawnSync(process.execPath, [SIM, '--bogus'], { encoding: 'utf8' }).status, 2);
  assert.equal(spawnSync(process.execPath, [SIM, '--pattern', 'nope', '--from', path.join(FIXTURES, 'data', 'sample.csv')], { encoding: 'utf8' }).status, 2);
  assert.equal(spawnSync(process.execPath, [SIM, path.join(tmp(), 'missing.md')], { encoding: 'utf8' }).status, 2);
});

for (const pattern of PATTERNS.filter((p) => p !== 'rename-away')) {
  test(`pattern ${pattern}: file ends with the content hash reported in the final event`, () => {
    const r = runOnCopy('markdown/kitchen-sink.md', ['--pattern', pattern, '--count', '4']);
    assert.equal(r.status, 0, r.stderr);
    const writes = r.events.filter((e) => e.type === 'write');
    const final = r.events.at(-1);
    assert.equal(writes.length, 4);
    assert.equal(final.type, 'final');
    assert.equal(sha(fs.readFileSync(r.file)), final.finalSha256);
    assert.equal(writes.at(-1).sha256AfterWrite, final.finalSha256);
    assert.ok(writes.every((w) => w.pattern === pattern));
    // Leftover temp/backup files must be cleaned up.
    assert.deepEqual(fs.readdirSync(r.workDir), [path.basename(r.file)]);
  });
}

test('pattern rename-away: target disappears and does not come back', () => {
  const r = runOnCopy('markdown/kitchen-sink.md', ['--pattern', 'rename-away', '--count', '3']);
  assert.equal(r.status, 0, r.stderr);
  assert.equal(r.events.at(-1).finalSha256, null);
  assert.equal(r.events.at(-1).stoppedEarly, true);
  assert.equal(fs.existsSync(r.file), false);
  assert.equal(fs.readdirSync(r.workDir).length, 1);
});

/** Run the sim asynchronously while polling for the target's existence at ~1 ms. */
async function observe(fixture, extra, { pollSizes = false } = {}) {
  const workDir = tmp();
  const file = path.join(workDir, path.basename(fixture));
  const child = spawn(process.execPath, [SIM, '--from', path.join(FIXTURES, fixture), '--work-dir', workDir, '--json', ...extra], { stdio: ['ignore', 'pipe', 'pipe'] });
  let out = '';
  child.stdout.on('data', (d) => { out += d; });
  let exited = false;
  const done = new Promise((res) => child.on('exit', (code) => { exited = true; res(code); }));
  let missing = 0, seenPresent = 0;
  const sizes = new Set();
  while (!exited) {
    if (fs.existsSync(file)) {
      seenPresent++;
      if (pollSizes) { try { sizes.add(fs.statSync(file).size); } catch { /* raced */ } }
    } else if (seenPresent > 0) missing++;
    await new Promise((r) => setTimeout(r, 1));
  }
  const code = await done;
  return { code, missing, sizes, events: parseEvents(out), file };
}

test('delete-create: target is observably absent for about --delay-ms, then reappears', async () => {
  const r = await observe('markdown/kitchen-sink.md', ['--pattern', 'delete-create', '--count', '2', '--interval-ms', '50', '--delay-ms', '300']);
  assert.equal(r.code, 0);
  assert.ok(r.missing >= 20, `expected sustained absence, polled-missing=${r.missing}`);
  assert.equal(sha(fs.readFileSync(r.file)), r.events.at(-1).finalSha256);
});

test('temp-delete-rename: target is observably absent during the gap', async () => {
  const r = await observe('markdown/kitchen-sink.md', ['--pattern', 'temp-delete-rename', '--count', '2', '--interval-ms', '50', '--gap-ms', '300']);
  assert.equal(r.code, 0);
  assert.ok(r.missing >= 20, `polled-missing=${r.missing}`);
  assert.equal(sha(fs.readFileSync(r.file)), r.events.at(-1).finalSha256);
});

test('vim style: target absent while renamed to name~, then recreated', async () => {
  const r = await observe('markdown/kitchen-sink.md', ['--pattern', 'vim', '--count', '2', '--interval-ms', '50', '--gap-ms', '300']);
  assert.equal(r.code, 0);
  assert.ok(r.missing >= 20, `polled-missing=${r.missing}`);
});

test('temp-rename: target never disappears (atomic replace)', async () => {
  const r = await observe('markdown/kitchen-sink.md', ['--pattern', 'temp-rename', '--count', '40', '--interval-ms', '5']);
  assert.equal(r.code, 0);
  assert.equal(r.missing, 0);
});

test('truncate-write: an empty file is observable between truncate and write', async () => {
  const r = await observe('markdown/kitchen-sink.md', ['--pattern', 'truncate-write', '--count', '2', '--interval-ms', '50', '--gap-ms', '300'], { pollSizes: true });
  assert.equal(r.code, 0);
  assert.ok(r.sizes.has(0), 'never observed a zero-byte file');
});

test('stream-append: file grows through intermediate sizes', async () => {
  const r = await observe('markdown/kitchen-sink.md', ['--pattern', 'stream-append', '--count', '1', '--stream-chunks', '10', '--stream-gap-ms', '40'], { pollSizes: true });
  assert.equal(r.code, 0);
  assert.ok(r.sizes.size >= 4, `observed sizes: ${[...r.sizes].join(',')}`);
  assert.equal(sha(fs.readFileSync(r.file)), r.events.at(-1).finalSha256);
});

test('noop rewrite leaves the hash unchanged', () => {
  const orig = sha(fs.readFileSync(path.join(FIXTURES, 'encoding', 'utf16le-bom-crlf.md')));
  const r = runOnCopy('encoding/utf16le-bom-crlf.md', ['--pattern', 'noop', '--count', '5']);
  assert.equal(r.status, 0, r.stderr);
  assert.ok(r.events.filter((e) => e.type === 'write').every((e) => e.sha256AfterWrite === orig));
  assert.equal(r.events.at(-1).finalSha256, orig);
});

const MUTATIONS = ['append', 'modify-middle', 'insert-heading', 'replace'];

for (const fixture of ['encoding/utf16le-bom-crlf.md', 'encoding/utf16be-bom-lf.md', 'encoding/utf8-bom-crlf.md', 'encoding/utf8-bom-lf.md', 'encoding/utf8-nobom-crlf.md']) {
  test(`preserves encoding/BOM/EOL: ${fixture}`, () => {
    const orig = fs.readFileSync(path.join(FIXTURES, fixture));
    const enc = detectEncoding(orig);
    const crlf = /crlf/.test(fixture);
    for (const mutation of MUTATIONS) {
      const r = runOnCopy(fixture, ['--pattern', 'inplace', '--mutation', mutation, '--count', '3']);
      assert.equal(r.status, 0, r.stderr);
      const bytes = fs.readFileSync(r.file);
      assert.equal(detectEncoding(bytes), enc, `${mutation}: BOM/encoding changed`);
      assert.notEqual(sha(bytes), sha(orig), `${mutation}: content did not change`);
      const text = decodeText(bytes, enc);
      if (crlf) assert.ok(!/(?<!\r)\n/.test(text), `${mutation}: lone LF introduced`);
      else assert.ok(!/\r/.test(text), `${mutation}: CR introduced`);
      if (enc.startsWith('utf16')) assert.equal(bytes.length % 2, 0, `${mutation}: odd UTF-16 byte length`);
    }
  });
}

test('no-trailing-newline files stay without a trailing newline', () => {
  for (const fixture of ['encoding/no-trailing-newline-lf.md', 'encoding/no-trailing-newline-crlf.md']) {
    for (const mutation of MUTATIONS) {
      const r = runOnCopy(fixture, ['--pattern', 'inplace', '--mutation', mutation, '--count', '2']);
      const text = fs.readFileSync(r.file, 'utf8');
      assert.ok(!/[\r\n]$/.test(text), `${fixture} ${mutation}`);
    }
  }
});

test('empty file can be mutated', () => {
  const r = runOnCopy('encoding/empty.md', ['--pattern', 'inplace', '--mutation', 'append', '--count', '2']);
  assert.equal(r.status, 0, r.stderr);
  assert.ok(fs.statSync(r.file).size > 0);
});

test('mixed line endings: untouched lines keep their own terminators', () => {
  const orig = fs.readFileSync(path.join(FIXTURES, 'encoding', 'mixed-line-endings.md'), 'utf8');
  const r = runOnCopy('encoding/mixed-line-endings.md', ['--pattern', 'inplace', '--mutation', 'append', '--count', '1']);
  assert.ok(fs.readFileSync(r.file, 'utf8').startsWith(orig.replace(/[\r\n]+$/, '')));
});

test('--mutate-encoding rotates encodings', () => {
  const r = runOnCopy('encoding/utf8-nobom-lf.md', ['--pattern', 'inplace', '--mutation', 'append', '--count', '1', '--mutate-encoding']);
  assert.equal(r.status, 0, r.stderr);
  assert.equal(detectEncoding(fs.readFileSync(r.file)), 'utf8bom');
});

test('deterministic with --seed; different seeds differ', () => {
  const args = ['--pattern', 'mixed', '--count', '12'];
  const hashes = (seed) => runOnCopy('markdown/kitchen-sink.md', [...args, '--seed', String(seed)]).events.filter((e) => e.type === 'write').map((e) => e.sha256AfterWrite);
  assert.deepEqual(hashes(7), hashes(7));
  assert.notDeepEqual(hashes(7), hashes(8));
});

test('burst writes back-to-back; mixed cycles through all non-terminal patterns', () => {
  const r = runOnCopy('markdown/kitchen-sink.md', ['--pattern', 'mixed', '--count', '20', '--burst', '5']);
  assert.equal(r.status, 0, r.stderr);
  const used = new Set(r.events.filter((e) => e.type === 'write').map((e) => e.pattern));
  assert.equal(used.size, PATTERNS.length - 1);
});

test('withRetry emits a retry event for every EPERM/EBUSY/EACCES retry, then succeeds', async () => {
  const events = [];
  const ctx = { retries: 5, retryDelayMs: 1, seq: 7, retriesThisWrite: 0, errorCodesThisWrite: new Set(), emit: (e) => events.push(e) };
  const codes = ['EPERM', 'EBUSY', 'EACCES'];
  let calls = 0;
  const result = await withRetry(ctx, 'rename temp over target', () => {
    if (calls < codes.length) { const err = new Error('locked'); err.code = codes[calls++]; throw err; }
    return 'ok';
  });
  assert.equal(result, 'ok');
  assert.equal(ctx.retriesThisWrite, 3);
  assert.deepEqual(
    events.map((e) => [e.type, e.seq, e.code, e.attempt, e.maxRetries, e.label]),
    codes.map((c, i) => ['retry', 7, c, i + 1, 5, 'rename temp over target']));
});

test('withRetry gives up after the bounded budget, naming the retries; other errors are not retried', async () => {
  const events = [];
  const ctx = { retries: 2, retryDelayMs: 1, seq: 1, retriesThisWrite: 0, errorCodesThisWrite: new Set(), emit: (e) => events.push(e) };
  await assert.rejects(withRetry(ctx, 'rename', () => { const e = new Error('denied'); e.code = 'EPERM'; throw e; }), /rename failed after 2 retries/);
  assert.equal(events.length, 2);
  await assert.rejects(withRetry(ctx, 'write', () => { const e = new Error('nope'); e.code = 'ENOENT'; throw e; }), /nope/);
  assert.equal(events.length, 2); // ENOENT emitted nothing
});
