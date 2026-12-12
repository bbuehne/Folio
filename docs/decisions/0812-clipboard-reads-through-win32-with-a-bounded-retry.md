# 0812. Clipboard reads go through Win32 with a bounded retry; a clipboard that cannot be read is reported

- **Status:** Accepted (revisit)
- **Date:** 2026-12-12
- **Task:** folio-9om (M8); amends ADR 0244 (paste image) on how the host reads the clipboard

## Context

With Windows clipboard history on, its service (cbdhsvc) opens the clipboard for a moment after every change, and Win+V
pastes while it holds it. `OpenClipboard` then fails with ERROR_ACCESS_DENIED (OLE: CLIPBRD_E_CANT_OPEN). In .NET 10 WPF's
`Clipboard` is built on the shared `ClipboardCore` (System.Private.Windows): it retries `OleGetClipboard` and
`OleSetClipboard`/`OleFlushClipboard` up to 10 more times, 100 ms apart, on any failure. But the *read* that follows goes through
the OLE clipboard data object, and the adapter (`Composition.NativeToManagedAdapter`) turns a failed `GetData` into null and a
failed `QueryGetData` into false unless the `ClipboardThrowExceptionsForGetAPIs` switch is set, and `GetDataPresent` never throws
(read in the dotnet/winforms and dotnet/wpf sources, 2026-12-12). So `ContainsImage` answers false and `GetText` answers ""
for a held clipboard: "busy" cannot be told from "empty". `RichClipboardPasteTests` saw exactly this (GetText "" in 2 of 4 runs,
commit 5053774).

For users this hit paste image (ADR 0244): the page has already cancelled the browser's paste when it asks the host, the host's
`GetImageAsync` read "no image" and answered `not_found`, and the page did nothing. A paste that silently does nothing.
Text paste into Monaco is Chromium reading the clipboard itself and is not affected by this seam.

## Decision

- **Reads go through Win32** (`Win32ClipboardReader`, App.Wpf): `OpenClipboard(NULL)`; while it is open, the formats are
  checked and copied (`IsClipboardFormatAvailable`, `GetClipboardData`, `GlobalLock`/`GlobalSize`); then `CloseClipboard`.
  A failed open is an HRESULT (HRESULT_FROM_WIN32 of the last error), so busy is a failure, not an empty read.
  Image: the registered "PNG" format when it starts with the PNG signature (cut after IEND: a global block may be padded,
  Core `PngBlock`), else CF_DIB turned into a .bmp file (Core `DibFile` adds the BITMAPFILEHEADER) and re-encoded as PNG with
  WIC after the clipboard is closed. Text: CF_UNICODETEXT up to its NUL.
- **Bounded retry behind a pure seam** (Core `ClipboardRetry.RunAsync`, attempt function, `TimeProvider` and wait injected):
  only CLIPBRD_E_CANT_OPEN and HRESULT_FROM_WIN32(ERROR_ACCESS_DENIED) are retried; any other failure returns at once. Default
  budget 400 ms after the first attempt, waits 10, 20, 40, 80 then 100 ms (about eight attempts), the last wait cut so the
  final attempt is at the budget. The waits are `Task.Delay` awaited on the UI thread, so the UI is not frozen by them; each
  attempt holds the clipboard for a copy only (the 250 ms freeze limit of ADR 0801 is not at risk from the waits).
- **Failure is reported.** `IClipboard.GetImageAsync`/`GetTextAsync` throw `ClipboardUnavailableException` (an `IOException`,
  `HResult` = last code, `Busy`, `Attempts`, `Elapsed`) instead of returning null. Paste image logs a warning with the HRESULT,
  shows the existing error dialog ("Cannot paste the image": another program is using the clipboard, often Windows clipboard
  history; try again, or the code for other failures) and answers `internal`; the page's existing handling stays silent for
  host-explained errors.
- **Writes keep WPF.** `SetDataObject(copy: true)` already retries the OLE set and flush (about 1 s) and *throws* when it still
  fails, so a write is never silent: Copy as Rich Text shows its error (ADR 0620), Copy Path is reported by the command's
  failure reporter. `SetTextAsync` now wraps that `ExternalException` in an `IOException` like `SetRichTextAsync`.

## Consequences

- Reading no longer needs STA or WPF's data object; formats are read under one open, so a read is consistent.
- CF_DIB from a 32-bit bitmap is decoded as BMP: alpha in a DIB is not kept (as with WPF's `GetImage` before); tools that
  keep alpha put "PNG" on the clipboard, which is read first.
- A paste-image that fails now shows a dialog where it used to do nothing.

## Alternatives rejected

- Retrying WPF's reads when they return empty: empty is a valid answer, so every genuine "no image" would wait the whole budget.
- The `ClipboardThrowExceptionsForGetAPIs` switch: `GetDataPresent`/`ContainsImage` still answer false without throwing.
- A synchronous retry loop with `Thread.Sleep` on the UI thread: freezes the window for the whole budget.

## Not verified

- The real-clipboard tests (`Folio.App.Wpf.Tests.WpfClipboardReadTests`) were written but not run by the agent (no desktop);
  in particular that a same-process thread holding `OpenClipboard(NULL)` makes the UI thread's open fail as another process does.
- That 400 ms covers clipboard history on every machine. How long the service holds the clipboard was not measured; the
  assumption is tens of milliseconds (the rich-paste test's own 20 x 50 ms native retry has been enough since commit 5053774).
- WPF's write retry may block the UI thread for up to about 1 s when the clipboard stays held; not measured (folio-264).
