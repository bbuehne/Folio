/**
 * Playwright harness for the editor page (folio-7aq.3).
 *
 * - Serves `dist/` as https://app.folio.invalid (the production virtual host, ADR 0017) through
 *   `context.route`, so the page's real origin guard, CSP and relative asset URLs are exercised.
 *   Every other request is aborted and recorded, like the WebView2 lockdown (ADR 0090).
 * - Installs a fake `window.chrome.webview` before any page script runs, with a fake host behind
 *   it that answers `bridge.hello`, chunks large host messages (ADR 0045) and reassembles chunked
 *   page messages. Tests drive it through `window.__folioHost`.
 */
import { readFile } from 'node:fs/promises';
import { extname, resolve, sep } from 'node:path';
import type { BrowserContext, Page } from '@playwright/test';
import type { HelloResult } from '../../src/bridge/protocol';

export const APP_ORIGIN = 'https://app.folio.invalid';
const DIST = resolve(import.meta.dirname, '../../dist');

const CONTENT_TYPES: Record<string, string> = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.ttf': 'font/ttf',
  '.woff2': 'font/woff2',
  '.json': 'application/json',
  '.svg': 'image/svg+xml',
};

export interface HostMessage {
  v: number;
  id: string;
  kind: 'request' | 'response' | 'event';
  type: string;
  correlationId?: string;
  payload?: unknown;
  error?: { code: string; message: string; details?: Record<string, unknown> };
}

export interface FakeHostApi {
  /** Every message the page sent (chunked ones reassembled), in arrival order. */
  readonly received: HostMessage[];
  /** Sends a host request and resolves with the page's response envelope. */
  request(type: string, payload: unknown): Promise<HostMessage>;
  /** Sends a host event. */
  emit(type: string, payload: unknown): Promise<void>;
  /** Payloads of the page events of `type` received so far. */
  events(type: string): unknown[];
  /** Forgets received messages. */
  clear(): void;
  /** Answers every later page request of `type` with `payload`, or with an error reply. */
  respond(type: string, reply: { payload: unknown } | { error: { code: string; message: string } }): void;
  /** Writes (or with null deletes) one of `EditorPageOptions.dataFiles`; tells the page nothing. */
  writeData(url: string, text: string | null): void;
}

declare global {
  interface Window {
    __folioHost: FakeHostApi;
  }
}

/**
 * A scripted answer to a page request (`link.open`, `content.requestRemote`): host events sent first
 * (like the real host's `content.policy` before the answer), then the result.
 */
export interface PageRequestAnswer {
  before?: { type: string; payload: unknown }[];
  result: unknown;
}

export const DEFAULT_HELLO: HelloResult = {
  protocolVersion: 1,
  buildId: 'dev',
  theme: { mode: 'light', accent: '#0078d4', reducedMotion: true },
  settings: { wordWrap: false, minimap: false, lineNumbers: true, fontFamily: 'Consolas, monospace', fontSize: 14, tabSize: 4, insertSpaces: true },
  forwardedShortcuts: [
    { chord: 'Ctrl+KeyS', commandId: 'file.save' },
    { chord: 'Ctrl+Shift+KeyP', commandId: 'app.commandPalette' },
  ],
  locale: 'en-US',
};

/**
 * Runs inside the page before its scripts (serialized by `addInitScript`): must not close over
 * anything from this module.
 */
