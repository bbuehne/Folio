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
- **Writes keep WPF.** *(Superseded by the folio-264 amendment below: writes now go through Win32 too.)* `SetDataObject(copy: true)` already retries the OLE set and flush (about 1 s) and *throws* when it still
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

## Measured: what blocks an open (2026-12-12, Windows 11, probe in a scratch process)

| Holder opened with | `OpenClipboard(NULL)` elsewhere | `OpenClipboard(window)` same process | `OpenClipboard(window)` other process |
|---|---|---|---|
| NULL | succeeds (same and other process) | fails, ERROR_ACCESS_DENIED | succeeds |
| a window | fails, ERROR_ACCESS_DENIED | fails, ERROR_ACCESS_DENIED | fails, ERROR_ACCESS_DENIED |

- Programs that hold the clipboard with a window, as OLE and WPF do, block Folio's NULL-owner read with ERROR_ACCESS_DENIED,
  which `ClipboardRetry` retries. Clipboard history is such a holder: OLE's own open, which uses a window, failed under it
  (commit 5053774), and a NULL-owner holder in another process does not block a window open.
- A program that opens with a NULL owner does not block Folio's read, and Folio's read does not block it. A read that
  overlaps such a program's write could see a part-written clipboard. This is accepted (revisit): reading under a
  message-only window of Folio's own would close that gap, at the cost of thread affinity for the reader.
- The first version of the real-clipboard busy tests held the clipboard with `OpenClipboard(NULL)` and so held nothing
  (CI run 48958975728: no exception in 9 ms). They now hold it through a message-only window and check first that an
  `OpenClipboard(NULL)` really fails.

## Not verified
- That 400 ms covers clipboard history on every machine. How long the service holds the clipboard was not measured; the
  assumption is tens of milliseconds (the rich-paste test's own 20 x 50 ms native retry has been enough since commit 5053774).
- WPF's write retry may block the UI thread for up to about 1 s when the clipboard stays held; not measured (folio-264).
  Measured since and fixed: see the amendment below.

## Amendment (folio-264, 2026-12-12): writes go through Win32 with the same bounded retry

**Measured** (`WpfClipboardWriteTests`, a WPF UI thread probed by `UiLatencyProbe` while a message-only window in another
thread holds the clipboard, Windows 11, before the change): with WPF `Clipboard.SetDataObject(copy: true)` the whole write
was one block of the UI thread. Clipboard held 150 ms: text write blocked it 114 ms in one go, rich write 219 ms. Clipboard
held 2 s: the write did **not** fail; it returned only after the holder let go, so the UI thread was blocked for about 2 s
(the probe got no sample inside the call; the class's run took 2.97 s in all, the other three tests about 0.5 s). Over the
250 ms freeze limit of ADR 0801.

WPF offers no way to turn its retry off: `System.Windows.Clipboard.SetDataObject(object, bool)` is the only write entry and
calls `ClipboardCore.SetData(dataObject, copy)` (System.Private.Windows, internal) with its own retry count and delay
(dotnet/wpf `clipboard.cs`, read through Context7 2026-12-12). The WinForms `SetDataObject(data, copy, retryTimes,
retryDelay)` overload does not exist in WPF.

**Decision.**
- `WpfClipboard.SetTextAsync`/`SetRichTextAsync` write through `Win32ClipboardWriter` (App.Wpf) under Core
  `ClipboardRetry.RunAsync`, the same policy as reads (400 ms budget, async waits 10..100 ms, only CLIPBRD_E_CANT_OPEN and
  HRESULT_FROM_WIN32(ERROR_ACCESS_DENIED) retried). One attempt: create a message-only window on the calling thread,
  `OpenClipboard(window)` (a NULL owner would make `SetClipboardData` fail after `EmptyClipboard`), `EmptyClipboard`, place
  each format with `GlobalAlloc(GMEM_MOVEABLE)` + `SetClipboardData`, `CloseClipboard`, destroy the window. Nothing waits
  inside an attempt; the waits between attempts are awaited, so the UI thread keeps pumping.
- **Formats and bytes** (Core `ClipboardEncoding`, pure, unit tested): text is CF_UNICODETEXT, UTF-16 + NUL (Windows
  synthesizes CF_TEXT, CF_OEMTEXT and CF_LOCALE from it, as it did for WPF's write). Rich copy places, in this order,
  "HTML Format" (the CF_HTML bytes exactly as built + one NUL), "Rich Text Format" (ASCII + NUL; a character outside
  ASCII, which the writers never emit, becomes `\uN?` rather than being lost) and CF_UNICODETEXT. WPF's extra
  `System.String` (.NET serialized) format is no longer placed; WPF's `GetText` and every native reader use CF_UNICODETEXT.
- **Kept after Folio exits.** The formats are placed as memory blocks, not by delayed rendering, so there is nothing to
  flush: the system owns them once `SetClipboardData` succeeds, as after WPF's `OleFlushClipboard`. Destroying the owner
  window right after `CloseClipboard` does not remove them (the system sends `WM_RENDERALLFORMATS` only for delayed formats).
  Tested by writing from a thread that then ends and reading from another.
- **Failure is reported** as before, now as `ClipboardUnavailableException` (an `IOException`, `Busy`, `HResult`,
  `Attempts`; message "Another program is using the clipboard ... Try again." or "could not be written (error 0x...)").
  Copy as Rich Text shows it in its error dialog (it catches `IOException`, ADR 0620); Copy Path and Copy Path of Selected
  Item go to the command failure reporter's error dialog. A write that could not open the clipboard leaves it unchanged
  (tested); one that fails after `EmptyClipboard` (out of memory, a refused format) may leave only the formats placed before.
- **Writes run one at a time** (a `SemaphoreSlim` in `WpfClipboard`), so two copies in quick succession while the clipboard
  is held land in the order asked for.
- No OLE is used for writes any more, so they no longer need an STA thread; the UI thread is still where they are called.

**Measured after** (same tests, 2026-12-12): held 150 ms, text written 41 ms after the holder let go, longest UI-thread
block 3.9 ms (posted message) / 5.8 ms (Input priority); rich write 2.9 / 15.9 ms. Held 2 s: busy exception after 420 ms
(text) and both writes failed by 848 ms, while the clipboard was still held; longest block 6.9 / 14.1 ms over 28 + 27 samples.
A second run: 3.8 / 0.9, 3.6 / 19.9 and 4.3 / 15.7 ms, busy after 412 ms.

**Consequences.** A copy while clipboard history holds the clipboard waits up to 400 ms without freezing the window, then
says so. EmptyClipboard sends `WM_DESTROYCLIPBOARD` to the previous owner; a hung previous owner can still stall it, as it
could stall OLE's `OleSetClipboard` before (not measured).

**Not verified.** Pasting the Win32-written formats into Word and Outlook (not automated; the CF_HTML bytes, the RTF and the
text are checked byte for byte, and a WPF RichTextBox pastes the RTF in `RichClipboardPasteTests`); behaviour against real
clipboard history rather than the test's holder window.
