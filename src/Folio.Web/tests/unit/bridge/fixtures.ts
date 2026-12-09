import { readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { Ajv, type ValidateFunction } from 'ajv';

/** tests/bridge-contract at the repository root, shared with the xUnit suite. */
export const contractDir = resolve(import.meta.dirname, '../../../../../tests/bridge-contract');

const schemaPath = resolve(import.meta.dirname, '../../../src/bridge/generated/bridge.schema.json');

export function readJson(relativePath: string): unknown {
  return JSON.parse(readFileSync(join(contractDir, relativePath), 'utf8'));
}

/** File names of a golden folder, sorted. */
export function goldenFiles(folder: string): string[] {
  return readdirSync(join(contractDir, folder))
    .filter((f) => f.endsWith('.json'))
    .sort();
}

interface Schema {
  definitions: Record<string, unknown> & {
    ProtocolMap: { properties: Record<string, { properties: Record<string, { $ref?: string; const?: unknown }> }> };
  };
}

export const schema = JSON.parse(readFileSync(schemaPath, 'utf8')) as Schema;

const ajv = new Ajv({ allErrors: true });
// Doc tag the generator copies into the schema for BridgeGen (ErrorCode fallback); no validation meaning.
ajv.addKeyword({ keyword: 'fallback', schemaType: 'string' });
ajv.addSchema(schema, 'bridge');

/** Ajv validator for the payload (or, for responses, the result) of a catalogue message. */
export function payloadValidator(type: string, kind: 'request' | 'response' | 'event'): ValidateFunction {
  const entry = schema.definitions.ProtocolMap.properties[type];
  if (entry === undefined) throw new Error(`No ProtocolMap entry for ${type}`);
  const ref = entry.properties[kind === 'response' ? 'result' : 'payload']?.$ref;
  if (ref === undefined) throw new Error(`No ${kind} type for ${type}`);
  const validate = ajv.getSchema(`bridge${ref}`);
  if (validate === undefined) throw new Error(`Ajv cannot resolve ${ref}`);
  return validate;
}
