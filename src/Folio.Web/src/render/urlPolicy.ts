/**
 * URL policy of the live preview (folio-7aq.5, ADR 0232 to 0234; replaces the interim policy of ADR
 * 0216). DOM-free: used by the render worker's hast stage (`sanitize.ts`) and again by the page when it
 * builds DOM (`patch.ts`, DOMPurify hook).
 *
 * Links (`a[href]`): kept for relative URLs, in-document `#fragment`s and http, https and mailto. Any
 * other scheme (`javascript:`, `vbscript:`, `data:`, `file:` ...) moves to `data-folio-blocked-href`.
 * The page never navigates; a click asks the host (`link.open`, which validates again).
 *
 * Images (`img[src]`), {@link decideImage}:
 * - `data:image/...` loads (the bytes are inline; an image context cannot run script, even SVG);
 * - a relative URL resolves against the document folder, served read-only by the host at
 *   `ContentPolicy.resourceBase` (`https://doc-<hash>.folio.invalid/`, ADR 0233). A path that climbs
 *   out of the folder (`../`, encoded or not) or is root-absolute (`/x.png`) is blocked, and so is
 *   every relative image of an untitled document (no folder);
 * - an http or https URL is remote: blocked unless the policy allows remote content (ADR 0234), and
 *   then always requested as https (the page is https; browsers upgrade such mixed content anyway);
 * - anything else is blocked.
 */
import { toPageAddress } from '../bridge/documentAddress';
import type { ContentPolicy } from '../bridge/protocol';
import { WEB_HOST, type WebHost } from '../bridge/webHost';

const SCHEME = /^([a-z][a-z0-9+.-]*):/i;
// Browsers drop ASCII tab and newline anywhere in a URL and trim C0 controls and spaces at the ends,
// so `java\nscript:` is `javascript:`. Check the scheme on the string the browser would see.
// eslint-disable-next-line no-control-regex
const STRIPPED = /[\u0000- ]/g;

const LINK_SCHEMES = new Set(['http', 'https', 'mailto']);

/** The only shape of `ContentPolicy.resourceBase` the page accepts (ADR 0233). */
export const RESOURCE_BASE = /^https:\/\/doc-[0-9a-f]{16}\.folio\.invalid\/$/;

/** A policy with nothing allowed: no folder, no remote content. */
export const NO_CONTENT: ContentPolicy = { remoteAllowed: false };

/** The URL as the browser's URL parser sees its scheme part. */
function stripped(url: string): string {
  return url.replace(STRIPPED, '');
}

/** The URL's scheme in lower case, or null for a relative URL or fragment. */
export function urlScheme(url: string): string | null {
  const match = SCHEME.exec(stripped(url));
  return match?.[1]?.toLowerCase() ?? null;
}

/** True for link targets the preview may keep in `href`. */
export function isSafeHref(href: string): boolean {
  const scheme = urlScheme(href);
  return scheme === null || LINK_SCHEMES.has(scheme);
}

/** True for image sources that fetch nothing (`data:image/...`). */
export function isInlineImage(src: string): boolean {
  return /^data:image\//i.test(stripped(src));
}

/** The policy's resource base when it has the one accepted shape, as the page loads it (`toPageAddress`), else undefined. */
export function resourceBaseOf(policy: ContentPolicy, host: WebHost = WEB_HOST): string | undefined {
  const base = policy.resourceBase;
  return base !== undefined && RESOURCE_BASE.test(base) ? toPageAddress(base, host) : undefined;
}

/** Why an image does not load. */
export type BlockedReason = 'remote' | 'unsaved' | 'outside' | 'scheme' | 'invalid';

export type ImageDecision =
  | { readonly kind: 'load'; readonly src: string; readonly remote: boolean }
  | { readonly kind: 'blocked'; readonly reason: BlockedReason };

const GUARD_HOST = 'folio-document.invalid';
const GUARD_ROOT = '/__folio_root__/';
const GUARD_BASE = `https://${GUARD_HOST}${GUARD_ROOT}`;

