/**
 * The level of a log line (folio-d64.8, ADR 0874): a guess by a few fixed rules on the start of the line, never a parser of log formats.
 * DOM-free.
 */

export const LEVEL_NONE = 0;
export const LEVEL_TRACE = 1;
export const LEVEL_DEBUG = 2;
export const LEVEL_INFO = 3;
export const LEVEL_WARN = 4;
export const LEVEL_ERROR = 5;
export type Level = 0 | 1 | 2 | 3 | 4 | 5;

/** The word shown beside a line, by level. */
export const LEVEL_LABELS: readonly string[] = ['', 'Trace', 'Debug', 'Info', 'Warning', 'Error'];

const WORDS: Readonly<Record<string, Level>> = {
  trace: 1, trc: 1, trce: 1, verbose: 1, vrb: 1, finest: 1, finer: 1,
  debug: 2, dbg: 2, dbug: 2, fine: 2,
  info: 3, inf: 3, information: 3, informational: 3, notice: 3,
  warn: 4, warning: 4, wrn: 4,
  error: 5, err: 5, fail: 5, fatal: 5, ftl: 5, crit: 5, critical: 5, severe: 5, panic: 5, emerg: 5, emergency: 5, alert: 5,
};

/** The level a word names, in any case (`Warning`, `ERR`); `LEVEL_NONE` for any other word. */
export function levelOfWord(word: string): Level {
  const key = word.trim().toLowerCase();
  return Object.hasOwn(WORDS, key) ? (WORDS[key] ?? LEVEL_NONE) : LEVEL_NONE;
}

/** pino and bunyan write a number: 10 trace, 20 debug, 30 info, 40 warn, 50 error, 60 fatal. Other numbers say nothing. */
export function levelOfNumber(token: string): Level {
  switch (token) {
    case '10':
      return LEVEL_TRACE;
    case '20':
      return LEVEL_DEBUG;
    case '30':
      return LEVEL_INFO;
    case '40':
      return LEVEL_WARN;
    case '50':
    case '60':
      return LEVEL_ERROR;
    default:
      return LEVEL_NONE;
  }
}

/** Only this much of a line is looked at: a level stands at its start, and a word further on is part of the message. */
export const LEVEL_SCAN_CHARS = 160;

const ANY_WORD = Object.keys(WORDS)
  .sort((a, b) => b.length - a.length)
  .join('|');
/** `[error]`, `<warn>`, `|INFO|`, `(debug)`: any case. */
const BRACKETED = new RegExp(`[\\[<(|] {0,3}(${ANY_WORD}) {0,3}[\\]>)|]`, 'i');
/** `level=error`, `severity: "warning"`: any case. */
const NAMED = new RegExp(`\\b(?:level|lvl|severity|loglevel) {0,3}[=:] {0,3}"?(${ANY_WORD})\\b`, 'i');
/** ` ERROR `, `WARN:`: a whole word in capitals. The three-letter codes only before a bracket, as in `[04:05:06 INF]`. */
const CAPITALS = /(?<![\w.-])(TRACE|VERBOSE|DEBUG|DBG|INFO|NOTICE|WARN|WARNING|ERROR|ERR|SEVERE|FATAL|CRITICAL|CRIT|PANIC|(?:TRC|VRB|INF|WRN|FTL)(?=\]))(?![\w.-]*\w)/;
/** A date or time at the start of a line, perhaps in a bracket. */
const TIME = '\\W{0,2}(?:\\d{4}[-/]\\d{2}[-/]\\d{2}|\\d{2}[:/.-]\\d{2}[:/.-]\\d{2}|[A-Z][a-z]{2} {1,2}\\d{1,2} \\d{2}:\\d{2}|\\d{10,13}\\b)';
const STARTS_WITH_TIME = new RegExp(`^${TIME}`);
/** `error: ...`, `fail: Category[0]`, also after a time: any case. */
const LEADING = new RegExp(`^(?:${TIME}[\\d:.,TZ+\\-\\]) ]{0,24})?(${ANY_WORD}):`, 'i');

/** The level `line` names itself, by the rule that matches first in the line; `LEVEL_NONE` when none does. */
export function levelOfText(line: string): Level {
  const head = line.length > LEVEL_SCAN_CHARS ? line.slice(0, LEVEL_SCAN_CHARS) : line;
  let at = Number.POSITIVE_INFINITY;
  let word: string | undefined;
  for (const rule of [NAMED, BRACKETED, CAPITALS, LEADING]) {
    const m = rule.exec(head);
    const found = m?.[1];
    if (m === null || found === undefined) continue;
    const index = m.index + m[0].indexOf(found);
    if (index < at) {
      at = index;
      word = found;
    }
  }

  return word === undefined ? LEVEL_NONE : levelOfWord(word);
}

/** True for a line with a date or time of its own at its start: an entry, not the rest of the one above. */
export function startsWithTime(line: string): boolean {
  return STARTS_WITH_TIME.test(line.length > 40 ? line.slice(0, 40) : line);
}
