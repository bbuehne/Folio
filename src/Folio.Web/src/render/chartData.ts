/**
 * Where a chart's (or map's) data may come from (folio-7aq.20, ADR 0310; SPEC 4.1 "data may be inline or a
 * relative file path next to the document"). DOM-free and bridge-free: the caller supplies the request function.
 *
 * {@link decideDataUrl} is the page's rule for a URL a Vega `data.url` (or, later, a map fence) names:
 * - a relative path resolves against the document's folder exactly as an image does (`urlPolicy.ts`): a path that
 *   climbs out (`../`, encoded or not), a root-absolute path, an encoded separator or NUL, and every relative path of
 *   an untitled document (no folder) are refused; the extension must be a data one; query and fragment are dropped;
 * - an http or https URL is remote: refused unless the document's remote content is allowed (ADR 0234);
 * - anything else (`javascript:`, `data:`, `file:`, `blob:` ...) is refused.
 *
 * The host decides again on its own (`BridgeSession.ReadDataAsync`, `DocumentDataFiles`, `RemoteDataFetcher`): this is
 * the first of the gates, not the only one. Nothing here touches the network; the page CSP is unchanged.
 *
 * {@link createDataReader} makes the reader one render uses. It adds one rule the host cannot know: once a render read
 * a local file, it may not also load remote data, so a spec cannot compute a remote URL from a local file's content
 * (Vega allows `"url": {"signal": ...}`) and send that content away.
 */
import type { ContentPolicy } from '../bridge/protocol';
import { resourceBaseOf, urlScheme } from './urlPolicy';

/** Data file extensions the host reads (`DocumentDataFiles.Extensions`). */
export const DATA_EXTENSIONS: readonly string[] = ['.csv', '.tsv', '.json', '.geojson', '.topojson'];

export type DataUrlDecision =
  /** A file of the document's folder: `path` is the percent-encoded path relative to it. */
  | { readonly kind: 'document'; readonly path: string }
  /** A remote http(s) URL the host may fetch. */
  | { readonly kind: 'remote'; readonly url: string }
  | { readonly kind: 'refused'; readonly reason: string };

// See urlPolicy.ts: tab, newline and C0 controls are ignored by the URL parser.
// eslint-disable-next-line no-control-regex
const STRIPPED = /[\u0000- ]/g;
const GUARD_HOST = 'folio-document.invalid';
const GUARD_ROOT = '/__folio_root__/';
const GUARD_BASE = `https://${GUARD_HOST}${GUARD_ROOT}`;
const MAX_URL_CHARS = 4096;

const REMOTE_BLOCKED = 'remote content is blocked for this document';

function isFolioHost(hostname: string): boolean {
  const host = hostname.toLowerCase().replace(/\.$/, '');
  return host === 'folio.invalid' || host.endsWith('.folio.invalid') || host.endsWith('.folio-user.invalid');
}

