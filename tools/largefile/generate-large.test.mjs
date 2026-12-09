// Run: node --test tools/
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { KINDS, parseSize } from './generate-large.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const GEN = path.join(HERE, 'generate-large.mjs');
const FIXTURES = path.resolve(HERE, '..', '..', 'fixtures');
const tmpDir = () => fs.mkdtempSync(path.join(os.tmpdir(), 'folio-largefile-test-'));
const MB = 1024 * 1024;

function gen(args) {
  const r = spawnSync(process.execPath, [GEN, '--json', ...args], { encoding: 'utf8', maxBuffer: 1 << 20 });
  return { ...r, summary: r.status === 0 ? JSON.parse(r.stdout) : null };
}
const sha = (f) => crypto.createHash('sha256').update(fs.readFileSync(f)).digest('hex');

test('parseSize understands units', () => {
  assert.equal(parseSize('10MB'), 10 * MB);
  assert.equal(parseSize('50mb'), 50 * MB);
  assert.equal(parseSize('1GB'), 1024 * MB);
  assert.equal(parseSize('2048'), 2048);
  assert.throws(() => parseSize('lots'));
});

test('refuses to write into fixtures/ (exit 3) and creates nothing', () => {
  const out = path.join(FIXTURES, 'large-should-not-exist.md');
  const r = gen(['--size', '1MB', '--out', out]);
  assert.equal(r.status, 3, r.stderr);
  assert.equal(fs.existsSync(out), false);
  const r2 = gen(['--size', '1MB', '--out', path.join(FIXTURES, 'encoding', '..', 'x.md')]);
  assert.equal(r2.status, 3);
});

test('usage errors exit 2', () => {
  assert.equal(gen(['--kind', 'nope']).status, 2);
  assert.equal(gen(['--size', 'huge']).status, 2);
});

for (const kind of KINDS) {
  test(`kind ${kind}: size within 1% and deterministic by seed`, () => {
    const dir = tmpDir();
    const size = 5 * MB;
    const a = gen(['--kind', kind, '--size', '5MB', '--seed', '3', '--out', path.join(dir, 'a.txt')]);
    const b = gen(['--kind', kind, '--size', '5MB', '--seed', '3', '--out', path.join(dir, 'b.txt')]);
    const c = gen(['--kind', kind, '--size', '5MB', '--seed', '4', '--out', path.join(dir, 'c.txt')]);
    for (const r of [a, b, c]) assert.equal(r.status, 0, r.stderr);
    const actual = fs.statSync(path.join(dir, 'a.txt')).size;
    assert.ok(Math.abs(actual - size) / size <= 0.01, `size ${actual} vs ${size}`);
    assert.equal(actual, a.summary.bytes);
    assert.equal(sha(path.join(dir, 'a.txt')), sha(path.join(dir, 'b.txt')));
    assert.equal(sha(path.join(dir, 'a.txt')), a.summary.sha256);
    assert.notEqual(sha(path.join(dir, 'a.txt')), sha(path.join(dir, 'c.txt')));
    // Valid UTF-8 text with no NULs.
    const text = new TextDecoder('utf-8', { fatal: true }).decode(fs.readFileSync(path.join(dir, 'a.txt')));
    assert.ok(!text.includes('\0'));
    assert.ok(text.endsWith('\n'));
  });
}

test('csv has a header and consistent leading id column', () => {
  const dir = tmpDir();
  const f = path.join(dir, 'x.csv');
  assert.equal(gen(['--kind', 'csv', '--size', '200000', '--out', f]).status, 0);
  const lines = fs.readFileSync(f, 'utf8').split('\n');
  assert.equal(lines[0], 'id,name,city,amount,note,active');
  assert.equal(lines[1].split(',')[0], '1');
});

test('--eol crlf produces CRLF only', () => {
  const f = path.join(tmpDir(), 'x.log');
  assert.equal(gen(['--kind', 'log', '--size', '300000', '--eol', 'crlf', '--out', f]).status, 0);
  const t = fs.readFileSync(f, 'utf8');
  assert.ok(t.includes('\r\n') && !/(?<!\r)\n/.test(t));
});

test('200MB generation: size within 1% and peak RSS stays bounded (<= 50% of file size)', () => {
  const f = path.join(tmpDir(), 'big.md');
  const size = 200 * MB;
  const r = gen(['--kind', 'markdown', '--size', '200MB', '--out', f]);
  assert.equal(r.status, 0, r.stderr);
  try {
    const actual = fs.statSync(f).size;
    assert.ok(Math.abs(actual - size) / size <= 0.01, `size ${actual} vs ${size}`);
    assert.ok(r.summary.peakRssBytes < size / 2, `peak RSS ${(r.summary.peakRssBytes / MB).toFixed(0)} MiB`);
  } finally { fs.rmSync(f, { force: true }); }
});
