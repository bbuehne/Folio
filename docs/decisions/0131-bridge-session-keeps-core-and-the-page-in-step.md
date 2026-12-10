# 0131. BridgeSession: how Core and the editor page stay in step

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09
- **Task:** folio-72m.22. Builds on ADR 0014, 0120, 0122, 0123 and 0124.

## Context

Each tab's page talks to its `DocumentTabViewModel` through the bridge. The rules for edits, versions, reloads and view state needed one owner. That owner must be unit-testable without WebView2, so it lives in `Folio.ViewModels/Editor/BridgeSession`.

## Decision

**Hello**

The hello reply carries:

- the theme (mode, the Windows accent, reduced motion);
- editor settings mapped from `FolioSettings` (`EditorHostContext.MapSettings`);
- the locale;
- `forwardedShortcuts`, built from the command registry's gestures (`EditorShortcuts`).

Gestures map to ADR 0123 chords, for example `Ctrl+S` becomes `Ctrl+KeyS`. Only gestures with Ctrl or Alt, or F-keys, are forwarded. Win chords are never forwarded.

Font family, tab size and insert-spaces are fixed defaults, because the settings schema has none yet.

**Open**

- `doc.open` is sent after every handshake. It carries Core's exact text and the ADR 0120 EOL rule (CRLF-dominant gives `crlf`, anything else gives `lf`).
- Its version is above any version the page has seen.
- It carries the restored view state:
  - the saved "monaco" blob in `TabViewState.Blobs`;
  - else one synthesized from the restored caret;
  - else the zoom only.

**Page edits**

- Each `doc.changed` is applied to Core as **one** `ApplyEdits` batch.
- The version is tracked from `baseVersion` and `version`.
- `origin: 'host'` events only advance the version (ADR 0122).
- User events that arrive while a host batch is pending are dropped. The page has rejected or reordered nothing; Core applies its own batch, and the echo follows.
- A `baseVersion` that does not match is out of step. The page is reopened from Core.

**Core changes (revert, later reload)**

- A Core text change goes to the page as one minimal `doc.applyEdits`: the common prefix and suffix are kept, and only the middle is replaced. It uses `keepScroll` and expects the host echo.
- A conflict, or a reply with no echo, reopens the page from Core.

**Errors from the page**

- `error.report` and `log.write` go to the log.
- After an `error.report`, the session flushes the page and compares the LF hash with Core. If they differ, the page is reopened from Core.

**View state**

- `view.state` updates `TabViewState`: caret line and column, first visible line, and the "monaco" blob as JSON.
- The status bar binds to the caret: "Ln X, Col Y".

**Reveal and commands**

- A `PendingRevealLine` is sent as `view.reveal` once the page has opened the document, then cleared.
- `command.invoke` runs the registry command.

**Pushes**

Theme and settings changes are pushed as `theme.changed` and `settings.changed`.

## Consequences

- Core stays the source of truth for text, EOLs and encoding. The page is a view that can always be rebuilt.
- Every recovery path is "reopen from Core", except a save mismatch (ADR 0132), where the editor wins.
- Unit tests in `tests/Folio.ViewModels.Tests/Editor/BridgeSessionTests.cs` run the session against a scripted page over a real `BridgeEndpoint`.
