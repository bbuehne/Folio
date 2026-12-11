# 0704. Releases are unsigned for now; how code signing plugs in

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11

## Context

SPEC M7 allows "signed-or-unsigned release build documented". No code-signing certificate or signing account exists, and
obtaining one needs the owner (cost, identity verification). Velopack calls signing "very recommended (but not
required)"; `vpk pack` signs every binary and the installer when given `--signParams` (signtool parameters),
`--signTemplate` (any command with `{{file}}`) or `--azureTrustedSignFile` (Azure Trusted Signing metadata). Without
them it warns ("414 file(s) will not be signed") and packs anyway.

## Decision

- Releases are **unsigned** until the owner provides signing. `Pack-Folio.ps1` prints a warning when no signing is
  configured; it already accepts `-SignParams` and `-AzureTrustedSignFile` and passes them to vpk.
- No certificate, account or secret is created or stored by this work.

## Consequences

- Windows SmartScreen shows "Windows protected your PC" for the downloaded Setup.exe until the file builds reputation;
  users click "More info" > "Run anyway". Some browsers and corporate policies (AppLocker, WDAC, Smart App Control) may
  block unsigned installers outright. RELEASING.md tells users what they will see.
- To sign later: (1) buy an OV/EV certificate or set up Azure Trusted Signing; (2) for the release workflow, store the
  credentials as GitHub Actions secrets (or use OIDC for Azure) and add `-AzureTrustedSignFile` or `-SignParams` with a
  timestamp server (`/tr ... /td sha256 /fd sha256`); (3) every binary and Setup.exe are then signed by vpk.
  Signing changes nothing for already installed copies.

## Alternatives considered

- **Self-signed certificate:** does not satisfy SmartScreen and teaches users to trust anything.

## References

- SPEC 7 (M7); ADR 0009, 0700, 0705; Beads folio-4x5.1
- https://docs.velopack.io/packaging/signing
