# 0265. Shiki grammar set: 56 permissively licensed grammars; cpp, ruby, julia, nginx and others excluded

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.10

## Context

Shiki's grammars come from many upstream repositories with different licenses (recorded by
tm-grammars 1.32.22, the source of @shikijs/langs 4.6.1). Everything shipped must be MIT, Apache-2.0,
BSD, ISC, MPL-2.0 or similarly permissive. A grammar module also eagerly imports the grammars it embeds,
so the license check must cover the import closure, not just the chosen ids.

## Decision

Bundle 56 grammars, checked with their full import closure (the closure is exactly these 56): bat, c,
clojure, cmake, csharp, css, dart, diff, docker, erlang, fsharp, go, graphql, groovy, haskell, hcl,
html, ini, java, javascript, json, json5, jsonc, jsx, kotlin, latex, less, log, lua, make, markdown,
objective-c, ocaml, perl, php, powershell, proto, python, r, razor, regexp, rust, scala, scss,
shellscript, sql, swift, terraform, tex, toml, tsx, typescript, vb, xml, yaml, zig, plus their usual
aliases (ts, js, sh, bash, ps1, c#, cs, py, yml, md, ...).

Licenses: MIT for all but erlang, ocaml (Apache-2.0), haskell (BSD-3-Clause), hcl, terraform (MPL-2.0,
shipped unmodified; source in hashicorp/syntax), yaml and toml (TextMate bundles with no SPDX license;
their READMEs grant "Permission to copy, use, modify, sell and distribute this software is granted",
treated as similarly permissive). Full list with sources in THIRD_PARTY_NOTICES.md.

Excluded (their fences render as plain text):

- **cpp**: imports glsl, whose source (polym0rph/GLSL.tmbundle) has no license at all (checked on
  GitHub 2026-12-10). Also excluded because they import cpp: ruby, julia, org, rst, typst.
- **nginx**: GPL-3.0.

Markdown's grammar embeds other languages lazily in Shiki 4 (not as imports), so it pulls nothing in.

## Consequences

- C++ and Ruby code blocks are plain. Revisit: a cpp grammar without the glsl embed (an in-repo copy of
  the MIT cpp grammar with that include removed) would bring C++ back; do it only with a test that the
  closure stays clean.
- Adding a grammar means re-running the closure check (`closure.mjs` approach in the folio-7aq.10 notes)
  and updating THIRD_PARTY_NOTICES.md in the same change.
