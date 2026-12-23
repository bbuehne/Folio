/**
 * One line of a `.jsonl` file (folio-d64.8, ADR 0874). `JSON.parse` only answers whether the line is valid JSON; everything shown is cut
 * out of the source text token by token. So a number keeps all its digits, a key that is there twice is shown twice, and escapes stay as
 * they were written: nothing is parsed and written again. DOM-free, no recursion (a line may nest very deeply).
 */
import { displayText, showControls } from './display';
import { type Level, LEVEL_NONE, levelOfNumber, levelOfWord } from './levels';

/** A member of an object: its decoded key and where its value stands in the line (`end` exclusive). */
export interface JsonMember {
  readonly key: string;
  readonly start: number;
  readonly end: number;
}

/** `object`: with its members, in order, repeated keys too. `value`: valid JSON of another type. `raw`: not valid JSON (or cut off). */
export type JsonLine = { readonly kind: 'object'; readonly members: readonly JsonMember[] } | { readonly kind: 'value' } | { readonly kind: 'raw' };

export function readJsonLine(line: string): JsonLine {
  try {
    JSON.parse(line);
  } catch {
    return { kind: 'raw' };
  }

  const start = skipSpace(line, 0);
  return line[start] === '{' ? { kind: 'object', members: membersAt(line, start) } : { kind: 'value' };
}

function skipSpace(s: string, i: number): number {
  for (; i < s.length; i++) {
    const c = s.charCodeAt(i);
    if (c !== 0x20 && c !== 0x09 && c !== 0x0a && c !== 0x0d) break;
  }

  return i;
}

/** The index after the string that starts at `i`. */
function endOfString(s: string, i: number): number {
  for (let j = i + 1; j < s.length; j++) {
    const c = s.charCodeAt(j);
    if (c === 0x5c) j++;
    else if (c === 0x22) return j + 1;
  }

  return s.length;
}

/** The index after a number or a word. */
function endOfWord(s: string, i: number): number {
  let j = i;
  for (; j < s.length; j++) {
    const c = s[j];
    if (c === ',' || c === '}' || c === ']' || c === ' ' || c === '\t' || c === '\n' || c === '\r') break;
  }

  return Math.max(j, i + 1);
}

/** The index after the value that starts at `i`, in valid JSON. */
function endOfValue(s: string, i: number): number {
  const c = s[i];
  if (c === '"') return endOfString(s, i);
  if (c !== '{' && c !== '[') return endOfWord(s, i);
  let depth = 0;
  for (let j = i; j < s.length; ) {
    const d = s[j];
    if (d === '"') {
      j = endOfString(s, j);
      continue;
    }

    j++;
    if (d === '{' || d === '[') depth++;
    else if ((d === '}' || d === ']') && --depth === 0) return j;
  }

  return s.length;
}

function decodeString(token: string): string {
  return token.includes('\\') ? (JSON.parse(token) as string) : token.slice(1, -1);
}

/** The members of the object that starts at `i`, in valid JSON. */
function membersAt(s: string, i: number): JsonMember[] {
  const out: JsonMember[] = [];
  let j = skipSpace(s, i + 1);
  while (j < s.length && s[j] !== '}') {
    const keyEnd = endOfString(s, j);
    const key = decodeString(s.slice(j, keyEnd));
    const start = skipSpace(s, skipSpace(s, keyEnd) + 1); // over the colon
    const end = endOfValue(s, start);
    out.push({ key, start, end });
    j = skipSpace(s, end);
    if (s[j] === ',') j = skipSpace(s, j + 1);
  }

  return out;
}

// ---- Summary ------------------------------------------------------------------------------------

const TIME_KEYS = ['time', 'timestamp', '@timestamp', 'ts', '@t', 'datetime', 'date'];
const LEVEL_KEYS = ['level', 'severity', 'lvl', 'loglevel', 'log_level', 'log.level', 'levelname', '@l'];
const MESSAGE_KEYS = ['message', 'msg', '@m', '@mt', 'text', 'event'];

/** The member of the first name of `names` that is there; of a repeated key the last one, as JSON readers do. Case is ignored. */
function memberNamed(members: readonly JsonMember[], names: readonly string[]): JsonMember | undefined {
  for (const name of names) {
    for (let i = members.length - 1; i >= 0; i--) {
      const m = members[i];
      if (m !== undefined && m.key.length === name.length && m.key.toLowerCase() === name) return m;
    }
  }

  return undefined;
}

/** A string or number as text; undefined for anything else. */
function scalar(line: string, m: JsonMember | undefined): string | undefined {
  if (m === undefined) return undefined;
  const c = line[m.start];
  if (c === '"') return decodeString(line.slice(m.start, m.end));
  return c === '{' || c === '[' || c === 't' || c === 'f' || c === 'n' ? undefined : line.slice(m.start, m.end);
}

