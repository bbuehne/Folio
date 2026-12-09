/**
 * Chunked transfers (ADR 0045): a payload whose envelope would exceed `maxMessageBytes` travels as
 * a carrier envelope with a `transfer` reference followed by `transfer.chunk` events. Mirrors
 * `TransferSplitter` and `TransferAssembler` in Folio.Core; the golden case
 * tests/bridge-contract/transfer/doc.getText.chunked.json pins the split.
 */
import type { BridgeError, ErrorCode, TransferChunk, TransferRef } from './protocol';
import { sha256Hex } from './text';

function isHigh(code: number): boolean {
  return code >= 0xd800 && code <= 0xdbff;
}

function isLow(code: number): boolean {
  return code >= 0xdc00 && code <= 0xdfff;
}

export interface SplitResult {
  ref: TransferRef;
  chunks: TransferChunk[];
}

/**
 * Splits `payloadJson` into chunks of at most `chunkChars` UTF-16 code units. A chunk never ends
 * between the two halves of a surrogate pair, so such a chunk is one unit shorter.
 */
export async function splitPayload(payloadJson: string, transferId: string, chunkChars: number): Promise<SplitResult> {
  if (payloadJson.length === 0) throw new RangeError('payloadJson is empty.');
  if (!Number.isInteger(chunkChars) || chunkChars < 2) throw new RangeError('chunkChars must be at least 2.');
  const chunks: TransferChunk[] = [];
  for (let start = 0; start < payloadJson.length; ) {
    let end = Math.min(start + chunkChars, payloadJson.length);
    if (end < payloadJson.length && isHigh(payloadJson.charCodeAt(end - 1)) && isLow(payloadJson.charCodeAt(end))) {
      end--;
    }

    chunks.push({ transferId, index: chunks.length, data: payloadJson.slice(start, end) });
    start = end;
  }

  const ref: TransferRef = {
    transferId,
    totalLength: payloadJson.length,
    chunkCount: chunks.length,
    sha256: await sha256Hex(payloadJson),
  };
  return { ref, chunks };
}

export type TransferUpdate =
  | { status: 'ignored'; transferId: string }
  | { status: 'pending'; transferId: string }
  | { status: 'failed'; transferId: string; error: BridgeError }
  | { status: 'completed'; transferId: string; payloadJson: string };

interface Incoming {
  ref: TransferRef;
  chunks: Map<number, string>;
  receivedChars: number;
}

/** Reassembles incoming transfers; chunks may arrive in any order. */
export class TransferAssembler {
  readonly #open = new Map<string, Incoming>();
  #bufferedChars = 0;

  constructor(
    private readonly chunkChars: number,
    private readonly maxTransferChars: number,
    private readonly maxConcurrent: number,
  ) {
    if (chunkChars < 2) throw new RangeError('chunkChars must be at least 2.');
  }

  get openCount(): number {
    return this.#open.size;
  }

  isOpen(transferId: string): boolean {
    return this.#open.has(transferId);
  }

  /** Opens a transfer for a carrier envelope. Returns an error if it cannot be accepted. */
  begin(ref: TransferRef): BridgeError | undefined {
    if (this.#open.has(ref.transferId)) return error('bad_request', `Transfer '${ref.transferId}' is already open.`);
    if (ref.totalLength > this.maxTransferChars || this.#bufferedChars + ref.totalLength > this.maxTransferChars) {
      return error('too_large', `Transfer of ${String(ref.totalLength)} characters exceeds the limit of ${String(this.maxTransferChars)}.`);
    }

    if (this.#open.size >= this.maxConcurrent) return error('too_large', `More than ${String(this.maxConcurrent)} transfers are open.`);

    // Every chunk but the last holds chunkChars - 1 or chunkChars units (surrogate rule).
    const maxChunks = Math.floor((ref.totalLength + this.chunkChars - 2) / (this.chunkChars - 1));
    const minChunks = Math.ceil(ref.totalLength / this.chunkChars);
    if (ref.chunkCount < minChunks || ref.chunkCount > maxChunks) {
      return error('bad_request', `Transfer chunkCount ${String(ref.chunkCount)} does not fit totalLength ${String(ref.totalLength)}.`);
    }

    this.#open.set(ref.transferId, { ref, chunks: new Map(), receivedChars: 0 });
    this.#bufferedChars += ref.totalLength;
    return undefined;
  }

  /** Adds one chunk. The final chunk resolves after the SHA-256 check. */
  async add(chunk: TransferChunk): Promise<TransferUpdate> {
    const incoming = this.#open.get(chunk.transferId);
    if (incoming === undefined) return { status: 'ignored', transferId: chunk.transferId };
    const { ref } = incoming;
    if (!Number.isInteger(chunk.index) || chunk.index < 0 || chunk.index >= ref.chunkCount) {
      return this.#fail(chunk.transferId, 'bad_request', `Chunk index ${String(chunk.index)} is outside 0..${String(ref.chunkCount - 1)}.`);
    }

    if (typeof chunk.data !== 'string' || chunk.data.length === 0 || chunk.data.length > this.chunkChars) {
      return this.#fail(chunk.transferId, 'bad_request', `Chunk ${String(chunk.index)} has an invalid length.`);
    }

    if (incoming.chunks.has(chunk.index)) return this.#fail(chunk.transferId, 'bad_request', `Chunk ${String(chunk.index)} arrived twice.`);
    incoming.chunks.set(chunk.index, chunk.data);
    incoming.receivedChars += chunk.data.length;
    if (incoming.receivedChars > ref.totalLength) return this.#fail(chunk.transferId, 'bad_request', 'Chunks are longer than totalLength.');
    if (incoming.chunks.size < ref.chunkCount) return { status: 'pending', transferId: chunk.transferId };

    const parts: string[] = [];
    for (let i = 0; i < ref.chunkCount; i++) parts.push(incoming.chunks.get(i) ?? '');
    const payloadJson = parts.join('');
    this.#close(chunk.transferId);
    if (payloadJson.length !== ref.totalLength) {
      return failed(chunk.transferId, 'bad_request', `Reassembled length ${String(payloadJson.length)} differs from totalLength ${String(ref.totalLength)}.`);
    }

    if ((await sha256Hex(payloadJson)) !== ref.sha256) {
      return failed(chunk.transferId, 'bad_request', 'Reassembled payload does not match its SHA-256.');
    }

    return { status: 'completed', transferId: chunk.transferId, payloadJson };
  }

  /** Fails an open transfer because no chunk arrived in time; undefined if it is not open. */
  expire(transferId: string): TransferUpdate | undefined {
    return this.#open.has(transferId)
      ? this.#fail(transferId, 'timeout', 'Chunks stopped arriving before the transfer completed.')
      : undefined;
  }

  clear(): void {
    this.#open.clear();
    this.#bufferedChars = 0;
  }

  #fail(transferId: string, code: ErrorCode, message: string): TransferUpdate {
    this.#close(transferId);
    return failed(transferId, code, message);
  }

  #close(transferId: string): void {
    const incoming = this.#open.get(transferId);
    if (incoming === undefined) return;
    this.#open.delete(transferId);
    this.#bufferedChars -= incoming.ref.totalLength;
  }
}

function error(code: ErrorCode, message: string): BridgeError {
  return { code, message };
}

function failed(transferId: string, code: ErrorCode, message: string): TransferUpdate {
  return { status: 'failed', transferId, error: error(code, message) };
}
