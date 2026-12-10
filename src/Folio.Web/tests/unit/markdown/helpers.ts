import { readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import type { Nodes as MdastNodes, Root } from 'mdast';
import { renderToHtml } from '../../../src/markdown';

/** fixtures/markdown at the repo root. Tests only read it; nothing here writes to fixtures/. */
export const fixtureDir = resolve(import.meta.dirname, '../../../../../fixtures/markdown');

export function readFixture(name: string): string {
  return readFileSync(join(fixtureDir, name), 'utf8');
}

export function fixtureNames(): string[] {
  return readdirSync(fixtureDir)
    .filter((name) => name.endsWith('.md'))
    .sort();
}

/** HTML without source attributes, for readable expectations. */
export function html(source: string): string {
  return renderToHtml(source, { sourcePositions: false });
}

/** All nodes of a type, depth first. */
export function findAll<T extends MdastNodes['type']>(
  tree: Root,
  type: T,
): Extract<MdastNodes, { type: T }>[] {
  const found: MdastNodes[] = [];
  const walk = (node: MdastNodes): void => {
    if (node.type === type) found.push(node);
    if ('children' in node) for (const child of node.children) walk(child);
  };
  walk(tree);
  return found as Extract<MdastNodes, { type: T }>[];
}

/** A deep copy of a tree with every `position` removed, for structural comparison. */
export function withoutPositions(tree: Root): unknown {
  return JSON.parse(JSON.stringify(tree, (key, value: unknown) => (key === 'position' ? undefined : value)));
}
