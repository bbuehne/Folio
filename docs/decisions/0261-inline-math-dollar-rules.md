# 0261. Inline math: Pandoc's dollar rules, so prices are not math

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.6

## Context

SPEC 4.1 lists inline `$...$` and block `$$...$$` math. remark-math 6 (micromark-extension-math) treats
any pair of `$` on a line as math, so "costs $5 and $6" renders "5 and " as a formula. Prose written by
people and agents uses dollar amounts far more often than inline math, and `fixtures/markdown/math.md`
says prices "should ideally not be treated as math".

## Decision

Use Pandoc's `tex_math_dollars` rules for a single `$`:

- the opening `$` must be followed by a non-space character;
- the closing `$` must be preceded by a non-space character and must not be followed immediately by a
  digit.

`$$...$$` inline (two dollars) keeps micromark-extension-math's behaviour; block `$$` and ```` ```math ````
fences come unchanged from micromark-extension-math 3.1.0. The inline construct is an in-repo fork of its
math-text tokenizer (`src/markdown/syntaxMathText.ts`, MIT, attributed in THIRD_PARTY_NOTICES.md) with
these rules added; the resolver and the mdast node (`inlineMath`) are unchanged, so serialization
(`mdast-util-math`, single-dollar on) round-trips. remark-math is no longer a dependency.

Examples (tested in `tests/unit/markdown/mathSyntax.test.ts`): `$5 and $6` is text; `$20,000 and
$30,000` is text; `$x$5` is text; `$x$` and `$a+b$.` are math; a failed opener followed by `$x$` still
finds the formula.

## Consequences

- A formula that ends with a space before the closing `$` (`$x $`) is not math; write `$x$`.
- `\$` escapes still work (CommonMark escapes run first).
- Revisit if GitHub-compatible behaviour is wanted instead (GitHub uses a similar but not identical
  heuristic).
