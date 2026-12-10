/**
 * Page side of Bridge v1 (ARCHITECTURE 6.7). Mirrors `BridgeEndpoint` in Folio.Core:
 * - `connect()` sends `bridge.hello`; nothing else is sent or accepted before it succeeds, and a
 *   `version_mismatch` answer leaves the client `incompatible`.
 * - Requests (M1: only the handshake) carry `w-<n>` ids and fail with `BridgeRequestError` on an error reply, timeout
 *   (catalogue `timeoutMs`), abort or disposal.
 * - Messages over `maxMessageBytes` are sent as a carrier plus `transfer.chunk` events (ADR 0045).
 *   Received messages are handled in arrival order: a message waits until every earlier chunked
 *   message has completed or failed, and handlers start in that order (an async request handler
 *   may still finish after a later event handler).
 */
import {
  type HostEventType,
  type HostRequestType,
  isMessageType,
  MESSAGES,
  type MessageType,
  type PageEventType,
  type PageRequestType,
  pageReceives,
  type PayloadOf,
  PROTOCOL,
  type ResultOf,
  timeoutOf,
} from './catalogue';
import { decodeEnvelope, isValidId, serializeEnvelope, type ReplyTo } from './envelope';
import type { BridgeError, Envelope, ErrorCode, HelloResult, TransferChunk } from './protocol';
import { utf8Length } from './text';
import { splitPayload, TransferAssembler, type TransferUpdate } from './transfer';
import type { BridgeTransport } from './transport';

/** A failed request: the host's error reply, or a local timeout, abort or disposal. */
export class BridgeRequestError extends Error {
  readonly code: ErrorCode;
  readonly retryable: boolean;
  readonly details: Readonly<Record<string, unknown>> | undefined;

  constructor(error: BridgeError) {
    super(error.message);
    this.name = 'BridgeRequestError';
    this.code = error.code;
    this.retryable = error.retryable ?? false;
    this.details = error.details;
  }

  /** `details.currentVersion` of a `conflict` reply, if present. */
  get currentVersion(): number | undefined {
    const value = this.details?.['currentVersion'];
    return typeof value === 'number' && Number.isSafeInteger(value) ? value : undefined;
  }

  toBridgeError(): BridgeError {
    const error: BridgeError = { code: this.code, message: this.message };
    if (this.retryable) error.retryable = true;
    if (this.details !== undefined) error.details = { ...this.details };
    return error;
  }
}

export type DiagnosticLevel = 'info' | 'warn' | 'error';

export interface BridgeClientOptions {
  /** Build id of the page bundle, sent in `bridge.hello`. */
  buildId: string;
  maxMessageBytes?: number;
  chunkChars?: number;
  maxTransferChars?: number;
  maxConcurrentTransfers?: number;
  transferIdleTimeoutMs?: number;
  /** Receives protocol problems the client handled itself. Defaults to the console. */
  onDiagnostic?: (level: DiagnosticLevel, message: string) => void;
}

export type ClientState = 'new' | 'connecting' | 'ready' | 'incompatible' | 'disposed';

export interface RequestOptions {
  signal?: AbortSignal;
  /** Replaces the catalogue timeout. */
  timeoutMs?: number;
}

interface Pending {
  type: MessageType;
  resolve: (value: unknown) => void;
  reject: (error: BridgeRequestError) => void;
  cleanup: () => void;
}

interface Held {
  envelope: Envelope;
  waiting: boolean;
  payload: unknown;
  error?: BridgeError;
}

type Handler = (payload: never) => unknown;

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function defaultDiagnostic(level: DiagnosticLevel, message: string): void {
  if (level === 'error') console.error(`[bridge] ${message}`);
  else if (level === 'warn') console.warn(`[bridge] ${message}`);
  else console.debug(`[bridge] ${message}`);
}