/** What the page does with a data URL under `policy`. */
export function decideDataUrl(raw: string, policy: ContentPolicy): DataUrlDecision {
  const url = raw.replace(STRIPPED, '');
  if (url.length === 0 || raw.length > MAX_URL_CHARS) return { kind: 'refused', reason: 'not a valid data URL' };
  const scheme = urlScheme(raw);
  const schemeRelative = /^[/\\]{2}/.test(url);
  if (scheme !== null || schemeRelative) {
    if (scheme !== null && scheme !== 'http' && scheme !== 'https') {
      return { kind: 'refused', reason: `${scheme}: URLs are not loaded; use a file next to the document` };
    }

    let parsed: URL;
    try {
      parsed = new URL(schemeRelative ? `https:${url.replace(/\\/g, '/')}` : raw);
    } catch {
      return { kind: 'refused', reason: 'not a valid URL' };
    }

    if (parsed.hostname.length === 0 || parsed.username !== '' || parsed.password !== '' || isFolioHost(parsed.hostname)) {
      return { kind: 'refused', reason: 'not a plain http or https URL' };
    }

    if (!policy.remoteAllowed) return { kind: 'refused', reason: REMOTE_BLOCKED };
    return { kind: 'remote', url: parsed.href };
  }

  if (resourceBaseOf(policy) === undefined) {
    return { kind: 'refused', reason: 'save the document first; data files are read from its folder' };
  }

  let parsed: URL;
  try {
    parsed = new URL(raw, GUARD_BASE);
  } catch {
    return { kind: 'refused', reason: 'not a valid path' };
  }

  if (parsed.protocol !== 'https:' || parsed.host !== GUARD_HOST) return { kind: 'refused', reason: 'not a valid path' };
  if (!parsed.pathname.startsWith(GUARD_ROOT) || /%(?:2f|5c|00)/i.test(parsed.pathname)) {
    return { kind: 'refused', reason: "the file is outside the document's folder" };
  }

  const path = parsed.pathname.slice(GUARD_ROOT.length);
  const last = path.split('/').at(-1) ?? '';
  const dot = last.lastIndexOf('.');
  const extension = dot < 0 ? '' : last.slice(dot).toLowerCase();
  if (path.length === 0 || !DATA_EXTENSIONS.includes(extension)) {
    return { kind: 'refused', reason: 'only .csv, .tsv, .json, .geojson and .topojson files can be loaded' };
  }

  return { kind: 'document', path };
}

/** What a drawn block read besides its source (ADR 0310 addendum). Live: it grows while the block is being drawn. */
export interface DataUse {
  /** The policy its data URLs were judged by. */
  readonly policy: ContentPolicy;
  /** The files of the document's folder it asked the host for, as `content.readData` names them; read or not. */
  readonly files: ReadonlySet<string>;
  /** True once a URL was refused only because remote content is blocked: the user may allow it (ADR 0234). */
  readonly remoteBlocked: boolean;
}

export function samePolicy(a: ContentPolicy, b: ContentPolicy): boolean {
  return a.remoteAllowed === b.remoteAllowed && a.resourceBase === b.resourceBase;
}

/** Reads the data of one chart render. */
export interface DataReader extends DataUse {
  read(url: string): Promise<string>;
  /** True once anything was read (or attempted): the result depends on files, so it is not cached. */
  readonly used: boolean;
}

/** Sends `content.readData` (the host's answer is the text; a refusal rejects with the host's reason). */
export type DataRequest = (url: string) => Promise<string>;

function shown(url: string): string {
  return url.length > 200 ? `${url.slice(0, 200)}...` : url;
}

/** The error a chart shows for a data URL it could not load. */
export function dataError(url: string, reason: string): Error {
  return new Error(`Folio cannot load data from ${shown(url)}: ${reason}.`);
}

/**
 * A reader for one render under `policy`, asking the host through `request` (undefined outside WebView2: every read
 * is refused).
 */
export function createDataReader(policy: ContentPolicy, request: DataRequest | undefined): DataReader {
  let used = false;
  let readLocal = false;
  let remoteBlocked = false;
  const files = new Set<string>();
  return {
    policy,
    files,
    get used() {
      return used;
    },
    get remoteBlocked() {
      return remoteBlocked;
    },
    async read(url: string): Promise<string> {
      used = true;
      const decision = decideDataUrl(url, policy);
      if (decision.kind === 'refused') {
        remoteBlocked ||= decision.reason === REMOTE_BLOCKED && !readLocal; // after a local file, allowing it would not help
        throw dataError(url, decision.reason);
      }

      if (decision.kind === 'remote' && readLocal) {
        throw dataError(url, 'a chart that reads a file next to the document cannot also load remote data');
      }

      if (request === undefined) throw dataError(url, 'there is no host to read it');
      if (decision.kind === 'document') {
        readLocal = true;
        files.add(decision.path);
      }

      try {
        return await request(decision.kind === 'document' ? decision.path : decision.url);
      } catch (e) {
        throw dataError(url, (e instanceof Error ? e.message : String(e)).replace(/\.$/, ''));
      }
    },
  };
}
