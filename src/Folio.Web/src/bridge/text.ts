/**
 * Text helpers shared by the bridge client and the editor. They must agree bit for bit with the
 * host: `TextDocument.ComputeLfNormalizedSha256()` and `TransferSplitter.Sha256Hex` in Folio.Core
 * (golden cases in tests/bridge-contract/text/lf-sha256.json).
 */

const REPLACEMENT = '�';

function isHigh(code: number): boolean {
  return code >= 0xd800 && code <= 0xdbff;
}

function isLow(code: number): boolean {
  return code >= 0xdc00 && code <= 0xdfff;
}

/**
 * Replaces every lone surrogate with U+FFFD, like `String.prototype.toWellFormed` (ES2024, not in
 * this project's ES2023 lib). The page applies it to every outgoing string (ADR 0046) because the
 * host's JSON reader rejects a lone surrogate escape.
 */
export function toWellFormed(text: string): string {
  let out: string[] | undefined;
  let start = 0;
  for (let i = 0; i < text.length; i++) {
    const code = text.charCodeAt(i);
    if (isHigh(code) && i + 1 < text.length && isLow(text.charCodeAt(i + 1))) {
      i++;
      continue;
    }

    if (isHigh(code) || isLow(code)) {
      out ??= [];
      out.push(text.slice(start, i), REPLACEMENT);
      start = i + 1;
    }
  }

  if (out === undefined) return text;
  out.push(text.slice(start));
  return out.join('');
}

/** Number of UTF-8 bytes `text` encodes to (lone surrogates count as U+FFFD, 3 bytes). */
export function utf8Length(text: string): number {
  let bytes = 0;
  for (let i = 0; i < text.length; i++) {
    const code = text.charCodeAt(i);
    if (code < 0x80) bytes += 1;
    else if (code < 0x800) bytes += 2;
    else if (isHigh(code) && i + 1 < text.length && isLow(text.charCodeAt(i + 1))) {
      bytes += 4;
      i++;
    } else bytes += 3;
  }

  return bytes;
}

/** SHA-256 of the UTF-8 encoding of `text` (lone surrogates as U+FFFD), lowercase hex. */
export async function sha256Hex(text: string): Promise<string> {
  // TextEncoder encodes lone surrogates as U+FFFD, matching .NET's Encoding.UTF8.
  const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(text));
  return Array.from(new Uint8Array(digest), (b) => b.toString(16).padStart(2, '0')).join('');
}

/** Replaces every line terminator (CRLF, lone CR, LF) with LF. */
export function normalizeToLf(text: string): string {
  return text.replace(/\r\n?/g, '\n');
}

export interface LfHash {
  /** SHA-256 of the UTF-8 of the LF-normalized text, lowercase hex. */
  lfSha256: string;
  /** Length of the LF-normalized text in UTF-16 code units. */
  length: number;
}

/**
 * The pre-save hash of `doc.flush` (ADR 0015): the same value as the host's
 * `TextDocument.ComputeLfNormalizedSha256()` for the same text.
 */
export async function lfSha256(text: string): Promise<LfHash> {
  const lf = normalizeToLf(text);
  return { lfSha256: await sha256Hex(lf), length: lf.length };
}
