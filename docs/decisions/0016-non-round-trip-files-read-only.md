# 0016. Files that do not round-trip open read-only

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 5.3 says never change a file except for the user's edits. A file with
invalid byte sequences, or in an encoding Folio does not support, decodes
lossily: saving it would silently change bytes the user never touched. The
spec does not say what to do with such files.

## Decision

After decoding, Core re-encodes the buffer with the detected encoding, BOM and
line terminators and compares the result to the original bytes. If they differ,
the document opens **read-only** with a notice explaining why ("This file
contains bytes Folio cannot preserve; editing is disabled"). Save As to a
chosen encoding remains available as an explicit user action.

Which non-Unicode encodings Folio supports was decided in folio-72m.1: ADR 0034 (Windows-1252 fallback).

## Consequences

- Folio can never corrupt such a file by accident.
- Users cannot edit these files in place; they see why and can convert them
  explicitly.
- Costs one extra encode and compare per open, done off the UI thread. For
  50 MB files this must be measured (M8).

## Alternatives considered

- **Open editable with replacement characters:** silent data loss on save,
  violates SPEC 5.3.
- **Refuse to open:** worse than read-only for a viewer.
- **Keep raw bytes for undecodable spans and splice on save:** complex; maybe
  later if read-only proves annoying.

## References

- SPEC 5.3, 4 (binary files refused separately)
- ARCHITECTURE 4.2, section 11 item 3
- Beads: folio-72m.1
