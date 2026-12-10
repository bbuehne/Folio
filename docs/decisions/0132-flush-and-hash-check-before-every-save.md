# 0132. Every save first flushes the page and checks the LF hash

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09
- **Task:** folio-72m.22. Implements ARCHITECTURE 4.3.

## Decision

**What runs before a save**

`DocumentTabViewModel.SaveAsync` and `SaveAsAsync` call `SaveVerifier` before they encode anything. `SaveVerifier` is an internal hook that `BridgeSession` sets. It runs these steps:

1. Send `doc.flush`.
2. Wait until every `doc.changed` up to the reported version has reached Core. The wait is bounded by `FlushCatchUpTimeout`, 5 s.
3. If the page moved on during the wait, retry, up to 3 times.
4. Compare the page's `lfSha256` with Core's `ComputeLfNormalizedSha256()`.

**When the hashes differ**

- Do not save.
- Read the page with `doc.getText`.
- Apply its text to Core as one minimal edit. The editor wins (ARCHITECTURE 4.3). Lines outside the edit keep their own terminators.
- Show an error that tells the user to check the document and save again.
- Read-only documents are never changed from the page. They are reopened from Core instead.

**When the bridge cannot answer**

- If the flush fails for a reason other than cancellation (timeout, page error), the save is refused with an error.
- A save with no page, or before the page has opened the document, needs no flush. Core already has every edit.

## Consequences

- No save can write text the user did not see.
- A desynchronised page costs one refused save and an error, not data.
- Tests:
  - `BridgeSessionTests`: a mismatch blocks the save and takes the editor's text, and a page that always reports a wrong hash never saves.
  - `TabEditorTests`: real WebView2 edit, save byte-exact with mixed line endings, renderer crash before saving.
