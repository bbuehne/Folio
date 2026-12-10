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
- Changing it reloads the view with `IsScriptEnabled` and the CSP's `allow-scripts` changed together.

## Consequences

- Tested: `HtmlPreviewSessionTests` (storage rule, live default), `HtmlPreviewTests` (scripts run, then do not, then run
  again in a real WebView2), and the FlaUI smoke test `HtmlPreviewUiTests` (toggle through UIA in Folio.exe).
- A user who disabled scripts for one document must do it again after a restart. Revisit if the owner wants it remembered.

## References

- SPEC 5.6, 7 (settings).
