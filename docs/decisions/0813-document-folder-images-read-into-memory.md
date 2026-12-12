# 0813. Document-folder images are read into memory and closed before the response is set

- **Status:** Accepted (revisit)
- **Date:** 2026-12-12
- **Task:** folio-64r (M8, discovered from folio-53e); amends ADR 0233 (how a served image is read) and closes the
  "outside Core, not fixed here" item of ADR 0375

## Context

`RequestBlocker.ServeDocumentFile` (App.Wpf) answered an image request to the document-folder host with an open
`FileStream` (`FileShare.ReadWrite | Delete`) as the response body. The Explorer preview handler
(`PreviewWebView.DocumentImage`) did the same. WebView2 reads a response stream later, on its own background thread, and
does not dispose it: Microsoft's "Working with local content" page wraps the stream in a class that disposes it at end of
data for exactly this reason (WebView2Feedback issue 2513), checked through Context7 for this ADR. So the image stayed open
until WebView2 had read it and the finalizer had run, an unbounded time. On Windows any open handle makes another program's
rename over the file (the usual atomic save) fail with access denied (ADR 0375); this was rechecked on the test machine by
`An_open_file_stream_does_block_the_rename_over_so_the_test_above_can_fail`.

The user-content HTML view (ADR 0401) already read files whole and served a `MemoryStream`.

## Decision

- New Core `DocumentFolderFiles.Load(folder, host, uri)`: `Resolve` (unchanged rules), then
  `SharedFile.ReadUpTo(path, MaxFileBytes + 1)`: one open with `FileShare.ReadWrite | Delete`, one read sized from the
  length, closed before returning. Result `DocumentFileContent` (bytes, type, path, reason, `DocumentFileProblem`).
  A missing file at read time is `NotFound`; an I/O or access error is `Refused`; a file that grew past the cap between
  the stat and the read is `TooLarge`.
- **Size: keep the existing 64 MiB cap (`MaxFileBytes`), no streaming path.** A preview image larger than that is
  already refused by `Resolve` (ADR 0233); holding a whole image of up to 64 MiB in memory for the lifetime of the
  response is acceptable for a preview, and a file stream for large files would bring the bug back for exactly the files
  that take longest to read. Answer for refused, missing, too large or unreadable: 404 `text/plain` with no body, as
  before.
- App.Wpf `ServeDocumentFile` takes a deferral, runs `Load` on the thread pool (the old code opened the file on the
  WebView2 thread and let WebView2 read it on its own thread; a 64 MiB read on the WebView2 thread would stall it), and
  sets the response back on the WebView2 thread's dispatcher context, like `FetchRemoteImage` (ADR 0407). Every path
  sets a response before completing the deferral; a disposed blocker or a closed view answers 404 if it still can.
- Headers unchanged, now built by Core `DocumentFolderFiles.ResponseHeaders(type)`:
  `Content-Type: <extension's type>`, `Cache-Control: no-store`, `X-Content-Type-Options: nosniff`.
  Content types unchanged (the extension table). Range requests were not handled before and are not now: `<img>` does
  not send them, and audio and video are not served (ADR 0233).
- The Explorer preview handler uses the same `Load`, synchronously on its thread (its handler sets the response inline
  and that thread is not known to have a synchronization context to return to); its headers stay `Content-Type` only,
  as before.

## Consequences

- The file is open only for the read itself (microseconds for a small image, a few milliseconds for tens of MB from
  cache, ADR 0375 table). During that read writers, truncation and deletes are never refused (the sharing); a rename
  over the file in that window can still fail (ADR 0375: unavoidable for any reader). After the response is set nothing
  of Folio's holds the file.
- Memory: each in-flight image is a byte array the size of the file (at most 64 MiB) until WebView2 releases the
  response stream; the `MemoryStream` holds no OS handle, so a late release costs only memory.
- Tests: Core `DocumentFolderFilesLoadTests` (12: bytes, types, headers, refused, missing, too large, 50 renames over
  the image right after a served request, rewrite/rename away/delete right after, the held-stream premise, writers and
  deleters never refused while 32 MiB reads run in a loop). Written, not run (needs a desktop, folio-8gx.14): App.Wpf
  `ContentPolicyTests.A_served_image_is_not_held_open_so_an_agent_can_rename_over_it` (real WebView2).
- Not verified: the real-WebView2 path of the change (deferral, response set after the read) was not run on this
  machine; it mirrors the remote-image path, which is covered by the window suites.
- Not changed, found on the way: `HtmlExportImages` (HTML export) reads document-folder images with
  `File.ReadAllBytesAsync` (`FileShare.Read`), which refuses a writer for the duration of that read; filed as folio-kmr (also `RichClipboard`).
