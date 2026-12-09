# 0006. Keep the fixture corpus byte-exact in git and in editors

- **Status:** Accepted
- **Date:** 2026-12-09

## Context

SPEC 5.3 says Folio preserves encoding, BOM, line endings and trailing-newline
state exactly. SPEC 8.3 requires fixtures that exercise those variants
(UTF-8 BOM, UTF-16 LE, CRLF, LF, no trailing newline). If git converts line
endings on checkout, or an editor trims or adds a final newline, the fixtures
stop testing what they claim and tests can pass for the wrong reason.

The rest of the repo uses `* text=auto` (normalize to LF in the repo), and
`.editorconfig` sets `end_of_line = lf`, `insert_final_newline = true` and
`trim_trailing_whitespace = true` for `[*]`.

## Decision

- `.gitattributes`: `fixtures/** -text`. `-text` turns off end-of-line
  conversion and the text heuristic for those paths. The rule appears last in
  the file as well, so it wins over later patterns such as `*.sh text eol=lf`.
  Fixtures stay diffable (no `binary`/`-diff`).
- `.editorconfig`: a `[fixtures/**]` section sets `charset`, `end_of_line`,
  `indent_style`, `indent_size` to `unset` and `insert_final_newline` and
  `trim_trailing_whitespace` to `false`, so editors and formatters leave the
  bytes alone.
- Tests copy fixtures to a temp folder before touching them; the originals are
  never written (ARCHITECTURE 1.1, SPEC 9.9).

## Consequences

- `git check-attr -a fixtures/<file>` shows `text: unset`; folio-53h.1 verified
  this when it closed.
- A new fixture added with a tool that rewrites line endings would still be
  committed wrong; fixture tests should assert the expected bytes (BOM present,
  CRLF count, last byte) so such a mistake fails loudly (folio-53h.7, folio-72m.1).
- Any formatter added later (Prettier, dotnet format) must exclude `fixtures/`.

## Alternatives considered

- **`binary` attribute:** also prevents conversion but hides diffs.
- **Per-file attributes:** easy to forget when adding fixtures.

## References

- SPEC 5.3, 8.3, 9.9
- ARCHITECTURE 1.1
- Beads: folio-53h.1, folio-53h.7
- gitattributes (`text`, unset `-text`, pattern precedence):
  https://git-scm.com/docs/gitattributes
- EditorConfig `unset` value: https://spec.editorconfig.org/
