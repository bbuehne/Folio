# 0701. Package self-contained win-x64; WebView2 through Velopack's bootstrapper

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11

## Context

Folio needs the .NET 10 Desktop Runtime and the WebView2 Evergreen Runtime. SPEC 5.9 and ADR 0009 want a per-user
install without elevation. Velopack's `--framework` bootstraps prerequisites before install (`net10.0-x64-desktop`,
`webview2`, ...) and warns not to combine a self-contained app with a .NET `--framework` entry. The .NET Desktop
Runtime installer installs machine-wide under Program Files, which needs administrator rights (general knowledge, not
re-checked against a current Microsoft page). The WebView2 Evergreen bootstrapper installs per user when not elevated
and is preinstalled on Windows 11 (Microsoft's WebView2 distribution docs; not re-checked today).

Measured on the first local package (version 0.0.1-local, 2026-12-11): publish folder 166,045,064 bytes in 675 files
(including the framework's 13 localized resource folders, now dropped, see below); full nupkg 73,409,956 bytes; portable
zip 73,408,922 bytes; Setup.exe 80,924,068 bytes. With English-only resources: publish 157,363,744 bytes in 519 files, full nupkg 69,940,782,
portable zip 69,939,748, Setup.exe 77,454,894 bytes.

## Decision

- `dotnet publish -c Release -r win-x64 --self-contained true` (no ReadyToRun, no PDBs,
  `SatelliteResourceLanguages=en` because the UI is English only). Trimming is not used (WPF does not support it).
- `vpk pack --framework webview2`: Setup.exe installs WebView2 only if missing. No .NET prerequisite.
- x64 only for now; arm64 would be a second runtime and package (not built, no test hardware).

## Consequences

- Installing needs no administrator rights when WebView2 is present (always on Windows 11); the app runs the .NET build
  it was tested with. .NET security fixes reach users only through a Folio release: each .NET patch Tuesday that
  touches the desktop runtime means a Folio release (RELEASING.md).
- Downloads are about 70-80 MB; Velopack delta packages keep later updates small.
- Not verified: the WebView2 bootstrap on a machine without WebView2 (needs a clean VM).

## Alternatives considered

- **Framework-dependent + `--framework net10.0-x64-desktop,webview2`:** smaller package, but the runtime install needs
  elevation, which breaks the per-user, no-admin install.
- **Bundling the WebView2 Fixed Version runtime:** about 150 MB more and Folio would have to ship its security updates.

## References

- SPEC 2, 5.9, 7 (M7); ADR 0009, 0700; Beads folio-4x5.1
- https://docs.velopack.io/packaging/bootstrapping
- https://learn.microsoft.com/microsoft-edge/webview2/concepts/distribution
