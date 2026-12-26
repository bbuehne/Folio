/**
 * The web view this bundle is built for (ADR 0884). The build fixes it (`FOLIO_WEB_HOST`, vite.config.ts); the page never finds
 * it out by looking. The comparison below is with a constant the build fills in, so the bundler drops the other web view's
 * origin and channel: a Windows bundle has no way to the WebKit channel, and the other way round.
 */
import { findWebKitHandler, findWebView, WebKitTransport, WebView2Transport, type BridgeTransport } from './transport';

export interface WebHost {
  /** The origin of Folio's own pages in this web view. */
  readonly appOrigin: string;
  /** The scheme under which the page can load the files of a document's folder (`https` is what the host and the bridge name). */
  readonly documentScheme: 'https' | 'folio-doc';
  /** The web view runs on Windows: copied text gets CRLF line breaks there, as Monaco does by itself. */
  readonly windows: boolean;
  /** The transport over this web view's channel, or undefined when the page has no such channel. */
  createTransport(win: object): BridgeTransport | undefined;
}

export const WEBVIEW2: WebHost = {
  appOrigin: 'https://app.folio.invalid',
  documentScheme: 'https',
  windows: true,
  createTransport(win) {
    const webview = findWebView(win);
    return webview === undefined ? undefined : new WebView2Transport(webview);
  },
};

/** WebKit cannot serve an `https` address from the app, so the pages come from a scheme of Folio's own (ADR 0850). */
export const WEBKIT: WebHost = {
  appOrigin: 'folio-app://app',
  documentScheme: 'folio-doc',
  windows: false,
  createTransport(win) {
    const handler = findWebKitHandler(win);
    return handler === undefined ? undefined : new WebKitTransport(handler, win);
  },
};

/** Vitest has no build constant and gets the Windows web view. */
export const WEB_HOST: WebHost = typeof __FOLIO_WEB_HOST__ !== 'undefined' && __FOLIO_WEB_HOST__ === 'webkit' ? WEBKIT : WEBVIEW2;
