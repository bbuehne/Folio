# 0032. Markdown parsing on the main thread vs a Web Worker: deferred to folio-7aq.4

- **Status:** Superseded by 0213
- **Date:** 2026-12-09

## Context

SPEC 5.2 targets live preview updates under 150 ms for typical documents while
typing. unified/remark parsing of a large document on the page's main thread
can block Monaco input. Because the Markdown module is DOM-free (ADR 0030), it
can run in a dedicated Web Worker; WebView2 virtual-host mappings cover
dedicated worker scripts, and ARCHITECTURE 7 already plans Vite `?worker`
imports for Monaco's workers.

## Decision

Not decided in M0. folio-7aq.4 measures parse + `toHast` time on the fixture
corpus (kitchen sink, large generated files) on the main thread. If the
150 ms budget is at risk, or typing latency suffers on large files, parsing
moves to a worker, and the decision is recorded in a new ADR that supersedes
this one.

## Consequences

- The module's API stays synchronous and pure either way, so moving it later
  does not change callers beyond an async wrapper.

## Alternatives considered

Main thread vs worker, as above.

## References

- SPEC 5.2, 5.10
- ARCHITECTURE 3.1, 7, section 11 item 20; ADR 0008, 0030
- Beads: folio-7aq.4, folio-7aq.14
- SetVirtualHostNameToFolderMapping (worker scripts covered): https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2.setvirtualhostnametofoldermapping
- Monaco ESM integration (Vite workers): https://github.com/microsoft/monaco-editor/blob/main/docs/integrate-esm.md