function installFakeHost(config: {
  hello: HelloResult;
  helloError: { code: string; message: string; details?: Record<string, unknown> } | null;
  answers: Record<string, PageRequestAnswer>;
  dataFiles: Record<string, string> | null;
}): void {
  const { hello, helloError, answers, dataFiles } = config;
  const MAX_BYTES = 1048576;
  const CHUNK_CHARS = 131072;
  type Msg = HostMessage & { transfer?: { transferId: string; chunkCount: number; totalLength: number; sha256: string } };
  const listeners = new Set<(e: { data: unknown }) => void>();
  const received: Msg[] = [];
  const pending = new Map<string, (m: Msg) => void>();
  const transfers = new Map<string, { carrier: Msg; parts: (string | undefined)[]; got: number }>();
  /** Page messages in arrival order; a chunked one holds later ones back until it completes. */
  const queue: { msg: Msg; ready: boolean }[] = [];
  const responders = new Map<string, { payload: unknown } | { error: { code: string; message: string } }>();
  let nextId = 1;
  let nextTransfer = 1;

  const encoder = new TextEncoder();
  const sha256 = async (text: string): Promise<string> => {
    const digest = await crypto.subtle.digest('SHA-256', encoder.encode(text));
    return Array.from(new Uint8Array(digest), (b) => b.toString(16).padStart(2, '0')).join('');
  };

  const post = (msg: unknown): void => {
    const data: unknown = JSON.parse(JSON.stringify(msg));
    setTimeout(() => {
      for (const l of [...listeners]) l({ data });
    }, 0);
  };

  const send = async (envelope: Msg): Promise<void> => {
    const json = JSON.stringify(envelope);
    if (encoder.encode(json).length <= MAX_BYTES) {
      post(envelope);
      return;
    }

    const payloadJson = JSON.stringify(envelope.payload);
    const chunks: string[] = [];
    for (let start = 0; start < payloadJson.length; ) {
      let end = Math.min(start + CHUNK_CHARS, payloadJson.length);
      const hi = payloadJson.charCodeAt(end - 1);
      const lo = payloadJson.charCodeAt(end);
      if (end < payloadJson.length && hi >= 0xd800 && hi <= 0xdbff && lo >= 0xdc00 && lo <= 0xdfff) end--;
      chunks.push(payloadJson.slice(start, end));
      start = end;
    }

    const transferId = `ht-${String(nextTransfer++)}`;
    const carrier: Msg = { ...envelope, transfer: { transferId, totalLength: payloadJson.length, chunkCount: chunks.length, sha256: await sha256(payloadJson) } };
    delete carrier.payload;
    post(carrier);
    chunks.forEach((data, index) => {
      post({ v: 1, id: `h-${String(nextId++)}`, kind: 'event', type: 'transfer.chunk', payload: { transferId, index, data } });
    });
  };

  const drain = (): void => {
    while (queue.length > 0 && queue[0]?.ready === true) {
      const head = queue.shift();
      if (head === undefined) break;
      const msg = head.msg;
      received.push(msg);
      if (msg.kind === 'request' && msg.type === 'bridge.hello') {
        void send({ v: 1, id: `h-${String(nextId++)}`, kind: 'response', type: 'bridge.hello', correlationId: msg.id, ...(helloError === null ? { payload: hello } : { error: helloError }) });
      } else if (msg.kind === 'request' && responders.has(msg.type)) {
        const reply = responders.get(msg.type) as { payload: unknown } | { error: { code: string; message: string } };
        void send({ v: 1, id: `h-${String(nextId++)}`, kind: 'response', type: msg.type, correlationId: msg.id, ...reply });
      } else if (msg.kind === 'request' && msg.type === 'content.readData' && dataFiles !== null) {
        const url = (msg.payload as { url?: string } | undefined)?.url ?? '';
        const reply = Object.hasOwn(dataFiles, url)
          ? { payload: { text: dataFiles[url] } }
          : { error: { code: 'not_found', message: `no data file ${url}` } };
        void send({ v: 1, id: `h-${String(nextId++)}`, kind: 'response', type: msg.type, correlationId: msg.id, ...reply });
      } else if (msg.kind === 'request' && Object.hasOwn(answers, msg.type)) {
        const answer = answers[msg.type];
        void (async () => {
          for (const e of answer?.before ?? []) await send({ v: 1, id: `h-${String(nextId++)}`, kind: 'event', type: e.type, payload: e.payload });
          await send({ v: 1, id: `h-${String(nextId++)}`, kind: 'response', type: msg.type, correlationId: msg.id, payload: answer?.result });
        })();
      } else if (msg.kind === 'response' && msg.correlationId !== undefined) {
        pending.get(msg.correlationId)?.(msg);
        pending.delete(msg.correlationId);
      }
    }
  };

  const onPageMessage = (raw: unknown): void => {
    const msg = JSON.parse(JSON.stringify(raw)) as Msg;
    if (msg.type === 'transfer.chunk' && msg.kind === 'event') {
      const chunk = msg.payload as { transferId: string; index: number; data: string };
      const t = transfers.get(chunk.transferId);
      if (t === undefined) return;
      if (t.parts[chunk.index] === undefined) t.got++;
      t.parts[chunk.index] = chunk.data;
      if (t.got === t.parts.length) {
        transfers.delete(chunk.transferId);
        const entry = queue.find((q) => q.msg === t.carrier);
        if (entry !== undefined) {
          const rest: Msg = { ...t.carrier };
          delete rest.transfer;
          entry.msg = { ...rest, payload: JSON.parse(t.parts.join('')) as unknown };
          entry.ready = true;
        }

        drain();
      }

      return;
    }

    if (msg.transfer !== undefined) {
      transfers.set(msg.transfer.transferId, { carrier: msg, parts: new Array<string | undefined>(msg.transfer.chunkCount).fill(undefined), got: 0 });
      queue.push({ msg, ready: false });
      return;
    }

    queue.push({ msg, ready: true });
    drain();
  };

  const webview = {
    postMessage(message: unknown): void {
      onPageMessage(message);
    },
    addEventListener(_type: 'message', listener: (e: { data: unknown }) => void): void {
      listeners.add(listener);
    },
    removeEventListener(_type: 'message', listener: (e: { data: unknown }) => void): void {
      listeners.delete(listener);
    },
  };
  const chrome = (Reflect.get(window, 'chrome') as object | undefined) ?? {};
  Reflect.set(chrome, 'webview', webview);
  Reflect.set(window, 'chrome', chrome);

  const api: FakeHostApi = {
    received,
    request(type, payload) {
      const id = `h-${String(nextId++)}`;
      return new Promise((resolvePromise) => {
        pending.set(id, resolvePromise);
        void send({ v: 1, id, kind: 'request', type, payload });
      });
    },
    emit(type, payload) {
      return send({ v: 1, id: `h-${String(nextId++)}`, kind: 'event', type, payload });
    },
    events(type) {
      return received.filter((m) => m.kind === 'event' && m.type === type).map((m) => m.payload);
    },
    clear() {
      received.length = 0;
    },
    respond(type, reply) {
      responders.set(type, reply);
    },
    writeData(url, text) {
      if (dataFiles === null) throw new Error('The page was opened without dataFiles.');
      if (text === null) Reflect.deleteProperty(dataFiles, url);
      else dataFiles[url] = text;
    },
  };
  window.__folioHost = api;
}

