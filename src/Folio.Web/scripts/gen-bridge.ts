/**
 * Regenerates the bridge contract (ADR 0023): `src/bridge/protocol.ts` -> JSON Schema -> C# records.
 *
 *   pnpm --dir src/Folio.Web run gen:bridge
 *
 * Step 1 runs ts-json-schema-generator over protocol.ts and writes
 * `src/bridge/generated/bridge.schema.json` (stable key order, LF line endings).
 * Step 2 runs `dotnet run --project tools/Folio.BridgeGen`, which writes
 * `src/Folio.Core/Bridge/Generated/*.g.cs`. CI runs this and fails on `git diff --exit-code`.
 */
import { spawnSync } from 'node:child_process';
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { createGenerator, type Config } from 'ts-json-schema-generator';

const webRoot = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const repoRoot = resolve(webRoot, '..', '..');
const protocolPath = resolve(webRoot, 'src', 'bridge', 'protocol.ts');
const schemaPath = resolve(webRoot, 'src', 'bridge', 'generated', 'bridge.schema.json');
const csharpOutDir = resolve(repoRoot, 'src', 'Folio.Core', 'Bridge', 'Generated');
const bridgeGenProject = resolve(repoRoot, 'tools', 'Folio.BridgeGen', 'Folio.BridgeGen.csproj');

const config: Config = {
  path: protocolPath,
  tsconfig: resolve(webRoot, 'tsconfig.json'),
  type: '*',
  expose: 'export',
  jsDoc: 'extended',
  topRef: true,
  // ARCHITECTURE 6.2: unknown fields are ignored by both sides, so the schema must allow them.
  additionalProperties: true,
  sortProps: true,
  skipTypeCheck: false,
  encodeRefs: false,
  functions: 'fail',
  // `@fallback` on a string-literal union names the value an old receiver uses for unknown values.
  extraTags: ['fallback'],
};

const schema = createGenerator(config).createSchema(config.type);
mkdirSync(dirname(schemaPath), { recursive: true });
writeFileSync(schemaPath, `${JSON.stringify(schema, null, 2)}\n`, { encoding: 'utf8' });
console.log(`gen:bridge: wrote ${schemaPath}`);

const result = spawnSync(
  'dotnet',
  ['run', '--project', bridgeGenProject, '-c', 'Release', '--', schemaPath, csharpOutDir],
  { stdio: 'inherit', cwd: repoRoot },
);
if (result.error !== undefined) {
  throw result.error;
}
if (result.status !== 0) {
  console.error(`gen:bridge: Folio.BridgeGen failed with exit code ${String(result.status)}`);
  process.exit(result.status ?? 1);
}
