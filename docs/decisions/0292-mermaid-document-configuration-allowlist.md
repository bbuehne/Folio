# 0292. What a document may configure in Mermaid

- **Status:** Accepted (revisit)
- **Amended by:** ADR 0883 (Mermaid 13)
- **Date:** 2026-12-10
- **Task:** folio-7aq.7

## Context

A Mermaid source can configure Mermaid two ways: `%%{init: {...}}%%` (and `initialize`, `wrap`) directives, and a
YAML front matter block with `config:`. Mermaid's own protection is the `secure` key list (by default
`secure, securityLevel, startOnLoad, maxTextSize, suppressErrorRendering, maxEdges`), deleted from directives at
every depth. Everything else a document could set includes `themeCSS` (raw CSS), `themeVariables` and
`fontFamily` (strings that end up in CSS, `url()` included), `htmlLabels` (HTML in `foreignObject`),
`dompurifyConfig` (Mermaid's sanitizer options), `layout: elk` (not bundled, ADR 0295) and `legacyMathML`.

## Decision

Folio takes all configuration out of the source before Mermaid sees it (`prepareMermaidSource`,
`mermaidConfig.ts`):

- **Directives:** every match of Mermaid's own directive pattern is removed, repeatedly (removal could join two
  halves into a new directive; more than 8 rounds is an error). `init`/`initialize` arguments (JSON with `'` read
  as `"`, as Mermaid does) and `wrap` are collected; unparsable ones are ignored, as Mermaid ignores them.
- **Front matter:** found with a copy of Mermaid's matcher, parsed with `yaml` (core schema, no aliases, no custom
  tags). Only `title` and `displayMode` are written back (re-serialized as YAML scalars, padded to the original
  line count so Mermaid's error lines still match). `config` goes to the filter.
- **The filter** (`filterDocumentConfig`) keeps, at the top level: `layout` (`dagre`, `layered`, `cose-bilkent`),
  `look` (`classic`, `handDrawn`, `neo`), `handDrawnSeed`, `fontSize` (8 to 48), `wrap`, `markdownAutoWrap`; and the
  per-diagram sections (`flowchart`, `sequence`, `gantt`, `class`, `state`, `er`, `pie`, ... 32 names). Inside a
  section: keys not matching
  `fontfamily|html|css|style|url|href|link|icon|image|img|callback|click|secur|theme|renderer|sanitiz|purify|script|menu|absolute|ticket|proto|constr|^__`,
  with booleans, numbers up to 10,000 in magnitude, plain strings up to 100 characters from
  `[A-Za-z0-9 _.,:%#()+-/]` without `url(`, `expression(`, `javascript:`, `data:` or `@import`, arrays of those,
  nested at most three levels. Everything else is dropped silently.
- **Fixed last:** `mermaidSiteConfig` merges Folio's defaults, the filtered document configuration, and then every
  security-relevant key again: `securityLevel: 'strict'`, `startOnLoad: false`, `htmlLabels: false` (and removed
  from every section), `theme: 'base'` with Folio's `themeVariables` (ADR 0293), `fontFamily`, `darkMode`,
  `suppressErrorRendering: true`, `maxTextSize`, `maxEdges`, `deterministicIds: false`, `arrowMarkerAbsolute`,
  `legacyMathML`, `forceLegacyMathML` false, `logLevel` 5, and `secure` = Mermaid's six plus all of these (so even
  if text reached Mermaid's own directive handling, Mermaid would delete these keys).
- **Never allowed:** `securityLevel`, `secure`, anything that loosens security, theming, CSS, fonts, URLs, HTML,
  icons, callbacks, and `layout: elk`.

## Consequences

- Documents keep useful options (`flowchart.curve`, `sequence.mirrorActors`, `gantt.dateFormat`, layout and look).
- Theme overrides in a document are ignored: diagrams always follow the app theme (ADR 0293).
- The pattern and front matter matcher are copies of Mermaid 12.4.1's; a Mermaid update must re-check them (the
  `init` tests in `mermaidConfig.node.test.ts` and the XSS corpus cases run against the real Mermaid in Edge).