/** True for `//host`, `\\host`, `/\host`, `\/host`: scheme-relative, so remote. */
function isSchemeRelative(url: string): boolean {
  return /^[/\\]{2}/.test(stripped(url));
}

/** What an image `src` becomes under `policy`. */
export function decideImage(src: string, policy: ContentPolicy, host: WebHost = WEB_HOST): ImageDecision {
  if (stripped(src).length === 0) return { kind: 'blocked', reason: 'invalid' };
  if (isInlineImage(src)) return { kind: 'load', src, remote: false };
  const scheme = urlScheme(src);
  if (scheme !== null || isSchemeRelative(src)) {
    if (scheme !== null && scheme !== 'http' && scheme !== 'https') return { kind: 'blocked', reason: 'scheme' };
    let url: URL;
    try {
      url = new URL(isSchemeRelative(src) ? `https:${stripped(src).replace(/\\/g, '/')}` : src);
    } catch {
      return { kind: 'blocked', reason: 'invalid' };
    }

    if (url.hostname.length === 0 || url.username !== '' || url.password !== '' || isFolioHost(url.hostname)) return { kind: 'blocked', reason: 'invalid' };
    if (!policy.remoteAllowed) return { kind: 'blocked', reason: 'remote' };
    url.protocol = 'https:';
    return { kind: 'load', src: url.href, remote: true };
  }

  const base = resourceBaseOf(policy, host);
  if (base === undefined) return { kind: 'blocked', reason: 'unsaved' };
  let url: URL;
  try {
    // The URL parser resolves `..`, `%2e%2e`, backslashes and the rest exactly as the browser would;
    // a result outside the guard root climbed out of the document folder (or was root-absolute).
    url = new URL(src, GUARD_BASE);
  } catch {
    return { kind: 'blocked', reason: 'invalid' };
  }

  if (url.protocol !== 'https:' || url.host !== GUARD_HOST) return { kind: 'blocked', reason: 'invalid' };
  if (!url.pathname.startsWith(GUARD_ROOT)) return { kind: 'blocked', reason: 'outside' };
  // The parser leaves an encoded slash, backslash or NUL alone (`..%2fx` stays one segment), but a file
  // server may decode it into a separator: refuse it rather than trust the host to (ADR 0233).
  if (/%(?:2f|5c|00)/i.test(url.pathname)) return { kind: 'blocked', reason: 'outside' };
  return { kind: 'load', src: base + url.pathname.slice(GUARD_ROOT.length) + url.search, remote: false };
}

/**
 * True when the page may put `src` on an `img` under `policy`: an inline image, a URL under the
 * policy's resource base, or (remote allowed) any https URL. The worker's output is checked with this
 * again before it reaches the DOM.
 */
export function isLoadableImageSrc(src: string, policy: ContentPolicy, host: WebHost = WEB_HOST): boolean {
  if (isInlineImage(src)) return true;
  let url: URL;
  try {
    url = new URL(src);
  } catch {
    return false;
  }

  if (url.username !== '' || url.password !== '') return false;
  const base = resourceBaseOf(policy, host);
  if (base !== undefined && url.href.startsWith(base)) return true;
  if (url.protocol !== 'https:') return false;
  if (isFolioHost(url.hostname)) return false; // other documents' folders, the app
  return policy.remoteAllowed;
}

/** Folio's own virtual hosts (the app, document folders): never a remote image. */
function isFolioHost(hostname: string): boolean {
  const host = hostname.toLowerCase().replace(/\.$/, '');
  return host === 'folio.invalid' || host.endsWith('.folio.invalid') || host.endsWith('.folio-user.invalid');
}

/** The message shown for a blocked image. */
export function blockedImageTitle(reason: BlockedReason, src: string): string {
  switch (reason) {
    case 'remote':
      return `Remote image not loaded: ${src}`;
    case 'unsaved':
      return `Save the document to show relative images: ${src}`;
    case 'outside':
      return `Image outside the document folder not loaded: ${src}`;
    default:
      return `Image not loaded: ${src}`;
  }
}
