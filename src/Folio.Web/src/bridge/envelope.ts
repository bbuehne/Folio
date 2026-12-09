/**
 * Envelope validation on the page. It mirrors `EnvelopeCodec.Validate` in Folio.Core. The page
 * checks envelope structure only; payloads come from the host, which is the trust boundary and
 * validates what the page sends (ADR 0046).
 */
import { MAX_TYPE_LENGTH, PROTOCOL } from './catalogue';
import type { BridgeError, Envelope, ErrorCode, Kind, TransferRef } from './protocol';
import { toWellFormed, utf8Length } from './text';

const ERROR_CODES: ReadonlySet<string> = new Set<ErrorCode>([
  'bad_request',
  'unknown_type',
  'version_mismatch',
  'not_found',
  'conflict',
  'too_large',
  'timeout',
  'cancelled',
  'forbidden',
  'internal',
]);

const KINDS: ReadonlySet<string> = new Set<Kind>(['request', 'response', 'event']);

/** Identity of a request that failed validation, so it can still be answered. */
export interface ReplyTo {
  id: string;
  type: string;
}

export type DecodeResult =
  | { ok: true; envelope: Envelope }
  | { ok: false; error: BridgeError; replyTo?: ReplyTo };

type Json = Record<string, unknown>;

function isObject(value: unknown): value is Json {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

export function isValidId(value: unknown): value is string {
  return typeof value === 'string' && value.length > 0 && value.length <= PROTOCOL.maxIdLength;
}

function isValidType(value: unknown): value is string {
  return typeof value === 'string' && value.length > 0 && value.length <= MAX_TYPE_LENGTH;
}

function isInt(value: unknown): value is number {
  return typeof value === 'number' && Number.isSafeInteger(value);
}

/** Unknown codes from a newer peer read as `internal` (`@fallback` in protocol.ts). */
export function toErrorCode(value: string): ErrorCode {
  return ERROR_CODES.has(value) ? (value as ErrorCode) : 'internal';
}

function readError(value: unknown): BridgeError | string {
  if (!isObject(value)) return 'Envelope error must be an object.';
  const { code, message, retryable, details } = value;
  if (typeof code !== 'string' || typeof message !== 'string') {
    return 'Envelope error needs string code and message.';
  }

  if (retryable !== undefined && typeof retryable !== 'boolean') return 'Error retryable must be a boolean.';
  if (details !== undefined && !isObject(details)) return 'Error details must be an object.';
  const error: BridgeError = { code: toErrorCode(code), message };
  if (retryable !== undefined) error.retryable = retryable;
  if (details !== undefined) error.details = details;
  return error;
}

function readTransfer(value: unknown): TransferRef | string {
  if (!isObject(value)) return 'Envelope transfer must be an object.';
  const { transferId, totalLength, chunkCount, sha256 } = value;
  if (!isValidId(transferId)) return 'Transfer id is empty or too long.';
  if (!isInt(totalLength) || totalLength < 1 || totalLength > PROTOCOL.maxTransferChars) {
    return 'Transfer totalLength is out of range.';
  }

  if (!isInt(chunkCount) || chunkCount < 1 || chunkCount > totalLength) return 'Transfer chunkCount is out of range.';
  if (typeof sha256 !== 'string' || !/^[0-9a-f]{64}$/.test(sha256)) {
    return 'Transfer sha256 must be 64 lowercase hex characters.';
  }

  return { transferId, totalLength, chunkCount, sha256 };
}

function replyIdentity(value: Json): ReplyTo | undefined {
  return value['kind'] === 'request' && isValidId(value['id']) && isValidType(value['type'])
    ? { id: value['id'], type: value['type'] }
    : undefined;
}

function fail(code: ErrorCode, message: string, raw: Json): DecodeResult {
  const replyTo = replyIdentity(raw);
  return replyTo === undefined ? { ok: false, error: { code, message } } : { ok: false, error: { code, message }, replyTo };
}

/**
 * Validates one message from the host (`chrome.webview` `message` event data, already parsed).
 * Extra fields are ignored (ADR 0046).
 */
export function decodeEnvelope(raw: unknown, maxMessageBytes: number = PROTOCOL.maxMessageBytes): DecodeResult {
  if (!isObject(raw)) return { ok: false, error: { code: 'bad_request', message: 'Envelope must be a JSON object.' } };
  if (utf8Length(JSON.stringify(raw)) > maxMessageBytes) {
    return fail('too_large', `Message exceeds ${String(maxMessageBytes)} bytes; large payloads must be chunked.`, raw);
  }

  const { v, id, kind, type } = raw;
  // Like System.Text.Json on the host, an explicit null in an optional field means absent.
  const correlationId = raw["correlationId"] ?? undefined;
  const payload = raw["payload"] ?? undefined;
  const error = raw["error"] ?? undefined;
  const transfer = raw["transfer"] ?? undefined;
  if (!isInt(v)) return fail('bad_request', 'Envelope v must be an integer.', raw);
  if (v !== PROTOCOL.protocolVersion) {
    return fail('version_mismatch', `Envelope version ${String(v)} is not supported; this side speaks 1.`, raw);
  }

  if (!isValidId(id)) return fail('bad_request', 'Envelope id is empty or too long.', raw);
  if (typeof kind !== 'string' || !KINDS.has(kind)) return fail('bad_request', 'Envelope kind is not request, response or event.', raw);
  if (!isValidType(type)) return fail('bad_request', 'Envelope type is empty or too long.', raw);
  if (payload !== undefined && transfer !== undefined) return fail('bad_request', 'Envelope has both payload and transfer.', raw);

  const envelope: Envelope = { v, id, kind: kind as Kind, type };
  if (kind === 'response') {
    if (!isValidId(correlationId)) return fail('bad_request', 'Response has no valid correlationId.', raw);
    envelope.correlationId = correlationId;
    if (error !== undefined) {
      if (payload !== undefined || transfer !== undefined) return fail('bad_request', 'Error response must not carry a payload.', raw);
      const read = readError(error);
      if (typeof read === 'string') return fail('bad_request', read, raw);
      envelope.error = read;
    }
  } else {
    if (correlationId !== undefined) return fail('bad_request', 'Only responses carry a correlationId.', raw);
    if (error !== undefined) return fail('bad_request', 'Only responses carry an error.', raw);
  }

  if (payload !== undefined) envelope.payload = payload;
  if (transfer !== undefined) {
    const read = readTransfer(transfer);
    if (typeof read === 'string') return fail('bad_request', read, raw);
    envelope.transfer = read;
  }

  return { ok: true, envelope };
}

/**
 * Serializes an outgoing envelope. Every string is made well-formed (lone surrogates become
 * U+FFFD) because the host's JSON reader rejects lone surrogate escapes (ADR 0046). Property
 * names are not rewritten; protocol property names are ASCII.
 */
export function serializeEnvelope(envelope: Envelope): string {
  return JSON.stringify(envelope, (_key, value: unknown) => (typeof value === 'string' ? toWellFormed(value) : value));
}
