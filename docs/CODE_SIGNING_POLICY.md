# Code signing policy

**Status: Folio releases are not code-signed yet.** Folio 0.9.0 and earlier are unsigned, so Windows SmartScreen warns when you run the installer (see the [README](../README.md#windows-will-warn-you-here-is-why)). The maintainer decided on 2026-12-12 to stay unsigned for now ([ADR 0818](decisions/0818-free-code-signing-through-signpath.md)). If Folio is ever signed through the free [SignPath Foundation](https://signpath.org) program for open-source projects, this page is the policy that will apply, and it will be updated on the day signing starts.

When signing is active, every signed release page will say:

> Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org)

The certificate is issued to SignPath Foundation, so Windows shows **SignPath Foundation** as the publisher.

## What is signed

Only files built from this repository's own source code, by the public [release workflow](../.github/workflows/release.yml) on GitHub Actions:

- `Folio-Setup.exe`, the installer you download;
- the programs it installs: `Folio.exe`, `folio.exe` (the command line) and `Folio.PreviewHandler.exe` (the Explorer preview), and Folio's own libraries.

Every signed file carries the product name **Folio** and the publisher **Folio contributors** in its file details. A test checks this ([FileMetadataTests](../tests/Folio.Architecture.Tests/FileMetadataTests.cs)).

Files made by other projects are not signed with this certificate. They are shipped as their authors publish them. This includes the .NET runtime (signed by Microsoft), the Velopack installer and update parts, and the open-source web libraries listed in [THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md). Folio uses the Microsoft Edge WebView2 Runtime that comes with Windows 11. It does not ship its own copy.

## Team roles

Folio has one maintainer, who holds every role:

| Role | Who | What it means |
|---|---|---|
| Committer and reviewer | [bbuehne](https://github.com/bbuehne) | Owns the repository. Reviews every pull request from anyone else before it is merged. |
| Approver | [bbuehne](https://github.com/bbuehne) | Approves each signing request by hand in SignPath, once per release. |

Most of Folio's code is written by AI coding agents that the maintainer runs in the maintainer's own repository ([How this was built](../README.md#how-this-was-built)). They are tools of the maintainer, not outside contributors. Their work goes through the same build, tests and checks as everything else.

The maintainer uses multi-factor authentication for GitHub and for SignPath.

## How a release is signed

1. The maintainer starts the release workflow on GitHub for a version.
2. The workflow builds Folio from the `main` branch and runs the tests. Publishing the release later tags that same commit.
3. The files are sent to SignPath, which checks that they came from this repository's workflow.
4. The maintainer approves the signing request in SignPath.
5. The signed files are uploaded as a draft release. The maintainer checks the draft and publishes it.

Nothing is signed without step 4. A signature confirms that the file is an automated build of the source in this repository. It is not a promise that the software has no bugs.

## Privacy

Folio sends no analytics or usage data and has no accounts. It goes online in exactly two cases, both described in the README's [Privacy section](../README.md#privacy):

- **Update check.** At start-up an installed Folio asks GitHub whether a newer release exists. It is on by default. The first-run Welcome window shows it, and you can turn it off there or in Settings > Updates and about.
- **Remote content in documents.** Only when you allow it, for all documents or for one.

Links you click open in your web browser. Crash reports and logs stay on your computer.

Folio displays documents with the Microsoft Edge WebView2 Runtime, which is part of Windows. Microsoft's privacy statement covers it.

## Reporting a problem

Security problems: see [SECURITY.md](../SECURITY.md). Anything else: [Issues](https://github.com/bbuehne/Folio/issues).
