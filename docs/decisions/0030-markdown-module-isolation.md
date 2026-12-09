# 0030. Isolated Markdown module; WYSIWYG edits splice serialized blocks by source range

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 3.3: keep the Markdown parse/serialize pipeline as an isolated module in
`Folio.Web` with its own tests, so a Phase 2 WYSIWYG editor (Milkdown) can plug
in beside Monaco on the same document. SPEC 5.3: never reformat a file except
for the user's edits. remark-stringify chooses its own markers and spacing
(options such as `bullet`, `emphasis`, `fence`, `listItemIndent`, `setext`), so
`serialize(parse(x))` over a whole file is not byte-identical.

## Decision

- `src/Folio.Web/src/markdown/` exposes pure functions: `parse`, `toHast`,
  `serialize`, and the list of extensions. No DOM, no Monaco, no bridge.
- Enforcement:
  - ESLint `no-restricted-imports` override on `src/markdown/**` forbids
    `monaco-editor`, `../bridge`, `../render`, `../views`.
  - Its Vitest suite runs in the `node` environment, so any DOM use fails tests.
- Tests: per-construct round-trip fidelity with a written list of known
  normalizations, plus "splice" tests.
- Phase 2 rule (not built now): a WYSIWYG edit becomes a **source edit**:
  find the top-level blocks whose mdast changed, serialize only those, and
  replace exactly their `position.start.offset..position.end.offset` range in
  the Monaco model. That edit flows through `doc.changed` like typing (ADR 0014).

## Consequences

- The module can run in a Web Worker if needed (ADR 0032).
- Untouched blocks keep their bytes when WYSIWYG lands; only edited blocks may
  be normalized, and the normalization list says how.
- Some rendering logic that needs the DOM (KaTeX, Mermaid, Shiki) lives in
  `src/render/`, outside the module.

## Alternatives considered

- **Whole-document serialize on WYSIWYG edit:** reformats the file; violates SPEC 5.3.
- **Enforcement by convention only:** drifts under unattended work.

## References

- SPEC 3.3, 5.3, 6 (Phase 2 WYSIWYG)
- ARCHITECTURE 1.2 item 4, 3.1, 3.2, section 11 item 18; ADR 0008, 0014, 0032
- Beads: folio-7aq.4
- remark-stringify options: https://github.com/remarkjs/remark/tree/main/packages/remark-stringify
- unist positions: https://github.com/syntax-tree/unist
- ESLint no-restricted-imports: https://eslint.org/docs/latest/rules/no-restricted-imports
- Vitest environment: https://vitest.dev/config/environment
