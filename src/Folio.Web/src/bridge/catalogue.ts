/**
 * Run-time view of the protocol in `protocol.ts`. The types here are derived from `ProtocolMap`,
 * and `MESSAGES` must list every entry with exactly the kind, direction, milestone and timeout
 * declared there, or the file does not compile.
 */
import type { Direction, ProtocolConstants, ProtocolMap } from './protocol';

export const PROTOCOL: ProtocolConstants = {
  protocolVersion: 1,
  maxMessageBytes: 1048576,
  chunkChars: 131072,
  maxTransferChars: 268435456,
  maxConcurrentTransfers: 16,
  transferIdleTimeoutMs: 10000,
  defaultTimeoutMs: 10000,
  maxIdLength: 64,
};

/** Longest accepted `type` string; mirrors `EnvelopeCodec.MaxTypeLength` on the host. */
export const MAX_TYPE_LENGTH = 128;

export type MessageType = keyof ProtocolMap;

/** Catalogue facts of one message type, without its payload and result types. */
export type MessageMeta<K extends MessageType> = Omit<ProtocolMap[K], 'payload' | 'result'>;

export const MESSAGES: { readonly [K in MessageType]: MessageMeta<K> } = {
  'bridge.hello': { kind: 'request', direction: 'pageToHost', milestone: 'M1', timeoutMs: 10000 },
  'transfer.chunk': { kind: 'event', direction: 'both', milestone: 'M1' },
  'doc.open': { kind: 'request', direction: 'hostToPage', milestone: 'M1', timeoutMs: 60000 },
  'doc.changed': { kind: 'event', direction: 'pageToHost', milestone: 'M1' },
  'doc.flush': { kind: 'request', direction: 'hostToPage', milestone: 'M1', timeoutMs: 5000 },
  'doc.applyEdits': { kind: 'request', direction: 'hostToPage', milestone: 'M1', timeoutMs: 10000 },
  'doc.getText': { kind: 'request', direction: 'hostToPage', milestone: 'M1', timeoutMs: 60000 },
  'doc.saved': { kind: 'event', direction: 'hostToPage', milestone: 'M1' },
  'doc.setOptions': { kind: 'event', direction: 'hostToPage', milestone: 'M1' },
  'view.state': { kind: 'event', direction: 'pageToHost', milestone: 'M1' },
  'view.reveal': { kind: 'event', direction: 'hostToPage', milestone: 'M1' },
  'view.ready': { kind: 'event', direction: 'pageToHost', milestone: 'M1' },
  'view.revealPreview': { kind: 'event', direction: 'pageToHost', milestone: 'M5' },
  'view.toggleOutline': { kind: 'event', direction: 'hostToPage', milestone: 'M5' },
  'view.regions': { kind: 'request', direction: 'hostToPage', milestone: 'M8', timeoutMs: 2000 },
  'view.focusRegion': { kind: 'event', direction: 'hostToPage', milestone: 'M8' },
  'view.setMode': { kind: 'event', direction: 'hostToPage', milestone: 'M2' },
  'view.setZoom': { kind: 'event', direction: 'hostToPage', milestone: 'M7' },
  'render.completed': { kind: 'event', direction: 'pageToHost', milestone: 'M2' },
  'content.policy': { kind: 'event', direction: 'hostToPage', milestone: 'M2' },
  'content.requestRemote': { kind: 'request', direction: 'pageToHost', milestone: 'M2', timeoutMs: 10000 },
  'link.open': { kind: 'request', direction: 'pageToHost', milestone: 'M2', timeoutMs: 30000 },
  'content.readData': { kind: 'request', direction: 'pageToHost', milestone: 'M2', timeoutMs: 30000 },
  'theme.changed': { kind: 'event', direction: 'hostToPage', milestone: 'M1' },
  'shortcuts.changed': { kind: 'event', direction: 'hostToPage', milestone: 'M9' },
  'theme.customCss': { kind: 'event', direction: 'hostToPage', milestone: 'M2' },
  'settings.changed': { kind: 'event', direction: 'hostToPage', milestone: 'M1' },
  'command.invoke': { kind: 'event', direction: 'pageToHost', milestone: 'M1' },
  'command.typedAhead': { kind: 'event', direction: 'pageToHost', milestone: 'M9' },
  'clipboard.pasteImage': { kind: 'request', direction: 'pageToHost', milestone: 'M2', timeoutMs: 30000 },
  'editor.action': { kind: 'event', direction: 'hostToPage', milestone: 'M2' },
  'editor.edit': { kind: 'request', direction: 'hostToPage', milestone: 'M9', timeoutMs: 10000 },
  'diff.open': { kind: 'request', direction: 'hostToPage', milestone: 'M3', timeoutMs: 60000 },
  'diff.close': { kind: 'event', direction: 'hostToPage', milestone: 'M3' },
  'diff.state': { kind: 'event', direction: 'pageToHost', milestone: 'M3' },
  'history.openDiff': { kind: 'request', direction: 'hostToPage', milestone: 'M9', timeoutMs: 60000 },
  'history.openVersion': { kind: 'request', direction: 'hostToPage', milestone: 'M9', timeoutMs: 60000 },
  'history.close': { kind: 'event', direction: 'hostToPage', milestone: 'M9' },
  'history.state': { kind: 'event', direction: 'pageToHost', milestone: 'M9' },
  'comments.passage': { kind: 'request', direction: 'hostToPage', milestone: 'M9', timeoutMs: 10000 },
  'content.dataChanged': { kind: 'event', direction: 'hostToPage', milestone: 'M9' },
  'content.dataFiles': { kind: 'event', direction: 'pageToHost', milestone: 'M9' },
  'comments.marks': { kind: 'event', direction: 'hostToPage', milestone: 'M9' },
  'issues.marks': { kind: 'event', direction: 'hostToPage', milestone: 'M9' },
  'image.show': { kind: 'event', direction: 'hostToPage', milestone: 'M9' },
  'comments.activated': { kind: 'event', direction: 'pageToHost', milestone: 'M9' },
  'changeMarks.count': { kind: 'event', direction: 'pageToHost', milestone: 'M9' },
  'view.userActive': { kind: 'event', direction: 'pageToHost', milestone: 'M9' },
  'export.html': { kind: 'request', direction: 'hostToPage', milestone: 'M6', timeoutMs: 120000 },
  'clipboard.richSelection': { kind: 'request', direction: 'hostToPage', milestone: 'M6', timeoutMs: 30000 },
  'clipboard.captureDone': { kind: 'event', direction: 'hostToPage', milestone: 'M9' },
  'render.report': { kind: 'request', direction: 'hostToPage', milestone: 'M7', timeoutMs: 10000 },
  'log.write': { kind: 'event', direction: 'pageToHost', milestone: 'M1' },
  'error.report': { kind: 'event', direction: 'pageToHost', milestone: 'M1' },
};

