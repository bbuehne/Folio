# image

The image view (folio-d64.9, ADR 0875). Shown in the preview pane by `LivePreview` (`../render/preview.ts`) for documents whose language is
`image` (a file the host describes with `image.show`) or `svg` (the text of the document).

| File | Role |
|---|---|
| `loadPicture.ts` | Loads a picture out of sight and checks its size in pixels before anything decodes it. `MAX_PIXELS` is the same as in `RasterImage.cs`. |
| `imageView.ts`, `image.css` | `ImageView`: the bar with sizes and zoom, the notes, the picture. It keeps the last whole picture while a file is half written. |

An SVG is only ever shown by an `<img>`, never as elements of the page: there a browser runs no script and loads nothing.

Tests: `tests/unit/image/`, `tests/unit/render/previewImage.test.ts` and `tests/e2e/image.spec.ts`.
