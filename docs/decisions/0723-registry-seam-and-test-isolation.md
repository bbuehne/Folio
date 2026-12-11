# 0723. Registry writes go through a seam; tests never reach the real hive

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11

## Context

Associations and PATH are written to `HKCU`. A test or an automation run that wrote `Software\Classes`, `Environment` or
`UserChoice` of the developer's machine, even briefly, could change what their files open with or break their PATH.

## Decision

- `Folio.Core.Integration.IRegistryAccess` (get/set/delete value, key exists/empty, delete tree; raw unexpanded values;
  types REG_SZ, REG_EXPAND_SZ, REG_NONE; anything else is read as `Other` and never written). All integration code takes
  it; key paths are relative to its root.
- `WindowsRegistryAccess` (Core, `[SupportedOSPlatform("windows")]`, `Microsoft.Win32.Registry` from the shared
  framework, no package) has two factories only: `CurrentUser()` (HKCU itself), used only by the installed app's hooks
  and the settings follower; and `ForTests(name)`, rooted at `HKCU\Software\Folio.Tests\<name>`, whose name must be a single
  key name, whose relative paths cannot contain `..` or a leading backslash, and whose `DeleteTestRoot()` removes it (and
  refuses on `CurrentUser()`).
- Core tests: an in-memory registry for the logic (snapshot comparisons), plus the real adapter against a per-test
  `Folio.Tests\<guid>` root created and deleted by the test.
- `IShellChangeNotifier` is the seam for `SHChangeNotify` and the `WM_SETTINGCHANGE` broadcast; tests use a recorder.
- The running app writes only when `ShellIntegrationPolicy.FollowsSettings` is true (installed layout, no data-dir
  override, no `--automation`; ADR 0724), so UI tests and Folio.Snap, which run dev builds with `--data-dir`, never do.

## Consequences

- Everything Folio does to the registry is unit tested without touching real associations or PATH. What Explorer and
  terminals make of it needs a real install (RELEASING.md manual checks).

## References

- ADR 0026, 0700, 0720, 0722, 0724; Beads folio-4x5.2, folio-4x5.3
