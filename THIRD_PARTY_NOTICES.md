# Third-Party Notices

Folio is MIT licensed. This file lists every third-party component bundled with
or shipped in the app, with its license.

## License rule

Only permissively licensed dependencies may be bundled: MIT, Apache-2.0, BSD
(2/3-clause), ISC, MPL-2.0, or similarly permissive licenses. No GPL or AGPL
component may be shipped in the app. Build-time and test-only tools are listed
too when practical. Any new dependency must be added to the table below in the
same change that introduces it.

| Component | Version | License | Used by | Source URL |
|-----------|---------|---------|---------|------------|
| CommunityToolkit.Mvvm | 8.4.2 | MIT | Folio.ViewModels (ObservableObject, source generators) | https://github.com/CommunityToolkit/dotnet |
| Microsoft.Extensions.Logging (+ .Abstractions, and transitive Microsoft.Extensions.* DI/Options/Primitives) | 10.0.14 | MIT | Folio.Core logging | https://github.com/dotnet/runtime |
| monaco-editor | 0.58.0 | MIT | Folio.Web editor page (raw editor, ADR 0121). Its license and ThirdPartyNotices.txt ship in `web\licenses\monaco-editor\` | https://github.com/microsoft/monaco-editor |
| Embedded in the monaco-editor bundle: marked 14.0.0 (MIT), DOMPurify 3.4.17 (MPL-2.0 OR Apache-2.0, used under Apache-2.0), @vscode/diff 0.0.2-145 (MIT), and the VS Code components listed in Monaco's ThirdPartyNotices.txt | as pinned by monaco-editor 0.58.0 | see each | Folio.Web editor page | https://github.com/microsoft/monaco-editor/blob/main/ThirdPartyNotices.txt |
| unified | 11.0.5 | MIT | Folio.Web Markdown module (`src/markdown`, ADR 0210) | https://github.com/unifiedjs/unified |
| remark-parse, remark-stringify | 11.0.0, 11.0.0 | MIT | Markdown module: parse and serialize | https://github.com/remarkjs/remark |
| remark-gfm | 4.0.1 | MIT | Markdown module: GFM | https://github.com/remarkjs/remark-gfm |
| remark-frontmatter | 5.0.0 | MIT | Markdown module: YAML front matter | https://github.com/remarkjs/remark-frontmatter |
| micromark-extension-math, mdast-util-math | 3.1.0, 3.0.0 | MIT | Markdown module: math syntax (`$$` blocks and math fences from micromark-extension-math; inline `$` math is the in-repo `syntaxMathText.ts`, modelled on micromark-extension-math 3.1.0 math-text (MIT, Titus Wormer) with Pandoc dollar rules, ADR 0261). Replaced remark-math 6.0.0 (folio-7aq.6) | https://github.com/micromark/micromark-extension-math, https://github.com/syntax-tree/mdast-util-math |
| micromark-extension-definition-list, mdast-util-definition-list | 2.0.2, 2.0.1 | MIT | Markdown module: definition lists | https://github.com/wataru-chocola/remark-definition-list |
| mdast-util-to-hast | 13.2.2 | MIT | Markdown module: mdast to hast | https://github.com/syntax-tree/mdast-util-to-hast |
| hast-util-to-html | 9.0.7 | MIT | Markdown module: hast to HTML | https://github.com/syntax-tree/hast-util-to-html |
| mdast-util-from-markdown, mdast-util-to-markdown, mdast-util-to-string | 2.1.0, 2.2.6, 4.0.0 | MIT | Markdown module: in-repo syntax extensions, headings | https://github.com/syntax-tree |
| micromark-util-character, -chunked, -classify-character, -resolve-all, -symbol | 2.1.1, 2.0.1, 2.0.1, 2.0.1, 2.0.1 | MIT | Markdown module: in-repo syntax extensions (sub/sup, mark, abbr); `syntaxMark.ts` is modelled on micromark-extension-gfm-strikethrough 2.1.0 (MIT, Titus Wormer) | https://github.com/micromark/micromark |
| unist-util-visit | 5.2.0 | MIT | Markdown module: tree walks | https://github.com/syntax-tree/unist-util-visit |
| github-slugger | 2.0.0 | ISC | Markdown module: heading anchors | https://github.com/Flet/github-slugger |
| gemoji | 8.1.0 | MIT | Markdown module: emoji shortcodes | https://github.com/wooorm/gemoji |
| yaml | 2.9.1 | ISC | Markdown module: front matter data | https://github.com/eemeli/yaml |
| property-information | 7.2.0 | MIT | Live preview render worker (`src/render/blocks.ts`): hast property to HTML attribute names (folio-7aq.14, ADR 0214). Was already a transitive dependency; now a direct one | https://github.com/wooorm/property-information |
| Transitive dependencies of the Markdown module packages above (micromark, micromark-core-commonmark and other micromark-*/mdast-util-*/unist-util-* packages, vfile, trough, bail, devlop, zwitch, ccount, character-entities*, property-information, stringify-entities, markdown-table, longest-streak, ts-dedent, unist-builder, @ungap/structured-clone (ISC), katex 0.16.47 and commander via micromark-extension-math) | as locked in `src/Folio.Web/pnpm-lock.yaml` | MIT unless noted (checked with `pnpm licenses list --prod`) | Markdown module. katex is only a dependency of the unused HTML half of micromark-extension-math; checked when the module was first bundled (folio-7aq.14, 2026-12-10): katex is tree-shaken out (micromark-extension-math declares `sideEffects: false`) and the string `katex` occurs in neither the render worker nor the editor bundle. Since folio-7aq.6 the app bundles katex 0.19.1 itself (row below); checked again 2026-12-10: only 0.19.1 is in dist (`version:"0.19.1"` in the KaTeX chunk), 0.16.47 is not bundled | see each package |
| dompurify | 3.5.1 | MPL-2.0 OR Apache-2.0 (used under Apache-2.0) | Live preview page: second sanitizer pass on every block before it enters the page (`src/render/purify.ts`, folio-7aq.5, ADR 0230). Its license ships in `web\licenses\dompurify\`. Independent of the copy embedded in monaco-editor | https://github.com/cure53/DOMPurify |
| hast-util-raw | 9.2.2 | MIT | Render worker: parses raw HTML inside Markdown into the tree (folio-7aq.5, ADR 0230) | https://github.com/syntax-tree/hast-util-raw |
| hast-util-sanitize | 5.0.2 | MIT | Render worker: allowlist sanitizer (folio-7aq.5, ADR 0230) | https://github.com/syntax-tree/hast-util-sanitize |
| vfile | 6.0.3 | MIT | Render worker: source positions through hast-util-raw (was transitive; now direct, folio-7aq.5) | https://github.com/vfile/vfile |
| Transitive dependencies of hast-util-raw: parse5 8.1.1, hast-util-from-parse5 8.0.4, hast-util-to-parse5 8.0.2, hastscript 9.0.3, hast-util-parse-selector 4.0.0, vfile-location 5.0.4, web-namespaces 2.0.1 (MIT); entities 9.0.0 (BSD-2-Clause) | as locked in `src/Folio.Web/pnpm-lock.yaml` | MIT, entities BSD-2-Clause (checked with `pnpm licenses list --prod`, 2026-12-10) | Render worker | see each package |
| katex | 0.19.1 | MIT (Copyright (c) 2013-2020 Khan Academy and other contributors) | Render worker: math rendering (folio-7aq.6, ADR 0262), loaded on first use as its own chunk; its stylesheet is in the editor page CSS. Its license ships in `web\licenses\katex\LICENSE.txt` | https://github.com/KaTeX/KaTeX |
| KaTeX fonts (the 20 `KaTeX_*.woff2` files of katex 0.19.1 `dist/fonts`, unmodified) | 0.19.1 | **SIL Open Font License 1.1** (Copyright (c) 2009-2010, Design Science, Inc.; Copyright (c) 2014-2018 Khan Academy; Reserved Font Names KaTeX_*), as stated in each font's name table (IDs 0, 13, 14), read 2026-12-10. The archived katex-fonts repository's LICENSE file says MIT; Folio follows what the fonts themselves state. OFL-1.1 is not in the license rule's list: accepted as a permissive font license in ADR 0263 (Accepted (revisit)). Only woff2 ships (vite.config.ts drops woff/ttf). A notice ships in `web\licenses\katex\FONTS.txt` | Editor page: math in the preview | https://github.com/KaTeX/KaTeX/tree/main/fonts, https://openfontlicense.org |
| hast-util-from-html | 2.1.0 | MIT | Render worker: parses KaTeX's HTML output into hast before the math scope allowlist (folio-7aq.6, ADR 0260) | https://github.com/syntax-tree/hast-util-from-html |
| shiki (+ @shikijs/core, @shikijs/engine-javascript, @shikijs/types, @shikijs/primitive, @shikijs/langs, @shikijs/themes 4.6.1; @shikijs/vscode-textmate 10.1.0) | 4.6.1 | MIT (shiki: Copyright (c) Pine Wu, Anthony Fu; @shikijs/vscode-textmate: Microsoft) | Render worker: code block highlighting (folio-7aq.10, ADR 0264) with the JavaScript regex engine (no WebAssembly). Its license ships in `web\licenses\shiki\LICENSE.txt`. @shikijs/engine-oniguruma is installed as a dependency of shiki but neither imported nor bundled | https://github.com/shikijs/shiki |
| Transitive dependencies of shiki: oniguruma-to-es 4.3.6, oniguruma-parser 0.12.2, regex 6.1.0, regex-recursion 6.0.2, regex-utilities 2.3.0 (MIT); hast-util-to-html 9.0.7 and its dependencies (MIT, listed above) | as locked in `src/Folio.Web/pnpm-lock.yaml` | MIT (checked with `pnpm licenses list --prod`, 2026-12-10) | Render worker | see each package |
| Shiki themes github-light, github-dark, github-dark-high-contrast (in @shikijs/themes 4.6.1, from primer/github-vscode-theme) | 4.6.1 | MIT | Render worker: token colours for the light, dark and high-contrast app themes (ADR 0264) | https://github.com/primer/github-vscode-theme |
| TextMate grammars bundled for code blocks: 56, each a lazily loaded chunk (from @shikijs/langs 4.6.1; licenses as recorded by tm-grammars 1.32.22 and checked 2026-12-10, ADR 0265). MIT (Microsoft VS Code): bat, c, clojure, csharp, css, dart, diff, docker, fsharp, go, groovy, html, ini, java, javascript, json, jsonc, jsx, latex, less, lua, make, markdown, objective-c, perl, php, powershell, python, rust, scss, shellscript, sql, tex, tsx, typescript, vb, xml. MIT (other authors): cmake (twxs/vs.language.cmake), graphql (prisma-labs/vscode-graphql), json5 (mrmlnc/vscode-json5), kotlin (fwcd/vscode-kotlin), log (emilast/vscode-logfile-highlighter), proto (zxh0/vscode-proto3), r (posit-dev/positron), razor (dotnet/razor), regexp (MagicStack/MagicPython), scala (scala/vscode-scala-syntax), swift (jtbandes/swift-tmlanguage), zig (ziglang/vscode-zig). Apache-2.0: erlang (erlang-ls/grammar), ocaml (reasonml-editor/vscode-reasonml). BSD-3-Clause: haskell (octref/language-haskell). MPL-2.0: hcl, terraform (hashicorp/syntax; shipped unmodified, source at that repository). TextMate permissive grant (no SPDX license; the bundle README grants "Permission to copy, use, modify, sell and distribute this software"): yaml (textmate/yaml.tmbundle), toml (textmate/toml.tmbundle), treated as similarly permissive in ADR 0265 | 4.6.1 | MIT, Apache-2.0, BSD-3-Clause, MPL-2.0, TextMate grant (see each) | Render worker. Deliberately not bundled (those fences render as plain text): cpp, and ruby, julia, org, rst, typst which import it (cpp imports glsl, whose source polym0rph/GLSL.tmbundle has no license); nginx (GPL-3.0) | https://github.com/shikijs/textmate-grammars-themes |
| vega, vega-lite, vega-interpreter and their 50 shipped dependencies (vega-* BSD-3-Clause; d3-* , topojson-client, internmap ISC; d3-ease BSD-3-Clause). Texts shipped in `licenses/vega/NOTICES.txt` by the build (ADR 0304) | vega 6.4.0, vega-lite 6.5.0, vega-interpreter 2.3.2 | BSD-3-Clause, ISC | Chart worker (lazy): `vega` and `vega-lite` fences. `d3-delaunay` is deliberately stubbed because it inlines robust-predicates (Unlicense, not on the allowlist), so the Vega `voronoi` transform is unavailable until the owner accepts that license | https://github.com/vega/vega |
| Microsoft.Web.WebView2 (Core, Wpf, WebView2Loader.dll) | 1.0.4370.26 | BSD-3-Clause (LICENSE.txt in the NuGet package; Copyright Microsoft Corporation) | Folio.App.Wpf (editor page hosting). The WebView2 Runtime itself is installed separately and is not redistributed | https://aka.ms/webview |

## Development and test only (not shipped)

| Component | Version | License | Used by | Source URL |
|-----------|---------|---------|---------|------------|
| xunit.v3.mtp-v2 | 4.0.4 | Apache-2.0 | .NET tests | https://github.com/xunit/xunit |
| FlaUI.Core / FlaUI.UIA3 | 5.0.0 | MIT | UI tests | https://github.com/FlaUI/FlaUI |
| vite | 8.4.2 | MIT | web build | https://github.com/vitejs/vite |
| vitest | 5.1.2 | MIT | web tests | https://github.com/vitest-dev/vitest |
| happy-dom | 21.0.4 | MIT | web tests | https://github.com/capricorn86/happy-dom |
| jsdom | 31.0.1 | MIT | web tests that run DOMPurify (it refuses in-place sanitizing under happy-dom; folio-7aq.5) | https://github.com/jsdom/jsdom |
| ts-json-schema-generator | 2.10.0 | MIT | bridge schema generation (gen:bridge) | https://github.com/vega/ts-json-schema-generator |
| ajv | 8.20.0 | MIT | bridge schema validation in web tests | https://github.com/ajv-validator/ajv |
| @playwright/test | 1.65.2 | Apache-2.0 | web e2e | https://github.com/microsoft/playwright |
| typescript | 6.0.3 | Apache-2.0 | web build | https://github.com/microsoft/TypeScript |
| eslint, @eslint/js | 10.16.0, 10.0.1 | MIT | web lint | https://github.com/eslint/eslint |
| typescript-eslint | 8.75.0 | MIT | web lint | https://github.com/typescript-eslint/typescript-eslint |
| globals | 17.15.0 | MIT | web lint | https://github.com/sindresorhus/globals |
| @types/node | 24.19.4 | MIT | web build | https://github.com/DefinitelyTyped/DefinitelyTyped |
| @types/mdast, @types/hast, @types/unist, micromark-util-types | 4.0.4, 3.0.5, 3.0.3, 2.0.3 | MIT | Markdown module type checking | https://github.com/DefinitelyTyped/DefinitelyTyped, https://github.com/micromark/micromark |

Transitive dev dependencies in `src/Folio.Web/pnpm-lock.yaml` (142 packages at M0) are MIT, Apache-2.0, BSD-2/3-Clause, ISC, MPL-2.0 (lightningcss) and BlueOak-1.0.0 (minimatch); none ship.
