# 0244. Paste image: the host reads the clipboard and saves the asset

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.15.

## Decision

- The page detects a paste with an image and no text, then sends `clipboard.pasteImage {docId}` (request, 30 s). No base64 crosses the page: the host reads
  the image through `IClipboard.GetImageAsync` on the UI thread. This replaces the `{docId, mime, data}` payload that ARCHITECTURE listed.
- Core `ImageAssets.SaveNew` writes `<docfolder>/assets/image-yyyyMMdd-HHmmss[-n].<ext>` (png, jpg, jpeg, gif, bmp, webp; 256 MiB cap): temp file, then
  `File.Move(overwrite:false)`, retrying with a numeric suffix on collision, so an existing file is never overwritten. `assets/` is created if needed; an `assets`
  that is a file or a link is refused.
- The host answers `{relativePath}` with forward slashes; the page inserts `![alt](assets/name.png)`, alt being the selected text.
- Untitled documents are refused ("save first", Forbidden) and read-only documents are refused (Forbidden), each with an error dialog. No image on the clipboard
  answers NotFound silently and the page falls back to a normal paste. Only the new image file is ever written; the document is untouched.
- `WpfClipboard` reads the `PNG` clipboard format, falling back to `GetImage()` encoded as PNG. Amended by ADR 0812: reads go
  through Win32 (PNG, else CF_DIB) with a bounded retry, and a clipboard that cannot be read shows an error instead of NotFound.
