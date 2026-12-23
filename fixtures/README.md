# Fixtures

Test inputs for Folio (SPEC 8.3). Git never converts line endings here (`fixtures/** -text` in `.gitattributes`, and `.editorconfig` skips this folder), so bytes on disk are the bytes in the repo.

## Rule: never modify the originals

Tests and tools **must copy fixtures to a temp directory before opening, saving, rewriting or building them**. Never edit, save over or build inside `fixtures/` itself. Encoding tests assert against `encoding/MANIFEST.json` hashes; a modified original breaks every later test.

## Folders

| Folder | Purpose |
|---|---|
| `markdown/` | `kitchen-sink.md` (every SPEC 4.1 item) plus one focused file per feature: tables, task lists, footnotes, alerts, front matter, math, Mermaid (all 12 listed types), Vega-Lite, Vega (each with inline data and a relative data file in `data/`), GeoJSON, TopoJSON, code blocks, emoji/deflist/sub-sup/mark/abbr, raw HTML (hostile content labelled "should NOT execute"), relative links/images plus a remote image (blocking test), heading outline, and `long-document.md` (about 4000 lines, scroll sync). |
| `broken/` | Malformed Mermaid, bad KaTeX, invalid Vega-Lite, invalid Vega, malformed GeoJSON/TopoJSON, and `mixed-valid-and-broken.md` (valid blocks around broken ones must still render). |
| `encoding/` | Byte-exact variants: UTF-8 with/without BOM, UTF-16 LE/BE with BOM, CRLF, LF, mixed, no trailing newline, empty. All non-empty files contain accents, CJK, emoji and RTL text. `MANIFEST.json` lists encoding, BOM, line ending, trailing newline and SHA-256 for each. |
| `latex/` | `simple.tex` (compiles), `error.tex` (deliberate error at line 10), `project/` (multi-file with `\input`, `\include`, `.bib`, and a `% !TEX root` magic comment). See `latex/README.md`. |
| `html/` | `outline.html` (h1 to h4 nested headings, for the outline panel shots), `static.html` (no scripts), `scripted.html` (inline JS draws visible output), `external-links.html` (links, `target=_blank`, `window.open`, download; must be blocked or sent to the system browser), `relative-assets.html` (sibling CSS and PNG). `export-site/` (folio-u6y.5): a page for File > Export > HTML with a stylesheet that imports another, a woff2 font (`fonts/fixture.woff2` is an unmodified copy of KaTeX 0.19.1 `KaTeX_Main-Regular.woff2`, SIL OFL-1.1, see THIRD_PARTY_NOTICES), PNG and SVG images, `srcset`, style attributes, an external and an inline script, a `noscript`, a frame, a remote image and references outside the folder\'s scope (`../outside.png`, `.hidden/secret.png`, which deliberately do not exist). |
| `data/` | `sample.csv` (quoted commas, embedded quotes, a multi-line field, numeric and text columns), `sample.tsv`, `sample.log` (every level, a stack trace), `sample.jsonl` (a big number, a line without a message, a half-written last line), JSON, YAML, TOML, XML, and `.cs`, `.ts`, `.py` for language detection. |
| `images/` | `picture.png` (320 x 200 pixels, a disc that fades into transparency) and `drawing.svg` (320 x 200, two boxes, an arrow and text on a transparent background) for the image view. |
| `binary/` | `sample.bin`: PNG signature followed by seeded random bytes with NULs, for "refuse politely" binary detection. |
| `workspace/` | A small project folder for the workspace tree (folio-y2u.1): nested folders, Markdown, LaTeX, HTML, CSV, a `.gitignore` (`build/`, `*.log`) with ignored files, and a hidden `.env` (fake value). Snap copies it; tests build their own trees in temp dirs. |
| `find-in-files/` | A small project folder for the Find in Files panel (folio-y2u.6): the word "agent" in Markdown, HTML and a log across nested folders, an indented match, a long line whose preview is cut, and a `.gitignore`d `build/` whose match must not be listed. Snap copies it. |

## Regenerating generated files

All generators are deterministic (no timestamps, fixed seeds). Run from the repo root:

```
node fixtures/encoding/generate.mjs        # encoding variants + MANIFEST.json
node fixtures/markdown/generate-assets.mjs # markdown/images/sample.png and long-document.md
node fixtures/binary/generate.mjs          # binary/sample.bin
node fixtures/data/generate-notebook.mjs   # data/sample.ipynb
node fixtures/images/generate-images.mjs   # images/picture.png
```

`html/sample.png` and `html/export-site/images/sample.png` are plain copies of `markdown/images/sample.png`. Re-copy it if the PNG generator changes.

The large-file generator and agent simulator are a separate task (folio-53h.8) and live elsewhere.
