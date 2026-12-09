/**
 * Transports carry envelopes between the page and the host. `WebView2Transport` uses
 * `window.chrome.webview`: `postMessage(object)` arrives at the host's `WebMessageReceived` (read
 * with `args.WebMessageAsJson`), and the host's `PostWebMessageAsJson` arrives as a `message`
 * event whose `data` is the parsed object. `TestTransport` stands in for it in Vitest.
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
