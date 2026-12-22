// The version a release must have, worked out from CHANGELOG.md (ADR 0705 amendment, docs/RELEASING.md section 3).
//
//   node tools/release/next-version.mjs --previous 0.9.17                  says which number comes next, and why
//   node tools/release/next-version.mjs --previous 0.9.17 --check 0.10.0   fails unless 0.10.0 is that number
//        --reason "text"   accepts another, higher number and says so; for 1.0.0, say, which only the owner decides
//        --changelog FILE  another changelog than the repository's
//
// --previous is the latest published release, with or without a leading v. No dependencies.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

/** What a heading of Keep a Changelog raises. After 1.0.0 removing something raises the first number. */
const RAISES = { Added: 'minor', Removed: 'removal', Deprecated: 'minor', Changed: 'patch', Fixed: 'patch', Security: 'patch' };
const VERSION = /^v?(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$/;

export function parseVersion(text) {
  const match = VERSION.exec(text ?? '');
  if (match === null) throw new Error(`"${text}" is not a version (MAJOR.MINOR.PATCH[-prerelease]).`);
  return { core: match.slice(1, 4).map(Number), pre: match[4] ?? '' };
}

const compare = (a, b) => a[0] - b[0] || a[1] - b[1] || a[2] - b[2];

/** The changelog's sections in order: { name, kinds: Map(heading -> number of entries) }. */
export function parseChangelog(text) {
  const sections = [];
  let kind = null;
  for (const line of text.split(/\r?\n/)) {
    const section = /^## \[([^\]]+)\]/.exec(line);
    if (section !== null) {
      sections.push({ name: section[1], kinds: new Map() });
      kind = null;
    } else if (sections.length > 0) {
      const heading = /^### (.+?)\s*$/.exec(line);
      const { name, kinds } = sections.at(-1);
      if (heading !== null) {
        kind = heading[1];
      } else if (/^[-*] /.test(line)) {
        if (kind === null) throw new Error(`An entry of [${name}] stands under no "###" heading: ${line.slice(0, 80)}`);
        kinds.set(kind, (kinds.get(kind) ?? 0) + 1);
      }
    }
  }
  return sections;
}

/** The next version after `previous`, from every section above it, and the reason in words. */
export function nextVersion(changelog, previous) {
  const { core } = parseVersion(previous);
  const sections = parseChangelog(changelog);
  const at = sections.findIndex(({ name }) => name === core.join('.'));
  if (at < 0) throw new Error(`CHANGELOG.md has no section for the latest release, ${core.join('.')}.`);

  const kinds = new Map();
  for (const { name, kinds: own } of sections.slice(0, at)) {
    for (const [kind, count] of own) {
      if (!Object.hasOwn(RAISES, kind)) throw new Error(`[${name}] has the heading "${kind}". Use one of: ${Object.keys(RAISES).join(', ')}.`);
      kinds.set(kind, (kinds.get(kind) ?? 0) + count);
    }
  }
  if (kinds.size === 0) throw new Error(`CHANGELOG.md lists no changes since ${core.join('.')}.`);

  const [major, minor, patch] = core;
  const raises = new Set([...kinds.keys()].map((kind) => RAISES[kind]));
  const version =
    raises.has('removal') && major > 0 ? [major + 1, 0, 0]
    : raises.has('removal') || raises.has('minor') ? [major, minor + 1, 0]
    : [major, minor, patch + 1];
  const counted = [...kinds].map(([kind, count]) => `${kind} (${count})`).join(', ');
  return { version: version.join('.'), why: `since ${core.join('.')} the changelog lists ${counted}` };
}

/** Throws unless `version` may be released after `previous`. Returns { message, isOverridden }. */
export function checkVersion(changelog, previous, version, reason = '') {
  const next = nextVersion(changelog, previous);
  const { core } = parseVersion(version);
  const name = core.join('.');

  if (compare(core, parseVersion(previous).core) <= 0) {
    throw new Error(`${version} is not higher than ${previous}: installed copies would not take it.`);
  }
  const [first, ...rest] = parseChangelog(changelog).filter(({ name: own, kinds }) => own !== 'Unreleased' || kinds.size > 0);
  if (first.name !== name) {
    throw new Error(first.name === 'Unreleased' && rest.some((one) => one.name === name)
      ? `CHANGELOG.md still lists changes under [Unreleased]. Move them to [${name}].`
      : `CHANGELOG.md has no section [${name}] at its top; it starts with [${first.name}]. Expected version: ${next.version} (${next.why}).`);
  }
  if (name === next.version) return { message: `${version} is the right number: ${next.why}.`, isOverridden: false };
  if (reason.trim() === '') {
    throw new Error(`Expected ${next.version}, not ${version}: ${next.why}. To release ${version} all the same, give a reason.`);
  }
  return { message: `${version} instead of ${next.version} (${next.why}). Reason given: ${reason.trim().replace(/\s+/g, ' ')}`, isOverridden: true };
}

function main(args) {
  const options = {};
  for (let i = 0; i < args.length; i += 2) {
    const name = args[i].replace(/^--/, '');
    if (!args[i].startsWith('--') || !['previous', 'check', 'reason', 'changelog'].includes(name) || args[i + 1] === undefined) {
      throw new Error(`Unknown or incomplete option: ${args[i]}`);
    }
    options[name] = args[i + 1];
  }
  if (options.previous === undefined) throw new Error('--previous <version> is needed: the latest published release.');

  const file = options.changelog ?? path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', 'CHANGELOG.md');
  const changelog = fs.readFileSync(file, 'utf8');
  if (options.check === undefined) {
    const { version, why } = nextVersion(changelog, options.previous);
    console.log(`${version}: ${why}.`);
    return;
  }
  const { message, isOverridden } = checkVersion(changelog, options.previous, options.check, options.reason);
  console.log(isOverridden ? `::warning::${message}` : message);
}

if (process.argv[1] !== undefined && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    main(process.argv.slice(2));
  } catch (error) {
    console.error(error.message);
    process.exitCode = 1;
  }
}
