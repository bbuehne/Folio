import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { ESLint } from 'eslint';
import { afterAll, describe, expect, it } from 'vitest';

const root = resolve(import.meta.dirname, '../../..');
const markdownDir = join(root, 'src', 'markdown');
const tempDirs: string[] = [];

afterAll(() => {
  for (const dir of tempDirs) rmSync(dir, { recursive: true, force: true });
});

/** Lints a real temp file under src/markdown with the project's own ESLint config. */
async function lintInMarkdownDir(source: string): Promise<ESLint.LintResult> {
  const dir = mkdtempSync(join(markdownDir, 'tmp-isolation-'));
  tempDirs.push(dir);
  const file = join(dir, 'probe.ts');
  writeFileSync(file, source);
  const eslint = new ESLint({ cwd: root });
  const [result] = await eslint.lintFiles([file]);
  if (!result) throw new Error('ESLint returned no result');
  return result;
}

const restricted = (r: ESLint.LintResult) =>
  r.messages.filter((m) => m.ruleId === 'no-restricted-imports');

describe('src/markdown isolation lint rule', () => {
  it.each([
    ['monaco-editor', "import * as monaco from 'monaco-editor';\nexport const m = monaco;\n"],
    ['monaco-editor subpath', "import { editor } from 'monaco-editor/esm/vs/editor/editor.api';\nexport const e = editor;\n"],
    ['../bridge', "import { x } from '../bridge/client';\nexport const y = x;\n"],
    ['../render', "import { x } from '../render';\nexport const y = x;\n"],
    ['../../views (nested folder)', "import { x } from '../../views/panel';\nexport const y = x;\n"],
  ])('rejects an import of %s', async (_name, source) => {
    const result = await lintInMarkdownDir(source);
    expect(restricted(result)).toHaveLength(1);
    expect(restricted(result)[0]?.severity).toBe(2);
  });

  it('allows an unrelated import', async () => {
    const result = await lintInMarkdownDir("import { sep } from 'node:path';\nexport const s = sep;\n");
    expect(restricted(result)).toHaveLength(0);
  });
});