export function levelOfMembers(line: string, members: readonly JsonMember[]): Level {
  const m = memberNamed(members, LEVEL_KEYS);
  const text = scalar(line, m);
  if (m === undefined || text === undefined) return LEVEL_NONE;
  return line[m.start] === '"' ? levelOfWord(text) : levelOfNumber(text);
}

/** Cheap: only a line that has one of the level names in quotes is read as JSON. */
const HAS_LEVEL_KEY = /"(?:level|severity|lvl|log[_.]?level|levelname|@l)"/i;

/** The level a `.jsonl` line names; `LEVEL_NONE` for a line that is not JSON. */
export function levelOfJsonLine(line: string): Level {
  if (!HAS_LEVEL_KEY.test(line)) return LEVEL_NONE;
  const json = readJsonLine(line);
  return json.kind === 'object' ? levelOfMembers(line, json.members) : LEVEL_NONE;
}

export interface JsonSummary {
  /** False: the line is not JSON, and `text` is the line itself. */
  readonly json: boolean;
  /** The time as the file has it: not converted. */
  readonly time: string;
  /** The message, or the whole line as it is when none of the common names holds a string. */
  readonly text: string;
}

export function summarize(line: string): JsonSummary {
  const json = readJsonLine(line);
  if (json.kind === 'raw') return { json: false, time: '', text: displayText(line) };
  if (json.kind === 'value') return { json: true, time: '', text: showControls(line.trim()) };
  const message = memberNamed(json.members, MESSAGE_KEYS);
  const text = message !== undefined && line[message.start] === '"' ? displayText(decodeString(line.slice(message.start, message.end))) : showControls(line.trim());
  return { json: true, time: displayText(scalar(line, memberNamed(json.members, TIME_KEYS)) ?? ''), text };
}

// ---- Pretty printing ----------------------------------------------------------------------------

/** `line` (valid JSON) with line breaks and two spaces of indentation, each token as it is in the file. Stops after `limit` characters. */
export function prettyJson(line: string, limit: number): { readonly text: string; readonly complete: boolean } {
  const out: string[] = [];
  let length = 0;
  let depth = 0;
  const put = (part: string): void => {
    out.push(part === '\n' ? part : showControls(part));
    length += part.length;
  };
  const lineBreak = (): void => {
    put('\n');
    // Never more spaces than are still shown: with very deep nesting they alone would be quadratic.
    put(' '.repeat(Math.min(depth * 2, Math.max(0, limit - length) + 1)));
  };

  let i = skipSpace(line, 0);
  while (i < line.length && length <= limit) {
    const c = line[i];
    if (c === '{' || c === '[') {
      const next = skipSpace(line, i + 1);
      if (line[next] === '}' || line[next] === ']') {
        put(c === '{' ? '{}' : '[]');
        i = next + 1;
      } else {
        put(c);
        depth++;
        lineBreak();
        i = next;
      }
    } else if (c === '}' || c === ']') {
      depth--;
      lineBreak();
      put(c);
      i++;
    } else if (c === ',') {
      put(c);
      lineBreak();
      i++;
    } else if (c === ':') {
      put(': ');
      i++;
    } else {
      const end = c === '"' ? endOfString(line, i) : endOfWord(line, i);
      put(line.slice(i, end));
      i = end;
    }

    i = skipSpace(line, i);
  }

  const text = out.join('');
  return { text, complete: i >= line.length && text.length <= limit };
}

// ---- Field filter -------------------------------------------------------------------------------

/**
 * True when the line has `field` with `value` (both lower case). `field` is a name, or names joined by dots for an object in an object; a
 * key that has a dot itself is found too. An empty `value` asks only for the field. A string matches when it contains `value`; a number,
 * `true`, `false` and `null` when they are written exactly so (12 does not find 312); an object or a list when its text contains it.
 * Of a repeated key each one counts.
 */
export function fieldMatches(line: string, field: string, value: string): boolean {
  const json = readJsonLine(line);
  if (json.kind !== 'object') return false;
  const open: { readonly members: readonly JsonMember[]; readonly path: string }[] = [{ members: json.members, path: field }];
  for (let next = open.pop(); next !== undefined; next = open.pop()) {
    for (const m of next.members) {
      const key = m.key.toLowerCase();
      if (key === next.path) {
        if (valueMatches(line, m, value)) return true;
      } else if (line[m.start] === '{' && next.path.startsWith(`${key}.`)) {
        open.push({ members: membersAt(line, m.start), path: next.path.slice(key.length + 1) });
      }
    }
  }

  return false;
}

function valueMatches(line: string, m: JsonMember, value: string): boolean {
  if (value === '') return true;
  const token = line.slice(m.start, m.end);
  const c = token[0];
  if (c === '"') return displayText(decodeString(token)).toLowerCase().includes(value);
  return c === '{' || c === '[' ? token.toLowerCase().includes(value) : token.toLowerCase() === value;
}
