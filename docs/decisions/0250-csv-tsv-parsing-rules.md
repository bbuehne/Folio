# 0250. CSV/TSV parsing: RFC 4180 with leniency, TSV without quoting, `;` sniffing, own parser

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.17.

## Context

Rendered and Split of a CSV/TSV tab show a table (ADR 0063: these formats offer Raw, Rendered and Split). The parser
decides what the user sees for every odd file an agent or a spreadsheet may write, so its rules are written down.

## Decision

**No dependency.** The parser is `src/Folio.Web/src/csv/parse.ts` (about 150 lines, DOM-free, runs in the table worker and
in Vitest). A library would add a license check, a pinned version and a `THIRD_PARTY_NOTICES.md` row for something this
small, and none of the mainstream parsers reports the source line each record starts and ends on, which scroll sync needs
(ADR 0253). Nothing is added to `package.json`.

**CSV (RFC 4180 plus the usual leniency):**

- A field is quoted only when it starts with `"`. Inside, `""` is a quote and a lone `"` closes the field. Delimiters,
  CR, LF and CRLF inside quotes are data; embedded breaks are normalised to LF in the value.
- Text between a closing quote and the next delimiter or line end is kept (`"ab"cd` is `abcd`). A quote in the middle of an
  unquoted field is data. An unterminated quote runs to the end of the file (what Excel does).
- Records end at CRLF, LF or a lone CR, the same breaks the editor model uses, so source line numbers agree.
- Blank lines are skipped (RFC 4180 would make each a record with one empty field; pandas, Excel import and most viewers
  skip them). A trailing line break does not start a record. A trailing delimiter makes a trailing empty field.
- Ragged rows are kept as they are; the table is as wide as the widest record, shorter rows get empty cells marked
  `folio-csv-missing`, and the summary line says that rows have different numbers of fields.
- A leading U+FEFF is skipped. Core already strips the BOM into document metadata (ADR 0063 and the encoding commands);
  the parser skip is defence only (tested).
- No trimming, no type conversion, no comment lines.

**TSV: no quoting at all.** Tab separates fields, `"` is an ordinary character, a field never spans lines. This is the
IANA `text/tab-separated-values` convention and what most tools write; it also means a stray quote can never swallow the
rest of the file, and the parse stays linear. The cost: a TSV written with Excel-style quoting for multi-line cells shows
those cells split over several rows. Revisit if that bites (option: honour a quote only when a field starts with one and
closes before the end of the line).

**Delimiter sniffing for `.csv` only, `,` or `;`.** Excel in many locales writes `;` (the comma is the decimal mark).
The first 20 records (at most 64 KB) are parsed with each candidate; the candidate whose records all have the same width as
the first record, with a width of at least two, wins; ties and no fit keep `,`. `name;price` / `foo;1,50` therefore
parses with `;`, an ordinary comma file never changes, and `;` inside quoted fields does not count. The delimiter is shown
in the summary line ("delimiter: semicolon"). TSV is never sniffed. Other delimiters (`|`, tab inside `.csv`) are not
sniffed (revisit on request); the Raw view always shows the true text.

## Consequences

- The rules above are pinned by `tests/unit/csv/parse.node.test.ts` (RFC 4180 corpus, line mapping, sniffing).
- A pathological file with one huge unterminated quote parses in one pass and becomes one cell.
- Delimiter detection is a heuristic; a wrong guess is visible (one wide column or a changed summary) and the Raw view
  is one click away. There is no per-file override yet.

## Alternatives considered

- **Papa Parse / csv-parse:** MIT, mature, but a dependency for ~150 lines, and no source-line mapping.
- **Quoting for TSV with scan-ahead:** ambiguous and potentially quadratic; rejected for the no-quote convention.
- **Skipping blank lines as empty records:** matches RFC literally but shows ghost rows for files with blank separators.
