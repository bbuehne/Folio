/**
 * Transports carry envelopes between the page and the host. `WebView2Transport` uses
 * `window.chrome.webview`: `postMessage(object)` arrives at the host's `WebMessageReceived` (read
 * with `args.WebMessageAsJson`), and the host's `PostWebMessageAsJson` arrives as a `message`
 * event whose `data` is the parsed object. `WebKitTransport` is its counterpart for a WKWebView (ADR 0884).
 * `TestTransport` stands in for both in Vitest.
 */

export type MessageListener = (data: unknown) => void;

export interface BridgeTransport {
  /** Posts one envelope object, already made safe for JSON by the client. */
  send(message: object): void;
  /** Subscribes to messages from the host; returns the unsubscribe function. */
  subscribe(listener: MessageListener): () => void;
}

/** The part of the WebView2 `chrome.webview` object the bridge uses. */
export interface WebViewObject {
  postMessage(message: unknown): void;
  addEventListener(type: 'message', listener: (event: { data: unknown }) => void): void;
  removeEventListener(type: 'message', listener: (event: { data: unknown }) => void): void;
}

/** Returns `window.chrome.webview` if the page runs inside WebView2. */
export function findWebView(win: object): WebViewObject | undefined {
  const chrome: unknown = Reflect.get(win, 'chrome');
  if (typeof chrome !== 'object' || chrome === null) return undefined;
  const webview: unknown = Reflect.get(chrome, 'webview');
  if (typeof webview !== 'object' || webview === null) return undefined;
  return typeof Reflect.get(webview, 'postMessage') === 'function' &&
    typeof Reflect.get(webview, 'addEventListener') === 'function'
    ? (webview as WebViewObject)
    : undefined;
}

export class WebView2Transport implements BridgeTransport {
  constructor(private readonly webview: WebViewObject) {}

  send(message: object): void {
    this.webview.postMessage(message);
  }

  subscribe(listener: MessageListener): () => void {
    const handler = (event: { data: unknown }): void => {
      listener(event.data);
    };
    this.webview.addEventListener('message', handler);
    return () => {
      this.webview.removeEventListener('message', handler);
    };
  }
}

/** The part of a WebKit script message handler (`webkit.messageHandlers.folio`) the bridge uses. */
export interface WebKitHandler {
  postMessage(message: unknown): unknown;
}

/** The name the shell registers its script message handler under. */
export const WEBKIT_HANDLER = 'folio';

/** The function the shell calls to give the page a message; it exists while the page listens. */
export const WEBKIT_RECEIVE = 'folioReceive';

/** Returns `window.webkit.messageHandlers.folio` if the page runs in a WKWebView that has it. */
export function findWebKitHandler(win: object): WebKitHandler | undefined {
  const webkit: unknown = Reflect.get(win, 'webkit');
  if (typeof webkit !== 'object' || webkit === null) return undefined;
  const handlers: unknown = Reflect.get(webkit, 'messageHandlers');
  if (typeof handlers !== 'object' || handlers === null) return undefined;
  const handler: unknown = Reflect.get(handlers, WEBKIT_HANDLER);
  if (typeof handler !== 'object' || handler === null) return undefined;
  return typeof Reflect.get(handler, 'postMessage') === 'function' ? (handler as WebKitHandler) : undefined;
}

/**
 * The bridge in a WKWebView. Both ways an envelope travels as JSON text: WebKit would turn an object into Objective-C values,
 * in which `true` and `1` are hard to tell apart. The page posts to the script message handler `folio`; the shell calls
 * `folioReceive(json)` in the page (`callAsyncJavaScript`, with the text as an argument, never pasted into the script).
 */
export class WebKitTransport implements BridgeTransport {
  readonly #listeners = new Set<MessageListener>();

  constructor(
    private readonly handler: WebKitHandler,
    private readonly win: object,
  ) {}

  send(message: object): void {
    this.handler.postMessage(JSON.stringify(message));
  }

  subscribe(listener: MessageListener): () => void {
    if (this.#listeners.size === 0) {
      Object.defineProperty(this.win, WEBKIT_RECEIVE, { value: this.#receive, configurable: true, enumerable: false, writable: false });
    }

    this.#listeners.add(listener);
    return () => {
      if (this.#listeners.delete(listener) && this.#listeners.size === 0) Reflect.deleteProperty(this.win, WEBKIT_RECEIVE);
    };
  }

  /** Text that is not JSON throws, so the shell's call fails instead of the message getting lost unseen. */
  readonly #receive = (json: string): void => {
    const data: unknown = JSON.parse(json);
    for (const listener of [...this.#listeners]) listener(data);
  };
}

/** In-memory transport for tests: records what the page sends and delivers host messages. */
export class TestTransport implements BridgeTransport {
  /** Every message the page sent, as the host would parse it. */
  readonly sent: Record<string, unknown>[] = [];
  readonly #listeners = new Set<MessageListener>();
  #waiters: { match: (m: Record<string, unknown>) => boolean; resolve: (m: Record<string, unknown>) => void }[] = [];

  send(message: object): void {
    // Round-trip through JSON like the real transport does.
    const copy = JSON.parse(JSON.stringify(message)) as Record<string, unknown>;
    this.sent.push(copy);
    this.#waiters = this.#waiters.filter((w) => {
      if (!w.match(copy)) return true;
      w.resolve(copy);
      return false;
    });
  }

  subscribe(listener: MessageListener): () => void {
    this.#listeners.add(listener);
    return () => this.#listeners.delete(listener);
  }

  /** Delivers a message from the host, as `PostWebMessageAsJson` would. */
  deliver(message: unknown): void {
    const data: unknown = typeof message === 'string' ? JSON.parse(message) : structuredClone(message);
    for (const listener of this.#listeners) listener(data);
  }

  get listenerCount(): number {
    return this.#listeners.size;
  }

  /** Resolves with the first sent message (already sent or future) that matches. */
  next(match: (m: Record<string, unknown>) => boolean): Promise<Record<string, unknown>> {
    const found = this.sent.find(match);
    if (found !== undefined) return Promise.resolve(found);
    return new Promise((resolve) => this.#waiters.push({ match, resolve }));
  }
}