type KindOf<K extends MessageType> = ProtocolMap[K]['kind'];
type DirectionOf<K extends MessageType> = ProtocolMap[K]['direction'];
type Select<Kind extends string, Dir extends Direction> = {
  [K in MessageType]: KindOf<K> extends Kind
    ? DirectionOf<K> extends Dir | 'both'
      ? K
      : never
    : never;
}[MessageType];

/**
 * Requests the page sends and the host answers. `bridge.hello` is sent by `BridgeClient.connect()`;
 * the others by `BridgeClient.request()` (M2, ADR 0235).
 */
export type PageRequestType = Select<'request', 'pageToHost'>;
/** Requests the page can send with `request()` (everything except the handshake). */
export type PageCallType = Exclude<PageRequestType, 'bridge.hello'>;
/** Requests the host sends and the page answers. */
export type HostRequestType = Select<'request', 'hostToPage'>;
/** Events the page may emit; `transfer.chunk` is internal to the client. */
export type PageEventType = Exclude<Select<'event', 'pageToHost'>, 'transfer.chunk'>;
/** Events the host may send; `transfer.chunk` is internal to the client. */
export type HostEventType = Exclude<Select<'event', 'hostToPage'>, 'transfer.chunk'>;

export type PayloadOf<K extends MessageType> = ProtocolMap[K]['payload'];
export type ResultOf<K extends MessageType> = ProtocolMap[K] extends { result: infer R } ? R : never;

export function isMessageType(type: string): type is MessageType {
  return Object.hasOwn(MESSAGES, type);
}

/** True if the page may receive `type` from the host. */
export function pageReceives(type: MessageType): boolean {
  return MESSAGES[type].direction !== 'pageToHost';
}

/** Timeout of a request type, in milliseconds. */
export function timeoutOf(type: MessageType): number {
  const meta = MESSAGES[type];
  return 'timeoutMs' in meta ? meta.timeoutMs : PROTOCOL.defaultTimeoutMs;
}
