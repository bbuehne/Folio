/**
 * Finds where the values of a JSON text stand in it, for views that show the source's own characters or its lines: the log view (ADR
 * 0874) and the notebook view (ADR 0875). The text must be valid JSON (`JSON.parse` said so). DOM-free, no recursion: a file may nest
 * very deeply.
 */

/** A member of an object: its decoded key and where its value stands in the line (`end` exclusive). */
export interface JsonMember {
  readonly key: string;
  readonly start: number;
  readonly end: number;
}

export function skipSpace(s: string, i: number): number {
  for (; i < s.length; i++) {
    const c = s.charCodeAt(i);
    if (c !== 0x20 && c !== 0x09 && c !== 0x0a && c !== 0x0d) break;
  }

  return i;
}

/** The index after the string that starts at `i`. */
export function endOfString(s: string, i: number): number {
  for (let j = i + 1; j < s.length; j++) {
    const c = s.charCodeAt(j);
    if (c === 0x5c) j++;
    else if (c === 0x22) return j + 1;
  }

  return s.length;
}

/** The index after a number or a word. */
export function endOfWord(s: string, i: number): number {
  let j = i;
  for (; j < s.length; j++) {
    const c = s[j];
    if (c === ',' || c === '}' || c === ']' || c === ' ' || c === '\t' || c === '\n' || c === '\r') break;
  }

  return Math.max(j, i + 1);
}

/** The index after the value that starts at `i`, in valid JSON. */
export function endOfValue(s: string, i: number): number {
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

export function decodeString(token: string): string {
  return token.includes('\\') ? (JSON.parse(token) as string) : token.slice(1, -1);
}

/** The members of the object that starts at `i`, in valid JSON. */
export function membersAt(s: string, i: number): JsonMember[] {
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

/** An item of a list: where it stands in the text (`end` exclusive). */
export interface JsonItem {
  readonly start: number;
  readonly end: number;
}

/** The items of the list that starts at `i`, in valid JSON. */
export function itemsAt(s: string, i: number): JsonItem[] {
  const out: JsonItem[] = [];
  let j = skipSpace(s, i + 1);
  while (j < s.length && s[j] !== ']') {
    const end = endOfValue(s, j);
    out.push({ start: j, end });
    j = skipSpace(s, end);
    if (s[j] === ',') j = skipSpace(s, j + 1);
  }

  return out;
}

/** The member `key` of the object that starts at `i`; of a repeated key the last one, as `JSON.parse` does. */
export function memberAt(s: string, i: number, key: string): JsonMember | undefined {
  return s[i] === '{' ? membersAt(s, i).findLast((m) => m.key === key) : undefined;
}
