# LaTeX parser test sources

Small documents written for the Tectonic log parser tests (folio-7kw.3). They are not user fixtures: the shared
LaTeX fixtures live in `fixtures/latex/`. `../logs/` holds what the real Tectonic 0.17.0 printed and wrote for each of
these and for the fixtures; `tools/latex/Capture-TectonicLogs.ps1` regenerates them.

- `warnings/`: undefined reference and citation, an overfull and an underfull box.
- `missing-package/`: `\usepackage` of a package that exists nowhere (line 2; TeX reports it at line 3).
- `nested-error/`: `main.tex` inputs `parts/first` and `parts/second`; the error is at `parts/second.tex:3`.
- `env-error/`: `\begin{itemize}` ended by `\end{enumerate}` at line 5.
