# 0818. Free code signing through the SignPath Foundation

- Status: On hold (owner, 2026-12-12: stay unsigned)
- Date: 2026-12-12
- Beads: folio-uuf
- Amends: ADR 0704 (launch unsigned)

## Context

Folio 0.9.0 shipped unsigned (owner decision q25, ADR 0704), so SmartScreen warns. Since 2024 no certificate removes the warning at once: SmartScreen builds reputation per file, and EV certificates no longer skip it. Signing still replaces "Unknown publisher" with a named publisher and lets reputation build. The owner decided (2026-12-12) not to pay for signing a free tool. Paid routes (Azure Artifact Signing, about USD 10 a month; a CA certificate, about USD 300-500 a year) are therefore out.

## Decision

Apply to the SignPath Foundation's free program for open-source projects. Prepare what its terms ask for before applying:

- a code signing policy page (docs/CODE_SIGNING_POLICY.md) linked from the README home page, with team roles, the signing steps and a privacy section;
- the same product name (Folio) and publisher (Folio contributors) on every shipped file, set once in src/Directory.Build.props and checked by FileMetadataTests, so SignPath's metadata restrictions can require Product = Folio;
- README privacy additions (crash reports and logs stay local, WebView2 is part of Windows).

The policy page says plainly that releases are not signed yet; it gets updated the day signing starts.

## Consequences

- Windows will show **SignPath Foundation**, not the project, as the publisher.
- Every release needs a manual approval in SignPath by the maintainer.
- The release workflow must be changed after acceptance. Velopack signs files during `vpk pack` with a sign command, while SignPath signs asynchronously through its own service with origin verification. The likely order is: sign the published files, pack without signing, then sign Folio-Setup.exe. This is not designed or tested yet.
- SignPath may in future require that signed packages contain only signed files; Velopack's own parts are not signed by their authors.
- Revisit if SignPath declines, or if its terms (marked draft) change.

## Update 2026-12-12

After the winget findings (ADR 0819: winget marks downloads, so it does not avoid SmartScreen), the owner decided to stay unsigned and not apply to SignPath for now. The preparation stays: the policy page (status changed to say so) and the single product name on every shipped file. Revisit if users report the warning as a real obstacle.
