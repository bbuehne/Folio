/**
 * Sectioning commands of a LaTeX document for the outline panel (folio-06s.4, SPEC 5.7, ADR 0201).
 *
 * A linear, DOM-free scan, not a TeX parser. Three passes over the text:
 *  1. mask what is not document text: comments (`%`, not `\%`), `verbatim`-like environments, `\verb`;
 *  2. mask the bodies of definitions (`\newcommand`, `\def`, `\newenvironment` and relatives), so a `\section` inside a macro body
 *     is not listed;
 *  3. find `\part` .. `\subparagraph` (optionally starred, optionally with a `[short title]`) and read the braced title.
 *
 * Masking replaces characters with spaces, so offsets, and therefore line and column numbers, stay those of the source.
 * Known limits: conditionals (`\iffalse ... \fi`), `\input`/`\include` (other files are not read), and a `\section` produced by
 * a user macro are not understood; `\catcode` changes are ignored.
 *
 * The title shown is the long one (`\section[short]{long}` shows `long`): it is the text the document itself prints.
 */

export interface LatexHeading {
  readonly depth: number;
  readonly text: string;
  readonly line: number;
  readonly column: number;
}

/** Depth per sectioning command, as written: `\part` is the shallowest. */
const SECTION_DEPTH: ReadonlyMap<string, number> = new Map([
  ['part', 1],
  ['chapter', 2],
  ['section', 3],
  ['subsection', 4],
  ['subsubsection', 5],
  ['paragraph', 6],
  ['subparagraph', 7],
]);

/** Environments whose content is not LaTeX source for the outline's purposes. */
const SKIPPED_ENVIRONMENTS: ReadonlySet<string> = new Set([
  'verbatim',
  'verbatim*',
  'lstlisting',
  'minted',
  'comment',
  'Verbatim',
  'Verbatim*',
  'BVerbatim',
  'LVerbatim',
  'filecontents',
  'filecontents*',
]);

/** Definition commands whose argument groups are masked, and how many braced groups follow the name. */
const DEFINITIONS: ReadonlyMap<string, number> = new Map([
  ['newcommand', 1],
  ['renewcommand', 1],
  ['providecommand', 1],
  ['DeclareRobustCommand', 1],
  ['NewDocumentCommand', 2],
  ['RenewDocumentCommand', 2],
  ['ProvideDocumentCommand', 2],
  ['DeclareDocumentCommand', 2],
  ['newenvironment', 2],
  ['renewenvironment', 2],
  ['NewDocumentEnvironment', 3],
  ['RenewDocumentEnvironment', 3],
]);
const DEF_LIKE: ReadonlySet<string> = new Set(['def', 'gdef', 'edef', 'xdef']);

type Range = readonly [start: number, end: number];

function isLetter(c: number): boolean {
  return (c >= 65 && c <= 90) || (c >= 97 && c <= 122);
}

function mask(text: string, ranges: readonly Range[]): string {
  if (ranges.length === 0) return text;
  const parts: string[] = [];
  let at = 0;
  for (const [start, end] of ranges) {
    if (start < at) continue;
    parts.push(text.slice(at, start), ' '.repeat(end - start));
    at = end;
  }

  parts.push(text.slice(at));
  return parts.join('');
}

/** Pass 1: comments, skipped environments, `\verb`. */
function commentAndVerbatimRanges(text: string): Range[] {
  const ranges: Range[] = [];
  const n = text.length;
  let i = 0;
  while (i < n) {
    const c = text.charCodeAt(i);
    if (c === 37 /* % */) {
      let end = text.indexOf('\n', i);
      if (end < 0) end = n;
      ranges.push([i, end]);
      i = end;
    } else if (c === 92 /* \ */) {
      const next = text.charCodeAt(i + 1);
      if (!isLetter(next)) {
        i += 2; // \%, \\, \{ ...: a control symbol
        continue;
      }

      let j = i + 1;
      while (j < n && isLetter(text.charCodeAt(j))) j++;
      const name = text.slice(i + 1, j);
      if (name === 'verb') {
        let k = j;
        if (text[k] === '*') k++;
        const delimiter = text[k];
        if (delimiter !== undefined && delimiter !== '\n' && delimiter !== ' ') {
          let end = text.indexOf(delimiter, k + 1);
          const eol = text.indexOf('\n', k + 1);
          if (end < 0 || (eol >= 0 && eol < end)) end = eol < 0 ? n - 1 : eol - 1;
          ranges.push([i, end + 1]);
          i = end + 1;
          continue;
        }
      } else if (name === 'begin') {
        const m = /^\{([^{}\r\n]*)\}/.exec(text.slice(j, j + 40));
        const env = m?.[1];
        if (env !== undefined && SKIPPED_ENVIRONMENTS.has(env)) {
          const closer = `\\end{${env}}`;
          const at = text.indexOf(closer, j);
          const end = at < 0 ? n : at + closer.length;
          ranges.push([i, end]);
          i = end;
          continue;
        }
      }

      i = j;
    } else {
      i++;
    }
  }

  return ranges;
}

