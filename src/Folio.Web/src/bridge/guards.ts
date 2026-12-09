/**
 * The bridge activates only in the top-level window of the app origin inside WebView2
 * (ARCHITECTURE 6.4). Frames, the document and user-content origins, and ordinary browsers never
 * get a transport. The host checks the origin of every message again (`OriginValidator`); this
 * check keeps other content from ever trying.
 */
import { findWebView, WebView2Transport, type BridgeTransport } from './transport';

export const APP_ORIGIN = 'https://app.folio.invalid';

/** The window facts the guard reads; a real `Window` satisfies it. */
export interface GuardWindow {
  readonly location: { readonly origin: string };
  readonly top: unknown;
}

/** True if `win` is the top-level window of exactly the app origin. */
export function isAppTopWindow(win: GuardWindow): boolean {
  let top: unknown;
  try {
    top = win.top;
  } catch {
    return false; // Reading top can throw in sandboxed frames.
  }

  // location.origin is serialized by the browser: lower-case host, no default port. A trailing
  // dot or another port therefore never equals APP_ORIGIN.
  return top === win && win.location.origin === APP_ORIGIN;
}

/** Returns the WebView2 transport, or undefined if the bridge must stay inactive here. */
export function createBridgeTransport(win: GuardWindow & object): BridgeTransport | undefined {
  if (!isAppTopWindow(win)) return undefined;
  const webview = findWebView(win);
  return webview === undefined ? undefined : new WebView2Transport(webview);
}
