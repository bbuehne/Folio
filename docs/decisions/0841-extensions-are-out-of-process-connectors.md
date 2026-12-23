# 0841. Extensions are out-of-process connectors, not in-process plugins

- **Status:** Accepted, amended by [ADR 0882](0882-issue-lists-from-eponine.md) (Folio may read data from a service itself, under five conditions)
- **Date:** 2026-12-18
- **Decided by:** the owner, after the comparison in `docs/design/claude-session-bridge.md` section 10
- **Builds on:** [ADR 0840](0840-claude-session-bridge-protocol.md) (session bridge protocol, `inbox` pipe capability)

## Context

The session bridge (Claude sessions and CC-Docket to Folio) raised the question of how tool-to-tool bridges plug into Folio: the
owner wants no hard dependency between CC-Docket and Folio, at worst a switch. The owner also intends to port Folio, and this
functionality, to other platforms including mobile.

## Decision

1. **Integrations are out-of-process connectors.** A connector is a separate program that talks to Folio only through a versioned
   message protocol (ADR 0840's inbox protocol is the first). It never runs inside Folio's process and never touches Folio's
   memory, documents, files or web views directly. `folio bridge` (Claude sessions through the `folio-link` mod) is the first
   connector.
2. **Folio knows no specific tool.** Nothing tool-specific (CC-Docket, Claude Code) is in Folio's code; it lives in the connector.
   Folio understands sessions, items, answers and capabilities.
3. **Every connector can be switched off.** Settings > Connections lists connectors (known and currently connected), each with an
   on/off switch, what it may do (its capabilities, for example "show items and receive your answers") and its state.
4. **Folio draws connector UI.** A connector describes what to show (items, options, text); Folio renders it with its own
   controls, theme and accessibility. Free-form connector UI, if ever needed, would be a sandboxed web page like user HTML today
   (SPEC 5.6), never native code.
5. **Content extensions** (new renderers, diagram types, editor actions), if a need appears, are sandboxed web modules in the web
   layer (like the Mermaid and Vega renderers): no file or network access, no bridge. Not built now; needs its own ADR.
6. **No in-process .NET plugins.** Folio does not load third-party assemblies.
7. **The protocol stays transport-neutral.** Messages are plain JSON and do not depend on the named pipe, so the same protocol can
   run over a socket or WebSocket on platforms without Windows pipes, and from a remote server (mobile cannot host local
   connectors the same way). Transport, authentication and encryption for anything beyond the current user on this machine are a
   separate design (concept section 10, the docket-server idea).

## Consequences

- A bug or crash in a connector cannot take Folio or unsaved work down; Folio sees a dropped connection.
- Connectors survive a port of Folio's shell (WinUI, Avalonia, macOS, Linux, mobile): they depend on the protocol, not on WPF.
- Each new kind of integration needs protocol design first (new messages, a capability), which is slower than a free-form plugin
  API, and is the point: Folio validates and decides what any connector can do.
- Connectors can be written in any language that reads and writes JSON lines, including Claude Code mods.

## Alternatives considered

- **In-process .NET plugins:** most capable and fastest, but a plugin runs with Folio's full rights (.NET cannot sandbox code in one
  process), can crash or freeze Folio, is tied to Folio's .NET version and to WPF, and would break on every platform port.
- **A separate extension-host process running .NET plugins (VS Code's model):** isolates crashes but still needs a large, stable
  API surface and keeps plugins .NET-only; the message protocol gives the isolation without it.
