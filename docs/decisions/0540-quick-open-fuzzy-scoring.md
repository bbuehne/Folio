# 0540. Quick Open scoring: subsequence match, best alignment, filename over folder

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10

## Context

Quick Open (SPEC 5.7, Ctrl+P) must find a file from a few typed letters. The scoring must be unit tested, give the
highlight ranges for the matched characters, and be cheap enough to rank 20,000 paths on every keystroke.

## Decision

`Folio.Core.Workspace.FuzzyMatcher` (no dependency; own code, so no licence question):

- A query matches when its characters are a subsequence of the relative path (`/` separated). Whitespace in the query is
  dropped and `\` is read as `/`.
- Among all alignments the best-scoring one is found by dynamic programming (O(query x path)), so the score and the
  highlight ranges always describe the same alignment. Paths that are not a subsequence are rejected first by a linear scan.
- Score: 16 per matched character; +18 when it directly follows the previous match (contiguous); +30 at the start of a path
  segment (after `/`, or the first character); +20 at the start of a word (after `-`, `_`, `.`, space); +18 at a camelCase
  step; +8 per matched character inside the file name; +2 for an exact-case match; gap open -5 and extend -1; -1 per
  character before the first match (capped at 8); +40 when the whole match is inside the file name; +200 when the file
  name without its extension equals the query.
- Case ("smart case"): a lowercase query character matches either case, an uppercase one only itself.
- Ordering of results: score (higher first), then the shorter path, then input order (index order), so ties are stable.
- `FuzzyMatcher.Rank` returns at most N hits plus the total number of matches, and checks cancellation every 256 items.
- The constants are guesses checked by `FuzzyMatcherTests`; they are not tuned on real workspaces (revisit).

## Consequences

- `readme` ranks `docs/README.md` above `readme-assets/a/b.md`; `fb` finds `foo-bar.ts`, `foo_bar.ts` and `fooBar.ts`.
- Not done: matching file content or symbols, a query syntax beyond the literal `/` matching a separator, and typo
  tolerance (transposed letters).

## References

- SPEC 5.7; Beads folio-y2u.3