/** A response for a non-app URL, served by a test (a document folder host, ADR 0233). */
export interface ServedResource {
  body: Buffer;
  contentType: string;
}

export interface EditorPageOptions {
  hello?: HelloResult;
  /** Answers `bridge.hello` with this error instead of `hello` (an incompatible host, folio-chl). */
  helloError?: { code: string; message: string; details?: Record<string, unknown> };
  /** Page requests the fake host answers, by message type. */
  answers?: Record<string, PageRequestAnswer>;
  /**
   * Data files `content.readData` answers, by the URL the page asks for (folio-7aq.20); a URL not listed gets
   * `not_found`. Undefined: `content.readData` is answered only through `answers`.
   */
  dataFiles?: Record<string, string>;
  /** Serves a non-app URL instead of blocking it (undefined: blocked). */
  serve?: (url: URL) => ServedResource | undefined;
}

export interface EditorPage {
  /** Non-app URLs the page tried to load (aborted). */
  blocked: string[];
  /** Non-app URLs answered by `serve`. */
  served: string[];
  /** Console errors and page errors. */
  errors: string[];
}

/** Routes the app origin to `dist/`, blocks everything else, installs the fake host, loads the page. */
export async function openEditorPage(page: Page, options: EditorPageOptions = {}): Promise<EditorPage> {
  const result: EditorPage = { blocked: [], served: [], errors: [] };
  await routeApp(page.context(), result, options.serve);
  page.on('console', (m) => {
    if (m.type() === 'error') result.errors.push(m.text());
  });
  page.on('pageerror', (e) => result.errors.push(e.message));
  await page.addInitScript(installFakeHost, { hello: options.hello ?? DEFAULT_HELLO, helloError: options.helloError ?? null, answers: options.answers ?? {}, dataFiles: options.dataFiles ?? null });
  await page.goto(`${APP_ORIGIN}/editor.html`);
  return result;
}

