// Run: node --test "tools/**/*.test.mjs"
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { checkVersion, nextVersion, parseChangelog } from './next-version.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const log = (top, previous = '0.9.17') => `# Changelog\n\nText.\n\n${top}\n## [${previous}] - 2026-12-22\n\n### Added\n- **Old.** Text.\n`;
const kinds = (...names) => names.map((name) => `### ${name}\n- **Entry.** Text.\n`).join('\n');
const next = (top, previous) => nextVersion(log(top, previous), previous ?? '0.9.17').version;

test('fixes and changes raise the last number', () => {
  assert.equal(next(`## [Unreleased]\n\n${kinds('Fixed', 'Changed', 'Security')}`), '0.9.18');
});

test('something added, removed or deprecated raises the middle number', () => {
  for (const kind of ['Added', 'Removed', 'Deprecated']) {
    assert.equal(next(`## [Unreleased]\n\n${kinds('Fixed', kind)}`), '0.10.0', kind);
  }
});

test('from 1.0.0 on, removing something raises the first number', () => {
  assert.equal(next(`## [Unreleased]\n\n${kinds('Added', 'Removed')}`, '1.4.2'), '2.0.0');
  assert.equal(next(`## [Unreleased]\n\n${kinds('Added')}`, '1.4.2'), '1.5.0');
});

test('sections that were never published count too, the released one does not', () => {
  assert.equal(next(`## [0.10.0] - x\n\n${kinds('Fixed')}\n## [0.9.18] - x\n\n${kinds('Added')}`), '0.10.0');
  assert.equal(next(`## [0.9.18] - x\n\n${kinds('Fixed')}`), '0.9.18');
});

test('a heading without entries does not count', () => {
  assert.equal(next(`## [Unreleased]\n\n### Added\n\n${kinds('Fixed')}`), '0.9.18');
});

test('what cannot be read is refused', () => {
  assert.throws(() => next('## [Unreleased]\n'), /no changes since 0\.9\.17/);
  assert.throws(() => next(`## [Unreleased]\n\n${kinds('New')}`), /heading "New"/);
  assert.throws(() => next('## [Unreleased]\n\n- **Entry.**\n'), /under no "###" heading/);
  assert.throws(() => nextVersion(log(''), '0.9.16'), /no section for the latest release, 0\.9\.16/);
  assert.throws(() => nextVersion(log(''), 'latest'), /not a version/);
});

test('the check takes the right number, with or without a prerelease part', () => {
  const text = log(`## [Unreleased]\n\n## [0.10.0] - x\n\n${kinds('Added')}`);
  assert.equal(checkVersion(text, 'v0.9.17', '0.10.0').isOverridden, false);
  assert.equal(checkVersion(text, 'v0.9.17', '0.10.0-beta.1').isOverridden, false);
});

test('the check refuses another number unless a reason is given', () => {
  const wrong = log(`## [0.9.18] - x\n\n${kinds('Added')}`);
  assert.throws(() => checkVersion(wrong, '0.9.17', '0.9.18'), /Expected 0\.10\.0, not 0\.9\.18/);
  assert.throws(() => checkVersion(wrong, '0.9.17', '0.9.18', '  '), /give a reason/);
  const one = log(`## [1.0.0] - x\n\n${kinds('Fixed')}`);
  const { message, isOverridden } = checkVersion(one, '0.9.17', '1.0.0', 'The beta\nis over');
  assert.ok(isOverridden);
  assert.match(message, /1\.0\.0 instead of 0\.9\.18 .*Reason given: The beta is over$/);
});

test('a reason does not excuse a lower number or a changelog that does not match', () => {
  assert.throws(() => checkVersion(log(`## [0.9.16] - x\n\n${kinds('Fixed')}`), '0.9.17', '0.9.16', 'x'), /not higher/);
  assert.throws(() => checkVersion(log(`## [Unreleased]\n\n${kinds('Fixed')}`), '0.9.17', '0.9.18', 'x'), /no section \[0\.9\.18\]/);
  assert.throws(
    () => checkVersion(log(`## [Unreleased]\n\n${kinds('Fixed')}\n## [0.9.18] - x\n\n${kinds('Fixed')}`), '0.9.17', '0.9.18', 'x'),
    /still lists changes under \[Unreleased\]/,
  );
});

test("the repository's own changelog can be read", () => {
  const sections = parseChangelog(fs.readFileSync(path.resolve(HERE, '..', '..', 'CHANGELOG.md'), 'utf8'));
  const released = sections.filter(({ name }) => name !== 'Unreleased');
  assert.ok(released.length > 10);
  for (const { name, kinds: own } of released.slice(0, 5)) {
    assert.match(name, /^\d+\.\d+\.\d+$/);
    assert.ok(own.size > 0, name);
  }
});

test('as a command: exit 0 with the number, exit 1 with the reason', () => {
  const run = (...args) => spawnSync(process.execPath, [path.join(HERE, 'next-version.mjs'), ...args], { encoding: 'utf8' });
  assert.equal(run('--previous', 'latest').status, 1);
  assert.equal(run('--check', '0.10.0').status, 1);
  const refused = run('--previous', '0.9.17', '--check', '0.9.17');
  assert.equal(refused.status, 1);
  assert.match(refused.stderr, /not higher|no changes since/);
});
