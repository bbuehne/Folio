# NNNN. Title in plain words

- **Status:** Accepted | Accepted (revisit) | Proposed | Superseded by NNNN
- **Date:** YYYY-MM-DD

## Context

What problem or question forced a decision. Facts only, with their source.
Say what you could not verify.

## Decision

What we do, in one short paragraph or a few bullets.

## Consequences

What becomes easier, what becomes harder, and what other work this creates.
Name the Beads tasks that must act on it.

## Platforms

Required for any decision about a feature, a protocol, stored data or a platform service (ADR 0842; checklist in
`docs/design/platform-ports.md` section 6). Write "Not applicable: <reason>" for process or tooling decisions.

- **Logic:** where it lives (Core / ViewModels / web layer); the shell only draws and wires.
- **Platform services:** which it needs (file watching, IPC, shell integration, notifications, secrets, printing, processes),
  each behind an interface, and the Windows implementation today.
- **macOS:** what changes (FSEvents, Unix socket, Finder/Quick Look, notarized app), or "same".
- **iOS companion (iPhone, iPad):** what it shows or does, or "desktop only" and what the companion shows instead.
- **Data and protocol:** OS-neutral (no registry keys, pipe names or Windows-only types stored or sent; paths normalized with a
  stated case rule); versioned.
- **Web layer:** works in WKWebView as well as WebView2 (no WebView2-specific API outside the bridge transport adapter); touch
  and narrow widths, if the companion shows it.
- **Linux (later):** anything a Linux port would need that the above does not cover (case-sensitive paths, inotify limits).

## Alternatives considered

- **Option:** why it was not chosen.

## References

- SPEC sections, ARCHITECTURE sections, Beads ids.
- Documentation URLs for every library or tool fact stated above.

<!--
Rules (see README.md in this folder):
- File name: NNNN-kebab-title.md, numbers never reused.
- "Accepted": the owner decided it, or SPEC.md fixes it.
- "Accepted (revisit)": an agent's judgment call (SPEC 9.3); the owner reviews it later.
- "Proposed": the decision is deferred to a named task.
- To change a decision, write a new ADR and set the old one to "Superseded by NNNN".
- Keep it short: typically 20-60 lines.
-->
