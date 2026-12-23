# 0874. Logs have a live view: rows, a filter, the end in sight

- **Status:** Accepted (revisit)
- **Date:** 2026-12-23
- **Tasks:** folio-d64.8
- **Builds on:** [ADR 0846](0846-append-aware-reload-and-follow-end.md) (append-aware reload, Follow end; its "logs have no rendered
  view" no longer holds), [ADR 0863](0863-the-table-view-limits-columns-and-cells.md), [ADR 0834](0834-change-highlights.md),
  [ADR 0872](0872-hold-updates-while-reading.md)

## Context

A person who watches an agent or a program reads its log in the source editor: no levels, no filter, and a `.jsonl` file is a wall of
JSON. ADR 0846 already adds only the new text to the editor's model and follows the end.

## Decision

1. **Formats.** `.log` (language `log`), `.jsonl` and `.ndjson` (language `jsonl`) are the new `FormatKind.Log`, with the same views and
   commands as CSV. They open in the view of `view.defaultMode` (Rendered unless changed), because the rows are what the formats are opened
   for; above `largeFile.previewThresholdBytes` they open in Raw, as every rendered format. Follow End is on by default for all three.
2. **No second reader.** The view is a function of the editor's model. It finds what the old and the new text share by comparing them, and
   reads on from there: added text costs the added lines, a half-written last line is read again when the rest comes, a rewritten or
   shortened text is read from the first line that differs. Hold Updates therefore holds the view: nothing reaches the model.
3. **Following** uses the host's `followEnd` flag. A view that shows the end goes on showing it, also with a filter on; scrolling up pauses
   it, and a button says so and goes back to the end. Without Follow End nothing scrolls. Added lines never move what is being read and
   leave the selection, the focus and opened rows alone.
4. **Levels of `.log` lines** are a guess from the first 160 characters, by fixed patterns; the rule that matches first in the line wins:
   `level=x`, a level in brackets, a whole word in capitals, `error:` at the start. Fatal and critical count as error. A line without a level
   and without a date or time at its start **continues the entry above it** (a stack trace): it is shown with an arrow and kept with that
   entry's level. Any other line has **no level**. A level filter leaves lines without a level out, says how many of those that fit the rest
   of the filter it left out, and "No level" shows just them.
5. **`.jsonl` rows** show time, level and message when common names hold them (a table in `jsonLine.ts`; pino's numbers are known), else the
   line as it is. Every line is an entry of its own. **Nothing shown is parsed and written again:** `JSON.parse` only says whether the line is
   valid, and the pretty print is the source's own tokens with line breaks, so big numbers, repeated keys and escapes stay. A line that is
   not valid is shown as text, marked "Text".
6. **Filters:** text is a case-insensitive substring of what is written or shown; no regular expressions. For `.jsonl` also a field (dots for
   nested objects) and a value: a string contains it, a number, `true`, `false` or `null` is written exactly so. The count reads "N of M
   lines". It is announced when the filter changes, not on every added line. The filter is kept per document while the page lives.
7. **Bounds.** Only the rows in view are elements. The index is five bytes per line; reading and filtering run in slices of 8 ms on the page
   and stop when the filter changes again. One list holds at most 500,000 rows, or fewer at a high zoom, because the browser cannot place
   more: the **last** ones are shown, the view says so, and a filter searches all lines. A row shows the first 1,000 characters; opening it
   shows 100,000, with a button for more.
8. **Untrusted text.** Every cell is set with `textContent`. Terminal codes are left out, other control characters are shown as pictures.
   There are no links.
9. **Access.** The rows are a `treegrid` with row counts; arrows, Page Up/Down, Home and End move, Enter, Right and Left open and close. A
   level is always a word, colour only repeats it. Find goes to the filter, because the find bar would see only the rows on screen; Find Next
   goes to the next match. Copy and Select All take the selected lines from the text, also those that are not elements.
10. **Follow Changes does not open logs.** It opens files whose format Folio knows, and was meant to leave build output alone.
11. **No Windows file association for `.jsonl` and `.ndjson`.** ADR 0839 lists its extensions one by one and `.jsonl` is not among them.
    `.log` stays as registered there. No new setting, bridge message or dependency.

## Consequences

- The display commands and `folio mcp` can open logs (they refused `.log`), and report the format `log`.
- "Supported files only" in the folder tree shows logs.
- A log that grows past the preview limit while it is shown changes to the notice; Raw goes on following it.
- A log restored with its tab opens at the end while Follow End is on, not where the reader was.
- The level rules can be wrong: `INFO handled ERROR page` is info, and a line of plain text after an error counts to it. The text is shown
  either way.
- One line is one step: a single line of several megabytes is read in one go (about 25 ms for 5 MB in Node on the development PC).

## Platforms

- **Logic:** the web layer (`src/Folio.Web/src/log/`); the formats and Follow End in ViewModels.
- **Platform services:** none.
- **macOS:** same.
- **iOS companion (iPhone, iPad):** the view can show a log the companion has the text of; the filter bar wraps on a narrow screen. Not tried.
- **Data and protocol:** nothing stored. The display protocol's `format` has the new value `log`.
- **Web layer:** no WebView2-specific API. `overflow: clip` and `:has()` need Safari 16; the CSS `zoom` of ADR 0734 is used as elsewhere.
- **Linux (later):** same.

## Alternatives considered

- **The table view:** made for sorting whole tables; a log needs a cheap append, virtual rows and a place that stays.
- **A worker:** the whole text would be copied to it on every write; 5 MB are read in under 0.2 s in slices.
- **Regular expression filters:** a slow pattern would stop the page, and the editor's find has them.
- **`JSON.parse` and `JSON.stringify` for the pretty print:** changes big numbers and drops repeated keys.

## References

- SPEC 3, 5.3, 5.10; folio-d64.8.
- WAI-ARIA treegrid pattern: https://www.w3.org/WAI/ARIA/apg/patterns/treegrid/
