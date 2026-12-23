/**
 * What a line of a log looks like on screen (folio-d64.8, ADR 0874). Terminal colour codes and the other escape sequences of a
 * terminal are left out; every other control character is shown as its Unicode picture (U+2400 and on), so nothing in the text acts
 * and nothing is hidden silently. DOM-free. Every pattern here is fixed: none is made from the file or from what the user types.
 */

/**
 * CSI (`ESC [ ... m` and the like, also with the one-character C1 introducer), string sequences with their terminator (OSC, DCS, SOS,
 * PM, APC: window titles, hyperlinks), character set choices and the two-character sequences. A string sequence without its end is not matched
 * as one: only its introducer goes, or it would hide the rest of the line.
 */
// eslint-disable-next-line no-control-regex -- matching control characters is the point
const ESCAPES = /(?:\u001b\[|\u009b)[0-?]*[ -/]*[@-~]|\u001b[\]PX^_][^\u0007\u001b]*(?:\u0007|\u001b\\)|\u001b[()*+][0-9A-Za-z]|\u001b[0-~]/g;

/** Control characters other than the tab. */
// eslint-disable-next-line no-control-regex -- as above
const CONTROLS = /[\u0000-\u0008\u000a-\u001f\u007f-\u009f]/g;

// eslint-disable-next-line no-control-regex -- as above
const ANY_CONTROL = /[\u0000-\u0008\u000a-\u001f\u007f-\u009f]/;

function picture(c: string): string {
  const code = c.charCodeAt(0);
  if (code < 0x20) return String.fromCharCode(0x2400 + code);
  return code === 0x7f ? '\u2421' : '\ufffd';
}

/** `text` with its control characters as pictures and nothing left out: for JSON, where an escape sequence must not swallow a quote. */
export function showControls(text: string): string {
  return ANY_CONTROL.test(text) ? text.replace(CONTROLS, picture) : text;
}

/** `line` as it is shown, searched and copied. The same string when it has no control character (nearly every line). */
export function displayText(line: string): string {
  if (!ANY_CONTROL.test(line)) return line;
  return line.replace(ESCAPES, '').replace(CONTROLS, picture);
}

/** The first `limit` characters of `text`, never half of a surrogate pair. */
export function cut(text: string, limit: number): string {
  if (text.length <= limit) return text;
  const last = text.charCodeAt(limit - 1);
  return text.slice(0, last >= 0xd800 && last <= 0xdbff ? limit - 1 : limit);
}
