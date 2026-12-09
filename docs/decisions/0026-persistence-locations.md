# 0026. Persistence: settings roaming, state and caches local, one override for tests

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 5.1 and 5.10 need settings, custom CSS, session, recent files, hot-exit
buffers, logs, crash reports and caches. SPEC 4.1 mentions a "settings folder"
for custom CSS. Tests and the screenshot harness (SPEC 8.2) must never touch the
user's real data. Velopack's docs recommend roaming AppData for settings that
must survive updates and uninstall, and delete `%LocalAppData%\{packId}` on
uninstall (ADR 0010).

## Decision

| Data | Location |
|---|---|
| `settings.json` | `%APPDATA%\Folio\settings.json` |
| Custom CSS | `%APPDATA%\Folio\styles\*.css` (sent via the bridge, never mapped as a host) |
| Session | `%LOCALAPPDATA%\Folio\State\session.json` |
| Recent files/folders | `%LOCALAPPDATA%\Folio\State\recent.json` |
| Hot-exit buffers | `%LOCALAPPDATA%\Folio\HotExit\` (file layout refined by ADR 0080: one `<sha256>.fhx` per buffer) |
| Logs, crash reports | `%LOCALAPPDATA%\Folio\Logs\`, `...\Crash\` |
| WebView2 data, Tectonic | `%LOCALAPPDATA%\Folio\Cache\WebView2\{App,UserContent}`, `...\Cache\Tectonic\` |

- Core's `AppPaths` is the only code that knows these paths.
- `--data-dir <path>` or `FOLIO_DATA_DIR` redirects both roots to
  `<path>\roaming` and `<path>\local`. FlaUI tests and Folio.Snap always use it.
- Hot-exit writes: temp file, flush, rename; debounced about 1 s after the last
  edit and on shutdown.

## Consequences

- Machine-specific paths and large buffers do not roam.
- Everything under `Cache` is regenerable and is the only thing the uninstall
  hook deletes (ADR 0010).
- Dev builds share data paths with installed builds; developers use
  `--data-dir` to keep them apart.

## Alternatives considered

- **Everything in `%LOCALAPPDATA%`:** settings would not roam; acceptable but
  loses a cheap benefit.
- **Data next to the exe:** lost on Velopack update (`current\` is replaced).

## References

- SPEC 4.1, 5.1, 5.10, 8.2
- ARCHITECTURE 8, section 11 item 13; ADR 0010, 0013, 0020
- Beads: folio-72m.2 (settings), folio-72m.4 (session and hot exit), folio-72m.3 (recent), folio-72m.6 (logging)
- Velopack preserved files: https://docs.velopack.io/integrating/preserved-files
- Environment.SpecialFolder: https://learn.microsoft.com/en-us/dotnet/api/system.environment.specialfolder
