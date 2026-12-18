# 0842. Platform targets: macOS desktop and an iOS companion; every feature states its platforms

- **Status:** Accepted
- **Date:** 2026-12-18
- **Decided by:** the owner, after `docs/design/platform-ports.md`
- **Builds on:** [ADR 0841](0841-extensions-are-out-of-process-connectors.md) (connectors, transport-neutral protocol)

## Context

With the two-way link to Claude sessions (concept `docs/design/claude-session-bridge.md`), Folio has two roles: watching the
files agents change (needs the machine the agents run on) and answering what agents ask (works from any device). The owner
intends to port Folio. No port is scheduled yet; the goal now is that features planned from here on account for the ports.

## Decision

1. **Targets, in order:** macOS desktop (full role), then iOS for iPhone and iPad as a **companion** (Inbox and answering, reading
   documents, diffs and history; no folder watching, no Tectonic, no local connectors). **Linux later.** Windows stays the
   primary platform.
2. **The companion is an App Store app**, so notifications work properly (push notifications need a server; see 3).
3. **A phone reaches sessions through both** a desktop Folio acting as hub (paired, authenticated, encrypted) and a server (the
   CC-Docket server idea, or a Folio relay), using the same versioned JSON protocol (ADR 0841 decision 7).
4. **The owner has an Apple Developer account**: macOS builds are signed and notarized, iOS ships through the App Store. (Windows
   stays unsigned, ADR 0704.)
5. **Every ADR about a feature, protocol, stored data or platform service has a Platforms section** (added to
   `0000-adr-template.md`): where the logic lives, platform services behind interfaces, macOS, the iOS companion, OS-neutral data,
   WKWebView compatibility, and Linux notes. Process and tooling ADRs write "Not applicable".

## Consequences

- Features designed now (the session bridge's Inbox panel, Settings > Connections, notifications) must say what the iOS companion
  shows and keep their state in ViewModels.
- Core's 138 case-insensitive path comparisons and its 14 Windows-API files get an audit before the macOS port (filed as a task).
- The shell technology (Avalonia, MAUI, Uno, native) is chosen after a spike (filed as a task); nothing is built for it yet.
- Push notifications for iOS mean a server is required for the full companion experience; the hub alone notifies only while the
  app is open.

## Platforms

This decision defines the section; see the template.

## Alternatives considered

- **Linux first:** cheaper (no signing), but the owner has an Apple account and prefers macOS and iOS.
- **A web app served by the desktop hub as the companion:** cheapest, but weaker notifications on iOS; the owner chose a store app.
- **Hub only or server only:** the hub needs the desktop awake; the server needs someone to run it; the owner wants both.

## References

- `docs/design/platform-ports.md`; ADR 0704 (unsigned on Windows), 0840, 0841; Beads folio-ltg.
