# 0050. Settings schema: sections, defaults, versioning, additive growth

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 4.1, 5.1, 5.3, 5.4, 5.6, 5.9 and 5.10 name settings but not their JSON shape, ranges or
some defaults. Core owns the schema (SPEC 5.10). Later milestones add settings, so adding one must
not need a file migration.

## Decision

- File: `settings.json` (path from `AppPaths.SettingsFile`). Immutable record `FolioSettings` plus
  nested section records. Every key is optional; a file holds only what the user changed.
- Key layout (JSON, camelCase) and defaults:

| Key | Default | Valid |
|---|---|---|
| `schemaVersion` | 1 (missing = 0) | integer >= 0 |
| `theme` | `"system"` | system, light, dark (case-insensitive) |
| `autoReloadWhenClean` | true (SPEC 5.4) | bool |
| `hotExit` | true (SPEC 5.1) | bool |
| `autosave.enabled` / `autosave.delayMs` | false (SPEC 5.3) / 1000 | bool / 250..600000 |
| `markdown.allowRemoteContent` | false (blocked, SPEC 4.1) | bool |
| `markdown.customCss` | true (ADR 0271; added in M2, no migration) | bool |
| `html.scriptsEnabledByDefault` | true (SPEC 5.6) | bool |
| `editor.wordWrap` / `minimap` / `lineNumbers` | true / false / true | bool |
| `editor.fontSize` / `editor.zoom` | 14 / 1.0 | int 6..72 / number 0.25..5 |
| `largeFile.previewThresholdBytes` | 5242880 (5 MiB) | integer 65536..2^40 |
| `fileAssociations.markdown` / `html` / `latex` | false | bool (stored only; registration is M7) |

- The wordWrap, minimap, lineNumbers, fontSize, zoom, delay and threshold defaults and ranges are
  judgment calls (SPEC gives none); the owner may retune them without a migration because they are
  only defaults.
- One descriptor per key in `SettingsSchema` (path, getter, setter, parser, writer). Adding a setting
  = one record property with a default + one descriptor line. Old files stay valid.
- `schemaVersion` + `SettingsMigration(FromVersion, Apply)` chain: each step edits the JSON tree from
  N to N+1 before values are read. The shipped chain has one step, 0 to 1, which changes nothing
  (files without a version are v0 and already use the v1 layout). The mechanism is tested with a
  synthetic, invented v0 layout; Folio never shipped a real v0. A file with a newer version is read
  best effort (Info diagnostic) and its version is not lowered on write. A missing step or a throwing
  step is a file-level error: last good settings stay, the file is untouched.
- A custom-CSS setting is not included: SPEC 4.1 uses "drop a CSS file in the settings folder"
  (`AppPaths.StylesDirectory`), which needs no key.

## Consequences

- Tasks that need a new setting (Monaco wiring, themes, hot exit, M7 associations) add one property
  and one descriptor line in Core.
- Validation is per key: a bad value uses its default and yields a `SettingsDiagnostic`; it never throws.

## Alternatives considered

- **`System.Text.Json` source-generated deserialization into the records:** one all-or-nothing parse,
  so one bad key would reject the file; and writing back would drop unknown keys. Per-key reads
  through `JsonNode` give the required behaviour.
- **Flat keys only:** simpler, but the settings UI needs sections and flat names grow unwieldy.

## References

- SPEC 4.1, 5.1, 5.3, 5.4, 5.6, 5.9, 5.10; ARCHITECTURE 8; ADR 0026; Beads folio-72m.2
- https://learn.microsoft.com/en-us/dotnet/api/system.text.json.nodes.jsonnode.parse