/** The index just after the group opened by the `{` at `open`, or -1 when it never closes. Control symbols (`\{`) are skipped. */
function groupEnd(text: string, open: number): number {
  let depth = 0;
  for (let i = open; i < text.length; i++) {
    const c = text.charCodeAt(i);
    if (c === 92) i++;
    else if (c === 123) depth++;
    else if (c === 125 && --depth === 0) return i + 1;
  }

  return -1;
}

function skipSpace(text: string, from: number): number {
  let i = from;
  while (i < text.length && /\s/.test(text.charAt(i))) i++;
  return i;
}

/** The index after a `[...]` argument starting at `open` (braces inside protect a `]`), or -1. */
function bracketEnd(text: string, open: number): number {
  let depth = 0;
  for (let i = open + 1; i < text.length; i++) {
    const c = text.charCodeAt(i);
    if (c === 92) i++;
    else if (c === 123) depth++;
    else if (c === 125) depth--;
    else if (c === 93 && depth <= 0) return i + 1;
  }

  return -1;
}

/** Pass 2: definitions. */
function definitionRanges(text: string): Range[] {
  const ranges: Range[] = [];
  const pattern = /\\([A-Za-z]+)/g;
  let match: RegExpExecArray | null;
  while ((match = pattern.exec(text)) !== null) {
    const name = match[1] ?? '';
    const groups = DEFINITIONS.get(name);
    const isDef = DEF_LIKE.has(name);
    if (groups === undefined && !isDef) continue;
    if (precededByEscape(text, match.index)) continue;
    let i = match.index + match[0].length;
    let end: number;
    if (isDef) {
      // \def\name#1#2{body}: the body starts at the first brace.
      const open = text.indexOf('{', i);
      const eol = text.indexOf('\n\n', i);
      if (open < 0 || (eol >= 0 && eol < open)) continue;
      end = groupEnd(text, open);
    } else {
      if (text[i] === '*') i++;
      i = skipSpace(text, i);
      // The command name: {\name} or \name.
      if (text[i] === '{') i = groupEnd(text, i);
      else if (text[i] === '\\') {
        i++;
        if (isLetter(text.charCodeAt(i))) while (i < text.length && isLetter(text.charCodeAt(i))) i++;
        else i++;
      } else continue;
      // Braced groups still to read after the name: the body, or the begin and end code of an environment (and an argument spec).
      let remaining = groups ?? 1;
      while (i >= 0 && i < text.length && remaining > 0) {
        i = skipSpace(text, i);
        if (text[i] === '[') i = bracketEnd(text, i);
        else if (text[i] === '{') {
          i = groupEnd(text, i);
          remaining--;
        } else break;
      }

      end = remaining === 0 ? i : -1;
    }

    if (end > match.index) {
      ranges.push([match.index, end]);
      pattern.lastIndex = end;
    }
  }

  return ranges;
}

function precededByEscape(text: string, index: number): boolean {
  let slashes = 0;
  for (let i = index - 1; i >= 0 && text.charCodeAt(i) === 92; i--) slashes++;
  return slashes % 2 === 1;
}

const TITLE_DROPPED_WITH_ARGUMENT: ReadonlySet<string> = new Set(['label', 'footnote', 'index', 'thanks', 'cite', 'ref', 'nocite', 'vspace', 'hspace', 'phantom']);
const TITLE_SPELLED: ReadonlyMap<string, string> = new Map([
  ['LaTeX', 'LaTeX'],
  ['TeX', 'TeX'],
  ['ldots', '...'],
  ['dots', '...'],
  ['textbackslash', '\\'],
  ['textunderscore', '_'],
  ['textasciitilde', '~'],
  ['textbullet', '*'],
  ['textendash', '-'],
  ['textemdash', '-'],
]);

