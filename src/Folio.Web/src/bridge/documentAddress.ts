/**
 * The address of a file in a document's folder (ADR 0233): on the bridge always `https://doc-<hash>.folio.invalid/...`. WebKit does
 * not let an app answer `https`, so there the page loads the same address under a scheme of Folio's own (`WebHost.documentScheme`).
 * Every other address stays as it is.
 */
import { WEB_HOST, type WebHost } from './webHost';

const DOCUMENT_HOST = String.raw`(?=:\/\/doc-[0-9a-f]{16}\.folio\.invalid\/)`;

/** What the page loads for `url` of the bridge. */
export function toPageAddress(url: string, host: WebHost = WEB_HOST): string {
  return host.documentScheme === 'https' ? url : url.replace(new RegExp(`^https${DOCUMENT_HOST}`), host.documentScheme);
}

/** What the bridge calls `url` of the page. */
export function toBridgeAddress(url: string, host: WebHost = WEB_HOST): string {
  return host.documentScheme === 'https' ? url : url.replace(new RegExp(`^${host.documentScheme}${DOCUMENT_HOST}`), 'https');
}
