/**
 * Page end of the per-tab document session before Monaco exists (folio-7aq.2, ADR 0092).
 *
 * The host sends `doc.open` after every successful `bridge.hello` (first load, reload, renderer
 * crash recovery), so this module only keeps the latest opened document as a plain string and
 * answers `doc.getText` and `doc.flush` from it. Monaco wiring (folio-7aq.3) replaces
 * `PlainTextDocument` with the Monaco model; the handler registration order stays the same:
 * handlers first, then `connect()` (the host may send `doc.open` right behind its hello reply).
 */
import { BridgeRequestError, type BridgeClient } from '../bridge/client';
import type { DocOpenPayload, HelloResult } from '../bridge/protocol';
import { lfSha256 } from '../bridge/text';

/** The document text the page holds: the latest `doc.open`. */
export class PlainTextDocument {
  #doc: DocOpenPayload | undefined;

  get current(): Readonly<DocOpenPayload> | undefined {
    return this.#doc;
  }

  open(payload: DocOpenPayload): number {
    this.#doc = payload;
    return payload.version;
  }

  /** The open document with this id, or a `not_found` error. */
  require(docId: string): Readonly<DocOpenPayload> {
    const doc = this.#doc;
    if (doc?.docId !== docId) {
      throw new BridgeRequestError({ code: 'not_found', message: `Document '${docId}' is not open in this page.` });
    }
    return doc;
  }
}

/** Registers the document handlers on `client`. Call before `client.connect()`. */
export function registerDocumentHandlers(client: BridgeClient, doc: PlainTextDocument): void {
  client.handle('doc.open', (payload) => ({ version: doc.open(payload) }));
  client.handle('doc.getText', ({ docId }) => {
    const current = doc.require(docId);
    return { version: current.version, content: current.content };
  });
  client.handle('doc.flush', async ({ docId }) => {
    const current = doc.require(docId);
    return { version: current.version, ...(await lfSha256(current.content)) };
  });
}

/** Registers the handlers, then performs the handshake. */
export async function startPageHost(client: BridgeClient, doc: PlainTextDocument): Promise<HelloResult> {
  registerDocumentHandlers(client, doc);
  return client.connect();
}
