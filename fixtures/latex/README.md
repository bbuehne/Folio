# LaTeX fixtures

- `simple.tex`: compiles cleanly with only standard packages (`article`, `amsmath`).
- `error.tex`: deliberate error at **line 10** (`\thisCommandDoesNotExist`, "Undefined control sequence"). The same line number is recorded in a comment at the top of the file. The error-panel parser should report `error.tex:10`.
- `project/`: multi-file project.
  - `main.tex` has `\documentclass`, pulls in `chapters/intro.tex` via `\input` and `chapters/results.tex` via `\include`, and uses `refs.bib`.
  - `chapters/results.tex` starts with `% !TEX root = ../main.tex`; root detection must resolve it to `project/main.tex`.
  - `chapters/intro.tex` has no magic comment; root detection from it falls back to finding the file with `\documentclass`.
  - `refs.bib` has three entries (`knuth1984`, `lamport1994`, `goossens1993`).

Tests must copy these to a temp directory before building (build output lands next to the sources).
