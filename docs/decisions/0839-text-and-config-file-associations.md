# 0839. Text and config file associations

- **Status:** Accepted (revisit)
- **Date:** 2026-12-18
- **Tasks:** folio-a0n (folio-a0n.1 association, folio-a0n.2 history exclusions, folio-a0n.3 growing logs)
- **Builds on:** [ADR 0720](0720-per-user-file-associations-and-open-with-folio.md) (per-user associations, never the default),
  [ADR 0735](0735-make-folio-the-default-through-windows-own-ui.md) (capable application), [ADR 0730](0730-icons-and-product-art.md)
  (type icons), [ADR 0828](0828-tex-file-association-toggle-returns.md) (the third type), [ADR 0833](0833-local-history.md),
  [ADR 0838](0838-per-tab-watch-mode.md)

## Context

The owner (2026-12-18) wants standard text files openable from Explorer. Folio already opens any text file from File > Open, drag
and drop and the command line (an editor-only tab, `FormatInfo`; UTF-8, UTF-16 and Windows-1252 are read and preserved), but
Explorer offers Folio only for Markdown, HTML and LaTeX. Owner decision **q51**: register `.txt`, `.log` and common config/data
files: `.json`, `.yaml`, `.toml`, `.ini`, `.xml`.

## Decision

1. **A fourth file type, "Text and config files".** ProgID `Folio.Text`, type name "Text document", icon `Text.ico` (new, in the
   style of the other type icons), extensions `.txt`, `.log`, `.json`, `.yaml`, `.yml`, `.toml`, `.ini`, `.xml`. `.yml` is included
   because it is the same format as `.yaml` and registering one spelling without the other would surprise. It registers exactly as
   the others (ADR 0720/0735): ProgID with `DefaultIcon` and `shell\open\command`, `.ext\OpenWithProgids\Folio.Text`, the
   `SystemFileAssociations\.ext\shell\Folio.Open` verb and the capabilities entry. Never the extension's default value, never
   `UserChoice`; unregistering removes only Folio's values and prunes keys that became empty.
2. **Setting `fileAssociations.text`, default off**, a Settings > Files checkbox beside the other three, and a first-run Welcome
   choice only if the Welcome page already lists each type (follow ADR 0731 as it stands). The "Make Folio the default?" offer
   (`askToMakeDefault`) stays Markdown-only: Folio does not ask to become the app for system-wide text and config files.
3. **Not registered, on purpose:** scripts and other text Windows runs on double-click (`.bat`, `.cmd`, `.ps1`, `.vbs`, `.js`,
   `.reg`), `.rtf`, `.url`, `.svg`, `.env`, key and certificate files. Folio still opens them from inside the app; it just does not
   put itself in their Explorer menus.
4. **No Explorer preview handler** for these types: Windows already previews plain text, and Folio's preview handler (ADR 0740 family)
   exists to render Markdown/HTML.
5. **Large and growing logs.** A `.log` that is too large opens with the existing size limit notice (no hang). A log that grows
   constantly in a Live tab rereads the whole file on each write (rate-limited by `MinReloadInterval`); a "follow the end" view is a
   separate task, not a precondition for the association.
6. **Secrets and local history.** Opening a secret file (`.env`, `*.pem`, `*.key`, `id_rsa`, ...) would otherwise copy it into local
   history for 30 days. A separate task adds a built-in list of file-name patterns local history never records (shown in Settings,
   with the reason). It is independent of this association.

## Consequences

- Turning the toggle on never changes what double-click does until the user chooses Folio in Windows (as for the other types).
- Folio appears in "Open with" for very common types (`.txt`, `.json`, `.xml`); this is the owner's choice and is off by default.
- Tests: registration and unregistration snapshots for the new type with other apps' keys present, the setting round trip, the
  Settings row, the uninstall hook unregistering it, and the "make default" offer not including it.
