# 0376. Folio.Snap: per-shot settings and afterLoad steps driven through UI Automation; Snap becomes net10.0-windows

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.10 (child of the M3 gate, folio-e33.9). Builds on ADR 0113 (Snap), 0114 (no-activate), 0110-0112 (automation channel).

## Context

The M3 gate needs screenshots of states that only exist after another program changes a file while Folio shows it (changed-on-disk banner,
diverged banner, deleted banner, background-tab marker, diff view, reload highlight). Snap could open files and capture, nothing more. The
automation channel has no command to click, select a tab or edit text, and the restored window of a seeded session has an id Snap cannot learn
(`OpenWindow` always creates a new window, and a path already open elsewhere is only activated there), so a seeded hot-exit buffer cannot be
captured.

## Decision

- **Manifest additions** (README, validated at parse time with messages naming shot, step number and kind): per shot `settings` (flat dotted keys
  from a short allowlist, written to the shot's own settings file) and `afterLoad` steps: `writeFile`, `editFile`, `deleteFile`, `waitElement`,
  `invoke`, `selectTab`, `waitRendered`. A shot with either runs in **one Folio process per theme** with its own data directory and its own copy
  of the inputs: the steps change files and app state, and settings are read at startup.
- **Files change like an agent saves** (temporary file in the same folder, then a rename over the target) and only inside the shot's temp input
  folder. `editFile` needs its text exactly once and keeps BOM and line endings, so a shot can start from a fixture instead of embedding a copy.
- **UI Automation through FlaUI** (already approved and pinned for the UI tests, MIT, in THIRD_PARTY_NOTICES) from a new `UiaDriver`. Patterns only
  (Invoke, SelectionItem), no real input, so no focus is taken. Search follows the UIA search rule of the UI tests: children-only, breadth-first,
  the WPF search never enters the WebView2. `inPage: true` opts into a bounded breadth-first walk of the page (never into `folio-editor`, stops at the
  first match) because the diff view and the "What changed" bar exist only there and are the only deterministic signals that they appeared.
  A timeout lists the names and AutomationIds the last search saw.
- **Unsaved text without typing:** invoke the status bar's line-ending picker (LF to CRLF). It marks the tab unsaved and changes no text; the line diff
  ignores terminators (ADR 0350). The seeded-buffer route was tried on paper and rejected (Context).
- **Quit, not close**, at the end of such a shot, so a tab with unsaved text does not raise the save prompt; hot exit keeps it in the temp data dir.
- **Timing:** every wait is a condition with a timeout. The only inherently timed shot is the reload highlight (1.8 s fade, ADR 0353): it waits for the
  "What changed" bar and render-complete, then captures; documented as timing-dependent in README and the manifest.
- **Project layout:** Folio.Snap moves from `net10.0` to `net10.0-windows`, because FlaUI targets Windows only. Snap is a tool, not one of the layered
  projects (SPEC 3), and nothing references it except the tests. Its manifest tests moved from `Folio.Core.Tests` (net10.0, cannot reference a windows
  project) to the new `tests/Folio.Snap.Tests` (net10.0-windows), unchanged apart from namespace, plus new tests for settings, steps and file steps.

## Consequences

- A run of the M3 manifest starts Folio 12 times (6 shots x 2 themes); about a minute and a half on the development machine.
- The allowlist of settings is a second place that names settings keys; a test writes every allowed key through Core's `SettingsStore` and requires no
  diagnostics, and a run re-reads the written file the same way.
- `invoke` and `waitElement` depend on AutomationIds and on Chromium exposing aria-labels as names; renaming either breaks a shot (it fails loudly, with
  what was seen), not silently.
- Not done: a way to type into the editor, so shots with edited text beyond the line ending are not possible; a "Keep mine" / "Reload" shot after the
  action would need a step list that clicks them (possible with `invoke`, not in the M3 set).
