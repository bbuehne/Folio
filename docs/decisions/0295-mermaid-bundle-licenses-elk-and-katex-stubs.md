# 0295. Mermaid's bundle: license closure checked at build time, ELK and Mermaid's KaTeX stubbed out

- **Status:** Accepted (revisit)
- **Amended by:** ADR 0883 (Mermaid 13)
- **Date:** 2026-12-10
- **Task:** folio-7aq.7

## Context

Mermaid 12.4.1 is MIT, but it depends on `elkjs` 0.12.2, licensed **EPL-2.0 OR GPL-3.0-or-later**, neither on
Folio's license allowlist (SPEC: MIT, Apache-2.0, BSD, ISC, MPL-2.0 or similarly permissive). Mermaid registers
ELK as a lazily loaded layout (`elk`, `elk.*`), so a plain build would ship it as a chunk. Mermaid also imports
`katex` (^0.18, a second copy next to Folio's 0.19.1) for `$$...$$` in labels.

## Decision

- **ELK is not shipped.** `vite.config.ts` (`mermaidStubs`) resolves `elkjs/lib/elk.bundled.js` imported from
  inside Mermaid to `src/render/stubs/mermaidElk.ts`, whose `layout()` rejects with "The ELK layout is not included
  in Folio (its license is not on the allowlist) ...". Folio's site configuration sets `layout: 'dagre'` and the
  document filter refuses `elk` (ADR 0292), so only `flowchart-elk` or similar reach the stub, as an error box.
  Verified: no ELK code (`org.eclipse.elk`) is in `dist`.
- **Mermaid's KaTeX is not shipped.** `katex` imported from inside Mermaid resolves to
  `src/render/stubs/mermaidKatex.ts`, which throws "Math ($$...$$) in Mermaid labels is not supported in Folio."
  (math in labels needs `foreignObject`, ADR 0294). Verified: `dist` holds one KaTeX (Folio's).
- The build fails if Mermaid stops importing either name (the stubs would silently be dead).
- **License closure from the bundle:** `mermaidNotices` walks the chunk graph from `mermaid.core`, collects every
  npm package in it, fails the build on a package with no license file or a `license` outside MIT, ISC,
  Apache-2.0, BSD-2/3-Clause, 0BSD (khroma 2.1.0 has no `license` field; its MIT license file was read), and ships
  each license file in `web/licenses/mermaid/packages/`, with Mermaid's LICENSE and THIRD_PARTY_NOTICES. Closure
  on 2026-12-10: 41 installed packages (MIT, ISC for d3, BSD-3-Clause for d3-sankey and its d3 1.x/2.x copies,
  Apache-2.0 for chevrotain). `@mermaid-js/parser` ships pre-bundled copies of langium 4.4.0, chevrotain-allstar
  0.5.0, the vscode-languageserver packages and path-browserify (MIT per their projects; not installed, so listed
  in a shipped text file rather than copied). `dompurify` 3.5.1 is shared with Folio's own copy (one copy in dist).
  `THIRD_PARTY_NOTICES.md` lists all of them.
- Dependencies pinned: `mermaid` 12.4.1 exact; the rest as locked in `pnpm-lock.yaml`.

## Consequences

- `layout: elk` diagrams do not render. Revisit if an allowlisted ELK build appears.
- The licenses of the packages pre-bundled inside `@mermaid-js/parser` are taken from their projects' published
  metadata and were not re-checked offline; their full license texts are not shipped (only names, licenses and
  source URLs). Follow-up noted on folio-7aq.7 (bd note) for the orchestrator to file.
