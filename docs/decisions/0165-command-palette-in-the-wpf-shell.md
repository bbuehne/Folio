# 0165. Command palette in the WPF shell

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-72m.15.

## Context

SPEC 5.10 wants shortcuts for everything common and a Command Palette on Ctrl+Shift+P. ADR 0025 and 0064 give one
command registry (`ICommandRegistry`) and have pages forward registry gestures through `command.invoke`. Folio.Core and
Folio.ViewModels must stay UI-free (SPEC 3), and a WinUI 3 port rewrites only what is in `Folio.App.Wpf`.

## Decision

**Where it lives.** The palette is a WPF window in the shell (`CommandPaletteWindow`), not part of the web layer. All logic is in
`Folio.ViewModels`: `CommandPaletteViewModel` (query, items, selection, running), `CommandPaletteFilter` (ranking) and the
`ICommandPalettePresenter` seam, like the settings window (ADR 0161). Reasons: the registry is in ViewModels, so a web palette would
need a second copy of the command list and its enabled states over the bridge; the palette must work with no document open
(empty window) and over HTML pages that have no bridge; and keyboard-only use and UI Automation are native in WPF.

**Command and gesture.** `app.commandPalette` ("Show Command Palette", category App) has the default gesture `Ctrl+Shift+P`, a View
menu item, and is enabled once the shell attaches a presenter (`AppViewModel.AttachCommandPalette`). Because it is a registry
command with a gesture, `EditorShortcuts.FromCommands` already lists it in `bridge.hello` `forwardedShortcuts`: the page's capture-phase
router (ADR 0025) swallows the chord before Monaco and sends `command.invoke`, so it works with focus inside WebView2/Monaco.
Monaco's own quick command palette is not bundled (monacoSetup.ts), so there is nothing to unbind.

**Behaviour.**
- It lists every command in the registry (category, name, shortcut). It reads `ICommandRegistry.Commands` each time it opens, so
  commands registered by later milestones appear without palette changes.
- Filtering is fuzzy with ranking: each whitespace-separated word must match; a word scores highest at the start of the name, then at a
  word start, then as a substring, then as a subsequence of letters ("svas" finds "Save As..."), then against "category name", and
  last against the id. Ties keep registry order (category, then name). Subsequence matching is included because people type
  abbreviations; real substrings still outrank it, so exact typing is never buried.
- Enter runs the highlighted command; Up/Down/PageUp/PageDown move the highlight (wrapping); Escape, losing focus and running a command
  close it. The palette closes before the command runs so the command's dialogs and windows belong to the document window.
- Disabled commands are listed, greyed, exposed as disabled to UI Automation ("..., unavailable"), never auto-selected when an enabled
  one exists, and do nothing on Enter: the palette stays open and its status line says so. The state is re-checked at run time.
- A command that throws is shown through the same error dialog as menu commands (`IDialogService.ShowErrorAsync`).
- Every control has an AutomationId (`CommandPalette`, `PaletteQuery`, `PaletteList`, `Palette_<commandId>`, `PaletteRun`,
  `PaletteStatus`) and an accessible name; the status line is a polite live region. The Run button exists for pointer and UI
  Automation use; it is not a tab stop.

**New default shortcuts.** `Ctrl+Shift+P` palette; `Ctrl+1` / `Ctrl+2` / `Ctrl+3` Raw / Rendered / Split view; `Ctrl+Shift+C` Copy Path (as
Windows Explorer's "Copy as path"). Not bound on purpose: Revert (destructive), Move Tab to New Window and Merge All Windows (rare;
palette and menu), `Ctrl+P` and `Ctrl+Shift+F` (SPEC 5.7 Quick Open and Find in Files, not built yet), and the zoom keys (page-owned, SPEC 5.2).
None of the new chords is a Monaco default that the app wants to keep; Monaco's Ctrl+K chords start with `Ctrl+K`, and the forwarded table wins over Monaco
anyway. A test fails if the defaults collide with each other or with the reserved set (Ctrl+P, Ctrl+Shift+F, zoom, Ctrl+B/I/K/F/H/Z/Y).

## Consequences

- A WinUI 3 port rewrites `CommandPaletteWindow` and its presenter only.
- Palette rows are a snapshot: enabled state changes while the palette is open show on the next keystroke, not live (the run-time check keeps it safe).
- User keybinding overrides (the settings table promised in ADR 0064) are still not implemented; the palette shows registry defaults and will show overrides once
  `FolioCommand` exposes the effective gesture.
- Focus return to the editor after the palette closes is left to Windows (the owner window is reactivated); not verified with a real WebView2 editor.
- Isolated user-HTML WebViews have no bridge, so Ctrl+Shift+P pressed with focus inside rendered user HTML does not reach the palette unless the host handles the key at the WebView2
  level; that is the WebHost layer's job and was out of scope for this task.

## Alternatives considered

- **Palette in the web layer (Monaco quick-pick or a custom overlay):** needs the command list pushed over the bridge, fails with no document open and over user HTML.
- **Pure substring filter:** simpler, but "svas"-style abbreviations are common in palettes; ranking keeps exact matches first.
- **Hiding disabled commands:** hides what exists and why it is unavailable; SPEC asks for them shown as disabled.

## References

- SPEC 5.10, 3.2; ADR 0025, 0064, 0114, 0161
- Beads: folio-72m.15

## Amendment 2026-12-22 (folio-cb6)

Shortcuts can be changed now, in Settings > Keyboard (ADR 0866). The palette shows the shortcut in effect.
