# 0301. Charts: no eval, no network, a refusing loader

- **Status:** Accepted (revisit); the loader is amended by [ADR 0310](0310-chart-data-files-through-a-bridge-request.md): `load` hands data URLs to the page, which applies its rules and asks the host (folio-7aq.20). `http`, `file` and `sanitize` still refuse.
- **Date:** 2026-12-10
- **Task:** folio-7aq.8

## Context

A spec is untrusted. Vega expressions normally compile through `new Function`, and Vega loads `data.url`,
images and links through its loader.

## Decision

- Expressions: `vega.parse(spec, config, { ast: true })` with `expr: expressionInterpreter` from
  `vega-interpreter`. No `new Function` or `eval` runs; the page CSP (`script-src 'self'`) is unchanged.
  A unit test makes `globalThis.Function` throw during rendering, and an e2e serves the worker script with
  `script-src 'self'` to prove the render needs no eval.
- Loader: `load`, `http` and `file` reject; `sanitize` resolves `{ href: null }` (a rejection crashes Vega's
  SVG renderer). Vega only logs "Loading failed", so a collecting logger turns that into the error
  `LOAD_REFUSED` ("cannot load data"); every other runtime error Vega only logs is collected and thrown too.
- Vega-Lite goes through `compile(spec, { config, logger })` and then the same path.
- `__proto__` keys are refused.
- Evidence: e2e proves remote data, `file:` data, remote images and links make no request;
  `PreviewRenderTests` asserts the real host filter saw no blocked request.
