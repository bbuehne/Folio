# 0405. "Disable scripts" is per document and per session; only a difference from the global default is stored

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7kw.6

## Context

SPEC 5.6: scripts on by default, with a per-document toggle and a global default (`html.scriptsEnabledByDefault`, which
already existed). SPEC does not say whether the toggle survives a restart.

## Decision

- A "Disable scripts" check box sits in the bar above the rendered view, beside Reload. It sets
  `DocumentTabViewModel.HtmlScriptsOverride`: null follows the setting, true or false is this document's choice.
- A choice **equal to the current default is stored as null**, so changing the setting later applies again to that tab.
- The override is **not saved with the session** (like `RemoteContentAllowed`). A restored tab follows the setting.
  *Superseded by the addendum below (folio-7kw.8): the override is now kept with the session.*
- Changing it reloads the view with `IsScriptEnabled` and the CSP's `allow-scripts` changed together.

## Consequences

- Tested: `HtmlPreviewSessionTests` (storage rule, live default), `HtmlPreviewTests` (scripts run, then do not, then run
  again in a real WebView2), and the FlaUI smoke test `HtmlPreviewUiTests` (toggle through UIA in Folio.exe).
- A user who disabled scripts for one document must do it again after a restart. Revisit if the owner wants it remembered.

## Addendum (folio-7kw.8, 2026-12-20): the choice is kept with the session

A user who disabled scripts for one page lost that choice on hot exit or restart, and Print (ADR 0849, owner q61), which
follows the same choice, printed the page with scripts again. The choice is now part of the session.

- **Stored data.** Each tab in `session.json` gets an optional boolean `"htmlScripts"`: `true` runs scripts, `false` does
  not, `null` or absent follows `html.scriptsEnabledByDefault`. Core: `SessionTab.HtmlScriptsOverride` and
  `TabSnapshot.HtmlScriptsOverride` (`bool?`), written by `SessionJson.TabToJson`, read by `SessionJson.ReadTab`.
- **Compatibility.** `schemaVersion` stays 1, following the pattern of `"color"`, `"watchMode"` and `"workspaceRoot"`:
  an optional field the reader ignores when absent. A file from an older Folio has no field and restores with no choice
  (the tab follows the setting). A value that is not a JSON boolean is read as no choice; the tab itself is kept. An older
  Folio reading a newer file ignores the unknown field (the reader ignores unknown fields; it does not keep them on rewrite,
  so going back to an older Folio and then forward again drops the choice once, as it does for `"watchMode"`).
- **HTML tabs only.** `SessionCoordinator` writes the override only when the tab's format is HTML and applies it on restore
  only to HTML tabs, before the tab's HTML view exists, so the first load of the view and Print follow it. A change to the
  override schedules a session write like a change of watch mode or color.
- The storage rule above is unchanged: a choice equal to the current default is stored as null, so a later change of the
  setting still applies to that tab after a restart.
- `RemoteContentAllowed` ("Load for this document", ADR 0404) stays session-only; this addendum does not change it.

**Platforms:** same everywhere. The choice is a JSON boolean in the OS-neutral session file, keyed to the tab like
`"watchMode"`; no platform service is involved. A macOS or iOS port reads and writes the same field.

**Tested:** `SessionHtmlScriptsTests` (Core: round trip of true, false and null for clean and dirty tabs, schema unchanged;
a schema-1 session file written as before folio-7kw.8, without the field, restores every tab with no choice; a non-boolean
value restores no choice), `HtmlScriptsSessionTests` (ViewModels: only HTML tabs are stored, a change is a session change,
a restored tab gets its choice and its `HtmlPreviewSession` loads with scripts on or off accordingly, an older session follows
the setting).

## References

- SPEC 5.6, 7 (settings).
- ADR 0080 (session file), ADR 0838 (watch mode, the same optional-field pattern), ADR 0849 (Print follows the choice).
