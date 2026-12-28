/**
 * The channel to the host (ADR 0203), on both web engines: WebView2's plain web messages, or a script message handler of WebKit
 * (ADR 0894). The messages and their checks are the same (./protocol).
 */

/** The name of the WebKit handler, and of the function the host calls. `PdfViewWebKit` in Folio.Core has the same two. */
export const WEBKIT_HANDLER = 'folioPdf';
export const WEBKIT_RECEIVE = 'folioPdfReceive';

export interface HostChannel {
  post(message: object): void;
  /** `handler` gets every message of the host, not yet checked. */
  listen(handler: (data: unknown) => void): void;
}

interface WebView2Channel {
  postMessage(message: unknown): void;
  addEventListener(type: 'message', listener: (event: { data: unknown }) => void): void;
}

interface HostWindow {
  chrome?: { webview?: WebView2Channel };
  webkit?: { messageHandlers?: Record<string, { postMessage(message: string): unknown } | undefined> };
  [WEBKIT_RECEIVE]?: (json: string) => void;
}

/** The host's channel, or null in a page that no Folio shows. */
export function hostChannel(target: object): HostChannel | null {
  const win = target as HostWindow;
  const webview = win.chrome?.webview;
  if (webview !== undefined) {
    return {
      post: (message) => {
        webview.postMessage(message);
      },
      listen: (handler) => {
        webview.addEventListener('message', (event) => {
          handler(event.data);
        });
      },
    };
  }

  const handler = win.webkit?.messageHandlers?.[WEBKIT_HANDLER];
  if (handler === undefined) return null;
  return {
    // As text: the host checks the same JSON as WebView2 gives it.
    post: (message) => {
      handler.postMessage(JSON.stringify(message));
    },
    listen: (receive) => {
      win[WEBKIT_RECEIVE] = (json) => {
        receive(JSON.parse(json));
      };
    },
  };
}

/**
 * Whether pdf.js would take its worker for a script of another origin. The address of a WKWebView page has a scheme of Folio's own, and
 * the origin of such an address is "null". pdf.js then wraps the worker in a blob, which the page's policy forbids.
 */
export function needsOwnWorker(address: string): boolean {
  return new URL(address).origin === 'null';
}
