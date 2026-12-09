# 0034. Encoding detection, binary refusal, Windows-1252 fallback and the line model

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 5.3 requires UTF-8 with/without BOM and UTF-16 to be preserved exactly,
SPEC 4 says binary files are refused politely, and ADR 0016 makes files that
do not round-trip read-only but left open which non-Unicode encodings Folio
supports. ADR 0015 keeps per-line terminators in Core but did not fix how
they are stored, which EOL inserted breaks get, or how the flush hash is computed.

## Decision

Detection (`DocumentCodec.Decode`), in order:

1. **BOM:** UTF-32 LE (only if the length is a multiple of 4), UTF-32 BE, UTF-8, UTF-16 LE, UTF-16 BE.
2. **No BOM, contains NUL bytes:** UTF-16 without BOM only if the length is
   even, at least 90% of NULs share one parity, and those NULs are at least a
   third of the code units; otherwise **binary**.
3. **No BOM, no NUL:** strict UTF-8. If invalid but it contains at least one
   valid multi-byte sequence, open as **UTF-8 read-only** (readable text,
   U+FFFD for the bad bytes). Otherwise **Windows-1252** (fixed, not the system
   ANSI code page, so results do not depend on the machine).
4. After decoding, **binary** if the text has U+0000, or at least 8 and more
   than 2% of the first 64 Ki chars are C0 controls other than TAB, LF, VT, FF, CR, ESC.
5. Strict decoders throw on invalid input; failure gives `InvalidEncodedData`
   (read-only, lossy text). Every editable document is then re-encoded in
   64 KiB chunks and compared to the file; a mismatch gives `NotRoundTrippable`.

Windows-1252 comes from `CodePagesEncodingProvider` (in the .NET shared
framework, no package). Its five undefined bytes decode to U+0081 etc. and
round-trip (tested), so such files stay editable. A character the encoding
cannot hold makes the save throw `DocumentEncodingException` with its line
and column; nothing is written. `ConvertEncoding` is the explicit conversion
ADR 0016 allows, including from a read-only document.

Model (`TextDocument`): the decoded text **with every original terminator
verbatim** plus an explicit array of line starts. Encoding the text gives the
file back byte for byte. Structure is never re-parsed after edits, so a lone
CR next to a following line's LF stays two lines, matching Monaco. Line breaks
inside edit text become `NewLineEnding`: the file's most common terminator
(ties: CRLF, then LF, then CR), LF for files with none (`DocumentLoadOptions`
can change that default). Edit ranges in a batch all refer to the snapshot
before the batch and must not overlap. `ComputeLfNormalizedSha256` hashes the
UTF-8 of the text with all terminators as `\n`, lone surrogates as U+FFFD
(what `TextEncoder` does in the page).

## Consequences

- Mostly-CJK UTF-16 files without a BOM are refused as binary, and UTF-32
  without a BOM is not detected. Both are rare.
- A file in another legacy code page (Shift-JIS, 1251) usually opens as
  Windows-1252 mojibake. It still saves byte-exact, because untouched bytes
  round-trip; only typed characters are in 1252.
- Edits copy the whole text once per batch (about 30 ms at 50 MB). A rope or
  piece table can replace the string later without changing the public API.
- The bridge task (folio-7aq.1) maps `doc.changed` to `TextEdit` and must
  confirm Monaco's change ranges are relative to the pre-change model; it
  computes the page-side hash as UTF-8 of `getValue()` with LF.

## Alternatives considered

- **System ANSI code page:** machine-dependent; on UTF-8 ACP systems it is UTF-8 again.
- **Open non-UTF-8 files read-only:** safe but needlessly blocks editing old files.
- **Store lines as separate strings:** about twice the memory for large files.
- **Re-derive lines from the text after each edit:** a lone CR and the next
  line's LF would merge into one CRLF line and drift from Monaco.

## References

- SPEC 4, 5.3, 5.10; ARCHITECTURE 4.2, 4.5; ADR 0015, 0016, 0031
- Beads: folio-72m.1, folio-7aq.1
- CodePagesEncodingProvider: https://learn.microsoft.com/en-us/dotnet/api/system.text.codepagesencodingprovider
- UTF8Encoding(bool, bool): https://learn.microsoft.com/en-us/dotnet/api/system.text.utf8encoding.-ctor
- UnicodeEncoding(bool, bool, bool): https://learn.microsoft.com/en-us/dotnet/api/system.text.unicodeencoding.-ctor
