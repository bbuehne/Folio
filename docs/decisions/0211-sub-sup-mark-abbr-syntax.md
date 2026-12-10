# 0211. Sub/superscript, highlight and abbreviation syntax; single-tilde strikethrough off

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10

## Context

SPEC 4.1 asks for sub/superscript, `==highlight==` and abbreviations but does not fix a syntax.
The fixture `fixtures/markdown/emoji-deflist-subsup-mark-abbr.md` (not to be edited) writes
`H~2~O`, `mc^2^`, `==text==` and `*[HTML]: ...`. GFM strikethrough in micromark accepts both
`~~x~~` and `~x~` by default (`singleTilde: true`), so `H~2~O` would render as struck-through
"2". GitHub itself has no sub/sup syntax. Agents write `~` for "approximately" (`~5 ms`) and
`^` in prose, so a loose rule would misfire.

## Decision

- **Strikethrough** is `~~x~~` only (remark-gfm `singleTilde: false`).
- **Subscript `~x~` and superscript `^x^`** follow Pandoc: content is non-empty, has no
  unescaped space, tab or line ending, and is plain text with backslash escapes and character
  references (no nested markup). A marker directly after the same marker (a `~~` run) never
  opens one. `~5 ms to ~10 ms`, `a ^ b`, `~a b~` stay literal. Math (`$x^2^$`) is parsed first
  by remark-math, so it is untouched.
- **Highlight `==x==`** works like GFM strikethrough with `=`: exactly two markers, the same
  left/right-flanking rules, may contain any phrasing. `a == b` and `===` stay literal.
- **Abbreviation definitions** use PHP Markdown Extra syntax `*[LABEL]: expansion`, one whole
  line, and like link reference definitions they cannot interrupt a paragraph. They render
  nothing; whole-word occurrences of LABEL in text (not in code, pre, kbd, samp) become
  `<abbr title="expansion">`. The first definition of a label wins.
- Serialization escapes a literal `^` followed by a non-space (`\^`) and a literal `==` (`\==`);
  `~` was already escaped by GFM. These are listed in `serialize.test.ts`.

## Consequences

- `~x~` written for strikethrough (GitHub accepts it) renders as subscript in Folio. This is the
  visible trade-off; owner may revisit.
- A sub/superscript whose text contains whitespace cannot be written back (only the WYSIWYG
  phase could create one); noted in `syntaxSubSup.ts`.
- An abbreviation definition directly under a paragraph line stays paragraph text.

## Alternatives considered

- **Keep `singleTilde` on and use another subscript marker:** the fixture syntax would not
  render, and changing the fixture is not allowed.
- **Flanking rules for sub/sup (like `==`):** `x~y and z~w` would become a subscript.
- **Abbreviation definitions that interrupt paragraphs:** a paragraph line starting `*[` would
  silently vanish from the render.

## References

- SPEC 4.1; ADR 0006 (byte-exact fixtures), 0210
- Beads: folio-7aq.4 (note on the fixture syntax)
- Pandoc superscript/subscript extension: https://pandoc.org/MANUAL.html#superscripts-and-subscripts
- PHP Markdown Extra abbreviations: https://michelf.ca/projects/php-markdown/extra/#abbr
- micromark-extension-gfm-strikethrough `singleTilde`: https://github.com/micromark/micromark-extension-gfm-strikethrough
