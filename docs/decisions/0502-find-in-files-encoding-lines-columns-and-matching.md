# 0502. Find in Files: decode as the editor does; Monaco lines and UTF-16 columns; matching rules

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-y2u.4

## Context

A result is useful only if clicking it lands on the same text in the editor. The editor decodes with `DocumentCodec`
(BOM, UTF-16 without BOM, strict UTF-8, damaged UTF-8 shown lossily, Windows-1252; ADR 0034) and Monaco addresses text by
1-based line and 1-based column counted in UTF-16 code units, with line breaks at CRLF, CR and LF only.

## Decision

- **Decoding:** `DocumentCodec.TryDecodeText` (new, internal) runs the exact detection and decoding path of
  `DocumentCodec.Decode` (now shared in one private method) without the round-trip check or building a `TextDocument`.
  Read-only files (undecodable bytes) are searched in the same lossy text the editor shows. Files the editor refuses as
  binary are skipped. A test decodes every file of `fixtures/encoding` both ways and requires the same text and encoding.
- **Positions:** `SearchMatch.Line` and `Column` are 1-based; columns count UTF-16 code units after the BOM (a supplementary
  character such as an emoji counts 2, a tab 1); `EndLine`/`EndColumn` is the exclusive end, a Monaco range end. Line breaks:
  CRLF, CR, LF; U+2028, U+2029 and U+0085 are not line breaks here (Monaco's model treats them as unusual terminators, not as
  breaks, as far as known; not verified by a test in this task). `Length` is in UTF-16 code units.
- **Matching:**
  - Text mode: the pattern is escaped and matched over the whole text (it can never cross a line).
  - Regex mode (.NET syntax): matched line by line, so `^` and `$` mean line start and end, before a CR too, as in Monaco's
    find; lookarounds do not see neighbouring lines. A pattern that mentions a line break (`\n` or `\r`, escaped or literal)
    is matched over the whole text with `RegexOptions.Multiline` and may span lines (then `$` matches only before LF).
  - Case: `MatchCase` false means `RegexOptions.IgnoreCase | CultureInvariant`.
  - Whole word: the pattern is wrapped as `(?<!\w)(?:pattern)(?!\w)`; word characters are .NET `\w` (letters of any script,
    digits, connector punctuation such as `_`). Monaco's separators differ slightly for punctuation; for letters, digits and
    `_` they agree.
  - Zero-length matches (for example `x*`) are skipped.
- **Preview:** the match's line without its terminator, cut around the match when longer than 250 characters
  (`PreviewOffset`, `PreviewMatchStart`, `PreviewMatchLength` locate the highlight; ADR 0501).

## Consequences

- The panel opens `FullPath` and selects `(Line, Column)` to `(EndLine, EndColumn)` in Monaco with no conversion.
- If the editor's decoding changes, search follows automatically (shared code path).

## Alternatives considered

- **Decode with `Decode` itself:** also checks the round trip and builds line tables for a document never shown; twice the
  work per file for nothing.
- **Regex over the whole text with `Multiline` always:** `$` would not match before CR in CRLF files (.NET `$` matches before
  `\n` only), so `foo$` would miss every line of a Windows file.
- **Byte or code point columns:** would not match Monaco.

## References

- SPEC 5.3, 5.7; ADR 0034, 0501, 0503; ARCHITECTURE 4.6.
- Monaco positions in UTF-16 code units: the same unit the bridge edit protocol already uses (ADR 0015, `doc.changed` /
  `doc.applyEdits` ranges). Context7 (`/microsoft/monaco-editor`) was queried and returned nothing more specific.
- Tests: `tests/Folio.Core.Tests/Search/FindInFilesEngineTests.cs`, `SearchDecodingTests.cs`.
