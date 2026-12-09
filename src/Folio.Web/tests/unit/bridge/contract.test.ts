/**
 * Golden envelopes in tests/bridge-contract (ADR 0023), read by this suite and by
 * tests/Folio.Core.Tests/Bridge/BridgeContractTests.cs.
 */
import { describe, expect, it } from 'vitest';
import { MESSAGES, type MessageType } from '../../../src/bridge/catalogue';
import { decodeEnvelope, serializeEnvelope } from '../../../src/bridge/envelope';
import type { Envelope } from '../../../src/bridge/protocol';
import { goldenFiles, payloadValidator, readJson, schema } from './fixtures';

function decodeOk(raw: unknown): Envelope {
  const decoded = decodeEnvelope(raw);
  if (!decoded.ok) throw new Error(decoded.error.message);
  return decoded.envelope;
}

describe('valid goldens', () => {
  it.each(goldenFiles('valid'))('%s decodes, matches the schema and re-serializes unchanged', (file) => {
    const raw = readJson(`valid/${file}`);
    const envelope = decodeOk(raw);
    expect(JSON.parse(serializeEnvelope(envelope))).toEqual(raw);

    if (envelope.payload !== undefined) {
      const validate = payloadValidator(envelope.type, envelope.kind);
      expect(validate(envelope.payload), JSON.stringify(validate.errors)).toBe(true);
    }
  });

  it('cover every catalogue message, and a response for every request', () => {
    const covered = new Set(
      goldenFiles('valid').map((f) => {
        const e = readJson(`valid/${f}`) as Envelope;
        return `${e.type}|${e.kind}`;
      }),
    );
    for (const [type, meta] of Object.entries(MESSAGES)) {
      expect(covered).toContain(`${type}|${meta.kind}`);
      if (meta.kind === 'request') expect(covered).toContain(`${type}|response`);
    }
  });
});

describe('catalogue', () => {
  it('matches the ProtocolMap in the committed schema', () => {
    const fromSchema = Object.entries(schema.definitions.ProtocolMap.properties).map(([type, entry]) => [
      type,
      {
        kind: entry.properties['kind']?.const,
        direction: entry.properties['direction']?.const,
        milestone: entry.properties['milestone']?.const,
        timeoutMs: entry.properties['timeoutMs']?.const,
      },
    ]);
    const fromCatalogue = Object.keys(MESSAGES).map((type) => {
      const meta: { kind: string; direction: string; milestone: string; timeoutMs?: number } = MESSAGES[type as MessageType];
      return [type, { kind: meta.kind, direction: meta.direction, milestone: meta.milestone, timeoutMs: meta.timeoutMs }];
    });
    expect(Object.fromEntries(fromCatalogue)).toEqual(Object.fromEntries(fromSchema));
  });
});

describe('invalid goldens', () => {
  const { cases } = readJson('invalid.json') as { cases: { name: string; error: string; message: unknown }[] };

  it.each(cases.map((c) => [c.name, c] as const))('%s is rejected', (_name, testCase) => {
    const decoded = decodeEnvelope(testCase.message);
    if (!decoded.ok) {
      expect(decoded.error.code).toBe(testCase.error);
      return;
    }

    // The page validates envelopes only (ADR 0046); payload rules live in the schema, which the
    // host enforces through the generated records.
    expect(testCase.error).toBe('bad_request');
    const { envelope } = decoded;
    const validate = payloadValidator(envelope.type, envelope.kind);
    expect(validate(envelope.payload)).toBe(false);
  });
});

describe('tolerant goldens', () => {
  it.each(goldenFiles('tolerant'))('%s is accepted', (file) => {
    const envelope = decodeOk(readJson(`tolerant/${file}`));
    if (envelope.payload !== undefined) {
      const validate = payloadValidator(envelope.type, envelope.kind);
      expect(validate(envelope.payload), JSON.stringify(validate.errors)).toBe(true);
    }

    if (envelope.error !== undefined) expect(envelope.error.code).toBe('internal');
  });
});
