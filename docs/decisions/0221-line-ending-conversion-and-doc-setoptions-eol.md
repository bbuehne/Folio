# 0221. Line-ending conversion and the page's model EOL

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.16.

## Context

Core documents keep every original terminator verbatim and the page edits an LF-normalized view of the same lines (ADR 0049).
Mixed line endings must be preserved untouched unless the user asks otherwise.

## Decision

- `Change Line Endings` (`lineEnding.change`, plus `lineEnding.lf` and `lineEnding.crlf`) converts every terminator to LF or
  CRLF in one explicit edit (cause `LineEndingsChanged`). Already uniform in that style is a no-op. A mixed document asks for
  confirmation first. CR is not offered as a target. Not available on read-only documents. A document with no line breaks
  just records the preferred style (bytes are identical, so it stays clean). Converting back to the original makes a uniform file
  clean again, because dirty state compares text and encoding with the baseline.
- No text edit goes to the page (it holds the same lines). A small protocol addition keeps its Monaco model in step so typed
  breaks and pastes use the new style: `doc.setOptions` gained optional `eol` (`lf`/`crlf`), handled with `model.setEOL`. The
  page ignores the resulting `isEolChange` content event. `setEOL` is not on Monaco's undo stack; Revert restores the document.
- Chosen over reopening the document (`doc.open`) because that would lose the page's undo history. Generated bridge files and a
  golden (`doc.setOptions.event.eol.json`) follow the BridgeGen flow.

## Consequences

Ctrl+Z does not undo a line-ending change (use Revert or convert back). Revisit if the page gets an undoable EOL edit.
