# 0611. Print the export document in a hidden, locked-down WebView2

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-u6y.1

## Context

WebView2 can print any page (`PrintToPdfStreamAsync`, `PrintAsync`, `ShowPrintUI`). Printing the live editor page would
print the editor chrome, depend on the current view mode, and hold the bridge-bearing page busy.

## Decision

- Print the **export document** (`export.html`, images embedded by Core) in a hidden `PrintDocumentView` created on the
  user-content environment (own process and data folder, the same environment as isolated HTML, ADR 0400s). The user's
  document therefore never reaches a bridge-bearing page.
- **Lockdown:** no bridge, no host objects, no web messages, scripts disabled (`UserContentLockdown.ApplySettings`,
  scriptsEnabled false), context menus off. The document is served from memory at `https://folio-print.invalid/document.html`
  through `WebResourceRequested`; every other request is answered 403 (recorded in `RefusedRequests`). Navigation,
  frame navigation, new windows, downloads, permissions, basic-auth and client-certificate requests are blocked. A process
  failure fails the job. The view lives in a never-shown, no-activate offscreen top-level window and is disposed after each
  job; jobs are serialised.
- **Readiness:** wait for `NavigationCompleted`, then `document.fonts.ready` through the DevTools protocol
  (`Runtime.evaluate` works with scripts disabled).
- **Export to PDF:** `PrintToPdfStreamAsync` to bytes, check the `%PDF-` magic, then Core `PdfExportFile.Write` (atomic,
  never the source document).
- **Print:** the WPF `PrintDialog` (UI thread) supplies printer, copies, collation, duplex, colour, orientation, paper and
  page range, mapped by the pure `PrintJobChoices.FromDialog` onto `CoreWebView2PrintSettings`, then `PrintAsync`.
  `ShowPrintUI` was rejected: its owner would be the hidden window and it returns no result to report.
- Omissions (missing images, diagram errors) are reported after a PDF export, not for Print.
- No new dependency (`System.Printing` is part of WPF); THIRD_PARTY_NOTICES.md unchanged.

## Consequences

Printing and PDF share one path and one lockdown. The system dialog is the one piece not testable without a printer.

## Not verified

`PrintAsync` against a real printer; the system print dialog's behaviour when the app window is the owner in the real app;
the WPF and FlaUI tests were compiled but not run in this task (another agent owned the desktop).