/** Readable text of a title: commands removed, their arguments kept, math delimiters and braces dropped. */
export function plainTitle(raw: string): string {
  const out: string[] = [];
  const n = raw.length;
  let i = 0;
  while (i < n) {
    const ch = raw.charAt(i);
    if (ch === '\\') {
      const next = raw.charAt(i + 1);
      if (isLetter(raw.charCodeAt(i + 1))) {
        let j = i + 1;
        while (j < n && isLetter(raw.charCodeAt(j))) j++;
        const name = raw.slice(i + 1, j);
        if (raw[j] === '*') j++;
        if (TITLE_DROPPED_WITH_ARGUMENT.has(name)) {
          let k = skipSpace(raw, j);
          if (raw[k] === '[') k = bracketEnd(raw, k) < 0 ? k : bracketEnd(raw, k);
          k = skipSpace(raw, k);
          if (raw[k] === '{') {
            const end = groupEnd(raw, k);
            j = end < 0 ? n : end;
          }
        } else if (name === 'texorpdfstring' || name === 'textcolor' || name === 'colorbox') {
          // First group dropped. \texorpdfstring{TeX}{plain}: the plain form is the readable one. \textcolor[model]{colour}{text}: the colour is not text.
          let k = skipSpace(raw, j);
          if (raw[k] === '[') k = bracketEnd(raw, k) < 0 ? k : bracketEnd(raw, k);
          k = skipSpace(raw, k);
          const first = raw[k] === '{' ? groupEnd(raw, k) : -1;
          if (first > 0) j = first; // the next group is then read as ordinary text
        } else {
          const spelled = TITLE_SPELLED.get(name);
          if (spelled !== undefined) out.push(spelled);
          else out.push(' ');
          // A command's optional argument is not text.
          if (raw[j] === '[') {
            const end = bracketEnd(raw, j);
            if (end > 0) j = end;
          }
        }

        i = j;
      } else if (next === '\\') {
        out.push(' ');
        i += 2;
      } else if (next === '(' || next === ')' || next === '[' || next === ']') {
        i += 2; // math delimiters
      } else if ('%&_#$@{}'.includes(next) && next !== '') {
        out.push(next === '@' ? '' : next);
        i += 2;
      } else if (next === ',' || next === ';' || next === ':' || next === '!' || next === ' ' || next === '/') {
        out.push(' ');
        i += 2;
      } else {
        i += next === '' ? 1 : 2;
      }
    } else if (ch === '{' || ch === '}') {
      // `}{` between two groups reads as a space (\frac{a}{b}).
      if (ch === '}' && raw[i + 1] === '{') out.push(' ');
      i++;
    } else if (ch === '$') {
      i++;
    } else if (ch === '~') {
      out.push(' ');
      i++;
    } else {
      out.push(ch);
      i++;
    }
  }

  return out.join('').replace(/\s+/g, ' ').trim();
}

/** The sectioning commands of `text`, in source order. `line` and `column` are 1-based and point at the backslash. */
export function latexHeadings(text: string): LatexHeading[] {
  const noComments = mask(text, commentAndVerbatimRanges(text));
  const masked = mask(noComments, definitionRanges(noComments));

  const lineStarts: number[] = [0];
  for (let i = text.indexOf('\n'); i >= 0; i = text.indexOf('\n', i + 1)) lineStarts.push(i + 1);
  const lineOf = (offset: number): number => {
    let lo = 0;
    let hi = lineStarts.length - 1;
    while (lo < hi) {
      const mid = (lo + hi + 1) >> 1;
      if ((lineStarts[mid] ?? 0) <= offset) lo = mid;
      else hi = mid - 1;
    }

    return lo;
  };

  const found: LatexHeading[] = [];
  const pattern = /\\(part|chapter|section|subsection|subsubsection|paragraph|subparagraph)(?![A-Za-z@])\*?/g;
  let match: RegExpExecArray | null;
  while ((match = pattern.exec(masked)) !== null) {
    if (precededByEscape(masked, match.index)) continue;
    const depth = SECTION_DEPTH.get(match[1] ?? '');
    if (depth === undefined) continue;
    let i = skipSpace(masked, match.index + match[0].length);
    if (masked[i] === '[') {
      const end = bracketEnd(masked, i);
      if (end < 0) continue;
      i = skipSpace(masked, end);
    }

    if (masked[i] !== '{') continue;
    const end = groupEnd(masked, i);
    if (end < 0) continue;
    const lineIndex = lineOf(match.index);
    found.push({
      depth,
      text: plainTitle(masked.slice(i + 1, end - 1)),
      line: lineIndex + 1,
      column: match.index - (lineStarts[lineIndex] ?? 0) + 1,
    });
    pattern.lastIndex = end;
  }

  return found;
}