async function routeApp(context: BrowserContext, record: EditorPage, serve?: (url: URL) => ServedResource | undefined): Promise<void> {
  await context.route('**/*', async (route) => {
    const url = new URL(route.request().url());
    if (url.origin !== APP_ORIGIN) {
      const resource = serve?.(url);
      if (resource !== undefined) {
        record.served.push(url.href);
        await route.fulfill({ status: 200, body: resource.body, contentType: resource.contentType });
        return;
      }

      if (url.protocol === 'http:' || url.protocol === 'https:') record.blocked.push(url.href);
      await route.abort('blockedbyclient');
      return;
    }

    const file = resolve(DIST, `.${decodeURIComponent(url.pathname)}`);
    if (!file.startsWith(DIST + sep)) {
      await route.fulfill({ status: 404 });
      return;
    }

    try {
      const body = await readFile(file);
      await route.fulfill({ status: 200, body, contentType: CONTENT_TYPES[extname(file)] ?? 'application/octet-stream' });
    } catch {
      await route.fulfill({ status: 404 });
    }
  });
}

/** Waits until the page's render state is complete for `seq`. */
export async function waitRendered(page: Page, seq: number): Promise<void> {
  await page.waitForFunction((s) => document.documentElement.dataset['folioRenderState'] === 'complete' && document.documentElement.dataset['folioRenderSeq'] === String(s), seq);
}

/** What the fake `chrome.webview` of the Explorer preview page records (folio-4x5.4, ADR 0736). */
declare global {
  interface Window {
    __folioExplorer: { posted: unknown[]; send(message: unknown): void };
  }
}

/** Runs in the page before its scripts: a `chrome.webview` that records what the page posts and delivers `send`. */
function installFakeWebView(): void {
  const listeners: ((e: { data: unknown }) => void)[] = [];
  const posted: unknown[] = [];
  const webview = {
    addEventListener: (_type: string, listener: (e: { data: unknown }) => void) => listeners.push(listener),
    postMessage: (message: unknown) => posted.push(message),
  };
  Object.defineProperty(window, 'chrome', { value: { webview }, configurable: true });
  window.__folioExplorer = {
    posted,
    send: (message) => {
      for (const listener of listeners) listener({ data: message });
    },
  };
}

/** Loads explorer-preview.html under the app origin with a fake `chrome.webview` (the preview handler's side). */
export function openExplorerPreviewPage(page: Page, serve?: (url: URL) => ServedResource | undefined): Promise<EditorPage> {
  return openBridgelessPage(page, 'explorer-preview.html', serve);
}

/**
 * Loads a page without a bridge (`explorer-preview.html`, `capture.html`) under the app origin with a fake `chrome.webview`
 * that records what the page posts (`window.__folioExplorer.posted`) and delivers `window.__folioExplorer.send`.
 */
export async function openBridgelessPage(page: Page, path: string, serve?: (url: URL) => ServedResource | undefined): Promise<EditorPage> {
  const result: EditorPage = { blocked: [], served: [], errors: [] };
  await routeApp(page.context(), result, serve);
  page.on('console', (m) => {
    if (m.type() === 'error') result.errors.push(m.text());
  });
  page.on('pageerror', (e) => result.errors.push(e.message));
  await page.addInitScript(installFakeWebView);
  await page.goto(`${APP_ORIGIN}/${path}`);
  return result;
}
