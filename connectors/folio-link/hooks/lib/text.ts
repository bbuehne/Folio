// Text rules of the session bridge protocol (ADR 0840; SessionBridgeCodec.cs refuses a whole message over one bad character),
// so everything that came from a session is fitted here before it goes out. No engine access: tested with plain Node.

/** The limits of SessionBridgeProtocol.cs, in UTF-16 units, as the C# side counts them. */
export const LIMITS = {
  id: 128,
  name: 200,
  cwd: 1024,
  root: 1024,
  client: 100,
  title: 500,
  body: 20_000,
  options: 12,
  option: 300,
  note: 2_000,
  assumption: 500,
  reason: 500,
  report: 2_000,
  items: 200,
} as const

/**
 * How much one item may cost on the wire. The protocol's limit is 64 KiB for a line, and `folio bridge` writes the line again
 * for Folio with every character outside a small ASCII set escaped (`\u00E9`, six bytes): the limit must hold for that form.
 * Releases after 0.11.0 write most of them as they are (folio-0pk); older versions do not, so the count stays.
 */
export const MAX_ITEM_COST = 60_000

const BIDI = /[\u202A-\u202E\u2066-\u2069]/g
const LONE_SURROGATE = /[\uD800-\uDBFF](?![\uDC00-\uDFFF])|(?<![\uD800-\uDBFF])[\uDC00-\uDFFF]/g
// eslint-disable-next-line no-control-regex
const CONTROL_BUT_BREAKS = /[\u0000-\u0008\u000B-\u001F\u007F-\u009F]/g
// eslint-disable-next-line no-control-regex
const CONTROL_AND_BREAKS = /[\u0000-\u001F\u007F-\u009F\u2028\u2029]/g

/** Whatever a value is, a string: a field another mod left out or changed must not stop the rest. */
export const asText = (value: unknown): string => (typeof value === 'string' ? value : '')

/** At most `max` units, an ellipsis where it was cut, never half a surrogate pair. */
export const cut = (text: string, max: number): string => {
  if (text.length <= max) {
    return text
  }

  if (max < 1) {
    return ''
  }

  const kept = text.slice(0, max - 1).replace(/[\uD800-\uDBFF]$/, '').trimEnd()

  return `${kept}…`
}

/** A single-line field: '' when nothing readable is left. */
export const fitLine = (value: unknown, max: number): string =>
  cut(asText(value).replace(BIDI, '').replace(LONE_SURROGATE, '\uFFFD').replace(CONTROL_AND_BREAKS, ' ').trim(), max)

/** A field that may have several lines: line breaks and tabs stay. */
export const fitBlock = (value: unknown, max: number): string =>
  cut(
    asText(value)
      .replace(/\r\n?/g, '\n')
      .replace(BIDI, '')
      .replace(LONE_SURROGATE, '\uFFFD')
      .replace(CONTROL_BUT_BREAKS, ' ')
      .trim(),
    max,
  )

const costOf = (unit: number): number => {
  if (unit === 0x0a || unit === 0x0d || unit === 0x09 || unit === 0x5c) {
    return 2
  }

  // What System.Text.Json's default encoder writes as it is: printable ASCII but " & ' + < > `
  const isPlain = unit >= 0x20 && unit < 0x7f && !'"&\'+<>`'.includes(String.fromCharCode(unit))

  return isPlain ? 1 : 6
}

/** Bytes the text takes in Folio's own JSON. */
export const wireCost = (text: string): number => {
  let cost = 0

  for (let at = 0; at < text.length; at++) {
    cost += costOf(text.charCodeAt(at))
  }

  return cost
}

/** Cut to a length and to a cost on the wire. */
export const cutToCost = (text: string, max: number, maxCost: number): string => {
  const short = cut(text, max)

  if (wireCost(short) <= maxCost) {
    return short
  }

  let cost = 6 // the ellipsis
  let at = 0

  while (at < short.length && cost + costOf(short.charCodeAt(at)) <= maxCost) {
    cost += costOf(short.charCodeAt(at))
    at++
  }

  return cost > maxCost ? '' : cut(short, at + 1)
}

/** True for an id the protocol takes as it is. */
const isId = (id: string): boolean => /^[A-Za-z0-9._:-]{1,128}$/.test(id)

const hash = (text: string, seed: number): string => {
  let value = seed

  for (let at = 0; at < text.length; at++) {
    value = Math.imul(value ^ text.charCodeAt(at), 0x01000193) >>> 0
  }

  return value.toString(16).padStart(8, '0')
}

/** The id an item or session has on the wire: its own, or a stable stand-in where the protocol would refuse it. */
export const wireId = (id: unknown): string => {
  const text = asText(id)

  return isId(text) ? text : `x-${hash(text, 0x811c9dc5)}${hash(text, 0x1000193)}`
}

/** A path that is absolute by itself, on Windows (`C:\x`, `\\server\share`) or elsewhere (`/x`). */
export const isFullPath = (path: string): boolean => /^[A-Za-z]:[\\/]/.test(path) || /^\\\\[^\\/]+[\\/][^\\/]+/.test(path) || path.startsWith('/')
