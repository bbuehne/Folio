/**
 * The bridge activates only in the top-level window of the app origin inside the web view the bundle is built for
 * (ARCHITECTURE 6.4, ADR 0884). Frames, the document and user-content origins, and ordinary browsers never
 * get a transport. The host checks the origin of every message again (`OriginValidator`); this
 * check keeps other content from ever trying.
 */
import type { BridgeTransport } from './transport';
import { WEB_HOST, type WebHost } from './webHost';

export const APP_ORIGIN = WEB_HOST.appOrigin;

/** The window facts the guard reads; a real `Window` satisfies it. */
export interface GuardWindow {
  readonly location: { readonly origin: string };
  readonly top: unknown;
}

/** True if `win` is the top-level window of exactly the app origin. */
export function isAppTopWindow(win: GuardWindow, host: WebHost = WEB_HOST): boolean {
  let top: unknown;
  try {
    top = win.top;
  } catch {
    return false; // Reading top can throw in sandboxed frames.
  }

  // location.origin is serialized by the browser: lower-case host, no default port. A trailing
  // dot or another port therefore never equals the app origin.
  return top === win && win.location.origin === host.appOrigin;
}

/** Returns the web view's transport, or undefined if the bridge must stay inactive here. */
export function createBridgeTransport(win: GuardWindow & object, host: WebHost = WEB_HOST): BridgeTransport | undefined {
  return isAppTopWindow(win, host) ? host.createTransport(win) : undefined;
}
