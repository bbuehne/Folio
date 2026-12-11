# 0730. Icons are hand-drawn SVGs rendered to multi-size .ico; generated art only for background plates

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11

## Context

Folio had no icon: the exe, its windows, the installer and the file types registered by ADR 0720 all showed Windows'
generic icons. The owner asked for icons and product art and allowed the local ComfyUI. An image model can suggest a
direction, but its output is a raster with soft, inconsistent detail that does not survive 16 px, and a logo should be an
editable, exact source.

## Decision

- **Direction from a model, drawing by hand.** Four FLUX.1 [schnell] concepts (local ComfyUI, Apache-2.0) set the idea:
  an open folio whose page is turning, in teal and amber, with a refresh arc (Folio is a live window onto files that change).
  The icons themselves are hand-written SVG in `assets/brand/`:
  - `folio-app.svg` (40-256 px) and `folio-app-small.svg` (16-32 px: no arc, two bolder lines, full-bleed tile);
  - `folio-markdown.svg` / `folio-html.svg`: a page with a folded corner and a badge (teal M-arrow for Markdown, amber
    `</>` for HTML), glyphs drawn as strokes (no font dependency), plus `-small` variants with a larger badge and no text lines.
- **Rendering.** `tools/brand/render_icons.py` (resvg-py 0.5.0, Pillow 13.0.0, run with `uv`) writes
  `src/Folio.App.Wpf/Assets/{Folio,Markdown,Html}.ico` with 16, 20, 24, 32 (small variant), 40, 48, 64 and 256 px (full
  drawing). The .ico files are committed so a build never needs Python.
- **Wiring.**
  - `Folio.ico` is the exe's `ApplicationIcon` (exe, taskbar, windows) and `vpk pack --icon` (Setup.exe).
  - `Markdown.ico` / `Html.ico` are copied to `<exe folder>\Assets\`. `FileTypeRegistration` gained `IconFile`; each
    ProgID's `DefaultIcon` is `"<exe folder>\Assets\<type>.ico",0` (`FileAssociations.TypeIconReference`). Velopack keeps
    the exe in `current\` (ADR 0721), so the path survives updates. The "Open with Folio" verb keeps the app icon.
  - A registration made before this change has the exe icon as `DefaultIcon`, so `IsRegistered` is false and the next
    `Apply` (update hook or settings follower, ADR 0724) rewrites it.
  - `Pack-Folio.ps1` refuses to pack when `Assets\Markdown.ico` or `Assets\Html.ico` is missing from the publish folder.
- **Product art.** Generated images are used only as backgrounds. `tools/brand/compose_art.py` puts the real icon on two
  FLUX.1 [schnell] plates (`assets/brand/plates/`, with prompts and seeds in its README) to make the README banner
  (`assets/brand/readme-banner.png`, 1280x333) and the Velopack splash (`assets/brand/installer-splash.png`, 600x400,
  `vpk pack --splashImage`). No text is generated or rendered into images (no font licensing question, no garbled
  lettering); the README's own heading names the product.

## Consequences

- Changing the icon means editing the SVG and rerunning the two scripts; the outputs are reviewed by eye and committed.
- Only FLUX.1 [schnell] (Apache-2.0) is used for anything committed; the other local models have non-commercial or unclear
  licences and are not used.
- Explorer caches icons: after an update the new file-type icons may only appear after Explorer refreshes its icon cache.
  This is not verified on a real install yet (owner's Windows Sandbox test, folio-4x5.8).
- Revisit: a light/dark or Windows 11 "Fluent" tile variant, a monochrome taskbar overlay, and a wordmark once Folio has a
  chosen (OFL) brand font.