export class BridgeClient {
  readonly #transport: BridgeTransport;
  readonly #buildId: string;
  readonly #maxMessageBytes: number;
  readonly #chunkChars: number;
  readonly #transferIdleTimeoutMs: number;
  readonly #diagnostic: (level: DiagnosticLevel, message: string) => void;
  readonly #assembler: TransferAssembler;
  readonly #pending = new Map<string, Pending>();
  readonly #eventHandlers = new Map<string, Handler>();
  readonly #requestHandlers = new Map<string, Handler>();
  readonly #transferTimers = new Map<string, ReturnType<typeof setTimeout>>();
  readonly #held: Held[] = [];
  readonly #unsubscribe: () => void;
  #state: ClientState = 'new';
  #nextId = 1;
  #nextTransferId = 1;
  #sendChain: Promise<void> = Promise.resolve();

  constructor(transport: BridgeTransport, options: BridgeClientOptions) {
    this.#transport = transport;
    this.#buildId = options.buildId;
    this.#maxMessageBytes = options.maxMessageBytes ?? PROTOCOL.maxMessageBytes;
    this.#chunkChars = options.chunkChars ?? PROTOCOL.chunkChars;
    this.#transferIdleTimeoutMs = options.transferIdleTimeoutMs ?? PROTOCOL.transferIdleTimeoutMs;
    this.#diagnostic = options.onDiagnostic ?? defaultDiagnostic;
    this.#assembler = new TransferAssembler(
      this.#chunkChars,
      options.maxTransferChars ?? PROTOCOL.maxTransferChars,
      options.maxConcurrentTransfers ?? PROTOCOL.maxConcurrentTransfers,
    );
    this.#unsubscribe = transport.subscribe((data) => {
      this.#receive(data);
    });
  }

  get state(): ClientState {
    return this.#state;
  }

  /** Performs the `bridge.hello` handshake. */
  async connect(options: RequestOptions = {}): Promise<HelloResult> {
    if (this.#state !== 'new') throw new Error(`connect() is not allowed in state '${this.#state}'.`);
    this.#state = 'connecting';
    try {
      return await this.#request('bridge.hello', { protocolVersion: PROTOCOL.protocolVersion, buildId: this.#buildId, page: 'editor' }, options);
    } catch (e) {
      // Read through the getter: the await may have changed the state (ready, incompatible, disposed).
      if (this.state === 'connecting') this.#state = 'new';
      throw e;
    }
  }

  /**
   * Sends a request to the host and resolves with its result (ADR 0048, 0235). Only after the
   * handshake; `bridge.hello` goes through {@link connect}. Fails with `BridgeRequestError` on an
   * error reply, the catalogue timeout (or `options.timeoutMs`), abort or disposal.
   */
  request<K extends Exclude<PageRequestType, 'bridge.hello'>>(type: K, payload: PayloadOf<K>, options: RequestOptions = {}): Promise<ResultOf<K>> {
    try {
      this.#assertReady();
    } catch (e) {
      return Promise.reject(e instanceof Error ? e : new Error(String(e)));
    }

    return this.#request(type, payload, options);
  }

  /** Sends an event to the host. Resolves once it (and every chunk) has been handed to the transport. */
  emit<K extends PageEventType>(type: K, payload: PayloadOf<K>): Promise<void> {
    this.#assertReady();
    return this.#send({ v: 1, id: this.#newId(), kind: 'event', type, payload });
  }

  /** Subscribes to a host event; one handler per type. Returns the unsubscribe function. */
  on<K extends HostEventType>(type: K, handler: (payload: PayloadOf<K>) => void): () => void {
    return this.#register(this.#eventHandlers, type, handler);
  }

  /** Answers a host request; one handler per type. Throw `BridgeRequestError` for a specific code. */
  handle<K extends HostRequestType>(type: K, handler: (payload: PayloadOf<K>) => ResultOf<K> | Promise<ResultOf<K>>): () => void {
    return this.#register(this.#requestHandlers, type, handler);
  }

  /** Stops the client: pending requests fail with `cancelled` and later messages are ignored. */
  dispose(): void {
    if (this.#state === 'disposed') return;
    this.#state = 'disposed';
    this.#unsubscribe();
    for (const timer of this.#transferTimers.values()) clearTimeout(timer);
    this.#transferTimers.clear();
    this.#assembler.clear();
    this.#held.length = 0;
    for (const [id, pending] of [...this.#pending]) {
      this.#pending.delete(id);
      pending.cleanup();
      pending.reject(new BridgeRequestError({ code: 'cancelled', message: 'The bridge client was disposed.' }));
    }
  }

  // ---- Sending ---------------------------------------------------------------------------------

  #assertReady(): void {
    if (this.#state !== 'ready') throw new Error(`The bridge is not ready (state '${this.#state}').`);
  }

  #register(map: Map<string, Handler>, type: string, handler: Handler): () => void {
    if (map.has(type)) throw new Error(`A handler for '${type}' is already registered.`);
    map.set(type, handler);
    return () => {
      if (map.get(type) === handler) map.delete(type);
    };
  }

  #newId(): string {
    return `w-${String(this.#nextId++)}`;
  }

  #request<K extends MessageType>(type: K, payload: PayloadOf<K>, options: RequestOptions): Promise<ResultOf<K>> {
    if (options.signal?.aborted === true) {
      return Promise.reject(new BridgeRequestError({ code: 'cancelled', message: 'The request was aborted.' }));
    }

    const id = this.#newId();
    return new Promise<ResultOf<K>>((resolve, reject) => {
      const timeoutMs = options.timeoutMs ?? timeoutOf(type);
      const timer = setTimeout(() => {
        this.#settle(id, new BridgeRequestError({ code: 'timeout', message: `'${type}' got no response within ${String(timeoutMs)} ms.` }));
      }, timeoutMs);
      const onAbort = (): void => {
        this.#settle(id, new BridgeRequestError({ code: 'cancelled', message: 'The request was aborted.' }));
      };
      options.signal?.addEventListener('abort', onAbort, { once: true });
      this.#pending.set(id, {
        type,
        resolve: resolve as (value: unknown) => void,
        reject,
        cleanup: () => {
          clearTimeout(timer);
          options.signal?.removeEventListener('abort', onAbort);
        },
      });
      this.#send({ v: 1, id, kind: 'request', type, payload }).catch((e: unknown) => {
        this.#settle(id, toRequestError(e));
      });
    });
  }

  /** Settles a pending request with an error, if it is still pending. */
  #settle(id: string, error: BridgeRequestError): void {
    const pending = this.#pending.get(id);
    if (pending === undefined) return;
    this.#pending.delete(id);
    pending.cleanup();
    pending.reject(error);
  }

  /** Queues one envelope; sends keep their order even when a chunked one is still hashing. */
  #send(envelope: Envelope): Promise<void> {
    const sent = this.#sendChain.then(() => this.#sendNow(envelope));
    this.#sendChain = sent.catch(() => undefined);
    return sent;
  }

  async #sendNow(envelope: Envelope): Promise<void> {
    if (this.#state === 'disposed') throw new BridgeRequestError({ code: 'cancelled', message: 'The bridge client was disposed.' });
    const json = serializeEnvelope(envelope);
    if (utf8Length(json) <= this.#maxMessageBytes) {
      this.#transport.send(JSON.parse(json) as object);
      return;
    }

    if (envelope.payload === undefined) {
      throw new BridgeRequestError({ code: 'too_large', message: `'${envelope.type}' exceeds ${String(this.#maxMessageBytes)} bytes.` });
    }

    // serializeEnvelope made every string well-formed; reuse its payload.
    const parsed = JSON.parse(json) as { payload: unknown };
    const payloadJson = JSON.stringify(parsed.payload);
    const { ref, chunks } = await splitPayload(payloadJson, `wt-${String(this.#nextTransferId++)}`, this.#chunkChars);
    const carrier: Envelope = { ...envelope, transfer: ref };
    delete carrier.payload;
    this.#post(carrier);
    for (const chunk of chunks) this.#post({ v: 1, id: this.#newId(), kind: 'event', type: 'transfer.chunk', payload: chunk });
  }

  #post(envelope: Envelope): void {
    const json = serializeEnvelope(envelope);
    if (utf8Length(json) > this.#maxMessageBytes) {
      throw new BridgeRequestError({ code: 'too_large', message: `A '${envelope.type}' frame exceeds ${String(this.#maxMessageBytes)} bytes.` });
    }

    this.#transport.send(JSON.parse(json) as object);
  }

  #reply(replyTo: ReplyTo, result: { payload: unknown } | { error: BridgeError }): void {
    const envelope: Envelope = { v: 1, id: this.#newId(), kind: 'response', type: replyTo.type, correlationId: replyTo.id };
    if ('error' in result) envelope.error = result.error;
    else envelope.payload = result.payload;
    this.#send(envelope).catch((e: unknown) => {
      this.#diagnostic('error', `Could not send the '${replyTo.type}' response: ${toRequestError(e).message}`);
      if (!('error' in result)) this.#reply(replyTo, { error: toRequestError(e).toBridgeError() });
    });
  }

  // ---- Receiving -------------------------------------------------------------------------------

  #receive(data: unknown): void {
    if (this.#state === 'disposed') return;
    const decoded = decodeEnvelope(data, this.#maxMessageBytes);
    if (!decoded.ok) {
      this.#diagnostic('warn', `Rejected a message: ${decoded.error.message}`);
      if (decoded.replyTo !== undefined) this.#reply(decoded.replyTo, { error: decoded.error });
      return;
    }

    const { envelope } = decoded;
    if (envelope.type === 'transfer.chunk' && envelope.kind === 'event') {
      void this.#receiveChunk(envelope);
      return;
    }

    const held: Held = { envelope, waiting: false, payload: envelope.payload };
    if (envelope.transfer !== undefined) {
      const error = this.#assembler.begin(envelope.transfer);
      if (error === undefined) {
        held.waiting = true;
        this.#armTransferTimer(envelope.transfer.transferId);
      } else held.error = error;
    }

    this.#held.push(held);
    this.#drain();
  }

  async #receiveChunk(envelope: Envelope): Promise<void> {
    const chunk = envelope.payload;
    if (!isObject(chunk) || !isValidId(chunk['transferId']) || typeof chunk['index'] !== 'number' || typeof chunk['data'] !== 'string') {
      this.#diagnostic('warn', 'Dropped an invalid transfer.chunk.');
      return;
    }

    const update = await this.#assembler.add(chunk as unknown as TransferChunk);
    if (this.#state === 'disposed') return;
    if (update.status === 'ignored') {
      this.#diagnostic('warn', `Dropped a chunk of unknown or closed transfer '${update.transferId}'.`);
    } else if (update.status === 'pending') {
      this.#armTransferTimer(update.transferId);
    } else {
      this.#finishTransfer(update);
    }
  }

  #armTransferTimer(transferId: string): void {
    const previous = this.#transferTimers.get(transferId);
    if (previous !== undefined) clearTimeout(previous);
    this.#transferTimers.set(
      transferId,
      setTimeout(() => {
        const update = this.#assembler.expire(transferId);
        if (update !== undefined) this.#finishTransfer(update);
      }, this.#transferIdleTimeoutMs),
    );
  }

  #finishTransfer(update: TransferUpdate): void {
    const timer = this.#transferTimers.get(update.transferId);
    if (timer !== undefined) clearTimeout(timer);
    this.#transferTimers.delete(update.transferId);
    const held = this.#held.find((h) => h.waiting && h.envelope.transfer?.transferId === update.transferId);
    if (held === undefined) return;
    held.waiting = false;
    if (update.status === 'completed') {
      try {
        held.payload = JSON.parse(update.payloadJson) as unknown;
      } catch {
        held.error = { code: 'bad_request', message: 'Reassembled payload is not JSON.' };
      }
    } else if (update.status === 'failed') {
      held.error = update.error;
    }

    this.#drain();
  }

  #drain(): void {
    while (this.#held.length > 0 && this.#held[0]?.waiting === false) {
      const held = this.#held.shift();
      if (held === undefined) break;
      const { envelope } = held;
      if (envelope.kind === 'response') this.#dispatchResponse(held);
      else if (envelope.kind === 'request') this.#dispatchRequest(held);
      else this.#dispatchEvent(held);
    }
  }

  #dispatchResponse(held: Held): void {
    const { envelope } = held;
    const id = envelope.correlationId ?? '';
    const pending = this.#pending.get(id);
    if (pending === undefined) {
      this.#diagnostic('warn', `Dropped a late or unknown response to '${id}'.`);
      return;
    }

    this.#pending.delete(id);
    pending.cleanup();
    const error =
      held.error ??
      envelope.error ??
      (envelope.type === pending.type ? undefined : { code: 'bad_request' as const, message: `Response type '${envelope.type}' does not match request '${pending.type}'.` }) ??
      (isObject(held.payload) ? undefined : { code: 'bad_request' as const, message: `'${envelope.type}' result must be a JSON object.` });

    if (pending.type === 'bridge.hello') {
      // Set before resolving so messages queued right behind the hello response see the result.
      if (error === undefined) this.#state = 'ready';
      else if (error.code === 'version_mismatch') this.#state = 'incompatible';
    }

    if (error === undefined) pending.resolve(held.payload);
    else pending.reject(new BridgeRequestError(error));
  }

  #dispatchRequest(held: Held): void {
    const { envelope } = held;
    const replyTo = { id: envelope.id, type: envelope.type };
    if (held.error !== undefined) {
      this.#reply(replyTo, { error: held.error });
      return;
    }

    if (this.#state !== 'ready') {
      this.#reply(replyTo, { error: { code: 'bad_request', message: 'Request received before the handshake completed.' } });
      return;
    }

    const handler = this.#requestHandlers.get(envelope.type);
    if (!isMessageType(envelope.type) || MESSAGES[envelope.type].kind !== 'request' || !pageReceives(envelope.type) || handler === undefined) {
      this.#reply(replyTo, { error: { code: 'unknown_type', message: `The page does not handle '${envelope.type}'.` } });
      return;
    }

    if (!isObject(held.payload)) {
      this.#reply(replyTo, { error: { code: 'bad_request', message: `'${envelope.type}' payload must be a JSON object.` } });
      return;
    }

    const onError = (e: unknown): void => {
      const error = toRequestError(e);
      if (!(e instanceof BridgeRequestError)) this.#diagnostic('error', `Handler for '${envelope.type}' failed: ${error.message}`);
      this.#reply(replyTo, { error: error.toBridgeError() });
    };
    // Start the handler now, so handlers start in arrival order like events (and like the host).
    let result: unknown;
    try {
      result = handler(held.payload as never);
    } catch (e) {
      onError(e);
      return;
    }

    Promise.resolve(result).then((value: unknown) => {
      this.#reply(replyTo, { payload: value });
    }, onError);
  }

  #dispatchEvent(held: Held): void {
    const { envelope } = held;
    if (held.error !== undefined) {
      this.#diagnostic('warn', `Chunked event '${envelope.type}' failed: ${held.error.message}`);
      return;
    }

    if (this.#state !== 'ready') {
      this.#diagnostic('warn', `Dropped event '${envelope.type}' received before the handshake.`);
      return;
    }

    if (!isMessageType(envelope.type) || MESSAGES[envelope.type].kind !== 'event' || !pageReceives(envelope.type)) {
      this.#diagnostic('warn', `Dropped unknown event '${envelope.type}'.`);
      return;
    }

    const handler = this.#eventHandlers.get(envelope.type);
    if (handler === undefined) {
      this.#diagnostic('info', `No handler for event '${envelope.type}'; dropped.`);
      return;
    }

    if (!isObject(held.payload)) {
      this.#diagnostic('warn', `Dropped '${envelope.type}': payload must be a JSON object.`);
      return;
    }

    try {
      handler(held.payload as never);
    } catch (e) {
      this.#diagnostic('error', `Handler for '${envelope.type}' failed: ${toRequestError(e).message}`);
    }
  }
}

function toRequestError(e: unknown): BridgeRequestError {
  if (e instanceof BridgeRequestError) return e;
  const message = e instanceof Error ? `${e.name}: ${e.message}` : String(e);
  return new BridgeRequestError({ code: 'internal', message });
}
