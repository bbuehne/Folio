# 0603. In no-activate mode the Save dialog is the shell's own path prompt

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-u6y.2

## Context

The export asks for a path through `IDialogService.PickSaveFileAsync`, which shows the Win32 common Save dialog. That
dialog always activates (it takes the foreground, which the owner's machine forbids for automated runs, ADR 0114) and is
not practical to drive through UI Automation. The FlaUI smoke test for File > Export > HTML needs to choose a path.
`ShowErrorAsync` already swaps `MessageBox` for `ShellDialog` in no-activate mode for the same reason.

## Decision

- In no-activate mode (`ShellActivation.NoActivate`: UI tests and automation with an overridden data dir),
  `DialogService.PickSaveFileAsync` shows `ShellDialog.ShowTextPrompt` titled like the request (`SaveFileRequest.Title`,
  default "Save As"), pre-filled with the suggested name in the initial folder. It accepts a full path whose folder
  exists, adds the first filter's extension when the name has none (as `AddExtension` does), and asks the same
  replace question for an existing file. Outside no-activate mode nothing changes, except that the common dialog now uses
  the request's title.
- `SaveFileRequest` gained an optional `Title` (init property), so Save As keeps "Save As" and the export says
  "Export to HTML".

## Consequences

- Save As in no-activate mode also uses the prompt. No existing UI test drives Save As's dialog (checked:
  `CommandPaletteTests` only looks at the palette entry).
- The real common dialog is not exercised by UI tests (it was not before either).
